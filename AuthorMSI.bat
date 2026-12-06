@echo off
setlocal enabledelayedexpansion

if "%SdkPath%"=="" (
    set "SdkPath=C:\Program Files (x86)\Windows Kits\10\bin\10.0.28000.0\x86"
)

set "PATH=%SdkPath%;%PATH%"

set "ROOT_DIR=%~dp0"
set "RELEASE_DIR=%ROOT_DIR%SI_Setup\bin\x64\Release"
set "FINAL_MSI=%ROOT_DIR%SylverInk.msi"
set "EN_MSI=%RELEASE_DIR%\en-US\SylverInk.msi"

if not exist "%EN_MSI%" (
    echo [ERROR] Base English MSI not found at: "%EN_MSI%"
    exit /b 1
)

:: Stage all MSI operations locally in %TEMP%
set "WORK_DIR=%TEMP%\SylverInk_MSI_Work"
if exist "%WORK_DIR%" rmdir /s /q "%WORK_DIR%"
mkdir "%WORK_DIR%"

set "WORK_BASE=%WORK_DIR%\SylverInk.msi"
copy /b /y "%EN_MSI%" "%WORK_BASE%"

if not exist "%WORK_BASE%" (
    echo [ERROR] Failed to copy "%EN_MSI%" to "%WORK_BASE%"
    exit /b 1
)

:: Add Culture:LCID pairs separated by spaces (e.g., "es-ES:3082 fr-FR:1036")
set "LOCALES=es-ES:3082"

set "VBS_SCRIPT=%WORK_DIR%\sync_pc.vbs"
(
    echo Set inst = CreateObject^("WindowsInstaller.Installer"^)
    echo Set dbBase = inst.OpenDatabase^(WScript.Arguments^(0^), 0^)
    echo Set viewBase = dbBase.OpenView^("SELECT `Value` FROM `Property` WHERE `Property`='ProductCode'"^)
    echo viewBase.Execute : Set rec = viewBase.Fetch : pc = rec.StringData^(1^)
    echo viewBase.Close
    echo Set dbTarget = inst.OpenDatabase^(WScript.Arguments^(1^), 1^)
    echo Set viewTarget = dbTarget.OpenView^("UPDATE `Property` SET `Value`='" ^& pc ^& "' WHERE `Property`='ProductCode'"^)
    echo viewTarget.Execute : viewTarget.Close
    echo Set viewMedia = dbTarget.OpenView^("UPDATE `Media` SET `Cabinet`='#cab1.cab' WHERE `DiskId`=1"^)
    echo viewMedia.Execute : viewMedia.Close
    echo dbTarget.Commit
) > "%VBS_SCRIPT%"

set "ALL_LCIDS=1033"

for %%L in (%LOCALES%) do (
    for /f "tokens=1,2 delims=:" %%C in ("%%L") do (
        set "CULTURE=%%C"
        set "LCID=%%D"
        set "SRC_MSI=%RELEASE_DIR%\!CULTURE!\SylverInk.msi"
        set "WORK_TARGET=%WORK_DIR%\!CULTURE!.msi"
        set "MST_FILE=%WORK_DIR%\!CULTURE!.mst"

        echo Processing !CULTURE! ^(LCID !LCID!^)...

        if not exist "!SRC_MSI!" (
            echo [ERROR] Could not find localized MSI at: "!SRC_MSI!"
            exit /b 1
        )

        copy /b /y "!SRC_MSI!" "!WORK_TARGET!" >nul

        :: Sync ProductCode, generate transform, and embed it locally on C:\
        cscript //nologo "%VBS_SCRIPT%" "%WORK_BASE%" "!WORK_TARGET!"
        msitran -g "%WORK_BASE%" "!WORK_TARGET!" "!MST_FILE!"
        cscript //nologo "%SdkPath%\wisubstg.vbs" "%WORK_BASE%" "!MST_FILE!" !LCID!

        :: Clean up the uncompressed .cab in the release folder
        del "%RELEASE_DIR%\!CULTURE!\*.cab" 2>nul

        set "ALL_LCIDS=!ALL_LCIDS!,!LCID!"
    )
)

echo Embedding language IDs: %ALL_LCIDS%
cscript //nologo "%SdkPath%\wilangid.vbs" "%WORK_BASE%" Package %ALL_LCIDS%

:: Copy the finished multilingual MSI back to the repository root and clean up %TEMP%
copy /b /y "%WORK_BASE%" "%FINAL_MSI%" >nul
rmdir /s /q "%WORK_DIR%" 2>nul

echo Done. Created %FINAL_MSI%
if /i not "%~1"=="noprompt" pause

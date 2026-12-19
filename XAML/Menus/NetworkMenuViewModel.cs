namespace SylverInk.XAML.Menus;

internal sealed class NetworkMenuViewModel : ViewModelBase
{
    private string _addressCode = string.Empty;

    public string AddressCode
    {
        get => _addressCode;
        set
        {
            _addressCode = value;
            OnPropertyChanged();
        }
    }

    public ICommand ConnectCommand { get; }
    public ICommand CopyCodeCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand ServeCommand { get; }
    public ICommand UnserveCommand { get; }

    internal NetworkMenuViewModel()
    {
        ConnectCommand = new RelayCommand(MenuConnect, CanConnect);
        CopyCodeCommand = new RelayCommand(MenuCopyCode, CanCopyCode);
        DisconnectCommand = new RelayCommand(MenuDisconnect, CanDisconnect);
        ServeCommand = new RelayCommand(MenuServe, CanServe);
        UnserveCommand = new RelayCommand(MenuUnserve, CanUnserve);
    }

    private static bool CanConnect(object? param) => !CurrentDatabase.Client.Active && !CurrentDatabase.Server.Active;

    private static bool CanCopyCode(object? param) => !CurrentDatabase.Client.Active && CurrentDatabase.Server.Active;

    private static bool CanDisconnect(object? param) => CurrentDatabase.Client.Active && !CurrentDatabase.Server.Active;

    private static bool CanServe(object? param) => !CurrentDatabase.Client.Active && !CurrentDatabase.Server.Active;

    private static bool CanUnserve(object? param) => !CurrentDatabase.Client.Active && CurrentDatabase.Server.Active;

    private static void CopyCode()
    {
        try
        {
            if (CurrentDatabase.Server.AddressCode is null)
                return;

            Clipboard.SetText(CurrentDatabase.Server.AddressCode);
        }
        catch (Exception e)
        {
            App.LogException(e);
            EventBus.Publish(new NotificationRequestedEvent(Strings.Tooltip_FailedCopy!));
        }
    }

    private void MenuCopyCode(object? param) => ShowCodePopup();

    private void MenuConnect(object? param)
    {
        AddressCode = string.Empty;
        SaveAddress(param);
    }

    private static void MenuDisconnect(object? param)
    {
        CurrentDatabase.Client.Disconnect();
        CurrentDatabase.Changed = true;
    }

    private async void MenuServe(object? param)
    {
        if (await CurrentDatabase.Server.Serve(0) is false)
            return;

        ShowCodePopup();
    }

    private static void MenuUnserve(object? param) => CurrentDatabase.Server.Close();

    private async void SaveAddress(object? param)
    {
        InputDialogViewModel dialog = new()
        {
            AutomationName = Strings.Label_AddressCode!,
            AutomationHelpText = Strings.ConnectLabelTooltip!,
            SaveButtonContent = Strings.Word_Connect,
        };

        var code = DialogService.ShowDialog(dialog);

        if (code is null)
            return; // Dialog was cancelled.

        if (string.IsNullOrWhiteSpace(code) || code.Length != 6)
        {
            MessageBox.Show(Strings.Message_InvalidAddressCode, Strings.Title_Error, MessageBoxButton.OK);
            return;
        }

        AddressCode = code;
        Database newDB = new();
        AddDatabase(newDB);
        await newDB.Client.Connect(AddressCode);
    }

    private void ShowCodePopup()
    {
        AddressCode = CurrentDatabase.Server.AddressCode ?? string.Empty;

        InputDialogViewModel dialog = new()
        {
            AutomationName = Strings.Label_AddressCode!,
            AutomationHelpText = Strings.ServerCodeLabelTooltip!,
            DialogResult = AddressCode,
            SaveButtonContent = Strings.Word_Copy,
        };

        if (!string.IsNullOrWhiteSpace(DialogService.ShowDialog(dialog)))
            CopyCode();
    }
}

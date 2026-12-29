using Microsoft.Win32;
using System.Globalization;

namespace SylverInk.XAML.ViewModels;

internal sealed class ImageViewViewModel : PopoutViewModel
{
    private ImageContainer? _source;
    private double _zoomLevel = 1.0;

    public ImageContainer? Source
    {
        get => _source;
        set
        {
            _source = value;
            OnPropertyChanged(null);
        }
    }

    public double ZoomLevel
    {
        get => _zoomLevel;
        set
        {
            _zoomLevel = value;
            OnPropertyChanged(null);
        }
    }

    public string ZoomLevelRender => $"{ZoomLevel:P0}";

    public ICommand ExportCommand { get; }

    internal ImageViewViewModel()
    {
        ExportCommand = new RelayCommand(Export);
    }

    private void Export(object? param)
    {
        SaveFileDialog dialog = new()
        {
            AddToRecent = true,
            OverwritePrompt = true,
            Filter = Strings.FileFilter_Image,
            FilterIndex = Source?.CompositedFrames.Count > 1 ? 1 : 2,
            ValidateNames = true,
        };

        if (dialog.ShowDialog() is not true)
            return;

        var path = dialog.FileName;

        if (Source?.CompositedFrames.Count > 1 && !Path.GetExtension(path).Equals(".gif", SystemStringComparison)
            && MessageBox.Show(Strings.Message_ConfirmAnimatedImageExportLoss, Strings.Title_Warning, MessageBoxButton.YesNo) == MessageBoxResult.No)
        {
            return;
        }

        try
        {
            using FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
            stream.Write(Source?.ToByteArray(ImageMimeType.GetImageMimeType(path)));
            stream.Flush();
        }
        catch (Exception ex)
        {
            EventBus.Publish(new NotificationRequestedEvent(Strings.Tooltip_ImageFailedToExport!));
            App.LogException(ex);
            return;
        }

        EventBus.Publish(new NotificationRequestedEvent(string.Format(CultureInfo.CurrentCulture, CacheImageSuccessfullyExported.Format, path)));
    }
}

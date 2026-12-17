namespace SylverInk.XAML.Menus;

internal sealed class HelpMenuViewModel : ViewModelBase
{
    private About? _about;
    private Changelog? _changelog;
    private ReferenceGuide? _referenceGuide;

    public ICommand AboutCommand { get; }
    public ICommand CheckForUpdatesCommand { get; }
    public ICommand OpenChangelogCommand { get; }
    public ICommand OpenReferenceGuideCommand { get; }

    internal HelpMenuViewModel()
    {
        AboutCommand = new RelayCommand(MenuShowAbout);
        CheckForUpdatesCommand = new RelayCommand(CheckForUpdates);
        OpenChangelogCommand = new RelayCommand(OpenChangelog);
        OpenReferenceGuideCommand = new RelayCommand(OpenReferenceGuide);
    }

    private static async void CheckForUpdates(object? param)
    {
        if (await UpdateHandler.CheckForUpdates(true))
            return;

        EventBus.Publish(new NotificationRequestedEvent(UpdateHandler.GracefulExit ? Strings.NoUpdateAvailable! : Strings.FailedUpdateCheck!));
    }

    private void MenuShowAbout(object? param)
    {
        _about?.Close();
        _about = new();
        _about?.Show();
    }

    internal void OpenChangelog(object? param)
    {
        if (_changelog is null || _changelog.IsClosed)
        {
            _changelog?.Close();
            _changelog = new();
            _changelog?.Show();
        }

        _changelog?.Activate();
        _changelog?.Focus();
    }

    internal void OpenReferenceGuide(object? param)
    {
        if (_referenceGuide is null || _referenceGuide.IsClosed)
        {
            _referenceGuide?.Close();
            _referenceGuide = new();
            _referenceGuide?.Show();
        }

        _referenceGuide?.Activate();
        _referenceGuide?.Focus();

        if (param is string uri)
            EventBus.Publish(new HelpHyperlinkNavigateEvent(uri));
    }
}

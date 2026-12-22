using System.Collections.ObjectModel;
using System.Windows.Controls;

namespace SylverInk.XAML.ViewModels;

internal sealed class ReferenceGuideViewModel : ViewModelBase
{
    private readonly Dictionary<string, FlowDocument> _helpDocuments = [];

    internal Dictionary<string, FlowDocument> HelpDocuments => _helpDocuments;
    public ObservableCollection<TreeViewItem> HelpItems { get; } = [];

    public ICommand CloseCommand { get; }

    public EventHandler? RequestClose;

    internal ReferenceGuideViewModel()
    {
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(null, EventArgs.Empty));
    }

    internal FlowDocument? GetHelpDocument(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        if (HelpDocuments.TryGetValue(tag, out var document))
            return document;

        using Stream? stream = GetHelpStream(tag);
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        document = TextConverter.Parse(reader.ReadToEnd(), TextFormat.Markdown);
        document.IsHyphenationEnabled = true;

        HelpDocuments.TryAdd(tag, document);
        return document;
    }
}

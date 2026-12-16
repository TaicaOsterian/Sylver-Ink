using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;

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
        if (HelpDocuments.TryGetValue(tag, out var document))
            return document;

        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"SylverInk.Docs._{CultureInfo.CurrentCulture.LCID}.{tag}.md")
            ?? Assembly.GetExecutingAssembly().GetManifestResourceStream($"SylverInk.Docs._1033.{tag}.md");
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        document = TextConverter.Parse(reader.ReadToEnd(), TextFormat.Markdown);
        document.IsHyphenationEnabled = true;

        HelpDocuments.TryAdd(tag, document);
        return document;
    }
}

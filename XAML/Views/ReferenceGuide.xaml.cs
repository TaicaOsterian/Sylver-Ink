using System.Reflection;

namespace SylverInk.XAML;

/// <summary>
/// Interaction logic for ReferenceGuide.xaml
/// </summary>
public sealed partial class ReferenceGuide : Window
{
    private readonly Dictionary<string, TreeViewItem> _items = [];

    internal bool IsClosed { get; private set; }
    internal ReferenceGuideViewModel ViewModel => (ReferenceGuideViewModel)DataContext;

    internal ReferenceGuide()
    {
        DataContext = new ReferenceGuideViewModel();
        ViewModel.RequestClose += (_, _) => Close();
        InitializeComponent();
        EventBus.Subscribe<HelpHyperlinkNavigateEvent>(OnLinkNavigated);
    }

    private TreeViewItem? CreateNewItem(string name)
    {
        var split = name.Split('.');
        var oldTag = string.Empty;
        var tag = split[3];

        for (int i = 3; i < split.Length - 1; i++)
        {
            if (!_items.TryGetValue(tag, out var newItem))
                newItem = new TreeViewItem()
                {
                    Header = split[i],
                    Tag = tag,
                };

            if (newItem.Parent is null && _items.TryGetValue(oldTag, out var oldItem))
                oldItem?.Items.Add(newItem);

            _items.TryAdd(tag, newItem);

            if (i == split.Length - 2)
                return newItem;

            oldTag = tag;
            tag = $"{tag}.{split[i + 1]}";
        }

        return default;
    }

    private void Drag(object? sender, MouseButtonEventArgs e) => DragMove();

    private void HelpTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (sender is not TreeView)
            return;

        if (e.NewValue is not TreeViewItem item)
            return;

        if (item.Tag is not string tag)
            return;

        try
        {
            HelpBox.Document = ViewModel.GetHelpDocument(tag) ?? new();
            HelpBox.IsReadOnly = true;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        IsClosed = true;
    }

    private void OnLinkNavigated(HelpHyperlinkNavigateEvent e)
    {
        if (e.Target is null)
            return;

        var target = e.Target;
        var header = string.Empty;

        if (target.StartsWith('#') && !target.StartsWith("##", StringComparison.OrdinalIgnoreCase))
            target = target[1..];

        var headerIndex = target.IndexOf("##", StringComparison.OrdinalIgnoreCase);
        if (headerIndex != -1)
        {
            header = target[(headerIndex + 2)..];
            target = headerIndex > 0 ? target[..headerIndex] : string.Empty;
        }

        if (_items.TryGetValue(target, out var item))
        {
            item.IsSelected = true;
            item.BringIntoView();
        }

        if (!string.IsNullOrEmpty(header)
                && HelpBox.Document.Blocks.FirstOrDefault(
                    b => b.Tag is string tag && tag.Equals(header, StringComparison.OrdinalIgnoreCase))
                is Paragraph para)
        {
            HelpBox.Focus();
            HelpBox.CaretPosition = (para.NextBlock ?? para).ContentEnd;
            para.BringIntoView();
        }

        if (!e.Target.StartsWith('#'))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = e.Target,
                UseShellExecute = true,
            });
        }
    }

    private void PreviewMouseLeftDown(object sender, MouseButtonEventArgs e) => ImageContainer.DetectImageDoubleClick(sender, e);

    private void TrySelectIntro()
    {
        if (HelpTree.SelectedItem is not null)
            return;

        if (_items.TryGetValue("Intro", out var intro))
            intro.IsSelected = true;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_items.Count != 0)
        {
            TrySelectIntro();
            return;
        }

        var rawNames = Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(s =>
            s.StartsWith("SylverInk.Docs", StringComparison.OrdinalIgnoreCase)
            && s.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var rawSplit = rawNames[0].Split('.');

        var prefix = $"{rawSplit[0]}.{rawSplit[1]}.{rawSplit[2]}.";
        var suffix = $".{rawSplit[^1]}";

        var names = rawNames.Select(s => s.Replace(prefix, string.Empty).Replace(suffix, string.Empty))
            .ToList();

        var leaves = new HashSet<string>(
            names.Where(name => !names.Any(other => other.StartsWith(name + ".", StringComparison.Ordinal))),
            StringComparer.Ordinal);

        names.Sort((a, b) =>
        {
            if (ReferenceEquals(a, b))
                return 0;

            var aParts = a.Split('.');
            var bParts = b.Split('.');
            var minLen = Math.Min(aParts.Length, bParts.Length);

            var common = 0;
            while (common < minLen && aParts[common] == bParts[common])
                common++;

            if (common == minLen)
                return aParts.Length - bParts.Length;

            var aSibling = string.Join('.', aParts, 0, common + 1);
            var bSibling = string.Join('.', bParts, 0, common + 1);

            var aLeaf = leaves.Contains(aSibling);
            var bLeaf = leaves.Contains(bSibling);
            if (aLeaf != bLeaf)
                return aLeaf ? -1 : 1;

            return string.CompareOrdinal(aSibling, bSibling);
        });

        names = [.. names.Select(s => $"{prefix}{s}{suffix}")];

        try
        {
            for (int i = 0; i < names.Count; i++)
            {
                var item = CreateNewItem(names[i]);
                if (item is null || item.Tag is not string tag)
                    continue;

                using Stream? stream = GetHelpStream(tag);
                if (stream is null)
                    continue;

                using var reader = new StreamReader(stream);
                if (reader.ReadLine() is not string content)
                    continue;

                item.Header = content.TrimStart('#', ' ');
            }

            foreach (var item in _items.Values)
            {
                if (item.Tag is not string tag)
                    continue;

                var split = tag.Split('.');
                if (split.Length == 1)
                    ViewModel.HelpItems.Add(item);
            }

            TrySelectIntro();
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
    }
}

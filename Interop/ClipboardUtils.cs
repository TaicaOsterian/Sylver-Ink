using System.Text;
using System.Windows.Media.Imaging;
using System.Xml;

namespace SylverInk.Interop;

internal static class ClipboardUtils
{
    private static Uri? ExtractHtmlImageUri(string baseHtml)
    {
        var html = baseHtml.ReplaceLineEndings();

        int? fragmentEnd = null;
        int? fragmentStart = null;
        int parse;

        foreach (string line in html.Split(Environment.NewLine))
        {
            var parts = line.Split(':');
            if (parts.Length < 2)
                break;

            switch (parts[0])
            {
                case "EndFragment":
                    if (int.TryParse(parts[1], out parse))
                        fragmentEnd = parse;
                    break;
                case "EndHTML":
                    if (int.TryParse(parts[1], out parse))
                        fragmentEnd ??= parse;
                    break;
                case "StartFragment":
                    if (int.TryParse(parts[1], out parse))
                        fragmentStart = parse;
                    break;
                case "StartHTML":
                    if (int.TryParse(parts[1], out parse))
                        fragmentStart ??= parse;
                    break;
            }
        }

        if (fragmentStart is null || fragmentEnd is null)
            return null;

        // Fragment measurements count UTF8 byte offsets, not string character offsets. If the HTML contains accented letters, emoji, etc. then naively slicing would truncate it.
        var bytes = Encoding.UTF8.GetBytes(baseHtml);
        var htmlFromBytes = Encoding.UTF8.GetString(bytes[(int)fragmentStart..(int)fragmentEnd]);

        using var stringReader = new StringReader(htmlFromBytes);
        using var xmlReader = XmlReader.Create(stringReader, new XmlReaderSettings()
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Ignore,
        });

        if (!xmlReader.ReadToFollowing("img"))
            return null;

        if (xmlReader.GetAttribute("src") is not string src)
            return null;

        return Uri.TryCreate(src, UriKind.Absolute, out var uri) ? uri : null;
    }

    private static ImageContainer? HandleFileDrop(IDataObject e, string format, bool autoConvert)
    {
        if (e.GetData(DataFormats.FileDrop, autoConvert) is not string[] files)
            return null;

        var file = files.FirstOrDefault(f => ImageFileExtensions.Contains(Path.GetExtension(f)));
        return file is null ? null : ImageContainer.Load(file);
    }

    private static ImageContainer? HandleFilePaste(IDataObject e, string format, bool autoConvert) => e.GetData(format, autoConvert) switch
    {
        MemoryStream stream => ImageContainer.FromStream(stream),
        BitmapSource bitmap => ImageContainer.FromSource(bitmap),
        byte[] array => new ImageContainer(array, format),
        _ => null,
    };

    internal static void HandlePaste(object? sender, DataObjectPastingEventArgs e)
    {
        if (sender is not RichTextBox rtb)
            return;

        try
        {
            if (e.DataObject.GetDataPresent(DataFormats.Html))
            {
                if (e.DataObject.GetData(DataFormats.Html) is string html
                    && ExtractHtmlImageUri(html) is Uri uri)
                {
                    _ = ResolveHtmlAndInsertAsync(rtb, uri);
                    e.CancelCommand();
                }
                else if (e.DataObject.GetData(DataFormats.Html) is MemoryStream stream)
                {
                    var buffer = Encoding.UTF8.GetString(stream.GetBuffer());
                    if (ExtractHtmlImageUri(buffer) is not Uri streamUri)
                        return;

                    _ = ResolveHtmlAndInsertAsync(rtb, streamUri);
                    e.CancelCommand();
                }

                return;
            }

            var handlers = new (string Format, Func<IDataObject, string, bool, ImageContainer?> Process, bool AutoConvert)[]
            {
                (DataFormats.Xaml, HandleXamlPaste, false),
                (DataFormats.FileDrop, HandleFileDrop, false),
                ("image/gif", HandleFilePaste, false),
                ("image/jpeg", HandleFilePaste, false),
                ("image/jfif", HandleFilePaste, false),
                ("image/png", HandleFilePaste, false),
                ("image/tiff", HandleFilePaste, false),
                ("GIF", HandleFilePaste, false),
                ("JPEG", HandleFilePaste, false),
                ("JFIF", HandleFilePaste, false),
                ("PNG", HandleFilePaste, false),
                ("TIFF", HandleFilePaste, false),
                (DataFormats.Bitmap, HandleFilePaste, false), // Lossless first...
                (DataFormats.Dib, HandleFilePaste, false),
                (DataFormats.Bitmap, HandleFilePaste, true), // Then lossy.
                (DataFormats.Dib, HandleFilePaste, true),
            };

            foreach (var (format, process, autoConvert) in handlers)
            {
                if (!e.DataObject.GetDataPresent(format, autoConvert))
                    continue;

                if (process(e.DataObject, format, autoConvert) is not ImageContainer img)
                    continue;

                e.CancelCommand();
                InsertImage(rtb, img);
                rtb.Focus();
                return;
            }
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
    }

    private static ImageContainer? HandleXamlPaste(IDataObject e, string format, bool autoConvert)
    {
        var item = e.GetData(DataFormats.Xaml, autoConvert);

        if (item is not string[] files)
            return null;

        var file = files.FirstOrDefault(f => ImageFileExtensions.Contains(Path.GetExtension(f)));
        return file is null ? null : ImageContainer.Load(file);
    }

    private static async Task ResolveHtmlAndInsertAsync(RichTextBox rtb, Uri uri)
    {
        try
        {
            if (await ResolveHtmlImageAsync(uri) is not ImageContainer img)
                return;

            InsertImage(rtb, img);
            rtb.Focus();
        }
        catch (Exception ex)
        {
            App.LogException(ex);
        }
    }

    private static async Task<ImageContainer?> ResolveHtmlImageAsync(Uri uri)
    {
        try
        {
            return await FromUri(uri);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return null;
        }
    }
}

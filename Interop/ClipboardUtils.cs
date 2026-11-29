using SylverInk.Mvvm;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Xml;

namespace SylverInk.Interop;

internal static class ClipboardUtils
{
    private static HttpClient fileClient = new();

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

        using var stringReader = new StringReader(baseHtml.Substring((int)fragmentStart, (int)fragmentEnd - (int)fragmentStart));
        using var xmlReader = XmlReader.Create(stringReader);

        if (!xmlReader.ReadToFollowing("img"))
            return null;

        if (xmlReader.GetAttribute("src") is not string src)
            return null;

        return Uri.TryCreate(src, UriKind.Absolute, out var uri) ? uri : null;
    }

    private static ImageContainer? HandleBitmapPaste(IDataObject e) => HandleImagePaste(e.GetData(DataFormats.Bitmap));

    private static ImageContainer? HandleDibPaste(IDataObject e) => HandleImagePaste(e.GetData(DataFormats.Dib));

    private static ImageContainer? HandleFileDrop(IDataObject e)
    {
        if (e.GetData(DataFormats.FileDrop) is not string[] files)
            return null;

        var file = files.FirstOrDefault(f => ImageFileExtensions.Contains(Path.GetExtension(f)));
        return file is null ? null : ImageContainer.Load(file);
    }

    private static ImageContainer? HandleFileStream(object? data) => data is Stream stream
        ? ImageContainer.FromStream(stream)
        : null;

    private static ImageContainer? HandleGifStream(IDataObject e) => HandleFileStream(e.GetData("GIF"));

    private static ImageContainer? HandleImagePaste(object? data) => data switch
    {
        BitmapSource bitmap => ImageContainer.FromSource(bitmap),
        MemoryStream stream => ImageContainer.FromStream(stream),
        _ => null,
    };

    private static ImageContainer? HandleJpegStream(IDataObject e) => HandleFileStream(e.GetData("JPEG"));

    internal static void HandlePaste(object? sender, DataObjectPastingEventArgs e)
    {
        if (sender is not RichTextBox rtb)
            return;

        try
        {
            if (e.DataObject.GetDataPresent(DataFormats.Html)
                && e.DataObject.GetData(DataFormats.Html) is string html
                && ExtractHtmlImageUri(html) is Uri uri)
            {
                e.CancelCommand();
                _ = ResolveHtmlAndInsertAsync(rtb, uri);
                return;
            }

            var handlers = new (string Format, Func<IDataObject, ImageContainer?> Process)[]
            {
                (DataFormats.FileDrop, HandleFileDrop),
                ("GIF", HandleGifStream),
                ("JPEG", HandleJpegStream),
                ("PNG", HandlePngStream),
                (DataFormats.Bitmap, HandleBitmapPaste),
                (DataFormats.Dib, HandleDibPaste),
            };

            foreach (var (format, process) in handlers)
            {
                if (!e.DataObject.GetDataPresent(format))
                    continue;

                if (process(e.DataObject) is not ImageContainer img)
                    return;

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

    private static ImageContainer? HandlePngStream(IDataObject e) => HandleFileStream(e.GetData("PNG"));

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
            switch (uri.Scheme)
            {
                case "data":
                    return ImageContainer.FromBase64(uri.AbsolutePath);
                case "file":
                    return ImageContainer.Load(uri.LocalPath);
                case "ftp":
                case "ftps":
                case "http":
                case "https":
                    var stream = await fileClient.GetStreamAsync(uri);
                    return ImageContainer.FromStream(stream);
                default:
                    return null;
            }
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return null;
        }
    }
}

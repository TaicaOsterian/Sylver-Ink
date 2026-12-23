using SylverInk.XAML;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: XmlnsDefinition("http://motebeta.com/sylverink/schemas/xaml", "SylverInk.Interop")]
[assembly: XmlnsDefinition("http://motebeta.com/sylverink/schemas/xaml", "SylverInk.Mvvm.Objects")]
[assembly: XmlnsPrefix("http://motebeta.com/sylverink/schemas/xaml", "si")]

namespace SylverInk.Mvvm.Objects;

[ContentProperty(nameof(Payload))]
public sealed class ImageContainer : Image, IDisposable
{
    private readonly List<BitmapSource> _compositedFrames = [];
    private long _currentDelay;
    private readonly DispatcherTimer _delayTimer;
    private bool _disposed;
    private string _format = "image/png";
    private int _frameIndex;
    private readonly List<long> _frameTiming = [];
    private static readonly ConditionalWeakTable<FrameworkElement, object> _hookedMenus = []; // Per-RichTextBox hook registration; ConditionalWeakTable so removed RichTextBoxes don't leak
    private static readonly object _hookSentinel = new();
    private bool _isAnimated;
    private bool _isDeflated;
    private long _lastVisibilityCheck;
    private const int _maxCompositeDimension = 1024;
    private const int _maxDisplayDimension = 2048;
    private byte[] _originalBytes = [];
    private Window? _parentWindow;
    private readonly List<BitmapFrame> _rawFrames = [];
    private static readonly object _renameSeparatorTag = new();
    private static readonly object _renameTag = new();
    private long _ticksElapsed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal List<BitmapSource> CompositedFrames
    {
        get => _compositedFrames;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal long CurrentDelay
    {
        get => _currentDelay;
        private set
        {
            _currentDelay = value;
            _delayTimer.Interval = TimeSpan.FromTicks(Math.Max(1, value / 4));
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DispatcherTimer DelayTimer
    {
        get => _delayTimer;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Format
    {
        get => _format;
        private set => _format = value;
    }

    /// <summary>
    /// The setter for this property explicitly computes the given value modulo the number of frames.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int FrameIndex
    {
        get => _frameIndex;
        set
        {
            _frameIndex = value % CompositedFrames.Count;
            CurrentDelay = FrameTiming[_frameIndex];
            Source = CompositedFrames[_frameIndex];
            TicksElapsed = DateTime.UtcNow.Ticks;
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal List<long> FrameTiming
    {
        get => _frameTiming;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsAnimated
    {
        get => _isAnimated;
        set => _isAnimated = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsDeflated
    {
        get => _isDeflated;
        set => _isDeflated = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal byte[] OriginalBytes
    {
        get => _originalBytes;
        private set => _originalBytes = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Window? ParentWindow
    {
        get => _parentWindow;
        set
        {
            _parentWindow = value;
        }
    }

    public string Payload
    {
        get => ToBase64(true);
        set
        {
            var data = value;
            var name = GetNameFragment(ref data);
            if (!string.IsNullOrWhiteSpace(name))
                AutomationProperties.SetName(this, name);
            var (bytes, format) = DecodeBase64(data);
            OriginalBytes = bytes;
            Format = format;
            BuildFrames();
            Init(format);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal List<BitmapFrame> RawFrames
    {
        get => _rawFrames;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new ImageSource? Source
    {
        get => base.Source;
        set => base.Source = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal long TicksElapsed
    {
        get => _ticksElapsed;
        set
        {
            _ticksElapsed = value;
        }
    }

    private EventHandler? _layoutHandler;

    public ImageContainer() : base()
    {
        _delayTimer = new(DispatcherPriority.Background);
        _delayTimer.Tick += (_, _) =>
        {
            if (DateTime.UtcNow.Ticks - TicksElapsed < CurrentDelay)
                return;

            FrameIndex++;
        };
    }

    internal ImageContainer(byte[] originalBytes, string format = "image/png") : this()
    {
        Format = format;
        OriginalBytes = originalBytes;

        BuildFrames();
        Init(format);

        if (OriginalBytes.Length == 0)
            return;

        if (IsAnimated)
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
    }

    private void BuildFrames()
    {
        if (_compositedFrames.Count > 0 || _originalBytes.Length == 0)
            return;

        int srcWidth, srcHeight;

        using (var probeStream = new MemoryStream(_originalBytes, writable: false))
        {
            var probe = BitmapDecoder.Create(probeStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            _format = !string.IsNullOrWhiteSpace(_format) ? _format! : probe.CodecInfo.MimeTypes.Split(',')[0];
            _isAnimated = probe.CodecInfo.SupportsAnimation && probe.Frames.Count > 1;
            srcWidth = probe.Frames[0].PixelWidth;
            srcHeight = probe.Frames[0].PixelHeight;
        }

        if (!_isAnimated)
        {
            _compositedFrames.Add(DecodeScaled(_originalBytes, srcWidth, srcHeight));
            return;
        }

        using var decodeStream = new MemoryStream(_originalBytes, writable: false);
        var decoder = CreateDecoder(decodeStream, _format);

        _frameTiming.Clear();
        for (int i = 0; i < decoder.Frames.Count; i++)
        {
            ushort rawDelay = 10;
            if (decoder.Frames[i].Metadata is BitmapMetadata meta
                && meta.GetQuery("/grctlext/Delay") is ushort us
                && us > 0)
                rawDelay = us;
            _frameTiming.Add(rawDelay * 100_000L);
        }

        if (decoder is GifBitmapDecoder gif)
        {
            try
            {
                CompositeFrames(gif);
            }
            catch (Exception ex)
            {
                App.LogException(ex);
            }
        }

        if (_compositedFrames.Count == 0)
            _compositedFrames.Add(Snapshot(decoder.Frames[0]));
    }

    private ImageContainer Clone()
    {
        using MemoryStream stream = new(ToByteArray(), writable: false);
        return Decode(stream, _format);
    }

    private void CompositeFrames(GifBitmapDecoder decoder)
    {
        if (decoder.Frames.Count == 0)
            return;

        BitmapMetadata? firstMeta = decoder.Frames[0].Metadata as BitmapMetadata;
        int screenWidth = GetQuery(firstMeta, "/logscrdesc/Width", (ushort)decoder.Frames[0].PixelWidth);
        int screenHeight = GetQuery(firstMeta, "/logscrdesc/Height", (ushort)decoder.Frames[0].PixelHeight);
        if (screenWidth <= 0)
            screenWidth = decoder.Frames[0].PixelWidth;
        if (screenHeight <= 0)
            screenHeight = decoder.Frames[0].PixelHeight;

        for (int i = 0; i < decoder.Frames.Count; i++)
        {
            var metadata = decoder.Frames[i].Metadata as BitmapMetadata;
            int left = GetQuery<ushort>(metadata, "/imgdesc/Left", 0);
            int top = GetQuery<ushort>(metadata, "/imgdesc/Top", 0);
            screenWidth = Math.Max(screenWidth, left + decoder.Frames[i].PixelWidth);
            screenHeight = Math.Max(screenHeight, top + decoder.Frames[i].PixelHeight);
        }

        byte bgIndex = GetQuery<byte>(firstMeta, "/logscrdesc/BackgroundColorIndex", 0);

        int largestDim = Math.Max(screenWidth, screenHeight);
        double scale = largestDim > _maxCompositeDimension ? (double)_maxCompositeDimension / largestDim : 1.0;
        int canvasWidth = Math.Max(1, (int)Math.Round(screenWidth * scale));
        int canvasHeight = Math.Max(1, (int)Math.Round(screenHeight * scale));

        var canvas = new WriteableBitmap(canvasWidth, canvasHeight, 96, 96, PixelFormats.Pbgra32, null);
        int canvasStride = canvasWidth * 4;
        int canvasByteCount = canvasStride * canvasHeight;

        byte[] fillBuffer = new byte[canvasByteCount];
        byte[] frameIndices = new byte[screenWidth * screenHeight];
        byte[] framePixels = new byte[screenWidth * screenHeight * 4];
        byte[] paletteBuffer = new byte[256 * 4];
        byte[] regionBlend = new byte[canvasByteCount];
        byte[] snapshotBuffer = new byte[canvasByteCount];

        for (int i = 0; i < decoder.Frames.Count; i++)
        {
            var frame = decoder.Frames[i];
            var metadata = frame.Metadata as BitmapMetadata;

            int left = GetQuery<ushort>(metadata, "/imgdesc/Left", 0);
            int top = GetQuery<ushort>(metadata, "/imgdesc/Top", 0);
            byte disposal = GetQuery<byte>(metadata, "/grctlext/Disposal", 0);
            if (disposal == 0)
                disposal = 1;
            bool hasTransparency = GetQuery(metadata, "/grctlext/TransparencyFlag", false);
            byte transparentIndex = GetQuery<byte>(metadata, "/grctlext/TransparentColorIndex", 0);

            BitmapPalette? palette = frame.Palette;
            Color bgColor = hasTransparency && palette != null && bgIndex < palette.Colors.Count
                ? palette.Colors[bgIndex]
                : Colors.Transparent;

            int fw = frame.PixelWidth;
            int fh = frame.PixelHeight;

            int clipLeft = Math.Max(0, left);
            int clipTop = Math.Max(0, top);
            int clipRight = Math.Min(screenWidth, left + fw);
            int clipBottom = Math.Min(screenHeight, top + fh);
            int clipWidth = clipRight - clipLeft;
            int clipHeight = clipBottom - clipTop;

            // Disposal = 3 captures the pre-draw state, full canvas.
            if (disposal == 3)
                canvas.CopyPixels(snapshotBuffer, canvasStride, 0);

            if (clipWidth > 0 && clipHeight > 0)
            {
                int srcX = clipLeft - left;
                int srcY = clipTop - top;

                // Map clipped region onto scaled canvas.
                int dstLeft = Math.Clamp((int)Math.Round(clipLeft * scale), 0, canvasWidth);
                int dstTop = Math.Clamp((int)Math.Round(clipTop * scale), 0, canvasHeight);
                int dstRight = Math.Clamp((int)Math.Round(clipRight * scale), dstLeft, canvasWidth);
                int dstBottom = Math.Clamp((int)Math.Round(clipBottom * scale), dstTop, canvasHeight);
                int dstWidth = dstRight - dstLeft;
                int dstHeight = dstBottom - dstTop;

                if (dstWidth > 0 && dstHeight > 0)
                {
                    int dstStride = dstWidth * 4;
                    bool indexed8 = frame.Format == PixelFormats.Indexed8 && palette != null;
                    int bpp = indexed8 ? (frame.Format.BitsPerPixel + 7) / 8 : 1;
                    int frameStride = fw * bpp;
                    int colorCount = 0;

                    // Opaque frames overwrite every pixel, so skip the expensive canvas read entirely.
                    if (hasTransparency)
                        canvas.CopyPixels(new Int32Rect(dstLeft, dstTop, dstWidth, dstHeight), regionBlend, dstStride, 0);

                    if (indexed8)
                    {
                        IList<Color> colors = palette!.Colors;
                        colorCount = colors.Count;

                        // Precompute palette in BGRA bytes once per frame; avoids Color struct lookups per pixel.
                        for (int c = 0; c < colorCount; c++)
                        {
                            Color color = colors[c];
                            int p = c * 4;
                            paletteBuffer[p] = color.B;
                            paletteBuffer[p + 1] = color.G;
                            paletteBuffer[p + 2] = color.R;
                            paletteBuffer[p + 3] = 255;
                        }

                        frame.CopyPixels(frameIndices, frameStride, 0);
                    }
                    else
                    {
                        frame.CopyPixels(framePixels, frameStride, 0);
                    }

                    for (int dy = 0; dy < dstHeight; dy++)
                    {
                        int sy = srcY + (int)((long)dy * clipHeight / dstHeight);
                        int srcRow = sy * frameStride;
                        int dstRow = dy * dstStride;

                        for (int dx = 0; dx < dstWidth; dx++)
                        {
                            int sx = srcX + (int)((long)dx * clipWidth / dstWidth);
                            int d = dstRow + dx * 4;
                            int s = srcRow + sx * bpp;

                            if (bpp == 4 && hasTransparency && framePixels[s + 3] == 0)
                                continue;

                            if (indexed8)
                            {
                                // Nearest-neighbour downsample during the blit.
                                byte idx = frameIndices[s];

                                if (hasTransparency && idx == transparentIndex)
                                    continue;

                                if (idx >= colorCount)
                                    continue;

                                s = idx * 4;
                                regionBlend[d] = paletteBuffer[s];
                                regionBlend[d + 1] = paletteBuffer[s + 1];
                                regionBlend[d + 2] = paletteBuffer[s + 2];
                                regionBlend[d + 3] = 255;
                            }
                            else
                            {
                                // Frame is not Indexed8. GIFs always should be, so this is defensive.
                                regionBlend[d] = framePixels[s];
                                regionBlend[d + 1] = bpp >= 3 ? framePixels[s + 1] : framePixels[s];
                                regionBlend[d + 2] = bpp >= 3 ? framePixels[s + 2] : framePixels[s];
                                regionBlend[d + 3] = bpp == 4 ? framePixels[s + 3] : (byte)255;
                            }
                        }
                    }

                    canvas.WritePixels(new Int32Rect(dstLeft, dstTop, dstWidth, dstHeight), regionBlend, dstStride, 0);
                }
            }

            CompositedFrames.Add(Snapshot(canvas));

            // Disposal semantics (region recomputed in canvas space).
            switch (disposal)
            {
                case 2:
                    // Restore only the visible slice of the frame region.
                    int dstLeft = Math.Clamp((int)Math.Round(clipLeft * scale), 0, canvasWidth);
                    int dstTop = Math.Clamp((int)Math.Round(clipTop * scale), 0, canvasHeight);
                    int dstRight = Math.Clamp((int)Math.Round(clipRight * scale), dstLeft, canvasWidth);
                    int dstBottom = Math.Clamp((int)Math.Round(clipBottom * scale), dstTop, canvasHeight);
                    int dstWidth = dstRight - dstLeft;
                    int dstHeight = dstBottom - dstTop;

                    if (dstWidth <= 0 || dstHeight <= 0)
                        break;

                    int needed = dstWidth * 4 * dstHeight;
                    if (hasTransparency)
                    {
                        Array.Clear(fillBuffer, 0, needed);
                        canvas.WritePixels(new Int32Rect(dstLeft, dstTop, dstWidth, dstHeight), fillBuffer, dstWidth * 4, 0);
                        break;
                    }

                    for (int p = 0; p < needed; p += 4)
                    {
                        fillBuffer[p] = bgColor.B;
                        fillBuffer[p + 1] = bgColor.G;
                        fillBuffer[p + 2] = bgColor.R;
                        fillBuffer[p + 3] = 255;
                    }

                    canvas.WritePixels(new Int32Rect(dstLeft, dstTop, dstWidth, dstHeight), fillBuffer, dstWidth * 4, 0);
                    break;
                case 3:
                    // Restore the entire canvas to the snapshot state.
                    canvas.WritePixels(new Int32Rect(0, 0, canvasWidth, canvasHeight), snapshotBuffer, canvasStride, 0);
                    break;
            }
        }
    }

    private static BitmapDecoder CreateDecoder(Stream stream, string? mime) => mime switch
    {
        "image/bmp" => new BmpBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
        "image/gif" => new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
        "image/jpeg" => new JpegBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
        "image/png" => new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
        "image/tiff" => new TiffBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
        _ => BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad),
    };

    private static ImageContainer Decode(Stream stream, string format = "image/png")
    {
        try
        {
            return new(ReadAllBytes(stream), format);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return new();
        }
    }

    private void Deflate()
    {
        if (_originalBytes.Length == 0)
            ToByteArray();

        if (_originalBytes.Length == 0)
            return;

        _delayTimer.Stop();
        _compositedFrames.Clear();
        _isDeflated = true;
        _rawFrames.Clear();
        Source = null;
    }

    private List<BitmapFrame> DecodeFullResolutionFrames()
    {
        if (_originalBytes.Length == 0)
            return [];

        try
        {
            using var stream = new MemoryStream(_originalBytes, writable: false);
            var decoder = CreateDecoder(stream, _format);
            var frames = new List<BitmapFrame>(decoder.Frames.Count);
            foreach (var frame in decoder.Frames)
                frames.Add(frame);
            return frames;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return [];
        }
    }

    private static BitmapImage DecodeScaled(byte[] originalBytes, int srcWidth, int srcHeight)
    {
        bool tooWide = srcWidth > _maxDisplayDimension;
        bool tooTall = srcHeight > _maxDisplayDimension;

        using var stream = new MemoryStream(originalBytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.None;

        // Setting a single dimension preserves aspect ratio and never upscales.
        if (tooWide && srcWidth >= srcHeight)
            image.DecodePixelWidth = _maxDisplayDimension;
        else if (tooTall)
            image.DecodePixelHeight = _maxDisplayDimension;

        image.EndInit();
        image.Freeze();
        return image;
    }

    internal static void DetectImageDoubleClick(object? sender, MouseButtonEventArgs e)
    {
        if (sender is not RichTextBox box || e.ClickCount != 2)
            return;

        var hitResult = VisualTreeHelper.HitTest(box, e.GetPosition(box));
        if (hitResult?.VisualHit is not DependencyObject hitObject)
            return;

        var container = FindAncestorOrSelf(hitObject);
        if (container == null)
            return;

        container.ExpandImage();
        e.Handled = true;
    }

    private void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            Unload();
            _compositedFrames.Clear();
            _frameTiming.Clear();
            _rawFrames.Clear();
            Source = null;
        }

        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    internal void EvaluateVisibility()
    {
        long now = DateTime.UtcNow.Ticks;
        if (now - _lastVisibilityCheck < 1e6) // At most, refresh ten times per second.
            return;
        _lastVisibilityCheck = now;

        if (!IsVisible || _parentWindow == null || ActualWidth == 0 || ActualHeight == 0)
        {
            UnhookAncestorContextMenu();
            _delayTimer.Stop();
            return;
        }

        try
        {
            HookAncestorContextMenu();

            GeneralTransform transform = TransformToAncestor(_parentWindow);
            Rect controlBounds = transform.TransformBounds(new Rect(0, 0, ActualWidth, ActualHeight));
            Rect windowBounds = new(0, 0, _parentWindow.ActualWidth, _parentWindow.ActualHeight);

            if (windowBounds.IntersectsWith(controlBounds))
                _delayTimer.Start();
            else
                _delayTimer.Stop();
        }
        catch (InvalidOperationException)
        {
            _delayTimer.Stop();
        }
    }

    internal void ExpandImage()
    {
        ImageView view = new();
        view.Construct(Clone());
        view.Show();
    }

    private static ImageContainer? FindAncestorOrSelf(DependencyObject? source)
    {
        if (source is null)
            return null;

        if (source is ImageContainer container)
            return container;

        try
        {
            var parent = VisualTreeHelper.GetParent(source);
            if (parent is ImageContainer parentContainer)
                return parentContainer; // We'll save one call on the stack. Why not?

            return FindAncestorOrSelf(parent);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return null;
        }
    }

    private static ImageContainer? FindImageUnderCursor()
    {
        DependencyObject? current = Mouse.DirectlyOver as DependencyObject;
        return FindAncestorOrSelf(current);
    }

    internal static ImageContainer FromBase64(string data)
    {
        var container = new ImageContainer() { Payload = data };
        return container;
    }

    internal static ImageContainer FromSource(BitmapSource source)
    {
        ImageContainer container = new();

        try
        {
            var normalized = NormalizeClipboardSource(source);
            var snapshot = Snapshot(normalized);

            container.BeginInit();
            container.RawFrames.Add(BitmapFrame.Create(snapshot));
            container.CompositedFrames.Add(snapshot);
            container.Init();
            container.EndInit();
            return container;
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return container;
        }
        finally
        {
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: true);
        }
    }

    internal static ImageContainer FromStream(Stream stream)
    {
        try
        {
            return Decode(stream);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return new();
        }
        finally
        {
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: true);
        }
    }

    internal static string GetNameFragment(ref string data)
    {
        var fragmentIndex = data.IndexOf('#');
        var name = string.Empty;
        if (fragmentIndex != -1)
        {
            name = data[(fragmentIndex + 1)..];
            data = data[..fragmentIndex];
        }
        return name;
    }

    private static bool HasParent(ImageContainer img)
    {
        DependencyObject? p = img;
        while (p is not null)
        {
            p = p is FrameworkElement fe ? fe.Parent : (p as TextElement)?.Parent;
            if (p is FlowDocument)
                return true;
        }
        return false;
    }

    private void HookAncestorContextMenu()
    {
        DependencyObject? current = VisualTreeHelper.GetParent(this);
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.ContextMenu != null)
            {
                bool added = false;
                _hookedMenus.GetValue(fe, _ => { added = true; return _hookSentinel; });
                if (added)
                    fe.ContextMenuOpening += OnAncestorContextMenuOpening;
                return;
            }
            current = VisualTreeHelper.GetParent(current);
        }
    }

    private void Inflate()
    {
        if (!_isDeflated)
            return;

        _isDeflated = false;

        if (_compositedFrames.Count == 0)
            BuildFrames();

        if (_compositedFrames.Count > 0)
        {
            FrameIndex = 0;
            Source = _compositedFrames[0];
        }
    }

    private void Init(string? format = null)
    {
        Format = format ?? "image/png";
        Margin = new Thickness(5, 0, 5, 0);
        if (OriginalBytes.Length == 0)
            ToByteArray(format);
        if (CompositedFrames.Count > 0)
            Source = CompositedFrames[0];
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.DownOnly;
        if (FrameTiming.Count == 0)
            FrameTiming.Add(1_000_000L); // For a static image, apply the software-default delay of 100 milliseconds (here written as 10^6 ticks) to keep other routines happy.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal static ImageContainer Load(string filename)
    {
        try
        {
            var bytes = File.ReadAllBytes(filename);
            using Stream imageStream = new MemoryStream(bytes);

            if (!imageStream.CanRead)
                return new();

            if (imageStream.Length == 0)
                return new();

            return Decode(imageStream);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return new();
        }
    }

    // Pasting a BitmapSource from the clipboard can sometimes leave its alpha channel filled with zeroes.
    private static BitmapSource NormalizeClipboardSource(BitmapSource source)
    {
        var fmt = source.Format;
        if (fmt != PixelFormats.Bgra32 && fmt != PixelFormats.Pbgra32)
            return source;

        int stride = source.PixelWidth * 4;
        byte[] pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);

        bool anyAlpha = false;
        bool anyRgb = false;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] != 0)
            {
                anyAlpha = true;
                break;
            }

            if (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0)
                anyRgb = true;
        }

        if (anyAlpha || !anyRgb)
            return source;

        var fixedBmp = new WriteableBitmap(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Bgr32, null);
        for (int i = 0; i < pixels.Length; i += 4)
            pixels[i + 3] = 0xFF;
        fixedBmp.WritePixels(new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight), pixels, stride, 0);
        fixedBmp.Freeze();
        return fixedBmp;
    }

    private static void OnAncestorContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.ContextMenu is not ContextMenu menu)
            return;

        // Undo any rename item left from a previous open of this (shared) menu.
        for (int i = menu.Items.Count - 1; i >= 0; i--)
        {
            if (menu.Items[i] is FrameworkElement el
                && (ReferenceEquals(el.Tag, _renameTag) || ReferenceEquals(el.Tag, _renameSeparatorTag)))
                menu.Items.RemoveAt(i);
        }

        ImageContainer? target = FindImageUnderCursor();
        if (target is null)
            return;

        var renameItem = new MenuItem
        {
            Header = "Rename...",
            InputGestureText = $"{Strings.Key_Ctrl}+{Strings.Key_Shift}+{HotKey.GetLocalizedKeyName(Key.R)}",
            Tag = _renameTag,
        };

        renameItem.Click += (_, _) =>
        {
            if (fe is RichTextBox rtb)
                target.PromptForRename(rtb);
        };

        menu.Items.Add(new Separator { Tag = _renameSeparatorTag });
        menu.Items.Add(renameItem);
    }

    internal static void OnLoaded(object? sender, EventArgs e)
    {
        if (sender is not ImageContainer container)
            return;

        container.Inflate();
        container.ParentWindow = Window.GetWindow(container);

        if (container.ParentWindow != null)
        {
            container._layoutHandler = (_, _) => container.EvaluateVisibility();
            container.ParentWindow.LayoutUpdated += container._layoutHandler;
        }

        container.EvaluateVisibility();
    }

    private static void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not ImageContainer container)
            return;

        container.Unload();

        //if (!HasParent(container))
        //    container.Deflate();
    }

    internal bool PromptForRename(RichTextBox? box)
    {
        if (box is null)
            return false;

        string currentName = AutomationProperties.GetName(this) ?? string.Empty;

        var dialog = new InputDialogViewModel()
        {
            AutomationName = Strings.Label_AssignAltText!,
            AutomationHelpText = Strings.HelpText_AssignAltTextToImage!,
            DialogText = currentName,
        };

        string? newName = ViewModelBase.DialogService.ShowDialog(dialog, ParentWindow);
        if (newName is null || newName == currentName)
            return false;

        AutomationProperties.SetName(this, newName);
        box.RaiseEvent(new TextChangedEventArgs(TextBoxBase.TextChangedEvent, UndoAction.Create));
        return true;
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        if (stream.CanSeek)
            stream.Position = 0;
        using var mem = new MemoryStream(stream.CanSeek ? (int)stream.Length : 0);
        stream.CopyTo(mem);
        return mem.ToArray();
    }

    protected override bool ShouldSerializeProperty(DependencyProperty dp)
    {
        if (dp == Image.SourceProperty)
            return false;

        return base.ShouldSerializeProperty(dp);
    }

    internal string ToBase64(bool includeName = false) => $"data:{_format};base64,{Convert.ToBase64String(ToByteArray())}{(AutomationProperties.GetName(this) is string name && includeName && !string.IsNullOrWhiteSpace(name) ? $"#{name}" : "")}";

    internal byte[] ToByteArray(string? exportFormat = null)
    {
        // Same-format request returns the original compressed bytes untouched.
        if (_originalBytes.Length > 0
            && (exportFormat is null || exportFormat.Equals(_format, StringComparison.OrdinalIgnoreCase)))
            return _originalBytes;

        exportFormat ??= _format;

        // Pasted images have no original bytes; use the frames we hold.
        List<BitmapFrame> frames = _rawFrames.Count > 0 ? _rawFrames : DecodeFullResolutionFrames();

        if (frames.Count == 0)
            return [];

        BitmapEncoder encoder = exportFormat switch
        {
            "image/bmp" => new BmpBitmapEncoder(),
            "image/gif" => new GifBitmapEncoder(),
            "image/jpeg" => new JpegBitmapEncoder() { QualityLevel = 100 },
            "image/png" => new PngBitmapEncoder() { Interlace = PngInterlaceOption.On },
            "image/tiff" => new TiffBitmapEncoder() { Compression = TiffCompressOption.Lzw },
            _ => new PngBitmapEncoder() { Interlace = PngInterlaceOption.On },
        };

        foreach (BitmapFrame frame in frames)
            encoder.Frames.Add(frame);

        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        _originalBytes = buffer.ToArray();

        if (encoder is GifBitmapEncoder)
        {
            List<long> timing = FrameTiming;
            if (timing.Count != frames.Count)
            {
                timing = new List<long>(frames.Count);
                for (int i = 0; i < frames.Count; i++)
                    timing.Add(1_000_000L); // 100-ms default for pasted images.
            }

            List<BitmapMetadata?> rawMetadata = new(frames.Count);
            foreach (BitmapFrame frame in frames)
                rawMetadata.Add(frame.Metadata as BitmapMetadata);

            _originalBytes = RewriteGif(_originalBytes, timing, rawMetadata);
        }

        return _originalBytes;
    }

    private void UnhookAncestorContextMenu()
    {
        DependencyObject? current = VisualTreeHelper.GetParent(this);
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.ContextMenu != null)
            {
                bool added = true;
                _hookedMenus.GetValue(fe, _ => { added = false; return _hookSentinel; });
                if (added)
                    fe.ContextMenuOpening -= OnAncestorContextMenuOpening;
                _hookedMenus.Remove(fe);
                return;
            }
            current = VisualTreeHelper.GetParent(current);
        }
    }

    internal void Unload()
    {
        DelayTimer.Stop();

        if (ParentWindow is null)
            return;

        if (_layoutHandler is not null)
            ParentWindow.LayoutUpdated -= _layoutHandler;

        _layoutHandler = null;
        ParentWindow = null;

        UnhookAncestorContextMenu();
    }
}

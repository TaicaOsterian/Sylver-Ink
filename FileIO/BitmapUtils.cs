using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace SylverInk.FileIO;

internal static class BitmapUtils
{
    private static readonly HttpClient fileClient = new();

    static BitmapUtils()
    {
        fileClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Sylver-Ink", Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)));
        fileClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://motebeta.com/sylverink; taica@motebeta.com)"));
    }

    /// <summary>
    /// Splits a "format;base64,payload" string (as emitted by
    /// <see cref="ImageContainer.ToBase64"/>) into the MIME type and decoded bytes.
    /// A bare base64 payload with no prefix is also accepted; <paramref name="Format"/>
    /// will be empty in that case so the decoder can sniff it.
    /// </summary>
    internal static (byte[] Bytes, string Format) DecodeBase64(ReadOnlySpan<char> data)
    {
        try
        {
            var format = string.Empty;

            if (data.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                data = data[5..];

            if (data.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                int semi = data.IndexOf(';');
                int comma = semi >= 0 ? data.IndexOf(',') : -1;

                if (semi < 0 || comma <= semi)
                    return ([], string.Empty); // Malformed prefix; caller gets a blank container.

                format = data[..semi].ToString();
                data = data[(comma + 1)..];
            }

            // Exact sizing for the common case (no whitespace - ToBase64 never emits any).
            // Whitespace only inflates Length, so this is a safe upper bound in all cases.
            int exact = (data.Length / 4) * 3;
            if (data.Length >= 1 && data[^1] == '=')
                exact -= data.Length >= 2 && data[^2] == '=' ? 2 : 1;

            var bytes = new byte[Math.Max(0, exact)];

            if (!Convert.TryFromBase64Chars(data, bytes, out int written))
                return ([], format);

            if (written != bytes.Length)
                Array.Resize(ref bytes, written); // Only fires if the input contained whitespace.

            return (bytes, format);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return ([], string.Empty);
        }
    }

    internal static async Task<ImageContainer?> FromUri(Uri uri)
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
                try
                {
                    await using var stream = await fileClient.GetStreamAsync(uri);
                    return ImageContainer.FromStream(stream);
                }
                catch (HttpRequestException ex)
                {
                    switch (ex.StatusCode)
                    {
                        case System.Net.HttpStatusCode.BadGateway:
                        case System.Net.HttpStatusCode.GatewayTimeout:
                        case System.Net.HttpStatusCode.InternalServerError:
                        case System.Net.HttpStatusCode.ServiceUnavailable:
                            EventBus.Publish(new NotificationRequestedEvent(Strings.Error_ImageServerError!));
                            break;
                        case System.Net.HttpStatusCode.Forbidden:
                        case System.Net.HttpStatusCode.Locked:
                        case System.Net.HttpStatusCode.TooManyRequests:
                        case System.Net.HttpStatusCode.Unauthorized:
                            EventBus.Publish(new NotificationRequestedEvent(Strings.Error_ImageForbidden!));
                            break;
                        case System.Net.HttpStatusCode.Gone:
                        case System.Net.HttpStatusCode.NotFound:
                            EventBus.Publish(new NotificationRequestedEvent(Strings.Error_ImageNotFound!));
                            break;
                        default:
                            EventBus.Publish(new NotificationRequestedEvent(Strings.Error_ImageFailedToPaste!));
                            break;
                    }
                    return null;
                }
            default:
                return null;
        }
    }

    private static int GetGlobalColorTableSize(byte[] gif)
    {
        byte packed = gif[10];
        return (packed & 0x80) != 0
            ? 3 * (1 << ((packed & 0x07) + 1))
            : 0;
    }
    private static bool GetMetadataBool(BitmapMetadata? metadata, string query)
    {
        if (metadata is null)
            return false;

        try
        {
            object value = metadata.GetQuery(query);
            return value is bool b && b;
        }
        catch
        {
            return false;
        }
    }

    private static byte? GetMetadataByte(BitmapMetadata? metadata, string query)
    {
        if (metadata is null)
            return null;

        try
        {
            object value = metadata.GetQuery(query);
            return value is null
                ? null
                : Convert.ToByte(value, CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    internal static T GetQuery<T>(BitmapMetadata? metadata, string path, T defaultValue) where T : struct
    {
        if (metadata is null)
            return defaultValue;

        try
        {
            object? value = metadata.GetQuery(path);

            if (value is T typed)
                return typed;

            return value is null
                ? defaultValue
                : (T)Convert.ChangeType(value, typeof(T), CultureInfo.CurrentCulture);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            return defaultValue;
        }
    }

    internal static byte[] RewriteGif(byte[] gifData, List<long> FrameTiming, List<BitmapMetadata?> frameMetadata)
    {
        if (gifData == null || gifData.Length < 13)
            throw new InvalidDataException("Not a valid GIF stream.");

        // Header (6 bytes) + Logical Screen Descriptor (7 bytes).
        int globalColorTableSize = GetGlobalColorTableSize(gifData);
        int position = 13 + globalColorTableSize;

        if (position > gifData.Length)
            throw new InvalidDataException("Truncated GIF header.");

        // Approximate capacity: original data + GCE per frame + loop extension.
        var output = new List<byte>(gifData.Length + 19 + FrameTiming.Count * 8);

        // Copy GIF header, logical screen descriptor, and global color table.
        output.AddRange(gifData.AsSpan(0, position));

        // Animated GIFs normally want a Netscape loop extension.
        WriteNetscapeLoopExtension(output);

        int frameIndex = 0;

        while (position < gifData.Length)
        {
            byte introducer = gifData[position];
            switch (introducer)
            {
                case 0x21: // Extension block.
                    if (position + 1 >= gifData.Length)
                        throw new InvalidDataException("Truncated GIF extension.");

                    byte label = gifData[position + 1];

                    if (label == 0xF9) // Graphic Control Extension.
                    {
                        // Discard the old GCE. We write our own before each image.
                        if (position + 7 >= gifData.Length || gifData[position + 2] != 4)
                            throw new InvalidDataException("Invalid GIF Graphic Control Extension.");

                        position += 8;
                        continue;
                    }

                    // Copy other extensions verbatim.
                    int extensionStart = position;
                    position += 2;
                    SkipSubBlocks(gifData, ref position);

                    output.AddRange(gifData.AsSpan(extensionStart, position - extensionStart));
                    continue;
                case 0x2C: // Image descriptor.
                    if (frameIndex >= FrameTiming.Count)
                        throw new InvalidDataException("GIF has more frames than supplied delays.");

                    WriteGraphicControlExtension(output, FrameTiming[frameIndex] / 100_000L, frameMetadata?[frameIndex]);

                    int imageStart = position;

                    if (position + 9 >= gifData.Length)
                        throw new InvalidDataException("Truncated GIF image descriptor.");

                    byte imagePacked = gifData[position + 9];
                    position += 10;

                    // Skip optional local color table.
                    if ((imagePacked & 0x80) != 0)
                        position += 3 * (1 << ((imagePacked & 0x07) + 1));

                    position++; // LZW minimum code size.
                    SkipSubBlocks(gifData, ref position);

                    // Copy image descriptor, local color table, and LZW data.
                    output.AddRange(gifData.AsSpan(imageStart, position - imageStart));

                    frameIndex++;
                    continue;
                case 0x3B: // Trailer.
                    output.Add(introducer);
                    position = gifData.Length;
                    break;
                default:
                    throw new InvalidDataException("Unexpected GIF block introducer.");
            }
        }

        if (frameIndex != FrameTiming.Count)
            throw new InvalidDataException("GIF has fewer frames than supplied delays.");

        return [.. output];
    }

    private static void SkipSubBlocks(byte[] gif, ref int position)
    {
        while (true)
        {
            if (position >= gif.Length)
                throw new InvalidDataException("Truncated GIF sub-block.");

            int count = gif[position++];
            if (count == 0)
                return;

            if (position + count > gif.Length)
                throw new InvalidDataException("Truncated GIF sub-block data.");

            position += count;
        }
    }

    internal static BitmapSource Snapshot(BitmapSource source)
    {
        var snapshot = new WriteableBitmap(source);
        snapshot.Freeze();
        return snapshot;
    }

    private static void WriteGraphicControlExtension(List<byte> output, long delay, BitmapMetadata? metadata)
    {
        byte packed = 0;
        byte transparentIndex = 0;

        byte? disposal = GetMetadataByte(metadata, "/grctlext/Disposal");
        if (disposal.HasValue)
            packed |= (byte)((disposal.Value & 0x07) << 2);

        if (GetMetadataBool(metadata, "/grctlext/TransparencyFlag"))
        {
            packed |= 0x01;
            byte? index = GetMetadataByte(metadata, "/grctlext/TransparentColorIndex");
            if (index.HasValue)
                transparentIndex = index.Value;
        }

        output.Add(0x21);              // Extension introducer.
        output.Add(0xF9);              // Graphic Control Extension label.
        output.Add(0x04);              // Block size.
        output.Add(packed);            // Disposal / transparency flags.
        output.Add((byte)(delay & 0xFF)); // Delay, little-endian.
        output.Add((byte)(delay >> 8));
        output.Add(transparentIndex);
        output.Add(0x00);              // Block terminator.
    }

    private static void WriteNetscapeLoopExtension(List<byte> output) => output.AddRange([
            0x21, 0xFF, 0x0B, // Application extension, 11-byte identifier.
            (byte)'N', (byte)'E', (byte)'T', (byte)'S', (byte)'C', (byte)'A', (byte)'P', (byte)'E',
            (byte)'2', (byte)'.', (byte)'0',
            0x03, 0x01,       // Sub-block size and loop sub-block id.
            0x00, 0x00,       // Loop count: 0 (loop indefinitely).
            0x00              // Terminator.
        ]);
}

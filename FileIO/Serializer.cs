using System.Globalization;
using System.Text;

namespace SylverInk.FileIO;

/// <summary>
/// Encapsulates reading and writing Sylver Ink database objects from and to files.
/// </summary>
internal sealed class Serializer : IDisposable
{
    private byte[] _buffer = [];
    private Stream? _fileStream;
    private bool _isOpen;
    private readonly LZWState _lzw = new();
    private string _path = string.Empty;
    private string _pathTmp = string.Empty;
    private byte[] _testBuffer = [];
    private bool _writing;

    /// <summary>
    /// See SIDB.md for a file format description.
    /// </summary>
    internal required byte DatabaseFormat { get; set; }
    internal byte Flags { get; set; }
    internal bool Headless { get; private set; }
    internal bool Hidden { get; set; }
    internal bool UseLZW { get; private set; }

    /// <summary>
    /// Clear previous buffers and prepare to perform a compression test.
    /// </summary>
    internal void BeginCompressionTest()
    {
        Close();

        _fileStream = new MemoryStream();
        _isOpen = true;
        _writing = true;

        Flags = 1; // UseLZW

        WriteHeader((byte)HighestSIDBFormat);
    }

    /// <summary>
    /// Clear all current buffers after a compression test.
    /// </summary>
    internal void ClearCompressionTest()
    {
        Close(true);

        _fileStream = null;
        _path = string.Empty;
        _pathTmp = string.Empty;
        _testBuffer = [];
    }

    /// <summary>
    /// Flush the open filestream buffer and dispose it.
    /// </summary>
    internal void Close(bool testing = false, bool cancel = false)
    {
        if (!_isOpen)
            return;

        try
        {
            _lzw.Close();
            _fileStream?.Flush();
        }
        catch (Exception e)
        {
            App.LogException(e);
        }

        _isOpen = false;

        if (testing)
            return;

        _fileStream?.Dispose();
        _fileStream = null;

        if (!_writing || string.IsNullOrWhiteSpace(_path) || !File.Exists(_pathTmp))
            return;

        try
        {
            if (cancel)
            {
                Erase(_pathTmp);
                return;
            }

            File.Move(_pathTmp, _path, true);

            if (Hidden)
            {
                var attributes = File.GetAttributes(_path);
                File.SetAttributes(_path, attributes | FileAttributes.Hidden);
            }
        }
        catch (Exception e)
        {
            App.LogException(e);
        }
    }

    public void Dispose()
    {
        try
        {
            Close();
        }
        catch (Exception e)
        {
            App.LogException(e);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Flush the compression test buffers, then read back from them to confirm the test's success.
    /// </summary>
    internal void EndCompressionTest()
    {
        Close(true);

        var _memoryStream = _fileStream as MemoryStream;
        _testBuffer = _memoryStream?.ToArray() ?? [];
        _fileStream = new MemoryStream(_testBuffer, false);
        _isOpen = true;
        _writing = false;

        ReadHeader();
    }

    /// <summary>
    /// WARNING: This method consumes the LZW state buffers. Do not call this method until we are ready to close the stream.
    /// </summary>
    /// <returns>The outgoing compression buffer</returns>
    internal byte[] GetOutgoingStream()
    {
        if (_writing)
            _lzw.Close();
        var _memoryStream = _fileStream as MemoryStream;
        return _memoryStream?.ToArray() ?? [];
    }

    /// <summary>
    /// Initialize the serializer, and optionally the LZW state engine, according to the features available with this database format.
    /// </summary>
    private void HandleFormat()
    {
        if (_fileStream is null)
            return;

        Headless = DatabaseFormat < 3;
        UseLZW = DatabaseFormat > 14 ? (Flags & 1) == 1 : DatabaseFormat % 2 == 0;

        if (!UseLZW)
            return;

        _lzw.Init(DatabaseFormat, _fileStream, _writing);
    }

    /// <summary>
    /// Initialize the serializer's underlying stream for reading.
    /// </summary>
    internal bool OpenRead(string path)
    {
        try
        {
            Close();

            _fileStream = new FileStream(path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            _isOpen = true;
            _path = path;
            _writing = false;

            ReadHeader();
        }
        catch (Exception e)
        {
            App.LogException(e);
            _fileStream?.Dispose();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Initialize the serializer's underlying stream for writing.
    /// </summary>
    internal bool OpenWrite(string? path = null)
    {
        try
        {
            Close();

            _path = path ?? string.Empty;
            _pathTmp = $"{_path}.tmp";

            _fileStream = string.IsNullOrWhiteSpace(_path) ? new MemoryStream() : new FileStream(_pathTmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096);
            _isOpen = true;
            _writing = true;

            WriteHeader();
        }
        catch (Exception e)
        {
            App.LogException(e);
            Erase(_pathTmp);

            _fileStream?.Dispose();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Consume a single uncompressed byte from the stream, and decompress as needed.
    /// </summary>
    internal byte ReadByte()
    {
        if (UseLZW)
        {
            var d = _lzw.Decompress();
            return d.Length > 0 ? d[0] : (byte)0;
        }

        _buffer = new byte[1];
        int count = ReadFully(_fileStream!, _buffer, 0, 1);
        if (count < 1)
            throw new EndOfStreamException();
        return _buffer[0];
    }

    /// <summary>
    /// Consume a certain number of uncompressed bytes from the stream, and decompress as needed.
    /// </summary>
    private byte[] ReadBytes(int byteCount)
    {
        if (UseLZW)
            return _lzw.Decompress(byteCount);

        _buffer = new byte[byteCount];
        int count = ReadFully(_fileStream!, _buffer, 0, byteCount);
        if (count < byteCount)
            throw new EndOfStreamException();
        return _buffer;
    }

    private static int ReadFully(Stream s, byte[] buf, int off, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = s.Read(buf, off + total, count - total);
            if (n <= 0)
                break;
            total += n;
        }
        return total;
    }

    /// <summary>
    /// Parse the database header.
    /// </summary>
    private void ReadHeader()
    {
        _buffer = new byte[5];
        int read = ReadFully(_fileStream!, _buffer, 0, 5);
        if (read < 5)
        {
            DatabaseFormat = (byte)HighestSIDBFormat;
            return;
        }

        string header = Encoding.UTF8.GetString(_buffer);
        if (!header.StartsWith("SYL ", StringComparison.Ordinal))
        {
            DatabaseFormat = (byte)HighestSIDBFormat;
            return;
        }

        DatabaseFormat = (byte)header[^1];

        if (DatabaseFormat > 14)
            Flags = (byte)(_fileStream?.ReadByte() ?? 0);

        HandleFormat();
    }

    internal int? ReadInt32()
    {
        if (!_isOpen)
            return null;

        int nextSize = (int)ReadUInt32();
        if (nextSize == 0)
            return null;

        try
        {
            _buffer = ReadBytes(nextSize);
            if (int.TryParse(Encoding.UTF8.GetString(_buffer), out int item))
                return item;

            return null;
        }
        catch (Exception e)
        {
            App.LogException(e);
            return null;
        }
    }

    internal long? ReadLong()
    {
        if (!_isOpen)
            return null;

        int nextSize = DatabaseFormat > 12 ? ReadUInt16() : (int)ReadUInt32();
        if (nextSize == 0)
            return null;

        try
        {
            _buffer = ReadBytes(nextSize);
            if (long.TryParse(Encoding.UTF8.GetString(_buffer), out long item))
                return item;

            return null;
        }
        catch (Exception e)
        {
            App.LogException(e);
            return null;
        }
    }

    internal string? ReadShortString()
    {
        if (!_isOpen)
            return null;

        if (DatabaseFormat < 13)
            return ReadString();

        var nextSize = ReadUInt16();
        if (nextSize == 0)
            return null;

        try
        {
            _buffer = ReadBytes(nextSize);
            return Encoding.UTF8.GetString(_buffer);
        }
        catch (Exception e)
        {
            App.LogException(e);
            return null;
        }
    }

    internal string? ReadString()
    {
        if (!_isOpen)
            return null;

        int nextSize = (int)ReadUInt32();
        if (nextSize == 0)
            return null;

        try
        {
            _buffer = ReadBytes(nextSize);
            return Encoding.UTF8.GetString(_buffer);
        }
        catch (Exception e)
        {
            App.LogException(e);
            return null;
        }
    }

    private ushort ReadUInt16()
    {
        var data = ReadBytes(2);
        return (ushort)((data[0] << 8) + data[1]);
    }

    private uint ReadUInt32()
    {
        var data = ReadBytes(4);
        return (uint)((data[0] << 24)
        + (data[1] << 16)
        + (data[2] << 8)
        + data[3]);
    }

    internal uint ReadUInt32(bool constrained) // For legacy compatibility, decode a length-defined constant similar to a string.
    {
        if (!constrained)
            return ReadUInt32();

        return (uint?)ReadInt32() ?? 0;
    }

    internal void WriteByte(byte data)
    {
        if (UseLZW)
        {
            _lzw.Compress([data]);
            return;
        }
        _fileStream?.WriteByte(data);
    }

    private void WriteBytes(byte[] data)
    {
        if (UseLZW)
        {
            _lzw.Compress(data);
            return;
        }
        _fileStream?.Write(data);
    }

    /// <summary>
    /// Write the database header to the stream.
    /// </summary>
    private void WriteHeader(byte? testFormat = null)
    {
        var format = testFormat ?? DatabaseFormat;
        _fileStream?.Write(Encoding.UTF8.GetBytes(
            $"SYL {(char)(format)}"
        ));

        if (format > 14)
        {
            Flags = (byte)(
                    //0 << 7 |
                    //0 << 6 |
                    //0 << 5 |
                    //0 << 4 |
                    //0 << 3 |
                    //0 << 2 |
                    //0 << 1 |
                    (UseLZW ? 1 : 0) // << 0
                );

            _fileStream?.Write([Flags]);
        }

        HandleFormat();
    }

    internal void WriteInt32(int value)
    {
        if (!_isOpen)
            return;

        _buffer = Encoding.UTF8.GetBytes(value.ToString(NumberFormatInfo.InvariantInfo));
        WriteUInt32((uint)_buffer.Length);
        WriteBytes(_buffer);
    }

    internal void WriteLong(long value)
    {
        if (!_isOpen)
            return;

        _buffer = Encoding.UTF8.GetBytes(value.ToString(NumberFormatInfo.InvariantInfo));

        if (DatabaseFormat < 13)
            WriteUInt32((uint)_buffer.Length);
        else
            WriteUInt16((ushort)_buffer.Length);

        WriteBytes(_buffer);
    }

    internal void WriteShortString(string? value)
    {
        if (!_isOpen)
            return;

        if (DatabaseFormat < 13)
        {
            WriteString(value);
            return;
        }

        _buffer = Encoding.UTF8.GetBytes(value ?? string.Empty);
        WriteUInt16((ushort)_buffer.Length);
        WriteBytes(_buffer);
    }

    internal void WriteString(string? value)
    {
        if (!_isOpen)
            return;

        _buffer = Encoding.UTF8.GetBytes(value ?? string.Empty);
        WriteUInt32((uint)_buffer.Length);
        WriteBytes(_buffer);
    }

    private void WriteUInt16(ushort data) => WriteBytes([
        (byte)((data >> 8) & 0xFF),
        (byte)(data & 0xFF)
    ]);

    private void WriteUInt32(uint data) => WriteBytes(data.ToByteArray());

    internal void WriteUInt32(uint data, bool constrained) // For legacy compatibility, encode a length-defined constant similar to a string.
    {
        if (!constrained)
        {
            WriteUInt32(data);
            return;
        }

        WriteInt32((int)data);
    }
}

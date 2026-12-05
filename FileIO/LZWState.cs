using System.Globalization;

namespace SylverInk.FileIO;

/// <summary>
/// The LZW state engine handles compressing and decompressing data into and out of Lempel-Ziv-Welch (LZW) formatted block text.
/// </summary>
internal sealed class LZWState
{
    private const uint ClearCode = 256U;
    private const uint EndCode = 257U;
    private const uint FirstCode = 258U;
    private const int MaxRange = 13;
    private const int MaxRestrictedWidth = (1 << 25) - 2;
    private const int MaxWidth = (1 << 13) - 2;

    private ulong _bitBuffer;
    private int _bitCount;
    private readonly List<byte> _byteStream = [];
    private readonly Dictionary<(uint Prefix, byte Suffix), uint> _codes = new(MaxWidth + 2);
    private byte[] _decodeStack = new byte[MaxWidth + 2];
    private Stream? _fileStream;
    private bool _hasW;
    private uint _lastCode;
    private uint _nextCode = FirstCode;
    private bool _open;
    private uint[] _prefix = new uint[MaxWidth + 2];
    private int _range = 9;
    private byte[] _suffix = new byte[MaxWidth + 2];
    private uint _wCode;
    private bool _writing;

    internal int Format { get; private set; }

    /// <summary>
    /// Resets the LZW state engine.
    /// </summary>
    internal void Close()
    {
        if (_open && _writing)
        {
            if (_hasW)
                WriteCode(_wCode);

            WriteCode(EndCode);
            FlushBits();
        }

        _bitBuffer = 0;
        _bitCount = 0;
        _byteStream.Clear();
        _codes.Clear();
        _hasW = false;
        _open = false;
        _wCode = 0;
        _writing = false;
    }

    /// <summary>
    /// Compresses a range of data.
    /// </summary>
    internal void Compress(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            byte entry = data[i];

            if (!_hasW)
            {
                _wCode = entry;
                _hasW = true;
                continue;
            }

            var key = (_wCode, entry);
            if (_codes.TryGetValue(key, out uint existing))
            {
                _wCode = existing;
                continue;
            }

            WriteCode(_wCode);
            _codes[key] = _nextCode++;
            _wCode = entry;

            if (_nextCode > MaxWidth && Format >= 11)
            {
                WriteCode(ClearCode);
                InitDictionary();
                continue;
            }

            UpdateRange(_nextCode);
        }
    }

    /// <summary>
    /// Consumes LZW-compressed data according to a requested number of uncompressed output bytes.
    /// </summary>
    /// <param name="byteCount">The desired number of uncompressed bytes to return.</param>
    internal byte[] Decompress(int byteCount = 1)
    {
        if (!_hasW)
            ReadFirstCode();

        if (_lastCode is ClearCode or EndCode)
            return [];

        while (_byteStream.Count == 0 || _byteStream.Count < byteCount)
        {
            _lastCode = ReadCode();
            if (_lastCode == EndCode)
            {
                break;
            }
            else if (_lastCode == ClearCode && Format >= 11)
            {
                InitDictionary();
                ReadFirstCode();
                if (_lastCode is ClearCode or EndCode)
                    break;
                continue;
            }

            byte firstByte;
            if (_lastCode < _nextCode)
            {
                firstByte = EmitCode(_lastCode);
            }
            else if (_lastCode == _nextCode && _hasW)
            {
                // KwKwK edge case: code is not in the table yet, so it must be W + W[0].
                firstByte = EmitCode(_wCode);
                _byteStream.Add(firstByte);
            }
            else
            {
                throw new InvalidDataException(string.Format(CultureInfo.CurrentCulture, CacheCorruptLZWStream.Format, _lastCode, _nextCode));
            }

            EnsureTableCapacity(_nextCode);
            _prefix[_nextCode] = _wCode;
            _suffix[_nextCode] = firstByte;
            _nextCode++;

            _wCode = _lastCode;
            UpdateRange(_nextCode + 1);
        }

        var limit = Math.Min(byteCount, _byteStream.Count);
        var range = _byteStream[..limit];
        _byteStream.RemoveRange(0, limit);
        return [.. range];
    }

    private byte EmitCode(uint code)
    {
        int stackTop = 0;
        uint current = code;

        while (current >= FirstCode)
        {
            _decodeStack[stackTop++] = _suffix[current];
            current = _prefix[current];
        }

        byte firstByte = (byte)current;
        _byteStream.Add(firstByte);

        while (stackTop > 0)
            _byteStream.Add(_decodeStack[--stackTop]);

        return firstByte;
    }

    private void EnsureTableCapacity(uint code)
    {
        if (code < _prefix.Length)
            return;

        // Only triggered for legacy databases (Format < 11) where the dictionary grows past 8190.
        int newSize = Math.Min(MaxRestrictedWidth + 2, _prefix.Length * 2);
        Array.Resize(ref _prefix, newSize);
        Array.Resize(ref _suffix, newSize);
        Array.Resize(ref _decodeStack, newSize);
    }

    private void FlushBits()
    {
        // Pad at least 9 zero bits, flushing all remaining partial bytes.
        if (_bitCount > 0)
        {
            int pad = 8 - (_bitCount % 8);
            if (pad < 8)
            {
                _bitBuffer <<= pad;
                _bitCount += pad;
            }

            while (_bitCount >= 8)
            {
                _bitCount -= 8;
                _fileStream?.WriteByte((byte)((_bitBuffer >> _bitCount) & 0xFF));
            }
        }

        // Write one trailing full byte.
        _fileStream?.WriteByte(0);
    }

    /// <summary>
    /// Initializes the LZW state engine.
    /// </summary>
    /// <param name="writing"><see langword="true"/> if we are compressing data and outputting it to the stream; <see langword="false"/> if we are reading and consuming LZW-compressed data.</param>
    internal void Init(int format, Stream fileStream, bool writing = false)
    {
        _bitBuffer = 0;
        _bitCount = 0;
        _byteStream.Clear();
        _fileStream = fileStream;
        Format = format;
        _hasW = false;
        _lastCode = 0;
        _open = true;
        _wCode = 0;
        _writing = writing;
        InitDictionary();
    }

    /// <summary>
    /// Initializes the LZW packet and code dictionaries to their default values.
    /// </summary>
    private void InitDictionary()
    {
        _codes.Clear();
        _nextCode = FirstCode;
        _range = 9;
    }

    /// <summary>
    /// Consumes <c>n</c> bits from the LZW stream (where <c>n</c> is the current LZW code range) and formats them as a single LZW code.
    /// </summary>
    /// <returns>The LZW code that was consumed from the stream.</returns>
    private uint ReadCode()
    {
        while (_bitCount < _range)
        {
            int n = _fileStream?.ReadByte() ?? -1;
            if (n == -1)
                return EndCode;

            _bitBuffer = (_bitBuffer << 8) | (byte)n;
            _bitCount += 8;
        }

        _bitCount -= _range;
        uint mask = (1U << _range) - 1U;
        return (uint)((_bitBuffer >> _bitCount) & mask);
    }

    private void ReadFirstCode()
    {
        _lastCode = ReadCode();
        if (_lastCode is ClearCode or EndCode)
            return;

        _wCode = _lastCode;
        _hasW = true;
        _byteStream.Add((byte)_wCode);
    }

    /// <summary>
    /// Checks for a need to dynamically expand the LZW code range, and expands it if needed.
    /// </summary>
    /// <param name="lastCode">The most recent code that was written to the LZW bit stream.</param>
    /// <exception cref="OverflowException">Past implementations did not reset the LZW dictionary past a certain size. If it reaches that size, LZW compression ceases to be more computationally efficient than plaintext.</exception>
    private void UpdateRange(uint lastCode)
    {
        for (int i = _range; i <= MaxRange; i++)
        {
            if (lastCode < (1U << i))
                break;
            _range = i + 1;
        }

        if (lastCode >= MaxRestrictedWidth)
            throw new OverflowException(Strings.DatabaseTooLargeForCompression!, new OverflowException());
    }

    /// <summary>
    /// Formats an LZW code according to the current range, and writes it to the bit stream.
    /// </summary>
    private void WriteCode(uint code)
    {
        _bitBuffer = (_bitBuffer << _range) | code;
        _bitCount += _range;

        while (_bitCount >= 8)
        {
            _bitCount -= 8;
            _fileStream?.WriteByte((byte)((_bitBuffer >> _bitCount) & 0xFF));
        }
    }
}

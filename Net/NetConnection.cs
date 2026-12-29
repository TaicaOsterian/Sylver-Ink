using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SylverInk.Net;

internal class NetConnection : IDisposable
{
    internal bool Active;
    protected IPAddress? Address;
    protected Database DB;
    protected bool _disposed;
    protected byte? Flags;
    internal System.Windows.Shapes.Ellipse? Indicator;
    protected readonly BackgroundWorker WatchTask = new() { WorkerSupportsCancellation = true };

    protected NetConnection(Database DB)
    {
        this.DB = DB;
        EventBus.Subscribe<NetworkStatusChangedEvent>(OnNetworkStatusChanged, true);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            Address = null;
            Indicator = null;
            EventBus.Unsubscribe<NetworkStatusChangedEvent>(OnNetworkStatusChanged);
        }

        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected void OnNetworkStatusChanged(NetworkStatusChangedEvent e)
    {
        if (Indicator is null)
            return;

        if (!e.Database.Equals(DB))
            return;

        Indicator.Fill = e.Status switch
        {
            IndicatorStatus.Connected => Brushes.Green,
            IndicatorStatus.Connecting => Brushes.Yellow,
            IndicatorStatus.Serving => Brushes.MediumPurple,
            IndicatorStatus.Inactive => Brushes.Transparent,
            _ => Brushes.Transparent
        };

        Indicator.Height = 12;
        Indicator.Margin = new(2, 4, 3, 4);
        Indicator.Stroke = Settings.MenuForeground;
        Indicator.Width = 12;
        Indicator.InvalidateVisual();

        Concurrent(e.Database.GetHeader);
    }

    protected async Task<byte[]> ParseNetworkMessage(TcpClient client)
    {
        var stream = client.GetStream();
        var outBuffer = new List<byte>();

        var type = (MessageType)stream.ReadByte();
        outBuffer.Add((byte)type);

        var bufferString = string.Empty;
        var intBuffer = new byte[4];
        byte[] textBuffer;
        var textCount = 0;

        await stream.ReadExactlyAsync(intBuffer, 0, 4);
        textCount = IntFromBytes(intBuffer);
        Guid recordUuid = new();

        if (textCount > 0)
        {
            textBuffer = new byte[textCount];
            await stream.ReadExactlyAsync(textBuffer, 0, textCount);
            string recordUuidString = Encoding.UTF8.GetString(textBuffer);
            if (!Guid.TryParse(recordUuidString, out recordUuid))
                recordUuid = MakeUUID(UUIDType.Record);

            outBuffer.AddRange(textBuffer);
        }

        switch (type)
        {
            case MessageType.DatabaseInit:
                await stream.ReadExactlyAsync(intBuffer, 0, 4);
                textCount = IntFromBytes(intBuffer);
                outBuffer.AddRange(intBuffer);

                if (textCount > 0)
                {
                    textBuffer = new byte[textCount];
                    await stream.ReadExactlyAsync(textBuffer, 0, textCount);
                    outBuffer.AddRange(textBuffer);

                    Concurrent(DB.Load, textBuffer);
                }
                break;
            case MessageType.RecordAdd:
                await stream.ReadExactlyAsync(intBuffer, 0, 4);
                textCount = IntFromBytes(intBuffer);
                outBuffer.AddRange(intBuffer);

                if (textCount > 0)
                {
                    textBuffer = new byte[textCount];
                    await stream.ReadExactlyAsync(textBuffer, 0, textCount);
                    outBuffer.AddRange(textBuffer);
                    bufferString = Encoding.UTF8.GetString(textBuffer);
                }

                Concurrent(DB.CreateRecord, bufferString, recordUuid, false);
                break;
            case MessageType.RecordLock:
                Concurrent(DB.Lock, recordUuid, false);
                break;
            case MessageType.RecordRemove:
                Concurrent(DB.DeleteRecord, recordUuid, false);
                break;
            case MessageType.RecordUnlock:
                Concurrent(DB.Unlock, recordUuid, false);
                break;
            case MessageType.TextInsert:
                await stream.ReadExactlyAsync(intBuffer, 0, 4);
                textCount = IntFromBytes(intBuffer);
                outBuffer.AddRange(intBuffer);

                if (textCount > 0)
                {
                    textBuffer = new byte[textCount];
                    await stream.ReadExactlyAsync(textBuffer, 0, textCount);
                    outBuffer.AddRange(textBuffer);
                    bufferString = Encoding.UTF8.GetString(textBuffer);
                }

                Concurrent(DB.CreateRevision, recordUuid, bufferString, false);
                break;
        }

        return [.. outBuffer];
    }
}

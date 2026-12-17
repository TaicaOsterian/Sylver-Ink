using System.ComponentModel;
using System.Net.Sockets;
using System.Threading;

namespace SylverInk.Net;

internal sealed class NetClient : NetConnection
{
    private TcpClient DBClient = new();

    internal bool Connected { get; private set; }

    internal NetClient(Database DB) : base(DB)
    {
        WatchTask.DoWork += (sender, _) =>
        {
            if (sender is not BackgroundWorker task)
                return;

            try
            {
                DBClient.Connect(Address!, TcpPort);
                DBClient.GetStream().Write(new List<byte>([Flags ?? 0]).ToArray());

                EventBus.Publish<NetworkStatusChangedEvent>(new()
                {
                    Database = DB,
                    Status = IndicatorStatus.Connected
                });

                while (!task.CancellationPending)
                {
                    Thread.Sleep(500);

                    if (Connected == false)
                        return;

                    if (DBClient.Available <= 0)
                        continue;

                    EventBus.Publish<NetworkMessageReceivedEvent>(new()
                    {
                        Client = DBClient,
                        Database = this.DB
                    });
                }
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                return;
            }
            finally
            {
                Disconnect();
            }
        };

        EventBus.Subscribe<NetworkMessageReceivedEvent>(OnMessageReceived);
    }

    internal async Task Connect(string code)
    {
        if (code.Length != 6)
            return;

        Indicator ??= new()
        {
            StrokeThickness = 1.0,
            Tag = DB
        };

        Active = true;
        Address = CodeToAddress(code, out Flags);

        if (DBClient.Connected)
            Disconnect();

        DBClient = new()
        {
            ReceiveBufferSize = int.MaxValue,
            SendBufferSize = int.MaxValue
        };

        EventBus.Publish<NetworkStatusChangedEvent>(new()
        {
            Database = DB,
            Status = IndicatorStatus.Connecting
        });

        try
        {
            WatchTask.RunWorkerAsync();
            Connected = true;
        }
        catch (Exception e)
        {
            App.LogException(e);
            Disconnect();
            EventBus.Publish(new NotificationRequestedEvent(Strings.FailedConnection!));
            Concurrent(RemoveDatabase, DB, false);
            return;
        }
    }

    internal async void Disconnect()
    {
        DBClient.Close();

        do
        {
            Thread.Sleep(200);
        } while (DBClient.Connected);

        Active = false;
        Connected = false;

        EventBus.Publish<NetworkStatusChangedEvent>(new()
        {
            Database = DB,
            Status = IndicatorStatus.Inactive
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            DBClient.Dispose();
            EventBus.Unsubscribe<NetworkMessageReceivedEvent>(OnMessageReceived);
            base.Dispose(disposing);
        }

        _disposed = true;
    }

    private async void OnMessageReceived(NetworkMessageReceivedEvent e)
    {
        if (!e.Database.Equals(DB))
            return;

        if (!e.Client.Equals(DBClient))
            return;

        try
        {
            if (e.Client.Available > 0)
                await ParseNetworkMessage(e.Client);

            if (!e.Client.Connected || !e.Client.GetStream().Socket.Connected)
                Concurrent(Disconnect);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            Concurrent(Disconnect);
        }
    }

    internal async void Send(MessageType type, byte[] data)
    {
        if (!DBClient.Connected)
            return;

        byte[] id = [(byte)type];
        byte[] streamData = [.. id, .. data];

        try
        {
            await DBClient.GetStream().WriteAsync(streamData);
        }
        catch (Exception e)
        {
            App.LogException(e);
            EventBus.Publish(new NotificationRequestedEvent(Strings.NetClosed!));
            Disconnect();
        }
        finally
        {
            EventBus.Publish(new NotesChangedEvent(DB));
        }
    }
}

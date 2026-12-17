using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;

namespace SylverInk.Net;

internal sealed class NetServer : NetConnection
{
    private readonly List<TcpClient> Clients = [];
    private TcpListener DBServer = new(IPAddress.Any, TcpPort);
    private static readonly string[] DNSAddresses = [
        "http://checkip.dyndns.org",
        "https://ifconfig.me/ip",
        "https://icanhazip.com",
        "https://api.ipify.org"
    ];

    internal string? AddressCode { get; private set; }
    internal bool Serving { get; private set; }

    internal NetServer(Database DB) : base(DB)
    {
        WatchTask.DoWork += (sender, _) =>
        {
            if (sender is not BackgroundWorker task)
                return;

            try
            {
                DBServer.Start(256);

                EventBus.Publish<NetworkStatusChangedEvent>(new()
                {
                    Database = DB,
                    Status = IndicatorStatus.Serving
                });

                while (!task.CancellationPending)
                {
                    Clients.ForEach(client =>
                    {
                        if (client.Available <= 0)
                            return;

                        EventBus.Publish<NetworkMessageReceivedEvent>(new()
                        {
                            Client = client,
                            Database = this.DB
                        });
                    });

                    Thread.Sleep(500);

                    if (!DBServer.Pending())
                        continue;

                    var client = DBServer.AcceptTcpClient();

                    do
                    {
                        Thread.Sleep(100);
                    } while (client.Available == 0);

                    var stream = client.GetStream();
                    Flags = (byte)stream.ReadByte();

                    var data = DB.SerializeRecords(true) ?? [];
                    int dataLength = data.Length;

                    if (dataLength > 0)
                    {
                        data = [(byte)MessageType.DatabaseInit, 0, 0, 0, 0, .. dataLength.ToByteArray(), .. data];
                        stream.WriteAsync(data).AsTask().Wait();
                    }

                    Clients.Add(client);
                }
            }
            catch (Exception ex)
            {
                App.LogException(ex);
                return;
            }
            finally
            {
                DBServer.Stop();
                EventBus.Publish<NetworkStatusChangedEvent>(new()
                {
                    Database = DB,
                    Status = IndicatorStatus.Inactive
                });
            }
        };

        EventBus.Subscribe<NetworkMessageReceivedEvent>(OnMessageReceived);
    }

    internal async void Broadcast(MessageType type, byte[] data)
    {
        foreach (var client in Clients)
        {
            if (!client.Connected)
                continue;

            byte[] id = [(byte)type];
            byte[] streamData = [.. id, .. data];

            await client.GetStream().WriteAsync(streamData);
        }

        EventBus.Publish(new NotesChangedEvent(DB));
    }

    internal void Close()
    {
        WatchTask.CancelAsync();

        Active = false;
        Serving = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        base.Dispose(disposing);

        if (!disposing)
            return;

        DBServer.Dispose();
        WatchTask.Dispose();
        Clients.Clear();
        EventBus.Unsubscribe<NetworkMessageReceivedEvent>(OnMessageReceived);

        _disposed = true;
    }

    private async void OnMessageReceived(NetworkMessageReceivedEvent e)
    {
        if (!Clients.Contains(e.Client))
            return;

        try
        {
            if (!e.Client.Connected || !e.Client.GetStream().Socket.Connected)
            {
                Clients.Remove(e.Client);
                return;
            }

            if (e.Client.Available > 0)
                await ReadFromStream(e.Client);
        }
        catch (Exception ex)
        {
            App.LogException(ex);
            e.Client.Close();
            Clients.Remove(e.Client);
        }
    }

    private async Task ReadFromStream(TcpClient client)
    {
        var outBuffer = await ParseNetworkMessage(client);

        for (int i = Clients.Count - 1; i > -1; i--)
        {
            if (Clients[i].Equals(client))
                continue;

            try
            {
                await Clients[i].GetStream().WriteAsync(outBuffer);
            }
            catch (Exception e)
            {
                App.LogException(e);
                Clients[i].Close();
                Clients.RemoveAt(i);
            }
        }
    }

    internal async Task<bool> Serve(byte Flags)
    {
        Indicator ??= new()
        {
            StrokeThickness = 1.0,
            Tag = DB
        };

        Active = true;
        Address = IPAddress.Loopback;
        Serving = false;

        this.Flags = Math.Min((byte)15, Flags);

        for (int i = 0; i < DNSAddresses.Length; i++)
        {
            try
            {
                using var client = new HttpClient();
                if (!IPAddress.TryParse((await client.GetStringAsync(DNSAddresses[i])).Trim(), out var address))
                    continue;

                AddressCode = CodeFromAddress(address, this.Flags);
                Address = CodeToAddress(AddressCode, out this.Flags);
                break;
            }
            catch (Exception e)
            {
                App.LogException(e);
                continue;
            }
        }

        if (Address.Equals(IPAddress.Loopback))
        {
            MessageBox.Show(Strings.FailedDNSConnection!, Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
            Active = false;
            Serving = false;
            return false;
        }

        try
        {
            DBServer = new(IPAddress.Any, TcpPort);
            DBServer.Server.ReceiveBufferSize = int.MaxValue;
            DBServer.Server.SendBufferSize = int.MaxValue;
        }
        catch (Exception e)
        {
            App.LogException(e);
            EventBus.Publish(new NotificationRequestedEvent(string.Format(CultureInfo.CurrentCulture, CacheFailedToOpenServer, TcpPort)));
            Active = false;
            Serving = false;
            return false;
        }

        WatchTask.RunWorkerAsync();

        Serving = true;
        return true;
    }
}

using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Messenger.Server.Services;
using Messenger.Server.Records.TcpPacketsRecords;

namespace Messenger.Server;

public class UdpServer
{
    private readonly int _port = 0;
    private readonly string _serverName;
    private readonly AuthStore _authStore;
    private readonly UserService _userService;
    private readonly int _tcpPort = 0;

    public UdpServer(int port, string serverName, int tcpPort, AuthStore authStore, UserService userService)
    {
        _port = port;
        _serverName = serverName;
        _tcpPort = tcpPort;
        _authStore = authStore;
        _userService = userService;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Dgram,
                                         ProtocolType.Udp);

        socket.EnableBroadcast = true;

        IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, _port);
        socket.Bind(endPoint);

        Log.Info("UDP", $"Сервер '{_serverName}' запущен по порту: {_port}");

        _ = Task.Run(CheckTimeoutsAsync);

        IPEndPoint dummyEndPoint = new IPEndPoint(IPAddress.Any,0);

        using IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(4096);
        Memory<byte> buffer = owner.Memory.Slice(0, 4096);

        while(!ct.IsCancellationRequested)
        {
            try
            {
                var result
                    = await socket.ReceiveFromAsync(buffer, SocketFlags.None, dummyEndPoint, ct);

                string message = Encoding.UTF8.GetString(buffer.Span.Slice(0,result.ReceivedBytes));
                IPEndPoint? remoteEndPoint = result.RemoteEndPoint as IPEndPoint;

                if (remoteEndPoint is null)
                    continue;

                _ = HandleClientAsync(socket,message,remoteEndPoint);
            } 
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exc) when (exc is SocketException or IOException)
            {
                Log.Error("UDP", $"Ошибка приема данных: {exc.Message}");
                return;
            }
        }

        Log.Info("UDP", "Сервер приостановлен");
    }

    private async Task HandleClientAsync(Socket socket, string message, IPEndPoint remoteEndPoint)
    {
        if(message == "DISCOVER")
        {

            string response = $"HERE|{_serverName}|{_tcpPort}";
            Memory<byte> data = Encoding.UTF8.GetBytes(response);

            await socket.SendToAsync(data,SocketFlags.None,remoteEndPoint);

        } else if(message.StartsWith("ALIVE|"))
        {
            string token = message[6..].Trim();
            if(_authStore.TryGetUserId(token, out int userId))
            {
                bool wasOnline = _authStore.IsOnline(userId);
                _authStore.Heartbeat(userId);

                if(!wasOnline)
                {
                    string name = _authStore.UserNames.GetValueOrDefault(userId, "?");
                    await ChatServer.SendToAllAsync("presence", new PresenceData(userId, name, true), except: null);
                }
            }
        } else if(message.StartsWith("BYE|"))
        {

            string token = message[4..].Trim();
            
            if(_authStore.TryGetUserId(token, out int userId))
            {
                _authStore.SetOffline(userId);
                string name = _authStore.UserNames.GetValueOrDefault(userId, "?");

                await ChatServer.SendToAllAsync("presence", new PresenceData(userId, name, false), except: null);
            }
        } else if(message.StartsWith("ONLINE_LIST"))
        {
            List<(int id, string Name, DateTime LastSeen)> list = _authStore.GetOnlineList();

            string response = $"ONLINE|{string.Join(",",list.Select(x => x.Name))}";
            Memory<byte> data = Encoding.UTF8.GetBytes(response);

            await socket.SendToAsync(data,SocketFlags.None,remoteEndPoint);
        }
    }

    private async Task CheckTimeoutsAsync()
    {
        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        while (await timer.WaitForNextTickAsync())
        {
            DateTime now = DateTime.UtcNow;

            foreach (var (userId, lastSeen) in _authStore.Online)
            {
                if ((now - lastSeen).TotalSeconds >= 6)
                {
                    if (_authStore.Online.TryRemove(userId, out _))
                    {
                        await _userService.UpdateLastSeenAsync(userId);
                        string name = _authStore.UserNames.GetValueOrDefault(userId, "?");

                        await ChatServer.SendToAllAsync("presence", new PresenceData(userId, name, false), except: null);
                    }
                }
            }
        }
    }
}

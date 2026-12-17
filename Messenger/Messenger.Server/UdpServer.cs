using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Messenger.Server;

public class UdpServer
{
    private readonly int _port = 0;
    private readonly string _serverName;
    private readonly AuthStore _authStore;
    private readonly int _tcpPort = 0;

    public UdpServer(int port, string serverName, int tcpPort, AuthStore authStore)
    {
        _port = port;
        _serverName = serverName;
        _tcpPort = tcpPort;
        _authStore = authStore;
    }

    public async Task RunAsync()
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Dgram,
                                         ProtocolType.Udp);

        socket.EnableBroadcast = true;

        IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, _port);
        socket.Bind(endPoint);

        Console.WriteLine($"Сервер запущен по порту: {_port}");
        Console.WriteLine($"Название сервера: {_serverName}");
        Console.WriteLine($"Порт TCP: {_tcpPort}");

        _ = Task.Run(CheckTimeoutsAsync);

        IPEndPoint dummyEndPoint = new IPEndPoint(IPAddress.Any,0);

        using IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(4096);
        Memory<byte> buffer = owner.Memory.Slice(0, 4096);

        while(true)
        {
            try
            {
                var result
                    = await socket.ReceiveFromAsync(buffer, SocketFlags.None, dummyEndPoint);

                string message = Encoding.UTF8.GetString(buffer.Span.Slice(0,result.ReceivedBytes));
                IPEndPoint? remoteEndPoint = result.RemoteEndPoint as IPEndPoint;

                if (remoteEndPoint is null)
                    continue;

                _ = HandleClientAsync(socket,message,remoteEndPoint);
            } catch (Exception exc) when (exc is SocketException or IOException)
            {
                Console.WriteLine($"Ошибка приема данных: {exc.Message}");
                return;
            }
        }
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
                    Console.WriteLine($"[+] {name} в сети");
                }
            }
        } else if(message.StartsWith("BYE|"))
        {

            string token = message[4..].Trim();
            
            if(_authStore.TryGetUserId(token, out int userId))
            {
                _authStore.SetOffline(userId);
                string name = _authStore.UserNames.GetValueOrDefault(userId, "?");

                Console.WriteLine($"[-] {name} вышел из сети");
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

        while(await timer.WaitForNextTickAsync())
        {
            DateTime now = DateTime.UtcNow;

            foreach(var(userId, lastSeen) in _authStore.Online)
            {
                if((now - lastSeen).TotalSeconds >= 6)
                {
                    if(_authStore.Online.TryRemove(userId, out _))
                    {
                        string name = _authStore.UserNames.GetValueOrDefault(userId, "?");
                        Console.WriteLine($"[-] {name} ушел по таймауту");
                    }
                }
            }
        }
    }
}

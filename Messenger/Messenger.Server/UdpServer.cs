using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;

public class UdpServer
{
    private readonly int _port;
    private readonly string _serverName;
    private readonly int _tcpPort;

    private static ConcurrentDictionary<string, DateTime> _onlineUsers = new();

    public UdpServer(int port, string serverName, int tcpPort)
    {
        _port = port;
        _serverName = serverName;
        _tcpPort = tcpPort;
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

            string name = message[6..].Trim();
            if (string.IsNullOrEmpty(name))
                return;

            if (_onlineUsers.TryAdd(name, DateTime.UtcNow))
            { 
                Console.WriteLine($"[+] '{name}' в сети");
                PrintOnlineList();
            }
            else
            {
                _onlineUsers[name] = DateTime.UtcNow;
            }

        } else if(message.StartsWith("BYE|"))
        {

            string name = message[4..].Trim();
            if (string.IsNullOrEmpty(name))
                return;

            if (_onlineUsers.TryRemove(name, out _))
            {
                Console.WriteLine($"[-] '{name}' вышел");
                PrintOnlineList();
            }
        }
    }

    private async Task CheckTimeoutsAsync()
    {
        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        while(await timer.WaitForNextTickAsync())
        {
            DateTime now = DateTime.UtcNow;

            foreach(var user in _onlineUsers)
            {
                if((now - user.Value).TotalSeconds >= 6)
                {
                    if(_onlineUsers.TryRemove(user.Key, out _)) {
                        Console.WriteLine($"[-] '{user.Key}' ушел по таймауту");
                    }
                }
            }
        }
    }

    private void PrintOnlineList()
    {
        string list = string.Join(",", _onlineUsers.Keys);
        Console.WriteLine($"Текущий список онлайн: {list}");
    }
}

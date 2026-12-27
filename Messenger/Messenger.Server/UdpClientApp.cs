using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Messenger.Server;

public static class UdpClientApp
{
    public static async Task DiscoverAsync()
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Dgram,
                                         ProtocolType.Udp);

        socket.EnableBroadcast = true;

        IPEndPoint broadcastEndPoint = new IPEndPoint(IPAddress.Broadcast, 5001);
        Memory<byte> discoverMessage = Encoding.UTF8.GetBytes("DISCOVER");

        Console.WriteLine("DISCOVER запущен");
        await socket.SendToAsync(discoverMessage,SocketFlags.None,broadcastEndPoint);

        HashSet<string> servers = new();

        using IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(4096);
        Memory<byte> buffer = owner.Memory.Slice(0,4096);

        IPEndPoint dummyEndPoint = new IPEndPoint(IPAddress.Any,0);

        using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        try
        {
            while (true)
            {
                var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, dummyEndPoint, cts.Token);
                string response = Encoding.UTF8.GetString(buffer.Span.Slice(0,result.ReceivedBytes));

                if (response.StartsWith("HERE|"))
                {
                    string[] parts = response.Split('|');

                    if (parts.Length >= 3)
                    {
                        string serverName = parts[1];
                        string tcpPort = parts[2];

                        string? ipWithoutPort = result.RemoteEndPoint.ToString()?.Split(':')[0];
                        string ip = !string.IsNullOrEmpty(ipWithoutPort) ? ipWithoutPort : "";

                        servers.Add($"{serverName}: {ip}; TCP-порт: {tcpPort}");
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception exc) when (exc is IOException or SocketException) { }

        string currentServersList = string.Join("\n",servers);

        Console.WriteLine($"Текущие найденные серверы: {currentServersList}");
    }

    public static async Task PresenceWithTokenAsync(string token)
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Dgram,
                                         ProtocolType.Udp);

        IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 5001);

        Console.WriteLine($"Клиент в сети. Нажмите [Enter] Для выхода");

        using CancellationTokenSource cts = new();

        var heartBeatTask = Task.Run(async () => {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    Memory<byte> message = Encoding.UTF8.GetBytes($"ALIVE|{token}");
                    await socket.SendToAsync(message, SocketFlags.None, endPoint);
                    await Task.Delay(2000, cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exc) when (exc is IOException or SocketException) { }
        });

        await Task.Run(() => Console.ReadLine());

        cts.Cancel();

        try
        {
            Memory<byte> bye = Encoding.UTF8.GetBytes($"BYE|{token}");
            await socket.SendToAsync(bye, SocketFlags.None, endPoint);
            Console.WriteLine("Вы вышли из сети");
        }
        catch (OperationCanceledException) { }
        catch (Exception exc) when (exc is IOException or SocketException) { }

        await heartBeatTask;
    }
}

using Messenger.Objects;
using Messenger.Shared;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;

public class ChatServer
{
    private static readonly ConcurrentDictionary<Socket, ClientInfo> _clients = new();

    public static async Task RunAsync()
    {
        IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, 5000);
        using Socket listener = new Socket(AddressFamily.InterNetwork,
                                           SocketType.Stream,
                                           ProtocolType.Tcp);

        listener.Bind(endPoint);
        listener.Listen(10);

        Console.WriteLine($"Сервер ждет подключения по точке доступа: {endPoint}");

        while(true)
        {
            Socket client = await listener.AcceptAsync();
            Console.WriteLine($"Клиент подключился по точке доступа: {client.RemoteEndPoint}");

            _ = Task.Run(() => HandleClientAsync(client));
        }
    }
    public static async Task HandleClientAsync(Socket socket)
    {
        string? frameName = null;
        NetworkStream? stream = null;

        try
        {
            stream = new NetworkStream(socket, ownsSocket: true);
            frameName = await FrameIO.ReadFrameAsync(stream);

            if (string.IsNullOrEmpty(frameName))
                return;


            frameName = frameName.Trim();

            ClientInfo clientInfo = new ClientInfo { Name = frameName, Stream = stream };
            _clients[socket] = clientInfo;

            Console.WriteLine($"Клиент '{frameName}' подключился по точке доступа '{socket.RemoteEndPoint}'");

            await SendToOthersAsync($"Сервер: Клиент '{frameName}' присоединился к чату", except: socket);

            using var idleCts = new CancellationTokenSource();
            idleCts.CancelAfter(TimeSpan.FromMinutes(2));

            while (true)
            {
                string? frame;
                try
                {
                    frame = await FrameIO.ReadFrameAsync(stream, idleCts.Token);
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        await FrameIO.WriteFrameAsync(stream, "Сервер: Время бездействия истекло, соединение закрывается");
                    }
                    catch { }
                    break;
                }

                if (string.IsNullOrEmpty(frame))
                    break;

                idleCts.CancelAfter(TimeSpan.FromMinutes(2));

                if (frame.StartsWith("/list", StringComparison.OrdinalIgnoreCase))
                {
                    string result = string.Join(",", _clients.Values.Select(c => c.Name));

                    await FrameIO.WriteFrameAsync(stream, result);
                }
                else if (frame.StartsWith("/w ", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = frame.Split(' ', 3);
                    if (parts.Length < 3)
                    {
                        await FrameIO.WriteFrameAsync(stream, "Сервер: Использование: /w <имя> <текст>");
                        continue;
                    }

                    string target = parts[1];
                    string text = parts[2];

                    var destination = _clients.FirstOrDefault(kv =>
                        string.Equals(kv.Value.Name, target, StringComparison.OrdinalIgnoreCase));

                    if (destination.Value is null)
                    {
                        await FrameIO.WriteFrameAsync(stream, $"Сервер: Пользователь '{target}' не найден");
                        continue;
                    }

                    await destination.Value.WriteLock.WaitAsync();
                    try
                    {
                        await FrameIO.WriteFrameAsync(destination.Value.Stream, $"Личное сообщение от '{frameName}': {text}");
                    }
                    finally
                    {
                        destination.Value.WriteLock.Release();
                    }

                    await FrameIO.WriteFrameAsync(stream, $"Личное сообщение для '{target}': {text}");
                }
                else
                {
                    await SendToOthersAsync($"{frameName}: {frame}", except: socket);
                }
            }
        }
        catch (Exception exc) when (exc is IOException or SocketException or ObjectDisposedException) { }
        finally
        {
            _clients.TryRemove(socket, out _);

            if (!string.IsNullOrEmpty(frameName))
            {
                Console.WriteLine($"Кадр клиента '{frameName}' отключен");
                await SendToOthersAsync($"Сервер: Клиент '{frameName}' отключился", except: null);
            }

            try { stream?.Dispose(); } catch { }
        }
    }
    private static async Task SendToOthersAsync(string text, Socket? except)
    {
        foreach(var (sock,info) in _clients) {

            if (except is not null && ReferenceEquals(sock, except)) continue;

            try
            {
                await FrameIO.WriteFrameAsync(info.Stream,text);
            } catch
            {
                _clients.TryRemove(sock, out _);
            }
        }
    }
}

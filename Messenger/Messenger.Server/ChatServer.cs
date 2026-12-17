using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Messenger.Shared;
using Messenger.Server.Services;

namespace Messenger.Server;

public class ChatServer
{
    private static readonly ConcurrentDictionary<Socket, ClientInfo> _clients = new();
    private static AuthStore _authStore = null!;
    private static MessageService _messageService = null!;

    private sealed class ClientInfo
    {
        public int UserId { get; init; }
        public string Name { get; init; } = "";
        public NetworkStream Stream { get; init; } = null!;
    }

    public static async Task RunAsync(AuthStore authStore, MessageService messageService)
    {
        _authStore = authStore;
        _messageService = messageService;

        IPEndPoint endpoint = new IPEndPoint(IPAddress.Any, 5000);
        using Socket listener = new Socket(AddressFamily.InterNetwork, 
                                           SocketType.Stream, 
                                           ProtocolType.Tcp);

        listener.Bind(endpoint);    
        listener.Listen(10);
        Console.WriteLine($"[TCP] Чат-сервер запущен на {endpoint}");

        while (true)
        {
            Socket client = await listener.AcceptAsync();
            _ = Task.Run(() => HandleClientAsync(client));
        }
    }

    private static async Task HandleClientAsync(Socket socket)
    {
        ClientInfo? info = null;
        NetworkStream? stream = null;

        try
        {
            stream = new NetworkStream(socket, ownsSocket: true);

            string? first = await FrameIO.ReadFrameAsync(stream);
            if (first is null || !first.StartsWith("AUTH|")) return;

            string token = first.Substring(5).Trim();
            if (!_authStore.TryGetUserId(token, out int userId))
            {
                await FrameIO.WriteFrameAsync(stream, "[server] Неверный токен");
                return;
            }

            string name = _authStore.UserNames.GetValueOrDefault(userId, $"User#{userId}");
            info = new ClientInfo { UserId = userId, Name = name, Stream = stream };
            _clients[socket] = info;

            Console.WriteLine($"[TCP] {name} подключился");
            await SendToOthersAsync($"[server] {name} присоединился", except: socket);

            var history = await _messageService.GetCommonAsync(20);
            foreach (var msg in history)
                await FrameIO.WriteFrameAsync(stream, $"[{msg.CreatedAt:HH:mm}] {msg.Sender}: {msg.Text}");

            while (true)
            {
                string? frame = await FrameIO.ReadFrameAsync(stream);
                if (string.IsNullOrEmpty(frame)) break;

                if (frame.Equals("/list", StringComparison.OrdinalIgnoreCase))
                {
                    string list = string.Join(", ", _clients.Values.Select(c => c.Name));
                    await FrameIO.WriteFrameAsync(stream, $"[server] В чате: {list}");
                    continue;
                }

                if (frame.StartsWith("/w ", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = frame.Split(' ', 3);
                    if (parts.Length < 3)
                    {
                        await FrameIO.WriteFrameAsync(stream, "[server] Использование: /w <имя> <текст>");
                        continue;
                    }

                    string targetName = parts[1];
                    string privateText = parts[2];

                    var dest = _clients.FirstOrDefault(kv =>
                        string.Equals(kv.Value.Name, targetName, StringComparison.OrdinalIgnoreCase));

                    if (dest.Value is null)
                    {
                        await FrameIO.WriteFrameAsync(stream, $"[server] Пользователь '{targetName}' не найден в чате");
                        continue;
                    }

                    try
                    {
                        await _messageService.SendAsync(userId, dest.Value.UserId, privateText);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[TCP] Ошибка сохранения личного сообщения: {ex.Message}");
                    }

                    await FrameIO.WriteFrameAsync(dest.Value.Stream, $"[private] {name}: {privateText}");
                    await FrameIO.WriteFrameAsync(stream, $"[private to {targetName}] {privateText}");
                    continue;
                }

                try
                {
                    await _messageService.SendAsync(userId, null, frame);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[TCP] Ошибка сохранения сообщения: {ex.Message}");
                }

                await SendToOthersAsync($"{name}: {frame}", except: socket);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { }
        finally
        {
            _clients.TryRemove(socket, out _);
            if (info is not null)
            {
                Console.WriteLine($"[TCP] {info.Name} отключился");
                await SendToOthersAsync($"[server] {info.Name} отключился", except: null);
            }
            try { stream?.Dispose(); } catch { }
        }
    }

    private static async Task SendToOthersAsync(string text, Socket? except)
    {
        foreach (var (sock, info) in _clients)
        {
            if (except is not null && ReferenceEquals(sock, except)) continue;
            try { await FrameIO.WriteFrameAsync(info.Stream, text); }
            catch { _clients.TryRemove(sock, out _); }
        }
    }
}
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Messenger.Objects;
using Messenger.Shared;
using Messenger.Server.Services;
using System.Text.Json;
using Messenger.Server.Records.TcpPacketsRecords;
using Messenger.Server.Data;
using Messenger.Server.Records.RoomPacketsRecords;
using Messenger.Server.Records.RoomPacketsRecord;

namespace Messenger.Server;

public class ChatServer
{
    private static readonly ConcurrentDictionary<Socket, ClientInfo> _clients = new();
    private static AuthStore _authStore = null!;
    private static AuthService _authService = null!;
    private static UserService _userService = null!;
    private static MessageService _messageService = null!;
    private static RoomService _roomService = null!;

    public static async Task RunAsync(AuthStore authStore, MessageService messageService, AuthService authService, UserService userService, RoomService roomService, CancellationToken ct = default)
    {
        _authStore = authStore;
        _messageService = messageService;
        _authService = authService;
        _userService = userService;
        _roomService = roomService;

        IPEndPoint endpoint = new IPEndPoint(IPAddress.Any, 5000);
        using Socket listener = new Socket(AddressFamily.InterNetwork,
                                           SocketType.Stream,
                                           ProtocolType.Tcp);

        listener.Bind(endpoint);
        listener.Listen(10);
        Log.Info("TCP-SERVER", $"Чат-сервер запущен на {endpoint}");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                Socket client = await listener.AcceptAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client));
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        Log.Info("TCP-SERVER", "Чат-сервер остановлен");
    }

    private static async Task HandleClientAsync(Socket socket)
    {
        ClientInfo? info = null;
        NetworkStream? stream = null;

        try
        {
            stream = new NetworkStream(socket, ownsSocket: true);

            using CancellationTokenSource authCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            Envelope? first;

            try
            {
                first = await ReadEnvelopeAsync(stream, authCts.Token);
            }
            catch (OperationCanceledException)
            {
                await WriteEnvelopeAsync(stream, "auth_error", new ErrorData("Таймаут аутентификации"));
                return;
            }

            if (first is null || first.Type != "auth")
            {
                await WriteEnvelopeAsync(stream, "auth_error", new ErrorData("Ожидался пакет auth"));
                return;
            }

            AuthData? authData = first.GetData<AuthData>();

            if (authData is null || string.IsNullOrEmpty(authData.Token))
            {
                await WriteEnvelopeAsync(stream, "auth_error", new ErrorData("Пустой токен"));
                return;
            }

            User? user = await _authService.ValidatedTokenAsync(authData.Token);

            if (user is null)
            {
                await WriteEnvelopeAsync(stream, "auth_error", new ErrorData("Неверный токен"));
                return;
            }

            string name = user.UserName;
            _authStore.UserNames[user.Id] = name;

            info = new ClientInfo
            {
                UserId = user.Id,
                Name = name,
                Stream = stream,
                WriteLock = new SemaphoreSlim(1, 1)
            };

            _clients[socket] = info;

            await WriteEnvelopeAsync(stream, "auth_ok", new { userId = user.Id, userName = user.UserName });

            await SendToAllAsync("presence", new PresenceData(info.UserId, info.Name, true), except: null);

            while (true)
            {
                Envelope? env = await ReadEnvelopeAsync(stream);

                if (env is null)
                    return;

                await HandleEnvelopeAsync(info, env);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { }
        finally
        {
            _clients.TryRemove(socket, out _);
            if (info is not null)
            {
                await SendToAllAsync("presence", new PresenceData(info.UserId, info.Name, false), except: null);
            }
            try { stream?.Dispose(); } catch { }
        }
    }

    public static async Task<Envelope?> ReadEnvelopeAsync(NetworkStream stream, CancellationToken ct = default)
    {
        string? json = await FrameIO.ReadFrameAsync(stream, ct);

        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<Envelope>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task HandleEnvelopeAsync(ClientInfo info, Envelope env)
    {
        try
        {
            if (env.Type == "send")
            {
                DateTime now = DateTime.UtcNow;

                while (info.SendTimestamps.Count > 0 && (now - info.SendTimestamps.Peek()).TotalSeconds > 1)
                    info.SendTimestamps.Dequeue();

                if (info.SendTimestamps.Count >= 5)
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Отправлено много сообщений"));
                    return;
                }

                info.SendTimestamps.Enqueue(now);

                SendData? sendData = env.GetData<SendData>();

                if (sendData is null || string.IsNullOrEmpty(sendData.Text))
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Пустой текст"));
                    return;
                }

                Log.Info("TCP-SERVER", $"SendAsync: senderId={info.UserId}, recipientId={sendData.To}, text={sendData.Text}");
                Message? message = await _messageService.SaveAsync(info.UserId, sendData.To, sendData.Text);

                if (message is null)
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Ошибка отправки сообщения"));
                    return;
                }

                MessageData payload = new MessageData(message.Id, info.Name, message.Body, message.SentAt, sendData.To);

                if (sendData.To is null)
                {
                    await SendToAllAsync("message", payload, except: null);
                }
                else
                {
                    await WriteEnvelopeAsync(info.Stream, "message", payload);

                    ClientInfo? destination = _clients.Values.FirstOrDefault(c => c.UserId == sendData.To.Value);

                    if (destination is not null)
                        await WriteEnvelopeAsync(destination.Stream, "message", payload);
                }
            }
            else if (env.Type == "typing")
            {
                TypingData? typingData = env.GetData<TypingData>();

                if (typingData?.To is int toId)
                {
                    ClientInfo? destination = _clients.Values.FirstOrDefault(c => c.UserId == toId);
                    if (destination is not null)
                        await WriteEnvelopeAsync(destination.Stream, "typing", new { from = info.Name });
                }
            }
            else if (env.Type == "read")
            {
                ReadData? read = env.GetData<ReadData>();

                if (read is not null)
                    await _userService.UpdateLastReadMessageAsync(info.UserId, read.messageId);
            }
            else if (env.Type == "create_room")
            {
                CreateRoomData? create = env.GetData<CreateRoomData>();

                if (create is null || string.IsNullOrWhiteSpace(create.Name))
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Пустое имя комнаты"));
                    return;
                }

                try
                {
                    Room? room = await _roomService.CreateRoomAsync(info.UserId, create.Name);
                    await WriteEnvelopeAsync(info.Stream, "create_room", new RoomCreatedData(room.Id, room.Name, room.OwnerId));
                }
                catch (ApiException exc)
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData(exc.Message));
                    return;
                }
            }
            else if (env.Type == "join_room")
            {
                JoinRoomData? join = env.GetData<JoinRoomData>();

                if (join is not null)
                {
                    try
                    {
                        await _roomService.JoinRoomAsync(join.RoomId, info.UserId);
                        await WriteEnvelopeAsync(info.Stream, "join_room", new RoomJoinedData(join.RoomId));
                    }
                    catch (ApiException exc)
                    {
                        await WriteEnvelopeAsync(info.Stream, "error", new ErrorData(exc.Message));
                        return;
                    }
                }
            }
            else if (env.Type == "send_room")
            {
                SendRoomData? send = env.GetData<SendRoomData>();

                if (send is null || string.IsNullOrEmpty(send.Text))
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Пустой текст сообщения"));
                    return;
                }

                if (!await _roomService.IsMemberAsync(send.RoomId, info.UserId))
                {
                    await WriteEnvelopeAsync(info.Stream, "error", new ErrorData("Пользователь не в комнате"));
                    return;
                }
                Message? message = await _messageService.SendToRoomAsync(info.UserId, send.RoomId, send.Text);
                RoomMessageData md = new RoomMessageData(send.RoomId, message.Id, info.Name, send.Text, message.SentAt);
                List<int>? memberIds = await _roomService.GetMemberIdAsync(send.RoomId);
                foreach (int id in memberIds)
                {
                    ClientInfo? c = _clients.Values.FirstOrDefault(x => x.UserId == id);
                    if (c is not null)
                        await WriteEnvelopeAsync(c.Stream, "room_message", md);
                }
            }
            else if (env.Type == "room_list")
            {
                List<Room>? rooms = await _roomService.GetRoomsForUserAsync(info.UserId);
                if (rooms is not null)
                {
                    List<RoomListItem> list = rooms.Select(r => new RoomListItem(r.Id, r.Name)).ToList();
                    await WriteEnvelopeAsync(info.Stream, "room_list", new RoomListData(list));
                }
            }
        }
        catch (Exception exc)
        {
            await WriteEnvelopeAsync(info.Stream, "error", new ErrorData(exc.Message));
            return;
        }
    }
    public static async Task WriteEnvelopeAsync(NetworkStream stream, string type, object? data = null)
    {
        Envelope env = data is null ? new Envelope { Type = type } : Envelope.Create(type, data);
        JsonSerializerOptions options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string json = JsonSerializer.Serialize(env, options);
        await FrameIO.WriteFrameAsync(stream, json);
    }
    public static async Task SendToAllAsync(string type, object? data, Socket? except)
    {
        foreach (var (sock, info) in _clients)
        {
            if (except is not null && ReferenceEquals(sock, except)) continue;
            await info.WriteLock.WaitAsync();
            try
            {
                await WriteEnvelopeAsync(info.Stream, type, data);
            }
            catch
            {
                _clients.TryRemove(sock, out _);
            }
            finally
            {
                info.WriteLock.Release();
            }
        }
    }
}

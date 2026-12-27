using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Messenger.Server.Records.RoomPacketsRecord;
using Messenger.Server.Records.RoomPacketsRecords;
using Messenger.Server.Records.TcpPacketsRecords;
using Messenger.Shared;

namespace Messenger.Server;

public class ChatClient
{
    private static SemaphoreSlim _writeLock = new(1, 1);
    private static JsonSerializerOptions _propertyNamingPolicy = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static JsonSerializerOptions _nameCaseInsensitive = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

    public static async Task RunWithTokenAsync(string token, CancellationToken ct = default)
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 5000);

        try
        {
            await socket.ConnectAsync(endPoint);
        }
        catch (SocketException exc)
        {
            Log.Error("TCP-CLIENT", $"Не удалось подключиться: {exc.Message}");
            return;
        }

        using NetworkStream stream = new NetworkStream(socket, ownsSocket: true);
        await WriteEnvelopeAsync(stream, "auth", new AuthData(token));

        Envelope? resp = await ReadEnvelopeAsync(stream);
        if (resp is null)
        {
            Log.Info("TCP-CLIENT", "Сервер закрыл соединение");
            return;
        }

        if (resp.Type == "auth_error")
        {
            ErrorData? err = resp.GetData<ErrorData>();
            Log.Error("TCP-CLIENT", $"Ошибка аутентификации: {err?.Message}");
            return;
        }
       
        if (resp.Type != "auth_ok")
        {
            Log.Error("TCP-CLIENT", $"Неожиданный ответ: {resp.Type}");
            return;
        }

        Log.Info("TCP-CLIENT", "Аутентификация успешна");

        using CancellationTokenSource cts = new CancellationTokenSource();

        ConsoleCancelEventHandler handler = (sender, e) =>
        {
            e.Cancel = true;
            if (!cts.IsCancellationRequested)
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException) { }
            }
        };

        Console.CancelKeyPress += handler;

        Task reader = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    Envelope? env = await ReadEnvelopeAsync(stream, cts.Token);
                    if (env is null) break;

                    if (env.Type == "message")
                    {
                        MessageData? msg = env.GetData<MessageData>();

                        if (msg is null)
                        {
                            Log.Error("TCP-CLIENT", "Не удалось считать данные сообщения");
                            return;
                        }

                        if (msg is not null)
                        {
                            Log.Info("TCP-CLIENT", $"[{msg.SentAt:HH:mm}] {msg.From}: {msg.Text}");
                            await WriteEnvelopeAsync(stream, "read", new ReadData(msg.Id));
                        }
                    }
                    else if (env.Type == "presence")
                    {
                        PresenceData? psc = env.GetData<PresenceData>();

                        if (psc is null)
                        {
                            Log.Error("TCP-CLIENT", "Неизвестная ошибка");
                            return;
                        }

                        if (psc is not null)
                            Log.Info("TCP-CLIENT", psc.IsOnline ? $"[+] {psc.UserName} в сети" : $"[-] {psc.UserName} не в сети");
                    }
                    else if (env.Type == "create_room")
                    {
                        RoomCreatedData? created = env.GetData<RoomCreatedData>();

                        if (created is null)
                        {
                            await WriteEnvelopeAsync(stream, "error", new ErrorData("Не удалось создать комнату"));
                            return;
                        }

                        Log.Info("TCP-CLIENT", $"Комната создана. ID: {created.Id} | Название: {created.Name}");
                    }
                    else if (env.Type == "join_room")
                    {
                        RoomJoinedData? joined = env.GetData<RoomJoinedData>();
                        if (joined is not null)
                            Log.Info("TCP-CLIENT", $"Вы вошли в комнату ID={joined.RoomId}");
                    }
                    else if (env.Type == "room_message")
                    {
                        RoomMessageData? rm = env.GetData<RoomMessageData>();

                        if (rm is not null)
                            Log.Info("TCP-CLIENT", $"[Room {rm.RoomId}] {rm.From}: {rm.Text}");
                    }
                    else if (env.Type == "room_list")
                    {
                        RoomListData? list = env.GetData<RoomListData>();
                        if (list is not null)
                        {
                            Log.Info("TCP-CLIENT", "Ваши комнаты:");
                            foreach (var r in list.Rooms)
                                Log.Info("TCP-CLIENT", $"ID={r.Id}: {r.Name}");
                        }
                    }
                    else if (env.Type == "typing")
                    {
                        TypingFromData? from = env.GetData<TypingFromData>();

                        if (from is not null)
                            Log.Info("TCP-CLIENT", $"{from.From} печатает...");
                    }
                    else if (env.Type == "error")
                    {
                        ErrorData? err = env.GetData<ErrorData>();

                        if (err is null)
                        {
                            Log.Error("TCP-CLIENT", "Не удалось считать ошибку");
                            return;
                        }

                        Log.Error("TCP-CLIENT", $"Ошибка: {err.Message}");
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exc) when (exc is IOException or ObjectDisposedException) { }
        });

        Task writer = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    string? line = await ReadlineAsync(cts.Token);
                    if (string.IsNullOrEmpty(line)) break;

                    if (line.StartsWith("/w "))
                    {
                        string[] parts = line.Split(' ', 3);
                        if (parts.Length >= 3 && int.TryParse(parts[1], out int toId))
                        {
                            await WriteEnvelopeAsync(stream, "typing", new TypingData(toId), cts.Token);
                            await WriteEnvelopeAsync(stream, "send", new SendData(parts[2], toId), cts.Token);
                        }
                    }
                    else if (line.StartsWith("/create_room"))
                    {
                        string name = line.Substring("/create_room".Length);
                        await WriteEnvelopeAsync(stream, "create_room", new CreateRoomData(name), cts.Token);
                    }
                    else if (line.StartsWith("/join_room"))
                    {
                        if (int.TryParse(line.Substring("/join_room".Length), out int roomId))
                            await WriteEnvelopeAsync(stream, "join_room", new JoinRoomData(roomId), cts.Token);
                    }
                    else if (line.StartsWith("/send_room"))
                    {
                        string[] parts = line.Split(' ');

                        if (int.TryParse(parts[1], out int roomId))
                            await WriteEnvelopeAsync(stream, "send_room", new SendRoomData(roomId, parts[2]), cts.Token);
                    }
                    else if (line.StartsWith("/rooms"))
                        await WriteEnvelopeAsync(stream, "room_list", null, cts.Token);
                    else
                    {
                        await WriteEnvelopeAsync(stream, "send", new SendData(line, null), cts.Token);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exc) when (exc is IOException or SocketException or ObjectDisposedException) { }
            finally
            {
                cts.Cancel();
            }
        });

        await Task.WhenAny(reader, writer);
        cts.Cancel();
        try { socket.Shutdown(SocketShutdown.Both); } catch { }

        await Task.WhenAll(reader, writer);

        Console.CancelKeyPress -= handler;
    }

    private static async Task<Envelope?> ReadEnvelopeAsync(NetworkStream stream, CancellationToken ct = default)
    {
        string? json = await FrameIO.ReadFrameAsync(stream, ct);
        if (string.IsNullOrEmpty(json)) return null;

        try
        {
            return JsonSerializer.Deserialize<Envelope>(json, _nameCaseInsensitive);
        }
        catch (JsonException) { return null; }
    }

    private static async Task WriteEnvelopeAsync(NetworkStream stream, string type, object? data = null, CancellationToken ct = default)
    {
        Envelope env = data is null ? new Envelope { Type = type } : Envelope.Create(type, data);
        string json = JsonSerializer.Serialize(env, _propertyNamingPolicy);

        await _writeLock.WaitAsync(ct);

        try
        {
            await FrameIO.WriteFrameAsync(stream, json, ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }
    private static async Task<string?> ReadlineAsync(CancellationToken ct)
    {
        StringBuilder sb = new StringBuilder();
        while (!ct.IsCancellationRequested)
        {
            if (!Console.KeyAvailable)
            {
                await Task.Delay(25, ct);
                continue;
            }
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return sb.ToString();
            }
            if (key.Key == ConsoleKey.Backspace && sb.Length > 0)
            {
                sb.Length--;
                Console.Write("\b \b");
            }
            else if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
                Console.Write(key.KeyChar);
            }
        }
        return null;
    }
}
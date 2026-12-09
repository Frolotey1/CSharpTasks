using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Messenger.Shared;

namespace Messenger.Server;

public class HttpApiServer
{
    private readonly HttpListener _httpListener = new();
    private readonly ConcurrentDictionary<string, UserDto> _users = new();
    private readonly ConcurrentDictionary<string, int> _tokens = new();
    private int _nextId = 1;
    private int _port = 0;

    public HttpApiServer(int? port)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
    }

    public async Task StartAsync()
    {
        _httpListener.Prefixes.Add($"http://localhost:{_port}/");
        _httpListener.Start();

        Console.WriteLine($"HTTP сервер запустился по порту: {_port}");

        await ListenLoop();
    }

    private async Task ListenLoop()
    {
        while(_httpListener.IsListening)
        {
            try
            {
                HttpListenerContext context = await _httpListener.GetContextAsync();
                _ = Task.Run(() => HandleRequestAsync(context));
            } catch (Exception exc)
            {
                Console.WriteLine($"Ошибка HTTP-сервера: {exc.Message}");
                return;
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;

        string method = request.HttpMethod;
        string path = request.Url?.AbsolutePath ?? string.Empty;

        try
        {
            if (method == "POST" && path == "/api/auth/register")
                await HandleRegisterAsync(context);
            else if (method == "POST" && path == "/api/auth/login")
                await HandleLoginAsync(context);
            else if (method == "GET" && path == "/api/auth/users")
                await HandleGetUsersAsync(context);
            else
                await SendJsonAsync(context.Response, 401, "Not Found");

        }
        catch (Exception exc) {
            Console.WriteLine($"Ошибка HTTP-сервера: {exc.Message}");
        } finally
        {
            Console.WriteLine($"Статус HTTP-запроса '{method} {path}': {response.StatusCode}");
            response.Close();
        }
    }

    private async Task HandleRegisterAsync(HttpListenerContext context)
    {
        var request = await ReadJsonAsync<RegisterRequest>(context.Request);

        if(request is null || string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            await SendJsonAsync(context.Response, 400, new ErrorDto("Пустой логин и пароль!"));
            return;
        }

        bool findUser = _users.Values.Any(u => u.Username.Equals(request.Username,StringComparison.OrdinalIgnoreCase));

        if(findUser)
        {
            await SendJsonAsync(context.Response,409,new ErrorDto("Логин уже занят!"));
            return;
        }

        int id = Interlocked.Increment(ref _nextId);

        UserDto user = new UserDto
        {
            Id = id,
            Username = request.Username,
        };

        _users.TryAdd(request.Username,user);

        await SendJsonAsync(context.Response, 201, user);
    }

    private async Task HandleLoginAsync(HttpListenerContext context)
    {
        var request = await ReadJsonAsync<LoginRequest>(context.Request);

        if (request is null || string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            await SendJsonAsync(context.Response, 409, new ErrorDto("Логин уже занят!"));
            return;
        }

        if(!_users.TryGetValue(request.Username,out var user))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Неверный логин и пароль!"));
            return;
        }

        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        _tokens.TryAdd(token, user.Id);

        await SendJsonAsync(context.Response, 200, new LoginResponse(token,user));
    }

    private async Task HandleGetUsersAsync(HttpListenerContext context)
    {
        string authHeader = context.Request.Headers["Authorization"] ?? "";

        if (!authHeader.StartsWith("Bearer ") || !_tokens.ContainsKey(authHeader.Substring(7))) {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Требуется авторизация!"));
            return;
        }

        List<UserDto> usersList = _users.Values.ToList();

        await SendJsonAsync(context.Response, 200, usersList);
    }

    private async Task<T?> ReadJsonAsync<T>(HttpListenerRequest request) where T : class
    {
        try
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            string json = await reader.ReadToEndAsync();

            JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            T? result = JsonSerializer.Deserialize<T>(json,options);

            return result;
        } catch (JsonException)
        {
            return null;
        }
    }

    private async Task SendJsonAsync<T>(HttpListenerResponse response, int statusCode, T data)
    {
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        string json = JsonSerializer.Serialize(data);

        Memory<byte> buffer = Encoding.UTF8.GetBytes(json);
        response.ContentLength64 = buffer.Length;

        await response.OutputStream.WriteAsync(buffer);
    }
}

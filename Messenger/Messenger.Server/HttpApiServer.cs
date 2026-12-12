using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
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
            else if (method == "GET" && path == "/api/users")
                await HandleGetUsersAsync(context);
            else if (path.StartsWith("/api/users") && int.TryParse(path.Substring(11),out int id))
            {
                switch(method)
                {
                    case "GET":
                        await HandleGetUserByIdAsync(context, id);
                        break;
                    case "DELETE":
                        await HandleDeleteUserByIdAsync(context, id);
                        break;
                    default:
                        await SendJsonAsync(context.Response, 405, "Метод и запрос недоступны");
                        break;
                }
            }
            else
                await SendJsonAsync(context.Response, 404, "Запрос и ответ не найден");

        }
        catch (Exception exc) {
            Console.WriteLine($"Ошибка HTTP-сервера: {exc.Message}");
            await SendJsonAsync(context.Response, 500, new ErrorDto("Ошибка подключения сервера!"));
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
            PasswordHash = PasswordHasher.Hash(request.Password),
        };

        _users.TryAdd(request.Username,user);

        await SendJsonAsync(context.Response, 201, user);
    }

    private async Task HandleLoginAsync(HttpListenerContext context)
    {
        var request = await ReadJsonAsync<LoginRequest>(context.Request);

        if (request is null || string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Неверный "));
            return;
        }

        if(!_users.TryGetValue(request.Username,out var user) || 
            !PasswordHasher.Verify(request.Password,user.PasswordHash))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Неверный логин и пароль!"));
            return;
        }

        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        _tokens.TryAdd(token, user.Id);

        context.Response.AppendHeader("Set-Cookie",$"auth_token={token}; Path=/; HttpOnly");
        await SendJsonAsync(context.Response, 200, new LoginResponse(token,user));
    }

    private async Task HandleGetUsersAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Требуется авторизация!"));
            return;
        }

        IEnumerable<UserDto> users = _users.Values;

        string? search = context.Request.QueryString["search"];

        if (!string.IsNullOrWhiteSpace(search))
        {
            users = users.Where(u => u.Username.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        await SendJsonAsync(context.Response, 200, users.ToList());
    }

    private async Task HandleGetUserByIdAsync(HttpListenerContext context, int id)
    {
        if(!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Требуется авторизация!"));
            return;
        }

        UserDto? user = _users.Values.FirstOrDefault(u => u.Id == id);

        if (user is null)
        {
            await SendJsonAsync(context.Response, 404, new ErrorDto("Пользователь не найден!"));
            return;
        }

        await SendJsonAsync(context.Response, 200, user);
    }

    private async Task HandleDeleteUserByIdAsync(HttpListenerContext context, int id)
    {
        if(!IsAuthorized(context.Request, out int currentUserId))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Требуется авторизация для удаления по ID!"));
            return;
        }

        if(currentUserId != id)
        {
            await SendJsonAsync(context.Response, 403, "Вы можете удалить только свой профиль!");
            return;
        }

        KeyValuePair<string,UserDto> userEntry = _users.FirstOrDefault(u => u.Value.Id == id);

        if(userEntry.Value is null)
        {
            await SendJsonAsync(context.Response, 404, new ErrorDto("Пользователь не найден!"));
            return;
        }

        _users.TryRemove(userEntry.Key, out _);

        foreach (var tokenEntry in _tokens.Where(t => t.Value == id).ToList())
            _tokens.TryRemove(tokenEntry.Key,out _);


        await SendJsonAsync(context.Response, 200, "Пользователь был удален успешно!");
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

    private bool IsAuthorized(HttpListenerRequest request, out int userId)
    {
        userId = 0;
        string authHeader = request.Headers["Authorization"] ?? string.Empty;
        string? token = string.Empty;

        if (authHeader.StartsWith("Bearer "))
            token = authHeader.Substring(7);

        if (string.IsNullOrEmpty(token))
            token = request.Cookies["auth_token"]?.Value;

        if (string.IsNullOrEmpty(token))
            return false;

        return _tokens.TryGetValue(token, out userId);
    }
}

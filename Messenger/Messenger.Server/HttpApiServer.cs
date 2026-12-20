using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Messenger.Server.Data;
using Messenger.Server.Records;
using Messenger.Server.Services;
using Messenger.Shared;

namespace Messenger.Server;

public class HttpApiServer
{
    private readonly HttpListener _httpListener = new();
    private readonly AuthStore _authStore;
    private readonly UserService _userService;
    private readonly MessageService _messageService;
    private int _port = 0;

    public HttpApiServer(int? port, AuthStore? authStore, UserService? userService, MessageService? messageService)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _authStore = authStore != null ? authStore : throw new ArgumentNullException(nameof(authStore));
        _userService = userService != null ? userService : throw new ArgumentNullException(nameof(userService));
        _messageService = messageService != null ? messageService : throw new ArgumentNullException(nameof(messageService));
    }

    public async Task StartAsync()
    {

        _httpListener.Prefixes.Add($"http://127.0.0.1:{_port}/");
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
            else if (path.StartsWith("/api/users") && int.TryParse(path.Substring(11), out int id))
            {
                switch (method)
                {
                    case "GET":
                        await HandleGetUserByIdAsync(context, id);
                        break;
                    case "DELETE":
                        await HandleDeleteUserByIdAsync(context, id);
                        break;
                    default:
                        await SendJsonAsync(context.Response, 404, "Метод и запрос недоступны");
                        break;
                }
            }
            else if (method == "GET" && path == "/api/messages/dialog")
                await HandleGetDialogAsync(context);
            else if (method == "GET" && path == "/api/messages/search")
                await HandleSearchMessagesAsync(context);
            else if (method == "GET" && path == "/api/messages/top-users")
                await HandleTopUsersAsync(context);
            else if (method == "GET" && path == "/api/messages/compare")
                await HandleCompareIncludeAndSelectAsync(context);
            else
                await SendJsonAsync(context.Response, 404, "Запрос и ответ не найден");

        }
        catch (Exception exc) {
            await SendJsonAsync(context.Response, 500, new ErrorDto($"Ошибка HTTP-сервера: {exc.Message}"));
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
            await SendJsonAsync(context.Response, 400, new ErrorDto("Пустой логин/пароль!"));
            return;
        }

        User user = await _userService.RegisterAsync(request.Username,request.Password);

        UserDto registryUser = new UserDto
        {
            Id = user.Id,
            Username = user.UserName
        };

        await SendJsonAsync(context.Response, 201, registryUser);
    }

    private async Task HandleLoginAsync(HttpListenerContext context)
    {
        var request = await ReadJsonAsync<LoginRequest>(context.Request);

        if (request is null || string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            await SendJsonAsync(context.Response, 400, new ErrorDto("Пустой логин или пароль"));
            return;
        }

        User? user = await _userService.LoginAsync(request.Username,request.Password);

        if(user is null)
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Неверный логин/пароль"));
            return;
        }

        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        UserDto loginUser = new UserDto
        { 
            Id = user.Id,
            Username = user.UserName
        };

        _authStore.RegisterToken(token, loginUser.Id, loginUser.Username);

        context.Response.AppendHeader("Set-Cookie",$"auth_token={token}; Path=/; HttpOnly");
        await SendJsonAsync(context.Response, 200, new LoginResponse(token,loginUser));
    }

    private async Task HandleGetUsersAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        List<User> allLoginUsers = await _userService.GetAllAsync();

        IEnumerable<UserDto> users = allLoginUsers.Select(user => new UserDto 
        {
            Id = user.Id,
            Username = user.UserName
        });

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
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        User? user = await _userService.GetUserByIdAsync(id);

        if(user is null)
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
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        if(currentUserId != id)
        {
            await SendJsonAsync(context.Response, 403, new ErrorDto("Вы можете удалить только свой профиль!"));
            return;
        }

        try
        {
            bool deleted = await _userService.DeleteUserByIdAsync(id);

            if(!deleted)
            {
                await SendJsonAsync(context.Response, 404, new ErrorDto("Пользователь не найден для удаления!"));
                return;
            }
        } catch (InvalidOperationException exc)
        {
            await SendJsonAsync(context.Response, 500, new ErrorDto(exc.Message));
            return;
        }

        _authStore.RemoveUserTokens(id);

        await SendJsonAsync(context.Response, 200, "Пользователь был удален успешно!");
    }

    private async Task HandleGetDialogAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return; 
        }

        string? userAStr = context.Request.QueryString["userA"];
        string? userBStr = context.Request.QueryString["userB"];
        string? takeStr = context.Request.QueryString["take"];
        string? beforeIdStr = context.Request.QueryString["beforeId"];

        if (!int.TryParse(userAStr, out int userA) || !int.TryParse(userBStr, out int userB))
        {
            await SendJsonAsync(context.Response, 400, new ErrorDto("Параметры userA и userB должны быть числами!"));
            return;
        }

        int take = int.TryParse(takeStr, out int t) ? t : 50;
        int? beforeId = int.TryParse(beforeIdStr, out int b) ? b : null;

        List<MessageView> dialogs = await _messageService.GetDialogAsync(userA, userB, take, beforeId);

        await SendJsonAsync(context.Response, 200, dialogs);
    }

    private async Task HandleTopUsersAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        List<TopUser> top = await _messageService.GetTopUsersAsync();

        await SendJsonAsync(context.Response, 200, top);
    }

    private async Task HandleSearchMessagesAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        string? query = context.Request.QueryString["q"];

        if (string.IsNullOrWhiteSpace(query))
        {
            await SendJsonAsync(context.Response, 404, new ErrorDto("Нужен параметр q"));
            return;
        }

        var found = await _messageService.SearchMessagesAsync(query);

        await SendJsonAsync(context.Response, 200, found);
    }

    private async Task HandleCompareIncludeAndSelectAsync(HttpListenerContext context)
    {
        if (!IsAuthorized(context.Request, out _))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        List<Message> withInclude = await _messageService.GetMessagesWithIncludeAsync();
        List<MessageView> withSelect = await _messageService.GetMessagesWithSelectAsync();

        await SendJsonAsync(context.Response, 200, new
        {
            includeCount = withInclude.Count,
            selectCount = withSelect.Count,
            note = "Сравни SQL-запросы в консоли сервера"
        });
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

        JsonSerializerOptions options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string json = JsonSerializer.Serialize(data,options);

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

        return _authStore.TryGetUserId(token, out _);
    }
}

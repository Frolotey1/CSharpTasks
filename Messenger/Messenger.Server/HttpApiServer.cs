using System.Net;
using System.Text;
using System.Text.Json;
using Messenger.Server.Data;
using Messenger.Server.Records;
using Messenger.Server.Services;
using Messenger.Shared;

namespace Messenger.Server;

public class HttpApiServer
{
    private readonly AuthService _authService;
    private readonly HttpListener _httpListener = new();
    private readonly AuthStore _authStore;
    private readonly UserService _userService;
    private readonly MessageService _messageService;
    private int _port = 0;

    public HttpApiServer(int? port, AuthStore? authStore, AuthService? authService, MessageService? messageService, UserService? userService)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _authStore = authStore != null ? authStore : throw new ArgumentNullException(nameof(authStore));
        _authService = authService != null ? authService : throw new ArgumentNullException(nameof(authService));
        _messageService = messageService != null ? messageService : throw new ArgumentNullException(nameof(messageService));
        _userService = userService != null ? userService : throw new ArgumentNullException(nameof(userService));
    }

    public async Task StartAsync(CancellationToken ct = default)
    {

        _httpListener.Prefixes.Add($"http://127.0.0.1:{_port}/");
        _httpListener.Start();

        Log.Info("HTTP", $"Сервер запущен по порту: {_port}");

        await ListenLoop(ct);
    }

    private async Task ListenLoop(CancellationToken ct = default)
    {
        while(!ct.IsCancellationRequested)
        {
            HttpListenerContext? context = null;
            try
            {
                Task<HttpListenerContext> contextTask = _httpListener.GetContextAsync();
                Task cancelTask = Task.Delay(Timeout.Infinite, ct);

                Task completed = await Task.WhenAny(contextTask, cancelTask);

                if (completed == cancelTask)
                    break;

                context = await contextTask;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (HttpListenerException exc)
            {
                Log.Error("HTTP", $"Ошибка сервера: {exc.Message}");
                break;
            }

            if (context is not null)
                _ = Task.Run(() => HandleRequestAsync(context));
        }

        _httpListener.Stop();
        Log.Info("HTTP", "Сервер остановлен");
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
            else if (method == "POST" && path == "/api/auth/logout")
                await HandleLogoutAsync(context);
            else if (method == "GET" && path == "/api/messages")
                await HandleGetMessagesAsync(context);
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
            else if (method == "POST" && path == "/api/messages/dialog")
                await HandleGetDialogAsync(context);
            else if (method == "POST" && path == "/api/messages/search")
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

        User user = await _authService.RegisterAsync(request.Username,request.Password);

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

        try
        {
            var (user, token) = await _authService.LoginAsync(request.Username, request.Password);

            if (user is null)
            {
                await SendJsonAsync(context.Response, 401, new ErrorDto("Неверный логин/пароль"));
                return;
            }

            _authStore.UserNames[user.Id] = user.UserName;

            UserDto loginUser = new UserDto
            {
                Id = user.Id,
                Username = user.UserName,
                IsOnline = _authStore.IsOnline(user.Id),
            };

            _authStore.RegisterToken(token, loginUser.Id, loginUser.Username);

            context.Response.AppendHeader("Set-Cookie", $"auth_token={token}; Path=/; HttpOnly");

            await SendJsonAsync(context.Response, 200, new LoginResponse(token, loginUser));

        } catch (ApiException exc)
        {
            await SendJsonAsync(context.Response, exc.StatusCode, new ErrorDto(exc.Message));
        }
    }

    private async Task HandleLogoutAsync(HttpListenerContext context)
    {
        string authHeader = context.Request.Headers["Authorization"] ?? string.Empty;

        if(!authHeader.StartsWith("Bearer "))
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        string token = authHeader.Substring(7);
        await _authService.LogoutAsync(token);

        await SendJsonAsync(context.Response, 200, "Выход выполнен!");
    }

    private async Task HandleGetUsersAsync(HttpListenerContext context)
    {
        var (ok, _) = await IsAuthorizedAsync(context.Request);

        if (!ok)
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена"));
            return;
        }

        List<User> allLoginUsers = await _userService.GetAllAsync();
        List<UserDto> result = allLoginUsers.Select(x => new UserDto
        {
            Id = x.Id,
            Username = x.UserName,
            IsOnline = _authStore.IsOnline(x.Id)
        }).ToList();

        string? search = context.Request.QueryString["search"];

        if (!string.IsNullOrWhiteSpace(search))
        {
            result = result.Where(u => u.Username.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        await SendJsonAsync(context.Response, 200, result.ToList());
    }

    private async Task HandleGetMessagesAsync(HttpListenerContext context)
    {
        var (ok, user) = await IsAuthorizedAsync(context.Request);

        if(!ok)
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена"));
            return;
        }

        string withStr = context.Request.QueryString["with"] ?? string.Empty;
        string beforeStr = context.Request.QueryString["before"] ?? string.Empty;
        string takeStr = context.Request.QueryString["take"] ?? string.Empty;

        int? withId = int.TryParse(withStr, out int w) ? w : null;
        int? beforeId = int.TryParse(beforeStr, out int b) ? b : null;
        int take = int.TryParse(takeStr, out int t) ? t : 50;

        List<MessageView> messages = withId is null
            ? await _messageService.GetCommonAsync(take) : await _messageService.GetDialogAsync(user!.Id, withId.Value, take, beforeId);

        await SendJsonAsync(context.Response, 200, messages);                               
    }

    private async Task HandleGetUserByIdAsync(HttpListenerContext context, int id)
    {
        var (ok, _) = await IsAuthorizedAsync(context.Request);

        if (!ok)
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

        UserDto dto = new UserDto 
        {   Id = user.Id, 
            Username = user.UserName, 
            IsOnline = _authStore.IsOnline(user.Id) 
        };

        await SendJsonAsync(context.Response, 200, dto);
    }

    private async Task HandleDeleteUserByIdAsync(HttpListenerContext context, int id)
    {
        var (ok, user) = await IsAuthorizedAsync(context.Request);

        if (!ok)
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        if (user!.Id != id)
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
        } catch (ApiException exc)
        {
            await SendJsonAsync(context.Response, exc.StatusCode, new ErrorDto(exc.Message));
            return;
        }

        _authStore.RemoveUserTokens(id);

        await SendJsonAsync(context.Response, 200, "Пользователь был удален успешно!");
    }

    private async Task HandleGetDialogAsync(HttpListenerContext context)
    {
        var (ok, _) = await IsAuthorizedAsync(context.Request);

        if (!ok)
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
        var (result, _) = await IsAuthorizedAsync(context.Request);

        if (!result)
        {
            await SendJsonAsync(context.Response, 401, new ErrorDto("Без токена!"));
            return;
        }

        List<TopUser> top = await _messageService.GetTopUsersAsync();

        await SendJsonAsync(context.Response, 200, top);
    }

    private async Task HandleSearchMessagesAsync(HttpListenerContext context)
    {
        var (result, _) = await IsAuthorizedAsync(context.Request);

        if (!result)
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

        List<MessageView> found = await _messageService.SearchMessagesAsync(query);

        await SendJsonAsync(context.Response, 200, found);
    }

    private async Task HandleCompareIncludeAndSelectAsync(HttpListenerContext context)
    {
        var (ok, _) = await IsAuthorizedAsync(context.Request);

        if (!ok)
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

    private async Task<(bool ok, User? user)> IsAuthorizedAsync(HttpListenerRequest request)
    {
        string authHeader = request.Headers["Authorization"] ?? string.Empty;

        if (!authHeader.StartsWith("Bearer "))
            return (false,null);

        string token = authHeader.Substring(7);
        User? user = await _authService.ValidatedTokenAsync(token);

        if (user is null)
            return (false, null);

        return (true, user);
    }
}

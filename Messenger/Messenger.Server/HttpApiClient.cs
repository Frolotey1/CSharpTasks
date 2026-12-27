using Messenger.Server.Records;
using Messenger.Server.Services;
using Messenger.Shared;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Messenger.Server;

public class HttpApiClient
{
    private readonly HttpClient _httpClient;
    private readonly string _url;
    private string? _token;

    public HttpApiClient(string? url)
    {
        _url = url ?? string.Empty;

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(_url)
        };
    }

    public async Task RunAsync()
    {
        string[] menu = ["1) Регистрация",
                         "2) Авторизация",
                         "3) Меню пользователей",
                         "4) Вывести пользователя по ID",
                         "5) Удалить пользователя по ID",
                         "6) Поиск пользователя по имени",
                         "7) Показать диалог с пагинацией",
                         "8) Топ-3 активных пользователя",
                         "9) Поиск сообщений в подстроке",
                         "10) Сравнить Include и Select",
                         "11) История сообщений",
                         "0) Выход"];

        string result = string.Join("\n",menu);

        while(true)
        {
            Console.WriteLine(result);
            Console.Write("Выберите действие: ");

            string? choice = Console.ReadLine();

            if (string.IsNullOrEmpty(choice)) {
                Console.WriteLine("Выберите действие!");
                continue;
            }

            if(!int.TryParse(choice, out _)) {
                Console.WriteLine("Выберите действие в виде числа!");
                continue;
            }

            if (choice == "0")
                break;

            try
            {
                switch(choice)
                {
                    case "1":
                        await RegisterAsync();
                        break;
                    case "2":
                        await LoginAsync();
                        break;
                    case "3":
                        await GetUsersAsync();
                        break;
                    case "4":
                        await GetUserByIdAsync();
                        break;
                    case "5":
                        await DeleteUserByIdAsync();
                        break;
                    case "6":
                        await SearchUsersAsync();
                        break;
                    case "7":
                        await GetDialogAsync();
                        break;
                    case "8":
                        await GetTopUsersAsync();
                        break;
                    case "9":
                        await SearchMessagesAsync();
                        break;
                    case "10":
                        await CompareIncludeAndSelectAsync();
                        break;
                    case "11":
                        await GetMessagesAsync();
                        break;
                    case "12":
                        await LogoutAsync();
                        break;
                    default:
                        Console.WriteLine("Неизвестное действие!");
                        break;
                }
            } catch (Exception exc)
            {
                Console.WriteLine($"Ошибка: {exc.Message}");
            }
        }
    }

    private async Task RegisterAsync()
    {
        Console.Write("Логин: ");
        string? login = Console.ReadLine();
        Console.Write("Пароль: ");
        string? password = Console.ReadLine();

        var response = await _httpClient.PostAsJsonAsync("/api/auth/register", new RegisterRequest(login!, password!));

        if(response.IsSuccessStatusCode)
        {
            UserDto? data = await response.Content.ReadFromJsonAsync<UserDto>();
            
            if(data is null)
            {
                Console.WriteLine("Не удалось вывести результат регистрации пользователя!");
                return;
            }

            Console.WriteLine($"Пользователь с ID '{data.Id}' зарегистрировался!");
        } else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task LoginAsync()
    {
        Console.Write("Логин: ");
        string? login = Console.ReadLine();
        Console.Write("Пароль: ");
        string? password = Console.ReadLine();

        var response = await _httpClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(login!, password!));

        if (response.IsSuccessStatusCode)
        {
            LoginResponse? data = await response.Content.ReadFromJsonAsync<LoginResponse>();

            if (data is null)
            {
                Console.WriteLine("Не удалость считать результат авторизации пользователя!");
                return;
            }

            _token = data.Token;
            UserDto user = data.User;

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _token);

            Console.WriteLine($"Пользователь под именем '{user.Username}' авторизован!");
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task LogoutAsync()
    {
        try
        {
            var response = await _httpClient.PostAsync("/api/auth/logout", content: null);

            if (!response.IsSuccessStatusCode)
            {
                ErrorDto? error = await response.Content.ReadFromJsonAsync<ErrorDto>();

                if (error is null)
                {
                    Console.WriteLine("Не удалось считать ошибку!");
                    return;
                }

                Console.WriteLine($"Ошибка: {error.Error}");
                return;
            }

            string result = await response.Content.ReadFromJsonAsync<string>() ?? string.Empty;
            Console.WriteLine($"Результат: {result}");

        } catch (HttpRequestException exc)
        {
            Console.WriteLine($"Ошибка запроса: {exc.Message}");
            return;
        }

    }

    public async Task<string?> LoginWithCredentialAsync(string userName, string password)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("/api/auth/login", 
                                                             new LoginRequest(userName,password));

            if(!response.IsSuccessStatusCode)
            {
                await PrintErrorAsync(response);
                return null;
            }

            JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            LoginResponse? data = await response.Content.ReadFromJsonAsync<LoginResponse>(options);

            if (data is null || string.IsNullOrEmpty(data.Token))
                return null;

            _token = data.Token;
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue($"Bearer", _token);

            return _token;
        } catch (HttpRequestException exc)
        {
            Console.WriteLine($"Ошибка запроса: {exc.Message}");
            return null;
        }
    }

    private async Task GetUsersAsync()
    {
        if(string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        var response = await _httpClient.GetAsync("/api/users");

        if(response.IsSuccessStatusCode)
        {
            List<UserDto>? users = await response.Content.ReadFromJsonAsync<List<UserDto>>();

            if(users is null)
            {
                Console.WriteLine("Не удалить получить список пользователей в системе!");
                return;
            }

            foreach (var user in users)
            {
                Console.WriteLine($"Имя пользователя: {user.Username} | ID: {user.Id}");
            }
        } else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task SearchUsersAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.Write("Введите подстроку для поиска (например, 'an'): ");
        string? search = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(search))
        {
            Console.WriteLine("Вы не ввели строку для поиска!");
            return;
        }

        var response = await _httpClient.GetAsync($"/api/users?search={search}");

        if (response.IsSuccessStatusCode)
        {
            List<UserDto>? users = await response.Content.ReadFromJsonAsync<List<UserDto>>();

            if (users is null || users.Count == 0)
            {
                Console.WriteLine("Пользователи по вашему запросу не найдены.");
                return;
            }

            Console.WriteLine("Найденные пользователи:");
            foreach (var user in users)
            {
                Console.WriteLine($"Имя пользователя: {user.Username} | ID: {user.Id}");
            }
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task GetUserByIdAsync() 
    {
        if(string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.WriteLine("ID пользователя: ");
        int id = int.TryParse(Console.ReadLine(), out int getId) ? getId : -1;

        if(id == -1)
        {
            Console.WriteLine("Не удалось распознать ID пользователя!");
            return;
        }

        var response = await _httpClient.GetAsync($"/api/users/{id}");

        if(response.IsSuccessStatusCode)
        {
            UserDto? user = await response.Content.ReadFromJsonAsync<UserDto>();

            Console.WriteLine($"Имя пользователя: {user!.Username} | ID: {user!.Id}");
        }
    }

    private async Task DeleteUserByIdAsync()
    {
        if(string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.WriteLine("ID пользователя: ");
        int id = int.TryParse(Console.ReadLine(), out int getId) ? getId : -1;

        if (id == -1)
        {
            Console.WriteLine("Не удалось распознать ID пользователя!");
            return;
        }

        var response = await _httpClient.DeleteAsync($"/api/users/{id}");

        if (response.IsSuccessStatusCode)
        {
            Console.WriteLine("Пользователь был удален успешно!");
        }
        else
        {
            await PrintErrorAsync(response); 
        }
    }

    private async Task GetMessagesAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.Write("with (ID собеседника, Enter — общий чат): ");
        string? withInput = Console.ReadLine();
        int? withId = int.TryParse(withInput, out int w) ? w : null;

        Console.Write("before (ID, до которого грузить, Enter — пропустить): ");
        string? beforeInput = Console.ReadLine();
        int? beforeId = int.TryParse(beforeInput, out int b) ? b : null;

        Console.Write("take (сколько вывести): ");
        int take = int.TryParse(Console.ReadLine(), out int t) ? t : 50;

        string url = $"/api/messages?take={take}";
        if (withId is not null) url += $"&with={withId}";
        if (beforeId is not null) url += $"&before={beforeId}";

        var response = await _httpClient.GetAsync(url);

        if (response.IsSuccessStatusCode)
        {
            List<MessageView>? messages = await response.Content.ReadFromJsonAsync<List<MessageView>>();

            if (messages is null || messages.Count == 0)
            {
                Console.WriteLine("Сообщений нет.");
                return;
            }

            foreach (var m in messages)
                Console.WriteLine($"[{m.CreatedAt:HH:mm}] {m.Sender}: {m.Text}");
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task GetDialogAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.Write("ID первого пользователя: ");
        if (!int.TryParse(Console.ReadLine(), out int userA))
        {
            Console.WriteLine("Неверный ID!");
            return;
        }

        Console.Write("ID второго пользователя: ");
        if (!int.TryParse(Console.ReadLine(), out int userB))
        {
            Console.WriteLine("Неверный ID!");
            return;
        }

        Console.Write("Сколько сообщений вывести (take): ");
        int take = int.TryParse(Console.ReadLine(), out int t) ? t : 20;

        Console.Write("ID, до которого грузить (Enter - пропустить): ");
        string? beforeInput = Console.ReadLine();
        int? beforeId = int.TryParse(beforeInput, out int b) ? b : null;

        string url = $"/api/messages/dialog?userA={userA}&userB={userB}&take={take}";

        if (beforeId is not null)
            url += $"&beforeId={beforeId}";

        var response = await _httpClient.PostAsync(url, content: null);

        if (response.IsSuccessStatusCode)
        {
            List<MessageView>? dialogs = await response.Content.ReadFromJsonAsync<List<MessageView>>();

            if (dialogs is null || dialogs.Count == 0)
            {
                Console.WriteLine("Сообщений нет.");
                return;
            }

            foreach (var d in dialogs)
                Console.WriteLine($"[{d.CreatedAt:HH:mm}] {d.Sender}: {d.Text}");
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task GetTopUsersAsync()
    {
        if(string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        var response = await _httpClient.GetAsync("/api/messages/top-users");

        if (response.IsSuccessStatusCode)
        {
            List<TopUser>? topUsers = await response.Content.ReadFromJsonAsync<List<TopUser>>();

            if (topUsers is null || topUsers.Count == 0)
            {
                Console.WriteLine("Не удалось считать топ-3 активных пользователей!");
                return;
            }

            foreach (var user in topUsers)
            {
                Console.WriteLine($"ID: {user.UserId} | " +
                    $"              Пользователь: {user.UserName} | " +
                    $"              Кол-во сообщений: {user.MessageCount}");
            }
        }
        else
            await PrintErrorAsync(response);

    }

    private async Task SearchMessagesAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        Console.Write("Введите подстроку для поиска: ");
        string? query = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(query))
        {
            Console.WriteLine("Пустой запрос!");
            return;
        }

        var response = await _httpClient.PostAsync($"/api/messages/search?q={Uri.EscapeDataString(query)}", content: null);

        if (response.IsSuccessStatusCode)
        {
            List<MessageView>? messages = await response.Content.ReadFromJsonAsync<List<MessageView>>();

            if (messages is null || messages.Count == 0)
            {
                Console.WriteLine("Ничего не найдено.");
                return;
            }

            Console.WriteLine($"Найдено сообщений: {messages.Count}");
            foreach (var m in messages)
                Console.WriteLine($"[{m.CreatedAt:HH:mm}] {m.Sender}: {m.Text}");
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task CompareIncludeAndSelectAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        var response = await _httpClient.GetAsync("/api/messages/compare");

        if (response.IsSuccessStatusCode)
        {
            Console.WriteLine("Запросы выполнены. Откройте консоль сервера и сравните SQL:");
            Console.WriteLine("  Include — SELECT всех колонок (включая PasswordHash/PasswordSalt)");
            Console.WriteLine("  Select  — SELECT только Id, UserName, Text, SentAt");
        }
        else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task PrintErrorAsync(HttpResponseMessage response)
    {
        try
        {
            ErrorDto? error = await response.Content.ReadFromJsonAsync<ErrorDto>();

            if(error is null)
            {
                Console.WriteLine("Не удалось считать результат ошибки!");
                return;
            }

            Console.WriteLine($"Ошибка: {error.Error}");
        } catch
        {
            int statusCode = Convert.ToInt32(response.StatusCode);
            string? reasonPhrase = response.ReasonPhrase;

            if(string.IsNullOrEmpty(reasonPhrase))
            {
                Console.WriteLine("Не удалось получить причину ошибки!");
                return;
            }

            Console.WriteLine($"Ошибка: {statusCode} | Причина: {reasonPhrase}");
        }
    }
}

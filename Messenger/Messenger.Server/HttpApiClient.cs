using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using System.Net.Http.Headers;
using Messenger.Shared;

namespace Messenger.Server;

public class HttpApiClient
{
    private readonly HttpClient _httpClient;
    private readonly string _url;
    private string? _token;

    public HttpApiClient(string? url)
    {
        _url = !string.IsNullOrEmpty(url) ? url : throw new ArgumentNullException(nameof(url));

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(_url)
        };
    }

    public async Task RunAsync()
    {
        string[] menu = ["1) Регистрация","2) Авторизация","3) Меню пользователей","0) Выход"];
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

        if(response.IsSuccessStatusCode)
        {
            LoginResponse? data = await response.Content.ReadFromJsonAsync<LoginResponse>();

            if(data is null)
            {
                Console.WriteLine("Не удалость считать результат авторизации пользователя!");
                return;
            }

            _token = data.Token;
            UserDto user = data.User;

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",_token);

            Console.WriteLine($"Пользователь под именем '{user.Username}' авторизован!");
        } else
        {
            await PrintErrorAsync(response);
        }
    }

    private async Task GetUsersAsync()
    {
        if(string.IsNullOrEmpty(_token))
        {
            Console.WriteLine("Вы не авторизованы. Нажмите 2 для авторизации!");
            return;
        }

        var response = await _httpClient.GetAsync("/api/auth/users");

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

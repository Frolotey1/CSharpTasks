using Messenger.Server;
using Messenger.Server.Data;
using Messenger.Server.Services;
using Microsoft.EntityFrameworkCore;
using System.Runtime.InteropServices.Marshalling;

if (args.Length == 0)
{
    Console.Write("Доступны следующие команды: 1) server\n2) client <host>\n3) chat-server\n4) chat-client <host> <name>");
    return;
}

switch (args[0])
{
    case "server":
        EchoServer.Run();
        break;
    case "client" when args.Length >= 2:
        EchoClient.Run(args[1]);
        break;
    case "user-client" when args.Length >= 3:
        string userName = args[1];
        string password = args[2];

        HttpApiClient hac = new HttpApiClient($"http://127.0.0.1:8080");
        string? token = await hac.LoginWithCredentialAsync(userName, password);

        if (string.IsNullOrEmpty(token))
        {
            Console.WriteLine("Не удалось войти!");
            return;
        }

        await Task.WhenAll(
            ChatClient.RunWithTokenAsync(token),
            UdpClientApp.PresenceWithTokenAsync(token)
        );

        break;
    case "discover-client":
        await UdpClientApp.DiscoverAsync();
        break;
    case "full-server":
        AuthStore authStore = new AuthStore();
        UserService userService = new UserService();
        MessageService messageService = new MessageService();

        await using (MessengerDbContext db = new MessengerDbContext()) 
        {
            List<string> pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Any())
                Console.WriteLine($"Не применённые миграции:\n{string.Join("\n", pending)}");
            else
                Console.WriteLine("Новых миграций нет");

            await db.Database.MigrateAsync();
            Console.WriteLine("База данных обновлена!");
        }

        HttpApiServer hap = new HttpApiServer(8080, authStore, userService, messageService);
        UdpServer us = new UdpServer(5001, "Класс-101", 5000, authStore);

        await Task.WhenAll(
            hap.StartAsync(),
            us.RunAsync(),
            ChatServer.RunAsync(authStore, messageService)
        );
        break;
    case "http-client":
        HttpApiClient httpApiClient = new HttpApiClient($"http://127.0.0.1:8080");
        await httpApiClient.RunAsync();
        break;
}
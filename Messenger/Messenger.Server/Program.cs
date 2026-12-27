using Messenger.Server;
using Messenger.Server.Data;
using Messenger.Server.Services;
using Microsoft.EntityFrameworkCore;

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
        {
            string password = args[2];
            string userName = args[1];

            HttpApiClient hac = new HttpApiClient($"http://127.0.0.1:8080");
            string? token = await hac.LoginWithCredentialAsync(userName, password);

            if (string.IsNullOrEmpty(token))
            {
                Console.WriteLine("Не удалось войти!");
                return;
            }

            using CancellationTokenSource cts = new();

            Task ccTask = ChatClient.RunWithTokenAsync(token, cts.Token);
            Task ucaTask = UdpClientApp.PresenceWithTokenAsync(token, cts.Token);

            await Task.WhenAll(ccTask, ucaTask);

            break;
        }
    case "discover-client":
        await UdpClientApp.DiscoverAsync();
        break;
    case "full-server":
        {
            using CancellationTokenSource cts = new();

            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            AuthStore authStore = new AuthStore();
            AuthService authService = new AuthService();
            UserService userService = new UserService();
            MessageService messageService = new MessageService();
            RoomService roomService = new RoomService();

            await using (MessengerDbContext db = new MessengerDbContext())
            {
                List<string> pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
                if (pending.Any())
                    Log.Info("DB", $"Непримеченные миграции: {string.Join("\n", pending)}");
                else
                    Log.Info("DB", "Новых миграций нет");

                await db.Database.MigrateAsync();
                Log.Info("DB", "База данных обновлена");
            }

            HttpApiServer hap = new HttpApiServer(8080, authStore, authService, messageService, userService);
            UdpServer us = new UdpServer(5001, "Класс-101", 5000, authStore, userService);

            Task httpTask = hap.StartAsync(cts.Token);
            Task udpTask = us.RunAsync(cts.Token);
            Task chatTask = ChatServer.RunAsync(authStore, messageService, authService, userService, roomService, cts.Token);
            
            await Task.WhenAll(httpTask, udpTask, chatTask);

            break;
        }
    case "http-client":
        HttpApiClient httpApiClient = new HttpApiClient($"http://127.0.0.1:8080");
        await httpApiClient.RunAsync();
        break;
}
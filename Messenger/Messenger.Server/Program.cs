using Messenger.Server;

if(args.Length == 0)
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
    case "chat-server":
        await ChatServer.RunAsync();
        break;
    case "chat-client" when args.Length >= 3:
        await ChatClient.RunAsync(args[1], args[2]);
        break;
    case "udp-server":
        var udpServer = new UdpServer(5001,"Класс-101",5000);

        await udpServer.RunAsync();
        break;
    case "discover-client":
        await UdpClientApp.DiscoverAsync();
        break;
    case "presence-client" when args.Length >= 3:
        await UdpClientApp.PresenceAsync(args[1], args[2]);
        break;
    case "full-server":
        var chatServerTask = ChatServer.RunAsync();
        var _udpServer = new UdpServer(5001, "Класс-101", 5000);
        var udpServerTask = _udpServer.RunAsync();

        await Task.WhenAll(chatServerTask, udpServerTask);
        break;
    case "http-server":
        HttpApiServer httpApiServer = new HttpApiServer(8080);
        await httpApiServer.StartAsync();
        break;
    case "http-client":
        HttpApiClient httpApiClient = new HttpApiClient("http://localhost:8080");
        await httpApiClient.RunAsync();
        break;
}
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;
public class EchoServer
{
    public static void Run()
    {
        IPEndPoint ipEndPoint = new IPEndPoint(IPAddress.Any,5000);
        using Socket server = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Stream,
                                         ProtocolType.Tcp);

        server.Bind(ipEndPoint);
        server.Listen(10);

        Console.WriteLine($"Сервер ожидает подключения на конечной точке: {ipEndPoint}");

        while(true)
        {
            Socket client = server.Accept();
            Console.WriteLine($"Клиент подключился: {client.RemoteEndPoint}");

            Thread thread = new Thread(() => HandleClient(client))
            {
                IsBackground = true
            };

            thread.Start();
        }
    }
    public static void HandleClient(Socket client)
    {
        using (client)
        {
            using IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(4096);
            Memory<byte> buffer = owner.Memory.Slice(4096);

            StringBuilder builder = new StringBuilder();

            try
            {
                while(true)
                {
                    int readBytes = client.Receive(buffer.Span);

                    if (readBytes == 0)
                        return;

                    string getStringsFromMessage = Encoding.UTF8.GetString(buffer.Span.Slice(0,readBytes));
                    builder.Append(getStringsFromMessage);

                    string allStringsInMessage = builder.ToString();
                    int indexOfNewLineInMessage = 0;

                    while((indexOfNewLineInMessage = allStringsInMessage.IndexOf('\n')) >= 0)
                    {
                        string line = allStringsInMessage.Substring(0, indexOfNewLineInMessage).TrimEnd('\r');
                        allStringsInMessage = allStringsInMessage.Substring(indexOfNewLineInMessage + 1);

                        Span<byte> response = Encoding.UTF8.GetBytes($"{line}\n");
                        client.Send(response);
                    }

                    builder.Clear();
                    builder.Append(allStringsInMessage);
                }
            } catch (SocketException exc)
            {
                Console.WriteLine($"Ошибка клиента в точке доступа '{client.RemoteEndPoint}': {exc.Message}");
            } finally
            {
                Console.WriteLine($"Клиент отключился: {client.RemoteEndPoint}");
            }

        }
    }
}

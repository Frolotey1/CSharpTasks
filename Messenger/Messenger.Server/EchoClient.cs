using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;
public class EchoClient
{
    public static void Run(string host)
    {
        IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse(host), 5000);

        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                        SocketType.Stream, 
                                        ProtocolType.Tcp);

        try
        {
            socket.Connect(endPoint);
        } catch (SocketException exc)
        {
            Console.WriteLine($"Не удалось подключиться по точке доступа '{endPoint}': {exc.Message}");
            return;
        }

        Console.WriteLine($"Клиент подключается по точке доступа: {endPoint}");

        Memory<byte> buffer = new byte[4096];
        StringBuilder builder = new StringBuilder();

        while(true)
        {
            string? result = Console.ReadLine();

            if (string.IsNullOrEmpty(result))
                break;

            Span<byte> response = Encoding.UTF8.GetBytes($"{result}\n");
            socket.Send(response);

            while(true)
            {
                int readBytes = socket.Receive(buffer.Span);

                if (readBytes == 0)
                    return;

                string getStringFromMessage = Encoding.UTF8.GetString(buffer.Span.Slice(0, readBytes));
                builder.Append(getStringFromMessage);

                string allStringsInMessage = builder.ToString();
                int indexOfNewLineInMessage = 0;

                if((indexOfNewLineInMessage = allStringsInMessage.IndexOf('\n')) >= 0)
                {
                    string line = allStringsInMessage.Substring(0, indexOfNewLineInMessage).TrimEnd('\r');
                    Console.WriteLine(line);

                    builder.Clear();
                    builder.Append(allStringsInMessage.Substring(indexOfNewLineInMessage + 1));

                    break;
                }
            }
        }

        socket.Shutdown(SocketShutdown.Both);
    }
}

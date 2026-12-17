using Messenger.Shared;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;

public class ChatClient
{
    public static async Task RunWithTokenAsync(string token)
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork,
                                         SocketType.Stream, 
                                         ProtocolType.Tcp);

        IPEndPoint endPoint = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 5000);

        try
        {
            await socket.ConnectAsync(endPoint);
        } catch (SocketException exc)
        {
            Console.WriteLine($"Не удалось подключиться по точке доступа '{endPoint}': {exc.Message}");
            return;
        }

        using NetworkStream stream = new NetworkStream(socket,ownsSocket: true);
        await FrameIO.WriteFrameAsync(stream, $"AUTH|{token}");

        using CancellationTokenSource cts = new CancellationTokenSource();

        Console.CancelKeyPress += (sender, e) =>
        {
            e.Cancel = true;
            cts.Cancel();

            try
            {
                FrameIO.WriteFrameAsync(stream, "").GetAwaiter().GetResult();
            }
            catch { }
        };

        Task reader = Task.Run(async () => {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    string? frame = await FrameIO.ReadFrameAsync(stream, cts.Token);

                    if (string.IsNullOrEmpty(frame))
                        break;

                    Console.WriteLine(frame);
                }
            } 
            catch (OperationCanceledException) { }
            catch (Exception exc) when (exc is IOException or ObjectDisposedException) { }
        });

        Task writer = Task.Run(async () => {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    string? result = Console.ReadLine();

                    if (string.IsNullOrEmpty(result) || cts.IsCancellationRequested)
                        break;

                    await FrameIO.WriteFrameAsync(stream, result, cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exc) when (exc is IOException or SocketException or ObjectDisposedException) { }
            finally
            {
                cts.Cancel();
            }
        });

        await Task.WhenAny(reader, writer);
        cts.Cancel();

        try { socket.Shutdown(SocketShutdown.Both); } catch { }

        await Task.WhenAll(reader, writer);
    }
}

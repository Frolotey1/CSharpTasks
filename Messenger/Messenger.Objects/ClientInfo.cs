using System.Net.Sockets;

namespace Messenger.Objects;

public class ClientInfo
{
    public int UserId { get; set; }
    public string Name { get; init; } = string.Empty;
    public NetworkStream Stream { get; init; } = null!;
    public SemaphoreSlim WriteLock { get; set; } = new(1, 1);
    public Queue<DateTime> SendTimestamps { get; set; } = new();
}

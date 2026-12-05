using System.Net.Sockets;

namespace Messenger.Objects;

public class ClientInfo
{
    public required string Name { get; init; }
    public required NetworkStream Stream { get; init; }
    public SemaphoreSlim WriteLock { get; } = new(1, 1);
}

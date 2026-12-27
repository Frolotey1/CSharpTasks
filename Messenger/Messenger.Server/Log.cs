namespace Messenger.Server;

public static class Log
{
    private static readonly object _lock = new();

    public static void Info(string channel, string message)
    {
        lock (_lock)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{channel}] INFO: {message}");
        }
    }

    public static void Error(string channel, string message)
    {
        lock (_lock)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{channel}] ERROR: {message}");
        }
    }
}
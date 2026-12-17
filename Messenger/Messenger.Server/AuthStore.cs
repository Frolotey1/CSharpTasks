using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server;

public class AuthStore
{
    public ConcurrentDictionary<string, int> Tokens { get; set; } = new();
    public ConcurrentDictionary<int, string> UserNames { get; set; } = new();
    public ConcurrentDictionary<int, DateTime> Online { get; set; } = new();

    public void RegisterToken(string token, int userId, string userName)
    {
        Tokens[token] = userId;
        UserNames[userId] = userName;
    }

    public string GetToken(string userName)
    {
        int userId = UserNames.FirstOrDefault(u => u.Value == userName).Key;
        string? token = Tokens.FirstOrDefault(t => t.Value ==  userId).Key;

        return token;
    }

    public bool TryGetUserId(string token, out int userId) =>
        Tokens.TryGetValue(token, out userId);

    public void Heartbeat(int userId) => Online.TryAdd(userId, DateTime.UtcNow);

    public void SetOffline(int userId) => Online.TryRemove(userId, out _);

    public bool IsOnline(int userId) => Online.ContainsKey(userId);

    public void RemoveUserTokens(int userId)
    {
        string findToken = Tokens.FirstOrDefault(t => t.Value == userId).Key;

        Tokens.TryRemove(findToken, out _);
        UserNames.TryRemove(userId, out _);
        Online.TryRemove(userId, out _);
    }

    public List<(int Id, string Name, DateTime LastSeen)> GetOnlineList() =>
        Online.Select(kv => (kv.Key, UserNames.GetValueOrDefault(kv.Key, "?"), kv.Value)).ToList();

}

using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Messenger.Server.Data;
using Messenger.Shared;

namespace Messenger.Server.Services;

public class AuthService
{
    public async Task<User> RegisterAsync(string userName, string password)
    {
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
            throw new ApiException(400, "Пустой логин и пароль");

        await using MessengerDbContext db = new MessengerDbContext();

        if (await db.Users.AnyAsync(u => u.UserName == userName))
            throw new ApiException(409, "Логин занят");


        Memory<byte> salt = RandomNumberGenerator.GetBytes(16);
        Memory<byte> hash = Rfc2898DeriveBytes.Pbkdf2
        (
            password.AsSpan(),
            salt.Span,
            100_000,
            HashAlgorithmName.SHA256,
            32
        );

        User user = new User
        {
            UserName = userName,
            PasswordHash = Convert.ToBase64String(hash.Span),
            PasswordSalt = Convert.ToBase64String(salt.Span),
            CreatedAt = DateTime.UtcNow,
            LastSeenAt = DateTime.UtcNow
        };

        await db.Users.AddAsync(user);
        await db.SaveChangesAsync();

        return user;
    }

    public async Task<(User? user, string token)> LoginAsync(string userName, string password)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        User? user = await db.Users.FirstOrDefaultAsync(u => u.UserName == userName);

        if (user is null)
            return (null,"");

        Memory<byte> expected = Convert.FromBase64String(user.PasswordHash);
        Memory<byte> salt = Convert.FromBase64String(user.PasswordSalt);

        Memory<byte> actual = Rfc2898DeriveBytes.Pbkdf2
            (
                password.AsSpan(),
                salt.Span,
                100_000,
                HashAlgorithmName.SHA256,
                32
            );

        if (!CryptographicOperations.FixedTimeEquals(expected.Span, actual.Span))
            throw new ApiException(401, "Неверный логин/пароль");

        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        await db.Sessions.AddAsync(new Session 
        {
            Token = token,
            UserId = user.Id,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(24),
        });

        await db.SaveChangesAsync();

        return (user,token);
    }

    public async Task LogoutAsync(string token)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        Session? session = await db.Sessions.FirstOrDefaultAsync(s => s.Token == token);

        if (session is null)
            return;

        db.Sessions.Remove(session);
        await db.SaveChangesAsync();
    }

    public async Task<User?> ValidatedTokenAsync(string token)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        Session? session = await db.Sessions
            .Include(s => s.User)                
            .FirstOrDefaultAsync(s => s.Token == token);

        if (session is null)
            return null;

        if (session.ExpiresAt < DateTime.UtcNow)
            return null;

        return session.User;
    }
}
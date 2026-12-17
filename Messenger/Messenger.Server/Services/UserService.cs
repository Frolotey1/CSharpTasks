using Messenger.Server.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace Messenger.Server.Services;

public class UserService
{
    public async Task<User> RegisterAsync(string userName, string password)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        if (await db.Users.AnyAsync(u => u.UserName == userName))
            throw new InvalidOperationException("Логин занят");

        Memory<byte> salt = RandomNumberGenerator.GetBytes(32);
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
        };

        await db.Users.AddAsync(user);
        await db.SaveChangesAsync();

        return user;
    }

    public async Task<User?> LoginAsync(string userName, string password)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        User? user = await db.Users.FirstOrDefaultAsync(u => u.UserName == userName);

        if (user is null)
            return null;

        Memory<byte> hash = Convert.FromBase64String(user.PasswordHash);
        Memory<byte> salt = Convert.FromBase64String(user.PasswordSalt);

        Memory<byte> actual = Rfc2898DeriveBytes.Pbkdf2
            (
                password.AsSpan(),
                salt.Span,
                100_000,
                HashAlgorithmName.SHA256,
                32
            );

        return CryptographicOperations.FixedTimeEquals(hash.Span, actual.Span) ? user : null;
    }

    public async Task<User?> GetUserByIdAsync(int id)
    {
        await using MessengerDbContext db = new MessengerDbContext();
        return await db.Users.FirstOrDefaultAsync(u => u.Id == id);
    }

    public async Task<bool> DeleteUserByIdAsync(int id)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        User? findUserAndDelete = await db.Users.FirstOrDefaultAsync(u => u.Id == id);

        if (findUserAndDelete is null)
            return false;

        db.Users.Remove(findUserAndDelete);
        await db.SaveChangesAsync();

        return true;
    }

    public async Task<List<User>> GetAllAsync()
    {
        await using MessengerDbContext db = new MessengerDbContext();
        return await db.Users.AsNoTracking().ToListAsync();
    }
}
using Messenger.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Server.Services;

public class UserService
{
   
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

    public async Task UpdateLastSeenAsync(int id)
    {
        await using MessengerDbContext db = new MessengerDbContext();
        User? user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);

        if (user is null)
            return;

        user.LastSeenAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task UpdateLastReadMessageAsync(int id, int messageId)
    {
        await using MessengerDbContext db = new MessengerDbContext();
        User? user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);

        if (user is null)
            return;

        user.LastReadMessageId = messageId;
        await db.SaveChangesAsync();
    }
}
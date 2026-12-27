using Messenger.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace Messenger.Server.Services;

public class RoomService
{
    public async Task<Room> CreateRoomAsync(int ownerId, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ApiException(400, "Пустое имя комнаты");

        await using MessengerDbContext db = new MessengerDbContext();

        if (await db.Rooms.AnyAsync(r => r.Name.ToLower() == name.ToLower()))
            throw new ApiException(409, "Комната уже существует");

        Room room = new Room
        {
            Name = name,
            OwnerId = ownerId,
            CreatedAt = DateTime.UtcNow
        };

        await db.Rooms.AddAsync(room);
        await db.SaveChangesAsync();

        RoomMember roomMember = new RoomMember
        {
            RoomId = room.Id,
            UserId = ownerId,
            JoinedAt = DateTime.UtcNow
        };

        await db.Members.AddAsync(roomMember);
        await db.SaveChangesAsync();

        return room;
    }

    public async Task JoinRoomAsync(int roomId, int userId)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        if (!await db.Rooms.AnyAsync(r => r.Id == roomId))
            throw new ApiException(404, "Комната не найдена");

        if (await db.Members.AnyAsync(r => r.RoomId == roomId && r.UserId == userId))
            return;

        RoomMember roomMember = new RoomMember
        {
            RoomId = roomId,
            UserId = userId,
            JoinedAt = DateTime.UtcNow
        };

        await db.Members.AddAsync(roomMember);

        await db.SaveChangesAsync();
    }

    public async Task<bool> IsMemberAsync(int roomid, int userId)
    {
        await using MessengerDbContext db = new MessengerDbContext();
        return await db.Members.AnyAsync(m => m.RoomId == roomid && m.UserId == userId);
    }

    public async Task<List<int>> GetMemberIdAsync(int roomId)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        return await db.Members.
            Where(m => m.RoomId == roomId).
            Select(m => m.UserId).
            ToListAsync();
    }

    public async Task<List<Room>> GetRoomsForUserAsync(int userId)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        return await db.Members.
            Where(m => m.UserId == userId).
            Select(m => m.Room).
            AsNoTracking().
            ToListAsync();
    }
}
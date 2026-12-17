using Messenger.Server.Data;
using Microsoft.EntityFrameworkCore;
using Messenger.Server.Records;

namespace Messenger.Server.Services;

public class MessageService
{
    public async Task<Message?> SendAsync(int senderId, int? recipientId, string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text))
                throw new ArgumentException("Текст не может быть пустым");

            await using MessengerDbContext db = new MessengerDbContext();

            if (recipientId is not null && !await db.Users.AnyAsync(u => u.Id == recipientId))
                throw new InvalidOperationException("Получатель не найден!");

            Message msg = new Message
            {
                SenderId = senderId,
                RecipientId = recipientId,
                Text = text,
                SentAt = DateTime.UtcNow
            };

            db.Messages.Add(msg);
            await db.SaveChangesAsync();

            return msg;
        } catch (InvalidOperationException exc)
        {
            Console.WriteLine($"Ошибка отправки сообщения: {exc.Message}");
        }

        return null;
    }

    public async Task<List<MessageView>> GetCommonAsync(int take)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        return await db.Messages.
                Where(m => m.RecipientId == null).
                OrderByDescending(m => m.Id).
                Take(take).
                OrderBy(m => m.Id).
                Select(m => new MessageView(m.Id,m.Sender!.UserName,m.Text,m.SentAt)).
                ToListAsync();
    }

    public async Task<List<MessageView>> GetDialogAsync(int userA, int userB, int take, int? beforeId = null)
    {
        await using var db = new MessengerDbContext();

        IQueryable<Message> query = db.Messages.Where(m => 
            (m.SenderId == userA && m.RecipientId == userB) || (m.SenderId == userB && m.RecipientId == userA));

        if (beforeId is not null)
            query = query.Where(m => m.Id < beforeId.Value);

        return await query
            .OrderByDescending(m => m.Id)
            .Take(take)
            .OrderBy(m => m.Id)
            .Select(m => new MessageView(m.SenderId, m.Sender!.UserName, m.Text, m.SentAt))
            .ToListAsync();
    }

    public async Task<List<TopUser>> GetTopUsersAsync()
    {
        await using MessengerDbContext db = new MessengerDbContext();

        var raw = await db.Messages
            .GroupBy(m => new { m.SenderId, m.Sender!.UserName })
            .Select(g => new
            {
                g.Key.SenderId,
                g.Key.UserName,
                MessageCount = g.Count()
            })
            .OrderByDescending(x => x.MessageCount)
            .Take(3)
            .ToListAsync();

        return raw
            .Select(x => new TopUser(x.SenderId, x.UserName, x.MessageCount))
            .ToList();
    }

    public async Task<List<MessageView>> SearchMessagesAsync(string substring)
    {
        await using MessengerDbContext db = new MessengerDbContext();

        string pattern = $"%{substring}%";

        return await db.Messages
            .Where(m => EF.Functions.Like(m.Text, pattern))
            .OrderByDescending(m => m.Id)
            .Take(5)
            .Select(m => new MessageView(m.SenderId, m.Sender!.UserName, m.Text, m.SentAt))
            .ToListAsync();
    }

    public async Task<List<Message>> GetMessagesWithIncludeAsync()
    {
        await using MessengerDbContext db = new MessengerDbContext();

        return await db.Messages
                     .Include(m => m.Sender)
                     .OrderByDescending(m => m.Id)
                     .Take(5)
                     .ToListAsync();
    }

    public async Task<List<MessageView>> GetMessagesWithSelectAsync()
    {
        await using MessengerDbContext db = new MessengerDbContext();

        return await db.Messages
                     .OrderByDescending(m => m.Id)
                     .Take(5)
                     .OrderBy(m => m.Id)
                     .Select(m => new MessageView(m.Id, m.Sender!.UserName, m.Text, m.SentAt))
                     .ToListAsync();
    }
}

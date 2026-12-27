namespace Messenger.Server.Data;

public class Room
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public DateTime CreatedAt { get; set; }

    public List<RoomMember> members { get; set; } = new();
    public List<Message> Messages { get; set; } = new();
}

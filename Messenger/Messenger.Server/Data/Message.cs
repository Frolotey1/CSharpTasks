namespace Messenger.Server.Data;

public class Message
{
    public int Id { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public int SenderId { get; set; }
    public User? Sender { get; set; }
    public int? RecipientId { get; set; }
    public User? Recipient { get; set; }
    public int? RoomId { get; set; }
    public Room? Room { get; set; }
}

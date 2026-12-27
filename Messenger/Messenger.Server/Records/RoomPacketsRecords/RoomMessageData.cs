namespace Messenger.Server.Records.RoomPacketsRecords;

public record RoomMessageData(int RoomId, int Id, string From, string Text, DateTime SentAt);
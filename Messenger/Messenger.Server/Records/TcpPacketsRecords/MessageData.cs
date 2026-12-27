namespace Messenger.Server.Records.TcpPacketsRecords;

public record MessageData(int Id, string From, string Text, DateTime SentAt, int? To);
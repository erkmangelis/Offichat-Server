namespace Offichat.Domain.Entities;

/// <summary>A message sent to the whole office. Nearby chat and whispers are never stored.</summary>
public class ChatLog
{
    public const string GlobalType = "Global";

    public long Id { get; set; }

    public int SenderPlayerId { get; set; }
    public required string SenderName { get; set; }

    // Only rows written by the first version of the server have a receiver.
    public int? ReceiverPlayerId { get; set; }
    public string? ReceiverName { get; set; }

    public required string Message { get; set; }
    public required string Type { get; set; }
    public DateTime Timestamp { get; set; }
}

using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>Stores messages sent to the whole office. Nearby chat and whispers never reach it.</summary>
public interface IChatHistory
{
    Task AddAsync(ChatMessage message, CancellationToken ct);

    /// <summary>The most recent messages, oldest first.</summary>
    Task<IReadOnlyList<ChatMessage>> RecentAsync(int count, CancellationToken ct);
}

using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>Stores messages sent to the whole office. Nearby chat and whispers never reach it.</summary>
public interface IChatHistory
{
    Task AddAsync(ChatMessage message, CancellationToken ct);

    /// <summary>
    /// The most recent messages of each of these text channels, oldest first. The first channel also has the
    /// messages that name no channel.
    /// </summary>
    Task<IReadOnlyList<ChatMessage>> RecentAsync(IReadOnlyList<string> channels, int count, CancellationToken ct);
}

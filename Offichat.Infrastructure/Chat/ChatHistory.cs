using Microsoft.EntityFrameworkCore;
using Offichat.Application.Office;
using Offichat.Application.Protocol;
using Offichat.Domain.Entities;
using Offichat.Infrastructure.Persistence;

namespace Offichat.Infrastructure.Chat;

public sealed class ChatHistory(OffichatDbContext db) : IChatHistory
{
    public async Task AddAsync(ChatMessage message, CancellationToken ct)
    {
        db.ChatLogs.Add(new ChatLog
        {
            SenderPlayerId = message.From,
            SenderName = message.Name,
            Message = message.Text,
            Type = ChatLog.GlobalType,
            Timestamp = message.At,
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> RecentAsync(int count, CancellationToken ct)
    {
        var logs = await db.ChatLogs
            .AsNoTracking()
            .Where(l => l.Type == ChatLog.GlobalType)
            .OrderByDescending(l => l.Id)
            .Take(count)
            .ToListAsync(ct);
        logs.Reverse();
        return [.. logs.Select(l =>
            new ChatMessage(l.SenderPlayerId, l.SenderName, ChatScope.Office, l.Message, l.Timestamp))];
    }
}

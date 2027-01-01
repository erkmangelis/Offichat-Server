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
            Type = TypeOf(message.Channel),
            Timestamp = message.At,
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> RecentAsync(
        IReadOnlyList<string> channels, int count, CancellationToken ct)
    {
        var logs = new List<ChatLog>();
        for (var i = 0; i < channels.Count; i++)
        {
            var type = TypeOf(i == 0 ? null : channels[i]);
            logs.AddRange(await db.ChatLogs
                .AsNoTracking()
                .Where(l => l.Type == type)
                .OrderByDescending(l => l.Id)
                .Take(count)
                .ToListAsync(ct));
        }
        return [.. logs.OrderBy(l => l.Id).Select(l => new ChatMessage(
            l.SenderPlayerId, l.SenderName, ChatScope.Office, l.Message, l.Timestamp, Channel: ChannelOf(l.Type)))];
    }

    private static string TypeOf(string? channel) =>
        channel is null ? ChatLog.GlobalType : ChatLog.ChannelPrefix + channel;

    private static string? ChannelOf(string type) =>
        type == ChatLog.GlobalType ? null : type[ChatLog.ChannelPrefix.Length..];
}

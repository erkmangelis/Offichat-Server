using System.Net.WebSockets;
using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Api.Realtime;

/// <summary>Runs one client's connection, from the hello until it closes.</summary>
public sealed class ClientHandler(
    OfficeWorld world,
    OfficeOptions options,
    IServiceScopeFactory scopes,
    TimeProvider time,
    TrafficCounter traffic,
    IHostApplicationLifetime lifetime,
    ILogger<ClientHandler> logger)
{
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(10);

    public async Task HandleAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var connection = new ClientConnection(socket, traffic);
        await using var stopping = lifetime.ApplicationStopping.Register(
            () => connection.Close((int)WebSocketCloseStatus.EndpointUnavailable));
        var writing = connection.WriteLoopAsync();
        try
        {
            if (await SignInAsync(connection) is { } profile)
                await RunAsync(profile, connection);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
            // The client vanished without closing, or didn't answer in time.
        }
        finally
        {
            connection.Close((int)WebSocketCloseStatus.NormalClosure);
            await writing;
        }
    }

    private async Task<Profile?> SignInAsync(ClientConnection connection)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(connection.Aborted);
        timeout.CancelAfter(HelloTimeout);

        if (await connection.ReceiveAsync(timeout.Token) is not { } bytes)
            return null;
        if (ProtocolJson.Deserialize(bytes.Span) is not HelloMessage hello)
        {
            connection.Close(CloseCodes.Unauthorized);
            return null;
        }
        if (hello.Version != ProtocolJson.Version)
        {
            connection.Close(CloseCodes.UnsupportedVersion);
            return null;
        }

        await using var scope = scopes.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .AuthenticateAsync(hello.Token, timeout.Token);
        if (profile is null)
        {
            connection.Close(CloseCodes.Unauthorized);
            return null;
        }
        if (world.IsRemoved(profile.PlayerId))
        {
            connection.Close(CloseCodes.Removed);
            return null;
        }
        return profile;
    }

    private async Task RunAsync(Profile profile, ClientConnection connection)
    {
        var ct = connection.Aborted;
        IReadOnlyList<ChatMessage> history;
        await using (var scope = scopes.CreateAsyncScope())
        {
            history = await scope.ServiceProvider.GetRequiredService<IChatHistory>()
                .RecentAsync(options.TextChannelNames, options.ChatHistorySize, ct);
        }

        world.Join(profile, connection, history);
        logger.LogInformation("Player {PlayerId} joined; {Online} online", profile.PlayerId, world.OnlineCount);
        var saidGoodbye = false;
        try
        {
            var limits = new MessageLimits(time);
            while (await connection.ReceiveAsync(ct) is { } bytes && !connection.IsClosing)
                await DispatchAsync(profile.PlayerId, connection, bytes, limits, ct);
            saidGoodbye = !connection.IsClosing;
        }
        finally
        {
            world.Leave(profile.PlayerId, connection, lost: !saidGoodbye);
            logger.LogInformation("Player {PlayerId} left; {Online} online", profile.PlayerId, world.OnlineCount);
        }
    }

    private async Task DispatchAsync(
        int playerId, ClientConnection connection, ReadOnlyMemory<byte> bytes, MessageLimits limits, CancellationToken ct)
    {
        if (!limits.All.TryTake())
        {
            SendError(connection, ErrorCodes.RateLimited);
            return;
        }

        switch (ProtocolJson.Deserialize(bytes.Span))
        {
            case MoveMessage move:
                world.Move(playerId, connection, move);
                break;

            // Doesn't go through the office: a client that only measures its connection is still idle.
            case PingMessage ping:
                connection.Send(ProtocolJson.Serialize(new PongMessage(ping.Id, connection.Queued, traffic.Read())));
                break;

            // Unfinished sentences come often, and losing one doesn't matter.
            case SendCaptionMessage caption:
                if (limits.Captions.TryTake())
                    world.Caption(playerId, connection, caption);
                break;

            case SendChatMessage or SendEmoteMessage or SetPresenceMessage or SetVoiceMessage
                or UpdateProfileMessage or StartCallMessage or AnnounceMessage or ModerateMessage
                or RecordMessage or AllowRecordingMessage or ShareScreenMessage or WatchScreenMessage or ShowHandMessage
                or SetReachMessage or SetChannelMessage or SetBubbleMessage or LockRoomMessage
                or SendKnockMessage or LetInMessage or RaiseHandMessage or SetLabMessage
                when !limits.Social.TryTake():
                SendError(connection, ErrorCodes.RateLimited);
                break;

            case SendChatMessage chat:
                if (world.Chat(playerId, connection, chat) is { } message)
                    await StoreAsync(message, ct);
                break;

            case SendEmoteMessage emote:
                world.Emote(playerId, connection, emote.Emote);
                break;

            case SetPresenceMessage presence:
                world.SetPresence(playerId, connection, presence.Presence);
                break;

            case SetVoiceMessage voice:
                world.SetVoice(playerId, connection, voice.State);
                break;

            case StartCallMessage call:
                world.Call(playerId, connection, call.To);
                break;

            case AnswerCallMessage answer:
                world.AnswerCall(playerId, connection, answer.Accept);
                break;

            case RecordMessage record:
                world.Record(playerId, connection, record.On);
                break;

            case AllowRecordingMessage allow:
                world.AllowRecording(playerId, connection, allow.Id, allow.Allow);
                break;

            case ShareScreenMessage share:
                world.ShareScreen(playerId, connection, share.On);
                break;

            case WatchScreenMessage watch:
                world.WatchScreen(playerId, connection, watch.Id);
                break;

            case SetReachMessage reach:
                world.SetReach(playerId, connection, reach.Reach);
                break;

            case SetChannelMessage channel:
                world.SetChannel(playerId, connection, channel.Name);
                break;

            case SetBubbleMessage bubble:
                world.SetBubble(playerId, connection, bubble.On);
                break;

            case LockRoomMessage door:
                world.LockRoom(playerId, connection, door.On);
                break;

            case SendKnockMessage knock:
                world.Knock(playerId, connection, knock.Room, knock.Bubble);
                break;

            case LetInMessage letIn:
                world.LetIn(playerId, connection, letIn.Id, letIn.Allow);
                break;

            case RaiseHandMessage hand:
                world.RaiseHand(playerId, connection, hand.On);
                break;

            case SetLabMessage lab:
                world.SetLab(playerId, connection, lab.Feature, lab.On);
                break;

            case OpenTableMessage open:
                world.OpenTable(playerId, connection, open.Table);
                break;

            case CloseTableMessage:
                world.CloseTable(playerId, connection);
                break;

            case GameActionMessage action:
                world.PlayGame(playerId, connection, action);
                break;

            case ShowHandMessage show:
                world.ShowHand(playerId, connection, show.Hand);
                break;

            case HangUpMessage:
                world.HangUp(playerId, connection);
                break;

            case AnnounceMessage announce:
                world.Announce(playerId, connection, announce.On);
                break;

            case ModerateMessage moderate:
                world.Moderate(playerId, connection, moderate.Id, moderate.Action);
                break;

            case UpdateProfileMessage update:
                await UpdateProfileAsync(playerId, connection, update, ct);
                break;

            default:
                SendError(connection, ErrorCodes.InvalidMessage);
                break;
        }
    }

    private async Task StoreAsync(ChatMessage message, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IChatHistory>().AddAsync(message, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Everyone has already seen the message; only the history will miss it.
            logger.LogError(e, "Could not store a chat message");
        }
    }

    private async Task UpdateProfileAsync(
        int playerId, ClientConnection connection, UpdateProfileMessage update, CancellationToken ct)
    {
        var profile = new Profile(
            playerId,
            AccountRules.CleanText(update.DisplayName),
            AccountRules.CleanText(update.JobTitle),
            AccountRules.CleanText(update.StatusMessage),
            update.Appearance);

        if (profile.DisplayName.Length is 0 or > AccountRules.DisplayNameMaxLength
            || profile.JobTitle.Length > AccountRules.JobTitleMaxLength
            || profile.StatusMessage.Length > AccountRules.StatusMessageMaxLength
            || !profile.Appearance.IsValid)
        {
            SendError(connection, ErrorCodes.InvalidProfile);
            return;
        }

        await using (var scope = scopes.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAccountService>().SaveProfileAsync(profile, ct);
        world.UpdateProfile(playerId, connection, profile);
    }

    private static void SendError(ClientConnection connection, string code) =>
        connection.Send(ProtocolJson.Serialize(new ErrorMessage(code)));

    private sealed class MessageLimits(TimeProvider time)
    {
        /// <summary>A walking client sends about ten messages a second.</summary>
        public TokenBucket All { get; } = new(capacity: 60, refillPerSecond: 30, time);

        public TokenBucket Captions { get; } = new(capacity: 10, refillPerSecond: 4, time);

        /// <summary>Things that people see or that touch the database.</summary>
        public TokenBucket Social { get; } = new(capacity: 8, refillPerSecond: 1.5, time);
    }
}

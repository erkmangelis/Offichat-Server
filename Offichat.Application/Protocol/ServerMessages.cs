using System.Text.Json.Serialization;
using Offichat.Application.Accounts;
using Offichat.Application.Office;

namespace Offichat.Application.Protocol;

/// <summary>Everything the server may send. The "t" property names the type. See docs/protocol.md.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "t")]
[JsonDerivedType(typeof(WelcomeMessage), "welcome")]
[JsonDerivedType(typeof(JoinedMessage), "joined")]
[JsonDerivedType(typeof(LeftMessage), "left")]
[JsonDerivedType(typeof(MovesMessage), "moves")]
[JsonDerivedType(typeof(CorrectMessage), "correct")]
[JsonDerivedType(typeof(ChatMessage), "chat")]
[JsonDerivedType(typeof(PlayerUpdatedMessage), "player")]
[JsonDerivedType(typeof(EmoteMessage), "emote")]
[JsonDerivedType(typeof(ErrorMessage), "error")]
[JsonDerivedType(typeof(PongMessage), "pong")]
public abstract record ServerMessage;

public sealed record PlayerState(
    int Id,
    string DisplayName,
    string JobTitle,
    string StatusMessage,
    Appearance Appearance,
    Presence Presence,
    float X,
    float Y,
    Facing Facing,
    Pose Pose);

public sealed record MoveState(int Id, float X, float Y, Facing Facing, Pose Pose);

/// <summary>
/// Answers a hello. <see cref="Players"/> includes the person who joined. Speed and radius are in pixels.
/// </summary>
public sealed record WelcomeMessage(
    int SelfId,
    float WalkSpeed,
    float NearbyRadius,
    OfficeMap Map,
    IReadOnlyList<PlayerState> Players,
    IReadOnlyList<ChatMessage> History) : ServerMessage;

public sealed record JoinedMessage(PlayerState Player) : ServerMessage;

public sealed record LeftMessage(int Id) : ServerMessage;

/// <summary>Everyone who moved since the last tick.</summary>
public sealed record MovesMessage(IReadOnlyList<MoveState> Moves) : ServerMessage;

/// <summary>The server refused a move; the client must go back to this position.</summary>
public sealed record CorrectMessage(float X, float Y) : ServerMessage;

/// <summary>The name is included so that history still reads correctly after the sender leaves.</summary>
public sealed record ChatMessage(
    int From,
    string Name,
    ChatScope Scope,
    string Text,
    DateTime At,
    int? To = null) : ServerMessage;

public sealed record PlayerUpdatedMessage(PlayerState Player) : ServerMessage;

public sealed record EmoteMessage(int Id, EmoteKind Emote) : ServerMessage;

/// <summary>A code that the client translates. The connection stays open unless the socket closes.</summary>
public sealed record ErrorMessage(string Code) : ServerMessage;

/// <summary>
/// Answers a ping. <see cref="Queued"/> is how many messages were waiting to be sent to this client.
/// </summary>
public sealed record PongMessage(int Id, int Queued, ServerTraffic Server) : ServerMessage;

/// <summary>Totals over all clients since the server started. Uptime is in seconds.</summary>
public sealed record ServerTraffic(long Uptime, long MessagesIn, long MessagesOut, long BytesIn, long BytesOut);

public static class ErrorCodes
{
    public const string RateLimited = "rate_limited";
    public const string InvalidMessage = "invalid_message";
    public const string InvalidProfile = "invalid_profile";
    public const string MessageTooLong = "message_too_long";
    public const string PlayerOffline = "player_offline";
}

/// <summary>WebSocket close codes. 4000 to 4999 is the range reserved for applications.</summary>
public static class CloseCodes
{
    public const int Unauthorized = 4001;
    public const int UnsupportedVersion = 4002;
    public const int SignedInElsewhere = 4003;
    public const int TooSlow = 4004;
}

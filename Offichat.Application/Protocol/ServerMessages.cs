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
[JsonDerivedType(typeof(VoicePassMessage), "voicePass")]
[JsonDerivedType(typeof(HearingMessage), "hearing")]
[JsonDerivedType(typeof(CallMessage), "call")]
[JsonDerivedType(typeof(LabMessage), "lab")]
[JsonDerivedType(typeof(RoomsMessage), "rooms")]
[JsonDerivedType(typeof(KnockMessage), "knock")]
[JsonDerivedType(typeof(KnockEndedMessage), "knockEnded")]
[JsonDerivedType(typeof(CaptionMessage), "caption")]
[JsonDerivedType(typeof(RecordingAllowedMessage), "recordingAllowed")]
[JsonDerivedType(typeof(GameMessage), "game")]
[JsonDerivedType(typeof(GameEventMessage), "gameEvent")]
[JsonDerivedType(typeof(GameClosedMessage), "gameClosed")]
[JsonDerivedType(typeof(HandRoundMessage), "handRound")]
[JsonDerivedType(typeof(HandRoundClosedMessage), "handRoundClosed")]
[JsonDerivedType(typeof(HandResultMessage), "handResult")]
[JsonDerivedType(typeof(ErrorMessage), "error")]
[JsonDerivedType(typeof(PongMessage), "pong")]
public abstract record ServerMessage;

/// <summary><see cref="Muted"/> is what an admin did. Someone's own microphone is in <see cref="Voice"/>.</summary>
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
    Pose Pose,
    VoiceState Voice,
    bool InCall,
    bool Announcing,
    bool Recording,
    bool Muted,
    bool Admin,
    bool It,
    VoiceReach Reach,
    string Channel,
    bool Hand,
    int? Bubble = null,
    bool Sharing = false,
    int? Watching = null);

public sealed record MoveState(int Id, float X, float Y, Facing Facing, Pose Pose);

/// <summary>
/// Answers a hello. <see cref="Players"/> includes the person who joined. Speed and radius are in pixels.
/// <see cref="Voice"/> tells whether this server offers voice. People come in through the door, and their client
/// then walks them to the tile <see cref="WalkTo"/>, which is where they were before or the entrance.
/// </summary>
public sealed record WelcomeMessage(
    int SelfId,
    float WalkSpeed,
    float NearbyRadius,
    OfficeMap Map,
    IReadOnlyList<PlayerState> Players,
    IReadOnlyList<ChatMessage> History,
    bool Voice,
    IReadOnlyList<LabFeature> Lab,
    IReadOnlyList<string> LockedRooms,
    IReadOnlyList<string> TextChannels,
    TilePoint? WalkTo = null) : ServerMessage;

/// <summary><see cref="Back"/> is true for someone who lost the connection a moment ago and goes on in place.</summary>
public sealed record JoinedMessage(PlayerState Player, bool Back = false) : ServerMessage;

/// <summary><see cref="Lost"/> is true when the connection broke, and false when the person left.</summary>
public sealed record LeftMessage(int Id, bool Lost = false) : ServerMessage;

/// <summary>Everyone who moved since the last tick.</summary>
public sealed record MovesMessage(IReadOnlyList<MoveState> Moves) : ServerMessage;

/// <summary>The server refused a move; the client must go back to this position.</summary>
public sealed record CorrectMessage(float X, float Y) : ServerMessage;

/// <summary>
/// The name is included so that history still reads correctly after the sender leaves. <see cref="Channel"/> is
/// one of <see cref="WelcomeMessage.TextChannels"/>, or null for the first one. Only office messages have one.
/// </summary>
public sealed record ChatMessage(
    int From,
    string Name,
    ChatScope Scope,
    string Text,
    DateTime At,
    int? To = null,
    string? Channel = null) : ServerMessage;

public sealed record PlayerUpdatedMessage(PlayerState Player) : ServerMessage;

public sealed record EmoteMessage(int Id, EmoteKind Emote) : ServerMessage;

/// <summary>
/// Lets one person into the media server, which carries the sound itself. The clients encrypt everything
/// with <see cref="Key"/>, which the media server doesn't get.
/// </summary>
public sealed record VoicePassMessage(string Url, string Token, string Key) : ServerMessage;

/// <summary>
/// Everyone in voice whom the receiver may hear, and the ids of those who may hear the receiver. These are
/// mostly the same people. Replaces the previous lists. The receiver's client lets only
/// <see cref="HeardBy"/> have its sound.
/// </summary>
public sealed record HearingMessage(IReadOnlyList<HeardPerson> People, IReadOnlyList<int> HeardBy) : ServerMessage;

/// <summary>
/// Volume goes from 0 to 1 and depends on the distance. Pan goes from -1 (left of the receiver) to 1 (right).
/// </summary>
public sealed record HeardPerson(int Id, float Volume, float Pan);

/// <summary>
/// Where the receiver's call stands. While it is active, <see cref="People"/> are all the others in it, and
/// <see cref="Inviting"/> is the person whom the receiver is calling into it.
/// </summary>
public sealed record CallMessage(
    CallState State, int With, IReadOnlyList<int>? People = null, int? Inviting = null) : ServerMessage;

/// <summary>The new ways of talking that are switched on. Replaces the previous list.</summary>
public sealed record LabMessage(IReadOnlyList<LabFeature> On) : ServerMessage;

/// <summary>The ids of the private rooms that are locked. Replaces the previous list.</summary>
public sealed record RoomsMessage(IReadOnlyList<string> Locked) : ServerMessage;

/// <summary>Somebody wants to come into the room or the bubble that the receiver is in.</summary>
public sealed record KnockMessage(int Id, string? Room = null, int? Bubble = null) : ServerMessage;

/// <summary>For the person who knocked, and for those who were asked.</summary>
public sealed record KnockEndedMessage(int Id, bool Allowed, string? Room = null) : ServerMessage;

/// <summary>What someone whom the receiver hears is saying.</summary>
public sealed record CaptionMessage(int Id, string Text, bool Final) : ServerMessage;

/// <summary>Tells a recorder whether they may keep that person's voice.</summary>
public sealed record RecordingAllowedMessage(int Id, bool Allow) : ServerMessage;

/// <summary>The game at the table that the receiver has open, each time it changes.</summary>
public sealed record GameMessage(int Table, GameView Game) : ServerMessage;

/// <summary>Something that happened in that game and that is not in its <see cref="GameView"/>.</summary>
public sealed record GameEventMessage(int Table, GameEvent Event) : ServerMessage;

public sealed record GameEvent(GameEventKind Kind)
{
    public int? Player { get; init; }
    /// <summary>A wrong guess. Missing for a right one.</summary>
    public string? Text { get; init; }
    /// <summary>
    /// The x and y of each point of a line, or a frame of pong: the ball's x and y, its speed in both
    /// directions, and the middle of the left and the right bat.
    /// </summary>
    public IReadOnlyList<float>? Values { get; init; }
    public int? Color { get; init; }
    public int? Size { get; init; }
}

/// <summary>The receiver doesn't see that table any more.</summary>
public sealed record GameClosedMessage(int Table) : ServerMessage;

public sealed record GamePlayer(int Id, string Name, int Score);

/// <summary>A game as one person may see it. Only what this kind of game has is filled in.</summary>
public sealed record GameView(
    GameKind Kind, GamePhase Phase, IReadOnlyList<GamePlayer> Players, int MinPlayers, int MaxPlayers)
{
    /// <summary>Row after row: "." for empty, or the index of the player.</summary>
    public string? Board { get; init; }
    public int? Columns { get; init; }
    /// <summary>The id of the player whose turn it is.</summary>
    public int? Turn { get; init; }
    /// <summary>The id of the winner. Missing after a draw.</summary>
    public int? Winner { get; init; }
    /// <summary>The cells that won.</summary>
    public IReadOnlyList<int>? Line { get; init; }
    /// <summary>What is drawn, with "_" for each letter while this person may not know it.</summary>
    public string? Word { get; init; }
    /// <summary>The word was shown, and the next person draws soon.</summary>
    public bool? Revealed { get; init; }
    /// <summary>The ids of those who found the word.</summary>
    public IReadOnlyList<int>? Guessed { get; init; }
    public int? SecondsLeft { get; init; }
}

/// <summary>
/// A round of rock paper scissors that the receiver can join or is in, each time someone chose. What they chose
/// stays secret until the <see cref="HandResultMessage"/>. <see cref="By"/> is who started it.
/// </summary>
public sealed record HandRoundMessage(int By, IReadOnlyList<int> Chosen, float SecondsLeft) : ServerMessage;

/// <summary>The receiver walked away from the round, or it ended without a result.</summary>
public sealed record HandRoundClosedMessage : ServerMessage;

/// <summary>Also sent to people near the players who didn't take part.</summary>
public sealed record HandResultMessage(int By, IReadOnlyList<ShownHand> Hands) : ServerMessage;

public sealed record ShownHand(int Id, Hand Hand, HandOutcome Outcome);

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
    public const string VoiceUnavailable = "voice_unavailable";
    public const string PersonBusy = "person_busy";
    public const string CallDeclined = "call_declined";
    public const string CallMissed = "call_missed";
    public const string NobodyNear = "nobody_near";
    public const string NobodyPlayed = "nobody_played";
    public const string NotAllowed = "not_allowed";
}

/// <summary>WebSocket close codes. 4000 to 4999 is the range reserved for applications.</summary>
public static class CloseCodes
{
    public const int Unauthorized = 4001;
    public const int UnsupportedVersion = 4002;
    public const int SignedInElsewhere = 4003;
    public const int TooSlow = 4004;
    public const int Removed = 4005;
}

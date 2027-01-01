using System.Text.Json.Serialization;
using Offichat.Application.Accounts;

namespace Offichat.Application.Protocol;

/// <summary>Everything a client may send. The "t" property names the type. See docs/protocol.md.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "t")]
[JsonDerivedType(typeof(HelloMessage), "hello")]
[JsonDerivedType(typeof(MoveMessage), "move")]
[JsonDerivedType(typeof(SendChatMessage), "chat")]
[JsonDerivedType(typeof(SetPresenceMessage), "presence")]
[JsonDerivedType(typeof(UpdateProfileMessage), "profile")]
[JsonDerivedType(typeof(SendEmoteMessage), "emote")]
[JsonDerivedType(typeof(SetVoiceMessage), "voice")]
[JsonDerivedType(typeof(StartCallMessage), "call")]
[JsonDerivedType(typeof(AnswerCallMessage), "answer")]
[JsonDerivedType(typeof(HangUpMessage), "hangUp")]
[JsonDerivedType(typeof(AnnounceMessage), "announce")]
[JsonDerivedType(typeof(ModerateMessage), "moderate")]
[JsonDerivedType(typeof(SendCaptionMessage), "caption")]
[JsonDerivedType(typeof(RecordMessage), "record")]
[JsonDerivedType(typeof(AllowRecordingMessage), "allowRecording")]
[JsonDerivedType(typeof(ShareScreenMessage), "shareScreen")]
[JsonDerivedType(typeof(WatchScreenMessage), "watchScreen")]
[JsonDerivedType(typeof(SetReachMessage), "reach")]
[JsonDerivedType(typeof(SetChannelMessage), "channel")]
[JsonDerivedType(typeof(SetBubbleMessage), "bubble")]
[JsonDerivedType(typeof(LockRoomMessage), "lockRoom")]
[JsonDerivedType(typeof(SendKnockMessage), "knock")]
[JsonDerivedType(typeof(LetInMessage), "letIn")]
[JsonDerivedType(typeof(RaiseHandMessage), "raiseHand")]
[JsonDerivedType(typeof(SetLabMessage), "lab")]
[JsonDerivedType(typeof(OpenTableMessage), "openTable")]
[JsonDerivedType(typeof(CloseTableMessage), "closeTable")]
[JsonDerivedType(typeof(GameActionMessage), "play")]
[JsonDerivedType(typeof(ShowHandMessage), "hand")]
[JsonDerivedType(typeof(PingMessage), "ping")]
public abstract record ClientMessage;

/// <summary>Must be the first message on a connection.</summary>
public sealed record HelloMessage(int Version, string Token) : ClientMessage;

public sealed record MoveMessage(float X, float Y, Facing Facing, Pose Pose) : ClientMessage;

/// <summary><see cref="Channel"/> is for office messages: a text channel, or null for the first one.</summary>
public sealed record SendChatMessage(ChatScope Scope, string Text, int? To = null, string? Channel = null)
    : ClientMessage;

public sealed record SetPresenceMessage(Presence Presence) : ClientMessage;

public sealed record UpdateProfileMessage(
    string DisplayName,
    string JobTitle,
    string StatusMessage,
    Appearance Appearance) : ClientMessage;

public sealed record SendEmoteMessage(EmoteKind Emote) : ClientMessage;

/// <summary>Leaving <see cref="VoiceState.Off"/> is answered with a <see cref="VoicePassMessage"/>.</summary>
public sealed record SetVoiceMessage(VoiceState State) : ClientMessage;

/// <summary>Calls one person, wherever they are. What happens next arrives as <see cref="CallMessage"/>.</summary>
public sealed record StartCallMessage(int To) : ClientMessage;

public sealed record AnswerCallMessage(bool Accept) : ClientMessage;

/// <summary>Ends a call, also one that nobody has answered yet.</summary>
public sealed record HangUpMessage : ClientMessage;

/// <summary>Only for admins: while it is on, everyone in voice hears the sender.</summary>
public sealed record AnnounceMessage(bool On) : ClientMessage;

/// <summary>Only for admins, and not about other admins.</summary>
public sealed record ModerateMessage(int Id, ModerationAction Action) : ClientMessage;

/// <summary>
/// What the sender is saying, as text. Until <see cref="Final"/>, the next one replaces it.
/// </summary>
public sealed record SendCaptionMessage(string Text, bool Final) : ClientMessage;

/// <summary>The sender's client starts or stops recording. Everyone sees it.</summary>
public sealed record RecordMessage(bool On) : ClientMessage;

/// <summary>Whether that recorder may keep the sender's voice. Nobody is recorded before they allow it.</summary>
public sealed record AllowRecordingMessage(int Id, bool Allow) : ClientMessage;

/// <summary>The sender starts or stops sharing their screen. Everyone sees that, but only who hears them can watch.</summary>
public sealed record ShareScreenMessage(bool On) : ClientMessage;

/// <summary>The sender watches the screen of the person with this id, or nobody's anymore.</summary>
public sealed record WatchScreenMessage(int? Id = null) : ClientMessage;

public sealed record SetReachMessage(VoiceReach Reach) : ClientMessage;

/// <summary>Joins the channel with this name, or leaves the current one when it is empty.</summary>
public sealed record SetChannelMessage(string Name) : ClientMessage;

/// <summary>Starts a bubble with the people right next to the sender, or leaves it.</summary>
public sealed record SetBubbleMessage(bool On) : ClientMessage;

/// <summary>The private room that the sender is in.</summary>
public sealed record LockRoomMessage(bool On) : ClientMessage;

/// <summary>Asks to come into a locked room (its zone id) or into a bubble. One of the two.</summary>
public sealed record SendKnockMessage(string? Room = null, int? Bubble = null) : ClientMessage;

/// <summary>Answers a <see cref="KnockMessage"/> from the person with this id.</summary>
public sealed record LetInMessage(int Id, bool Allow) : ClientMessage;

public sealed record RaiseHandMessage(bool On) : ClientMessage;

/// <summary>Only for admins.</summary>
public sealed record SetLabMessage(LabFeature Feature, bool On) : ClientMessage;

/// <summary>Watches the game on this map object. Answered with a <see cref="GameMessage"/>.</summary>
public sealed record OpenTableMessage(int Table) : ClientMessage;

public sealed record CloseTableMessage : ClientMessage;

/// <summary>At the table that is open. Which fields are needed depends on the action.</summary>
public sealed record GameActionMessage(
    GameAction Action,
    int? Cell = null,
    string? Text = null,
    IReadOnlyList<int>? Points = null,
    int? Color = null,
    int? Size = null,
    float? Position = null) : ClientMessage;

/// <summary>
/// Rock paper scissors: joins the round nearby, or starts one with the people around. The first hand counts.
/// </summary>
public sealed record ShowHandMessage(Hand Hand) : ClientMessage;

/// <summary>Asks for a <see cref="PongMessage"/> with the same id, to measure the connection.</summary>
public sealed record PingMessage(int Id) : ClientMessage;

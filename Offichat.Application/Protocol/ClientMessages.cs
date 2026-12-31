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
[JsonDerivedType(typeof(PingMessage), "ping")]
public abstract record ClientMessage;

/// <summary>Must be the first message on a connection.</summary>
public sealed record HelloMessage(int Version, string Token) : ClientMessage;

public sealed record MoveMessage(float X, float Y, Facing Facing, Pose Pose) : ClientMessage;

public sealed record SendChatMessage(ChatScope Scope, string Text, int? To = null) : ClientMessage;

public sealed record SetPresenceMessage(Presence Presence) : ClientMessage;

public sealed record UpdateProfileMessage(
    string DisplayName,
    string JobTitle,
    string StatusMessage,
    Appearance Appearance) : ClientMessage;

public sealed record SendEmoteMessage(EmoteKind Emote) : ClientMessage;

/// <summary>Leaving <see cref="VoiceState.Off"/> is answered with a <see cref="VoicePassMessage"/>.</summary>
public sealed record SetVoiceMessage(VoiceState State) : ClientMessage;

/// <summary>Asks for a <see cref="PongMessage"/> with the same id, to measure the connection.</summary>
public sealed record PingMessage(int Id) : ClientMessage;

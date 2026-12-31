namespace Offichat.Application.Protocol;

public enum Facing { Down, Up, Left, Right }

public enum Pose { Idle, Walk, Sit }

public enum Presence { Available, Busy, Away }

/// <summary>Whether someone takes part in voice, and what others can expect from them.</summary>
public enum VoiceState
{
    /// <summary>Not in voice: hears nobody and is heard by nobody.</summary>
    Off,
    /// <summary>Listens, with the microphone off.</summary>
    Muted,
    /// <summary>Listens, with the microphone on.</summary>
    Live,
    /// <summary>In voice, but hears nobody and has the microphone off.</summary>
    Deafened,
}

public enum ChatScope
{
    /// <summary>People close by, or everyone in the same private room.</summary>
    Nearby,
    /// <summary>Everyone who is online.</summary>
    Office,
    /// <summary>One person.</summary>
    Whisper,
}

public enum EmoteKind { Wave, Heart, Laugh, ThumbsUp, Question, Coffee }

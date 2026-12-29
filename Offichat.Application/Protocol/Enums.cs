namespace Offichat.Application.Protocol;

public enum Facing { Down, Up, Left, Right }

public enum Pose { Idle, Walk, Sit }

public enum Presence { Available, Busy, Away }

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

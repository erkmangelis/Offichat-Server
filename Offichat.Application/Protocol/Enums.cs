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

/// <summary>How far somebody's voice goes. Never out of a private room or into one.</summary>
public enum VoiceReach
{
    /// <summary>As far as nearby chat.</summary>
    Nearby,
    /// <summary>Only right next to the speaker.</summary>
    Whisper,
    /// <summary>Two and a half times as far as usual.</summary>
    Shout,
    /// <summary>The whole zone, however large, and whoever is nearby.</summary>
    Room,
    /// <summary>Everyone who isn't in a private room.</summary>
    Office,
    /// <summary>Only the speaker's channel.</summary>
    Channel,
}

/// <summary>What admins can switch on and off, to try it.</summary>
public enum LabFeature
{
    Whisper,
    Shout,
    RoomVoice,
    OfficeVoice,
    Channels,
    GroupCalls,
    Bubbles,
    /// <summary>Locking a private room, and asking to come in.</summary>
    Knocking,
    Stage,
    RaiseHand,
}

/// <summary>How a call looks to the person who gets the message.</summary>
public enum CallState
{
    /// <summary>There is no call, or not any more.</summary>
    Ended,
    /// <summary>We called, and they have not answered yet.</summary>
    Calling,
    /// <summary>They called, and we have not answered yet.</summary>
    Ringing,
    Active,
}

public enum ModerationAction
{
    /// <summary>Nobody gets this person's sound, camera or screen until <see cref="Unmute"/>.</summary>
    Mute,
    Unmute,
    /// <summary>Out of the office, and not back in for some minutes.</summary>
    Remove,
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

public enum GameKind
{
    TicTacToe,
    ConnectFour,
    /// <summary>One draws, the others guess.</summary>
    Drawing,
    /// <summary>Through the whole office.</summary>
    Tag,
    Pong,
    /// <summary>A ready-made web page that people play alone. The server has nothing to do with it.</summary>
    Web2048,
}

public enum GameEventKind
{
    /// <summary>Somebody drew.</summary>
    Line,
    /// <summary>The picture is empty again.</summary>
    Clear,
    Guess,
    /// <summary>Where everything is in a fast game, many times a second.</summary>
    Frame,
}

/// <summary>In rock paper scissors.</summary>
public enum Hand { Rock, Paper, Scissors }

public enum HandOutcome { Win, Lose, Draw }

public enum GamePhase
{
    /// <summary>For enough people, or for somebody to start.</summary>
    Waiting,
    Playing,
    /// <summary>The result can be seen, and the same people can play again.</summary>
    Over,
}

public enum GameAction
{
    Sit,
    StandUp,
    Start,
    /// <summary>Puts a piece on <see cref="GameActionMessage.Cell"/>.</summary>
    Place,
    /// <summary>Adds a line through <see cref="GameActionMessage.Points"/> to the picture.</summary>
    Draw,
    /// <summary>Empties the picture.</summary>
    Clear,
    Guess,
    /// <summary>Moves the sender's bat towards <see cref="GameActionMessage.Position"/>.</summary>
    Bat,
}

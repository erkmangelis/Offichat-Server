using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>Who hears whom, and how loud.</summary>
public sealed partial class OfficeWorld
{
    // Voices are at full volume up close, and still just audible where they end.
    private const float FullVolumeWithin = 1 / 3f;
    private const float LowestVolume = 0.1f;

    // Compared with the usual distance.
    private const float WhisperReach = 1 / 3f;
    private const float ShoutReach = 2.5f;

    /// <summary>How the listener hears the speaker, or null for not at all. Both are in voice.</summary>
    private HeardPerson? Hear(Occupant listener, Occupant speaker)
    {
        // A deafened person stays out of every list, so nobody sends them sound for nothing.
        if (speaker == listener || speaker.Voice == VoiceState.Deafened || listener.Voice == VoiceState.Deafened)
            return null;
        if (speaker.IsMuted)
            return null;
        if (speaker.IsAnnouncing)
            return Clearly(speaker);
        if (speaker.Group is not null || listener.Group is not null)
            return speaker.Group == listener.Group ? Clearly(speaker) : null;
        if (speaker.Bubble is not null || listener.Bubble is not null)
            return speaker.Bubble == listener.Bubble ? Clearly(speaker) : null;
        if (HearFromAround(listener, speaker) is { Volume: 1 } around)
            return around;
        return speaker.Channel.Length > 0 && speaker.Channel == listener.Channel
            ? Clearly(speaker)
            : HearFromAround(listener, speaker);
    }

    private HeardPerson? HearFromAround(Occupant listener, Occupant speaker)
    {
        if (speaker.Reach == VoiceReach.Channel)
            return null;

        var distance = OfficeMap.Distance(speaker.X, speaker.Y, listener.X, listener.Y);
        var isClose = distance <= options.NearbyRadius * WhisperReach;
        // Whatever somebody chose: nothing gets out of a private room, and nothing gets in.
        var room = PrivateRoomOf(speaker);
        if (room is not null || PrivateRoomOf(listener) is not null)
        {
            return room == PrivateRoomOf(listener) && (speaker.Reach != VoiceReach.Whisper || isClose)
                ? WithVolume(1)
                : null;
        }

        if (speaker.Reach == VoiceReach.Whisper)
            return isClose ? WithVolume(1) : null;
        if (speaker.Reach == VoiceReach.Office || IsOnStageFor(speaker, listener))
            return Clearly(speaker);
        if (speaker.Reach == VoiceReach.Room && AreaOf(speaker) is { } area && area == AreaOf(listener))
            return WithVolume(1);

        var radius = options.NearbyRadius * (speaker.Reach == VoiceReach.Shout ? ShoutReach : 1);
        if (distance > radius)
            return null;
        // In steps, so that few messages are needed.
        var faded = Math.Clamp(((distance / radius) - FullVolumeWithin) / (1 - FullVolumeWithin), 0, 1);
        return WithVolume(MathF.Round(1 - (faded * (1 - LowestVolume)), 1));

        HeardPerson WithVolume(float volume) => new(speaker.Profile.PlayerId, volume, PanOf(speaker, listener));
    }

    /// <summary>At full volume, from no side.</summary>
    private static HeardPerson Clearly(Occupant speaker) => new(speaker.Profile.PlayerId, 1, 0);

    /// <summary>On which side of the listener the speaker is, in steps for the same reason.</summary>
    private float PanOf(Occupant speaker, Occupant listener)
    {
        var side = Math.Clamp((speaker.X - listener.X) / options.NearbyRadius, -1, 1);
        return MathF.Round(side * 4) / 4;
    }

    /// <summary>The usual distance, which nearby chat always has.</summary>
    private bool CanHear(Occupant speaker, Occupant listener)
    {
        var speakerRoom = PrivateRoomOf(speaker);
        var listenerRoom = PrivateRoomOf(listener);
        if (speakerRoom is not null || listenerRoom is not null)
            return speakerRoom == listenerRoom;
        return OfficeMap.Distance(speaker.X, speaker.Y, listener.X, listener.Y) <= options.NearbyRadius;
    }

    private Zone? PrivateRoomOf(Occupant occupant) =>
        map.ZoneAt(occupant.X, occupant.Y) is { Private: true } zone ? zone : null;

    /// <summary>The id of the zone around someone. A stage belongs to the zone that it is in.</summary>
    private string? AreaOf(Occupant occupant) =>
        map.ZoneAt(occupant.X, occupant.Y) is { } zone ? zone.StageOf ?? zone.Id : null;

    private bool IsOnStageFor(Occupant speaker, Occupant listener) =>
        _lab.Contains(LabFeature.Stage)
        && map.ZoneAt(speaker.X, speaker.Y) is { StageOf: { } area }
        && area == AreaOf(listener);
}

using Offichat.Application.Accounts;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>
/// Ways of talking that are being tried out. Admins turn each one on or off while the office is open, and
/// what nobody likes can go.
/// </summary>
public sealed partial class OfficeWorld
{
    private const int LongestChannel = 20;

    /// <summary>The locked room or the bubble that somebody wants to come into.</summary>
    private sealed record Door(string? Room, int? Bubble);

    public void SetLab(int playerId, IClientLink link, LabFeature feature, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var admin))
                return;
            Touch(admin);
            if (!admin.IsAdmin)
            {
                Send(admin, new ErrorMessage(ErrorCodes.NotAllowed));
                return;
            }
            if (!(on ? _lab.Add(feature) : _lab.Remove(feature)))
                return;
            Broadcast(new LabMessage([.. _lab]));
            if (!on)
                StopUsing(feature);
            _hearingMayHaveChanged = true;
        }
    }

    /// <summary>How far the sender's voice goes from now on.</summary>
    public void SetReach(int playerId, IClientLink link, VoiceReach reach)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            var isPossible = reach switch
            {
                VoiceReach.Whisper => _lab.Contains(LabFeature.Whisper),
                VoiceReach.Shout => _lab.Contains(LabFeature.Shout),
                VoiceReach.Room => _lab.Contains(LabFeature.RoomVoice),
                VoiceReach.Office => _lab.Contains(LabFeature.OfficeVoice),
                VoiceReach.Channel => occupant.Channel.Length > 0,
                _ => true,
            };
            if (!isPossible || occupant.Reach == reach || occupant.Voice == VoiceState.Off)
                return;
            occupant.Reach = reach;
            Changed(occupant);
        }
    }

    /// <summary>Joins a channel, whose people hear each other from anywhere. An empty name leaves it.</summary>
    public void SetChannel(int playerId, IClientLink link, string name)
    {
        name = AccountRules.CleanText(name);
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            if (name.Length > LongestChannel
                || occupant.Voice == VoiceState.Off
                || (name.Length > 0 && !_lab.Contains(LabFeature.Channels)))
                return;
            // "team" and "Team" are the same one, written as whoever came first wrote it.
            var same = _occupants.Values.FirstOrDefault(
                o => o != occupant && o.Channel.Equals(name, StringComparison.OrdinalIgnoreCase));
            LeaveChannel(occupant);
            occupant.Channel = same?.Channel ?? name;
            Changed(occupant);
        }
    }

    /// <summary>
    /// Starts a bubble with whoever stands right next to the sender, or leaves one. Its people hear only each
    /// other, and nobody else hears them.
    /// </summary>
    public void SetBubble(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            if (on == occupant.Bubble is not null || occupant.Voice == VoiceState.Off)
                return;
            if (!on)
            {
                LeaveBubble(occupant);
                return;
            }
            if (!_lab.Contains(LabFeature.Bubbles) || occupant.Group is not null)
                return;

            var bubble = ++_lastBubble;
            var together = _occupants.Values.Where(o =>
                o.Voice != VoiceState.Off
                && o.Bubble is null
                && o.Group is null
                && CanHear(occupant, o)
                && OfficeMap.Distance(occupant.X, occupant.Y, o.X, o.Y) <= options.NearbyRadius / 2).ToList();
            foreach (var member in together)
            {
                member.Bubble = bubble;
                Changed(member);
            }
        }
    }

    /// <summary>For the private room that the sender is in. It opens again when it is empty.</summary>
    public void LockRoom(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            if (PrivateRoomOf(occupant) is not { } room || (on && !_lab.Contains(LabFeature.Knocking)))
                return;
            if (!(on ? _lockedRooms.Add(room.Id) : _lockedRooms.Remove(room.Id)))
                return;
            if (!on)
                OpenDoor(room.Id);
            Broadcast(new RoomsMessage([.. _lockedRooms]));
        }
    }

    /// <summary>Asks the people in a locked room or in a bubble to let the sender in.</summary>
    public void Knock(int playerId, IClientLink link, string? room, int? bubble)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            var door = room is not null ? new Door(room, null) : new Door(null, bubble);
            var isThere = room is not null
                ? _lockedRooms.Contains(room) && occupant.MayEnter != room
                : bubble is not null && occupant.Bubble is null && occupant.Group is null
                    && occupant.Voice != VoiceState.Off
                    && PeopleBehind(door).Any(o => CanHear(o, occupant));
            if (!isThere || occupant.KnockingAt is not null || PeopleBehind(door).Contains(occupant))
                return;
            occupant.KnockingAt = door;
            occupant.KnockingSince = time.GetTimestamp();
            foreach (var inside in PeopleBehind(door))
                Send(inside, new KnockMessage(playerId, room, bubble));
        }
    }

    /// <summary>Anyone inside can decide for all.</summary>
    public void LetIn(int playerId, IClientLink link, int who, bool allow)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || !_occupants.TryGetValue(who, out var knocker)
                || knocker.KnockingAt is not { } door
                || !PeopleBehind(door).Contains(occupant))
                return;
            Touch(occupant);
            if (allow && door.Room is not null)
                knocker.MayEnter = door.Room;
            StopKnocking(knocker, allow);
            // They may have left voice, or started a call, since they asked.
            if (allow && door.Bubble is not null && knocker.Voice != VoiceState.Off && knocker.Group is null)
            {
                knocker.Bubble = door.Bubble;
                Changed(knocker);
            }
        }
    }

    public void RaiseHand(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            if (occupant.HasHandUp == on || (on && !_lab.Contains(LabFeature.RaiseHand)))
                return;
            occupant.HasHandUp = on;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    private void Changed(Occupant occupant)
    {
        _hearingMayHaveChanged = true;
        Broadcast(new PlayerUpdatedMessage(occupant.State));
    }

    private void StopUsing(LabFeature feature)
    {
        if (feature == LabFeature.Knocking)
        {
            foreach (var room in _lockedRooms)
                OpenDoor(room);
            _lockedRooms.Clear();
            Broadcast(new RoomsMessage([]));
        }

        foreach (var occupant in _occupants.Values)
        {
            var before = occupant.State;
            switch (feature)
            {
                case LabFeature.Whisper when occupant.Reach == VoiceReach.Whisper:
                case LabFeature.Shout when occupant.Reach == VoiceReach.Shout:
                case LabFeature.RoomVoice when occupant.Reach == VoiceReach.Room:
                case LabFeature.OfficeVoice when occupant.Reach == VoiceReach.Office:
                    occupant.Reach = VoiceReach.Nearby;
                    break;
                case LabFeature.Channels:
                    LeaveChannel(occupant);
                    break;
                case LabFeature.Bubbles:
                    if (occupant.KnockingAt?.Bubble is not null)
                        StopKnocking(occupant, allowed: false);
                    occupant.Bubble = null;
                    break;
                case LabFeature.RaiseHand:
                    occupant.HasHandUp = false;
                    break;
            }
            if (occupant.State != before)
                Changed(occupant);
        }
    }

    private static void LeaveChannel(Occupant occupant)
    {
        occupant.Channel = "";
        if (occupant.Reach == VoiceReach.Channel)
            occupant.Reach = VoiceReach.Nearby;
    }

    private void LeaveBubble(Occupant occupant)
    {
        occupant.Bubble = null;
        Changed(occupant);
    }

    /// <summary>Whoever walks away from the others is out.</summary>
    private void LeaveBubblesLeftBehind()
    {
        var gone = _occupants.Values
            .Where(o => o.Bubble is not null)
            .GroupBy(o => o.Bubble)
            .Where(members => members.Count() > 1)
            .SelectMany(members => members.Where(o => !members.Any(other => other != o && CanHear(other, o))))
            .ToList();
        gone.ForEach(LeaveBubble);
    }

    private bool IsLockedFor(Occupant occupant, Zone? room) =>
        room is not null
        && _lockedRooms.Contains(room.Id)
        && occupant.MayEnter != room.Id
        && PrivateRoomOf(occupant) != room;

    private void UnlockEmptyRooms()
    {
        var empty = _lockedRooms
            .Where(room => !_occupants.Values.Any(o => PrivateRoomOf(o)?.Id == room))
            .ToList();
        if (empty.Count == 0)
            return;
        foreach (var room in empty)
        {
            _lockedRooms.Remove(room);
            OpenDoor(room);
        }
        Broadcast(new RoomsMessage([.. _lockedRooms]));
    }

    /// <summary>Everyone who waits there can walk in now, and nobody needs a yes from before any more.</summary>
    private void OpenDoor(string room)
    {
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.MayEnter == room)
                occupant.MayEnter = null;
            if (occupant.KnockingAt?.Room == room)
                StopKnocking(occupant, allowed: true);
        }
    }

    private List<Occupant> PeopleBehind(Door door) =>
        [.. _occupants.Values.Where(o => door.Room is not null
            ? PrivateRoomOf(o)?.Id == door.Room
            : door.Bubble is not null && o.Bubble == door.Bubble)];

    private void StopWaitingAtDoors()
    {
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.KnockingAt is not null && time.GetElapsedTime(occupant.KnockingSince) >= options.RingFor)
                StopKnocking(occupant, allowed: false);
        }
    }

    /// <summary>Does nothing for someone who isn't knocking.</summary>
    private void StopKnocking(Occupant occupant, bool allowed)
    {
        if (occupant.KnockingAt is not { } door)
            return;
        occupant.KnockingAt = null;
        var message = new KnockEndedMessage(occupant.Profile.PlayerId, allowed, door.Room);
        Send(occupant, message);
        foreach (var inside in PeopleBehind(door).Where(o => o != occupant))
            Send(inside, message);
    }
}

using Offichat.Application.Accounts;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>
/// Who is in the office, where they are and who can hear them. All state lives in memory behind one
/// lock; nothing inside the lock waits, because sending only puts bytes in the client's own queue.
/// </summary>
public sealed partial class OfficeWorld(
    OfficeMap map, OfficeOptions options, TimeProvider time, IVoicePasses? voicePasses = null)
{
    // Phones and laptops deliver moves in clumps, so allow one second of walking to arrive at once.
    private const double SpeedTolerance = 1.25;

    // Voices are at full volume up close, and still just audible where nearby chat ends.
    private const float FullVolumeWithin = 1 / 3f;
    private const float LowestVolume = 0.1f;

    private readonly Lock _lock = new();
    private readonly Dictionary<int, Occupant> _occupants = [];
    private readonly Dictionary<int, (float X, float Y)> _lastPositions = [];
    // Both by player id, so that signing in again doesn't undo them.
    private readonly HashSet<int> _muted = [];
    private readonly Dictionary<int, long> _removedAt = [];
    private int _nextSpawn;
    private bool _hearingMayHaveChanged;

    public OfficeMap Map => map;

    public int OnlineCount
    {
        get
        {
            lock (_lock)
                return _occupants.Count;
        }
    }

    /// <summary>
    /// Puts someone in the office and sends them the welcome message. If they are already in it from
    /// another device, that device is signed out and the new one takes over in place.
    /// </summary>
    public void Join(Profile profile, IClientLink link, IReadOnlyList<ChatMessage> history)
    {
        lock (_lock)
        {
            if (_occupants.TryGetValue(profile.PlayerId, out var occupant))
            {
                occupant.Link.Close(CloseCodes.SignedInElsewhere);
                EndCall(occupant);
                CloseTable(occupant);
                LeaveRound(occupant);
                occupant.Link = link;
                occupant.Profile = profile;
                occupant.LeaveVoice();
                _hearingMayHaveChanged = true;
                Touch(occupant);
                Broadcast(new PlayerUpdatedMessage(occupant.State), except: profile.PlayerId);
            }
            else
            {
                var (x, y) = ChooseStart(profile.PlayerId);
                occupant = new Occupant(profile, link, x, y, NewMoveBudget(), time.GetTimestamp())
                {
                    IsAdmin = options.IsAdmin(profile.Username),
                    IsMuted = _muted.Contains(profile.PlayerId),
                };
                _occupants.Add(profile.PlayerId, occupant);
                Broadcast(new JoinedMessage(occupant.State), except: profile.PlayerId);
            }

            Send(occupant, new WelcomeMessage(
                profile.PlayerId,
                options.WalkSpeed,
                options.NearbyRadius,
                map,
                [.. _occupants.Values.Select(o => o.State)],
                history,
                voicePasses is not null));
        }
    }

    /// <summary>Does nothing when the person has since connected again through another link.</summary>
    public void Leave(int playerId, IClientLink link)
    {
        lock (_lock)
        {
            if (TryGet(playerId, link, out var occupant))
                TakeOut(occupant);
        }
    }

    /// <summary>Whether an admin removed this person a short time ago.</summary>
    public bool IsRemoved(int playerId)
    {
        lock (_lock)
        {
            if (!_removedAt.TryGetValue(playerId, out var removedAt))
                return false;
            if (time.GetElapsedTime(removedAt) < options.RemovedFor)
                return true;
            _removedAt.Remove(playerId);
            return false;
        }
    }

    public void Move(int playerId, IClientLink link, MoveMessage move)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;

            if (!IsAllowed(occupant, move))
            {
                Send(occupant, new CorrectMessage(occupant.X, occupant.Y));
                return;
            }

            occupant.X = move.X;
            occupant.Y = move.Y;
            occupant.Facing = move.Facing;
            occupant.Pose = move.Pose;
            occupant.Moved = true;
            Touch(occupant);
        }
    }

    /// <summary>Tells everyone who moved since the last call, in one message.</summary>
    public void FlushMoves()
    {
        lock (_lock)
        {
            var moves = new List<MoveState>();
            foreach (var occupant in _occupants.Values.Where(o => o.Moved))
            {
                occupant.Moved = false;
                moves.Add(new MoveState(
                    occupant.Profile.PlayerId, occupant.X, occupant.Y, occupant.Facing, occupant.Pose));
            }
            if (moves.Count > 0)
            {
                Broadcast(new MovesMessage(moves));
                _hearingMayHaveChanged = true;
                CloseTablesLeftBehind();
            }
            StopRinging();
            UpdateRounds();
            if (_hearingMayHaveChanged)
                SendHearing();
        }
    }

    /// <summary>
    /// Delivers a message to the people who can hear it. Returns the message when it was meant for
    /// the whole office, so that the caller can store it, and null otherwise.
    /// </summary>
    public ChatMessage? Chat(int playerId, IClientLink link, SendChatMessage chat)
    {
        var text = AccountRules.CleanText(chat.Text);
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var sender) || text.Length == 0)
                return null;
            if (text.Length > options.ChatMaxLength)
            {
                Send(sender, new ErrorMessage(ErrorCodes.MessageTooLong));
                return null;
            }

            Touch(sender);
            var message = new ChatMessage(
                playerId, sender.Profile.DisplayName, chat.Scope, text, time.GetUtcNow().UtcDateTime);

            switch (chat.Scope)
            {
                case ChatScope.Office:
                    Broadcast(message);
                    return message;

                case ChatScope.Nearby:
                    var bytes = ProtocolJson.Serialize(message);
                    foreach (var listener in _occupants.Values.Where(o => CanHear(sender, o)))
                        listener.Link.Send(bytes);
                    return null;

                case ChatScope.Whisper:
                    if (chat.To is not { } to || to == playerId || !_occupants.TryGetValue(to, out var receiver))
                    {
                        Send(sender, new ErrorMessage(ErrorCodes.PlayerOffline));
                        return null;
                    }
                    message = message with { To = to };
                    Send(receiver, message);
                    Send(sender, message);
                    return null;

                default:
                    return null;
            }
        }
    }

    public void Emote(int playerId, IClientLink link, EmoteKind emote)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            Broadcast(new EmoteMessage(playerId, emote));
        }
    }

    public void SetPresence(int playerId, IClientLink link, Presence presence)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            occupant.LastActive = time.GetTimestamp();
            occupant.IsAutoAway = false;
            ChangePresence(occupant, presence);
        }
    }

    public void SetVoice(int playerId, IClientLink link, VoiceState state)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            if (voicePasses is null)
            {
                Send(occupant, new ErrorMessage(ErrorCodes.VoiceUnavailable));
                return;
            }

            Touch(occupant);
            if (occupant.Voice == state)
                return;
            if (occupant.Voice == VoiceState.Off)
                Send(occupant, voicePasses.Create(playerId));
            if (state == VoiceState.Off)
            {
                EndCall(occupant);
                occupant.LeaveVoice();
            }
            else
                occupant.Voice = state;
            _hearingMayHaveChanged = true;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    /// <summary>Nobody else hears a call, and the two don't hear the people around them.</summary>
    public void Call(int playerId, IClientLink link, int to)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var caller))
                return;
            Touch(caller);
            if (voicePasses is null)
            {
                Send(caller, new ErrorMessage(ErrorCodes.VoiceUnavailable));
                return;
            }
            if (to == playerId || !_occupants.TryGetValue(to, out var receiver))
            {
                Send(caller, new ErrorMessage(ErrorCodes.PlayerOffline));
                return;
            }
            if (caller.Partner is not null)
                return;
            if (receiver.Partner is not null || receiver.Presence == Presence.Busy)
            {
                Send(caller, new ErrorMessage(ErrorCodes.PersonBusy));
                return;
            }

            caller.RingingSince = time.GetTimestamp();
            SetCall(caller, CallState.Calling, receiver);
            SetCall(receiver, CallState.Ringing, caller);
        }
    }

    public void AnswerCall(int playerId, IClientLink link, bool accept)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant) || occupant.Call != CallState.Ringing)
                return;
            Touch(occupant);
            var caller = occupant.Partner!;
            if (!accept)
            {
                EndCall(occupant);
                Send(caller, new ErrorMessage(ErrorCodes.CallDeclined));
                return;
            }

            foreach (var (one, other) in new[] { (caller, occupant), (occupant, caller) })
            {
                SetCall(one, CallState.Active, other);
                Broadcast(new PlayerUpdatedMessage(one.State));
            }
            _hearingMayHaveChanged = true;
        }
    }

    public void HangUp(int playerId, IClientLink link)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            EndCall(occupant);
        }
    }

    public void Announce(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            if (!occupant.IsAdmin)
            {
                Send(occupant, new ErrorMessage(ErrorCodes.NotAllowed));
                return;
            }
            if (occupant.IsAnnouncing == on || occupant.Voice == VoiceState.Off)
                return;
            occupant.IsAnnouncing = on;
            _hearingMayHaveChanged = true;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    /// <summary>Goes to the people who hear the speaker, and is never stored.</summary>
    public void Caption(int playerId, IClientLink link, SendCaptionMessage caption)
    {
        var text = AccountRules.CleanText(caption.Text);
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var speaker)
                || speaker.Voice == VoiceState.Off
                || text.Length == 0
                || text.Length > options.ChatMaxLength)
                return;
            Touch(speaker);
            var bytes = ProtocolJson.Serialize(new CaptionMessage(playerId, text, caption.Final));
            foreach (var listener in _occupants.Values)
            {
                if (listener.Voice != VoiceState.Off && HearsVoice(speaker, listener))
                    listener.Link.Send(bytes);
            }
        }
    }

    public void Record(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || occupant.IsRecording == on
                || occupant.Voice == VoiceState.Off)
                return;
            Touch(occupant);
            occupant.IsRecording = on;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    public void AllowRecording(int playerId, IClientLink link, int recorder, bool allow)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || !_occupants.TryGetValue(recorder, out var receiver)
                || !receiver.IsRecording)
                return;
            Touch(occupant);
            Send(receiver, new RecordingAllowedMessage(playerId, allow));
        }
    }

    public void Moderate(int playerId, IClientLink link, int target, ModerationAction action)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var admin))
                return;
            Touch(admin);
            if (!_occupants.TryGetValue(target, out var occupant))
            {
                Send(admin, new ErrorMessage(ErrorCodes.PlayerOffline));
                return;
            }
            if (!admin.IsAdmin || occupant.IsAdmin)
            {
                Send(admin, new ErrorMessage(ErrorCodes.NotAllowed));
                return;
            }

            if (action == ModerationAction.Remove)
            {
                _removedAt[target] = time.GetTimestamp();
                TakeOut(occupant);
                occupant.Link.Close(CloseCodes.Removed);
                return;
            }
            occupant.IsMuted = action == ModerationAction.Mute;
            if (occupant.IsMuted)
                _muted.Add(target);
            else
                _muted.Remove(target);
            _hearingMayHaveChanged = true;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    public void UpdateProfile(int playerId, IClientLink link, Profile profile)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            occupant.Profile = profile;
            Touch(occupant);
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    /// <summary>
    /// Marks people who have been still for a while as away. Someone with the microphone on is in a
    /// conversation, even when they work in another window.
    /// </summary>
    public void MarkIdleAsAway()
    {
        lock (_lock)
        {
            foreach (var occupant in _occupants.Values)
            {
                if (occupant.Presence != Presence.Available
                    || occupant.Voice == VoiceState.Live
                    || time.GetElapsedTime(occupant.LastActive) < options.AwayAfter)
                    continue;
                occupant.IsAutoAway = true;
                ChangePresence(occupant, Presence.Away);
            }
        }
    }

    /// <summary>Tells everyone in voice whose list changed whom they can hear now.</summary>
    private void SendHearing()
    {
        _hearingMayHaveChanged = false;
        var inVoice = _occupants.Values.Where(o => o.Voice != VoiceState.Off).ToList();
        foreach (var listener in inVoice)
        {
            List<HeardPerson> heard = [.. inVoice.Where(o => HearsVoice(o, listener)).Select(o => HeardBy(listener, o))];
            List<int> heardBy = [.. inVoice.Where(o => HearsVoice(listener, o)).Select(o => o.Profile.PlayerId)];
            if (listener.LastHearing is { } last && last.People.SequenceEqual(heard) && last.HeardBy.SequenceEqual(heardBy))
                continue;
            listener.LastHearing = new HearingMessage(heard, heardBy);
            Send(listener, listener.LastHearing);
        }
    }

    /// <summary>For two people who are both in voice.</summary>
    private bool HearsVoice(Occupant speaker, Occupant listener)
    {
        // A deafened person stays out of every list, so nobody sends them sound for nothing.
        if (speaker == listener || speaker.Voice == VoiceState.Deafened || listener.Voice == VoiceState.Deafened)
            return false;
        if (speaker.IsMuted)
            return false;
        if (speaker.IsAnnouncing)
            return true;
        if (speaker.Call == CallState.Active || listener.Call == CallState.Active)
            return speaker.Partner == listener && speaker.Call == CallState.Active;
        return CanHear(speaker, listener);
    }

    private HeardPerson HeardBy(Occupant listener, Occupant speaker) =>
        speaker.IsAnnouncing || speaker.Call == CallState.Active
            ? new HeardPerson(speaker.Profile.PlayerId, 1, 0)
            : new HeardPerson(
                speaker.Profile.PlayerId, VolumeBetween(speaker, listener), PanOf(speaker, listener));

    /// <summary>For two people who can hear each other. In steps, so that few messages are needed.</summary>
    private float VolumeBetween(Occupant one, Occupant other)
    {
        if (PrivateRoomOf(one) is not null)
            return 1;
        var distance = OfficeMap.Distance(one.X, one.Y, other.X, other.Y) / options.NearbyRadius;
        var faded = Math.Clamp((distance - FullVolumeWithin) / (1 - FullVolumeWithin), 0, 1);
        return MathF.Round(1 - (faded * (1 - LowestVolume)), 1);
    }

    /// <summary>On which side of the listener the speaker is, in steps for the same reason.</summary>
    private float PanOf(Occupant speaker, Occupant listener)
    {
        var side = Math.Clamp((speaker.X - listener.X) / options.NearbyRadius, -1, 1);
        return MathF.Round(side * 4) / 4;
    }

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

    private static void SetCall(Occupant occupant, CallState state, Occupant partner)
    {
        occupant.Call = state;
        occupant.Partner = state == CallState.Ended ? null : partner;
        Send(occupant, new CallMessage(state, partner.Profile.PlayerId));
    }

    /// <summary>Does nothing for someone who isn't in a call.</summary>
    private void EndCall(Occupant occupant)
    {
        if (occupant.Partner is not { } partner)
            return;
        var wasActive = occupant.Call == CallState.Active;
        SetCall(occupant, CallState.Ended, partner);
        SetCall(partner, CallState.Ended, occupant);
        if (!wasActive)
            return;
        _hearingMayHaveChanged = true;
        Broadcast(new PlayerUpdatedMessage(occupant.State));
        Broadcast(new PlayerUpdatedMessage(partner.State));
    }

    private void StopRinging()
    {
        foreach (var caller in _occupants.Values)
        {
            if (caller.Call != CallState.Calling || time.GetElapsedTime(caller.RingingSince) < options.RingFor)
                continue;
            EndCall(caller);
            Send(caller, new ErrorMessage(ErrorCodes.CallMissed));
        }
    }

    private void TakeOut(Occupant occupant)
    {
        var playerId = occupant.Profile.PlayerId;
        EndCall(occupant);
        CloseTable(occupant);
        LeaveRound(occupant);
        _occupants.Remove(playerId);
        _lastPositions[playerId] = (occupant.X, occupant.Y);
        _hearingMayHaveChanged = true;
        Broadcast(new LeftMessage(playerId));
    }

    private bool IsAllowed(Occupant occupant, MoveMessage move)
    {
        if (!map.IsClearPath(occupant.X, occupant.Y, move.X, move.Y))
            return false;
        if (move.Pose == Pose.Sit && !IsFreeSeat(occupant, move))
            return false;
        return occupant.MoveBudget.TryTake(OfficeMap.Distance(occupant.X, occupant.Y, move.X, move.Y));
    }

    private bool IsFreeSeat(Occupant occupant, MoveMessage move) =>
        map.IsSeatAt(move.X, move.Y)
        && !_occupants.Values.Any(o =>
            o != occupant
            && o.Pose == Pose.Sit
            && OfficeMap.Distance(o.X, o.Y, move.X, move.Y) < map.TileSize / 2f);

    /// <summary>People come back to where they last were; new people start at the entrance.</summary>
    private (float X, float Y) ChooseStart(int playerId)
    {
        if (_lastPositions.Remove(playerId, out var last))
            return last;
        return map.CenterOf(map.Spawns[_nextSpawn++ % map.Spawns.Count]);
    }

    private TokenBucket NewMoveBudget(float factor = 1)
    {
        var pixelsPerSecond = options.WalkSpeed * SpeedTolerance * factor;
        return new TokenBucket(pixelsPerSecond, pixelsPerSecond, time);
    }

    private void Touch(Occupant occupant)
    {
        occupant.LastActive = time.GetTimestamp();
        if (!occupant.IsAutoAway)
            return;
        occupant.IsAutoAway = false;
        ChangePresence(occupant, Presence.Available);
    }

    private void ChangePresence(Occupant occupant, Presence presence)
    {
        if (occupant.Presence == presence)
            return;
        occupant.Presence = presence;
        Broadcast(new PlayerUpdatedMessage(occupant.State));
    }

    private bool TryGet(int playerId, IClientLink link, out Occupant occupant) =>
        _occupants.TryGetValue(playerId, out occupant!) && ReferenceEquals(occupant.Link, link);

    private static void Send(Occupant occupant, ServerMessage message) =>
        occupant.Link.Send(ProtocolJson.Serialize(message));

    private void Broadcast(ServerMessage message, int? except = null)
    {
        var bytes = ProtocolJson.Serialize(message);
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.Profile.PlayerId != except)
                occupant.Link.Send(bytes);
        }
    }

    private sealed class Occupant(
        Profile profile, IClientLink link, float x, float y, TokenBucket moveBudget, long now)
    {
        public Profile Profile { get; set; } = profile;
        public IClientLink Link { get; set; } = link;
        public float X { get; set; } = x;
        public float Y { get; set; } = y;
        public Facing Facing { get; set; } = Facing.Down;
        public Pose Pose { get; set; } = Pose.Idle;
        public Presence Presence { get; set; } = Presence.Available;
        public bool IsAutoAway { get; set; }
        public VoiceState Voice { get; set; }
        /// <summary>What the last hearing message said, or null when none was sent since joining voice.</summary>
        public HearingMessage? LastHearing { get; set; }
        public CallState Call { get; set; }
        /// <summary>The other person of a call, from the first ring on.</summary>
        public Occupant? Partner { get; set; }
        public long RingingSince { get; set; }
        /// <summary>The game that they are looking at.</summary>
        public GameTable? Table { get; set; }
        /// <summary>The round of rock paper scissors that they are asked for or take part in.</summary>
        public HandRound? Round { get; set; }
        /// <summary>In a game of tag.</summary>
        public bool IsIt { get; set; }
        public bool IsAdmin { get; init; }
        public bool IsAnnouncing { get; set; }
        public bool IsRecording { get; set; }
        /// <summary>By an admin.</summary>
        public bool IsMuted { get; set; }
        public bool Moved { get; set; }
        public long LastActive { get; set; } = now;
        public TokenBucket MoveBudget { get; set; } = moveBudget;

        public void LeaveVoice()
        {
            Voice = VoiceState.Off;
            LastHearing = null;
            IsAnnouncing = false;
            IsRecording = false;
        }

        public PlayerState State => new(
            Profile.PlayerId, Profile.DisplayName, Profile.JobTitle, Profile.StatusMessage,
            Profile.Appearance, Presence, X, Y, Facing, Pose, Voice,
            Call == CallState.Active, IsAnnouncing, IsRecording, IsMuted, IsAdmin, IsIt);
    }
}

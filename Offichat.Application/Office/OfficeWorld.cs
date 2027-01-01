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

    private readonly Lock _lock = new();
    private readonly Dictionary<int, Occupant> _occupants = [];
    private readonly Dictionary<int, LastPlace> _lastPlaces = [];
    // Both by player id, so that signing in again doesn't undo them.
    private readonly HashSet<int> _muted = [];
    private readonly Dictionary<int, long> _removedAt = [];
    private readonly HashSet<LabFeature> _lab = [.. Enum.GetValues<LabFeature>().Except(options.SwitchedOff)];
    private readonly HashSet<string> _lockedRooms = [];
    private readonly IReadOnlyList<string> _textChannels = options.TextChannelNames;
    private int _nextSpawn;
    private int _lastBubble;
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
            TilePoint? walkTo = null;
            if (_occupants.TryGetValue(profile.PlayerId, out var occupant))
            {
                occupant.Link.Close(CloseCodes.SignedInElsewhere);
                EndCall(occupant);
                CloseTable(occupant);
                LeaveRound(occupant);
                occupant.Link = link;
                occupant.Profile = profile;
                StopKnocking(occupant, allowed: false);
                occupant.LeaveVoice();
                _hearingMayHaveChanged = true;
                Touch(occupant);
                Broadcast(new PlayerUpdatedMessage(occupant.State), except: profile.PlayerId);
            }
            else
            {
                (var x, var y, walkTo) = ChooseStart(profile.PlayerId);
                occupant = new Occupant(profile, link, x, y, NewMoveBudget(), time.GetTimestamp())
                {
                    IsAdmin = options.IsAdmin(profile.Username),
                    IsMuted = _muted.Contains(profile.PlayerId),
                };
                _occupants.Add(profile.PlayerId, occupant);
                Broadcast(new JoinedMessage(occupant.State, Back: map.HasDoor && walkTo is null), except: profile.PlayerId);
            }

            Send(occupant, new WelcomeMessage(
                profile.PlayerId,
                options.WalkSpeed,
                options.NearbyRadius,
                map,
                [.. _occupants.Values.Select(o => o.State)],
                history,
                voicePasses is not null,
                [.. _lab],
                [.. _lockedRooms],
                _textChannels,
                walkTo));
        }
    }

    /// <summary>
    /// Does nothing when the person has since connected again through another link. <paramref name="lost"/> tells
    /// whether the connection broke, instead of being closed by the person.
    /// </summary>
    public void Leave(int playerId, IClientLink link, bool lost = false)
    {
        lock (_lock)
        {
            if (TryGet(playerId, link, out var occupant))
                TakeOut(occupant, lost);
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

            if (occupant.MayEnter is { } room && PrivateRoomOf(occupant)?.Id == room && map.ZoneAt(move.X, move.Y)?.Id != room)
                occupant.MayEnter = null;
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
                LeaveBubblesLeftBehind();
                UnlockEmptyRooms();
            }
            StopRinging();
            StopWaitingAtDoors();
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
            var channel = chat.Scope == ChatScope.Office ? chat.Channel : null;
            if (channel is not null && !_textChannels.Contains(channel))
            {
                Send(sender, new ErrorMessage(ErrorCodes.InvalidMessage));
                return null;
            }
            var message = new ChatMessage(
                playerId, sender.Profile.DisplayName, chat.Scope, text, time.GetUtcNow().UtcDateTime,
                Channel: channel == _textChannels[0] ? null : channel);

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
                if (listener.Voice != VoiceState.Off && Hear(listener, speaker) is not null)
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

    public void ShareScreen(int playerId, IClientLink link, bool on)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || occupant.IsSharing == on
                || occupant.Voice == VoiceState.Off)
                return;
            Touch(occupant);
            occupant.IsSharing = on;
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
    }

    /// <summary>Everyone sees who watches whose screen. Null is for nobody's.</summary>
    public void WatchScreen(int playerId, IClientLink link, int? sharer)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || occupant.Watching == sharer
                || occupant.Voice == VoiceState.Off
                || sharer == playerId
                || (sharer is { } id && !(_occupants.TryGetValue(id, out var other) && other.IsSharing)))
                return;
            Touch(occupant);
            occupant.Watching = sharer;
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
                TakeOut(occupant, lost: false);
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
            List<HeardPerson> heard = [.. inVoice.Select(o => Hear(listener, o)).OfType<HeardPerson>()];
            List<int> heardBy = [.. inVoice.Where(o => Hear(o, listener) is not null).Select(o => o.Profile.PlayerId)];
            if (listener.LastHearing is { } last && last.People.SequenceEqual(heard) && last.HeardBy.SequenceEqual(heardBy))
                continue;
            listener.LastHearing = new HearingMessage(heard, heardBy);
            Send(listener, listener.LastHearing);
        }
    }

    private void TakeOut(Occupant occupant, bool lost)
    {
        var playerId = occupant.Profile.PlayerId;
        EndCall(occupant);
        CloseTable(occupant);
        StopKnocking(occupant, allowed: false);
        LeaveRound(occupant);
        _occupants.Remove(playerId);
        _lastPlaces[playerId] = new LastPlace(occupant.X, occupant.Y, lost ? time.GetTimestamp() : null);
        _hearingMayHaveChanged = true;
        Broadcast(new LeftMessage(playerId, lost));
        UnlockEmptyRooms();
    }

    private bool IsAllowed(Occupant occupant, MoveMessage move)
    {
        if (!map.IsClearPath(occupant.X, occupant.Y, move.X, move.Y))
            return false;
        if (IsLockedFor(occupant, map.ZoneAt(move.X, move.Y)))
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

    /// <summary>
    /// People come in through the door and then walk to where they last were, or to the entrance. Someone whose
    /// connection broke a moment ago goes on in place, and so does everyone on a map without a door.
    /// </summary>
    private (float X, float Y, TilePoint? WalkTo) ChooseStart(int playerId)
    {
        var isKnown = _lastPlaces.Remove(playerId, out var last)
            && !(map.ZoneAt(last.X, last.Y) is { } zone && _lockedRooms.Contains(zone.Id));
        var isBack = last.LostAt is { } lostAt && time.GetElapsedTime(lostAt) < options.BackInPlaceWithin;
        if (isKnown && (isBack || !map.HasDoor))
            return (last.X, last.Y, null);

        var turn = _nextSpawn++;
        var (x, y) = map.CenterOf(map.Spawns[turn % map.Spawns.Count]);
        if (!map.HasDoor)
            return (x, y, null);
        var walkTo = isKnown && !map.IsOutside(last.X, last.Y)
            ? map.TileAt(last.X, last.Y)
            : map.Arrivals![turn % map.Arrivals.Count];
        return (x, y, walkTo);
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

    /// <summary><see cref="LostAt"/> is set when the connection broke.</summary>
    private readonly record struct LastPlace(float X, float Y, long? LostAt);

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
        /// <summary>The call that they are in, with at least one other person.</summary>
        public List<Occupant>? Group { get; set; }
        /// <summary>The other side while one of the two rings.</summary>
        public Occupant? Partner { get; set; }
        /// <summary>Of the two, this one called.</summary>
        public bool IsCaller { get; set; }
        public long RingingSince { get; set; }
        public VoiceReach Reach { get; set; }
        /// <summary>Empty for none.</summary>
        public string Channel { get; set; } = "";
        public int? Bubble { get; set; }
        public bool HasHandUp { get; set; }
        /// <summary>Where they wait to be let in.</summary>
        public Door? KnockingAt { get; set; }
        public long KnockingSince { get; set; }
        /// <summary>A locked room that they were let into, until they leave it.</summary>
        public string? MayEnter { get; set; }
        /// <summary>The game that they are looking at.</summary>
        public GameTable? Table { get; set; }
        /// <summary>The round of rock paper scissors that they are asked for or take part in.</summary>
        public HandRound? Round { get; set; }
        /// <summary>In a game of tag.</summary>
        public bool IsIt { get; set; }
        public bool IsAdmin { get; init; }
        public bool IsAnnouncing { get; set; }
        public bool IsRecording { get; set; }
        /// <summary>Their screen.</summary>
        public bool IsSharing { get; set; }
        /// <summary>Whose screen they watch.</summary>
        public int? Watching { get; set; }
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
            IsSharing = false;
            Watching = null;
            // Nobody should be heard further than they think after coming back.
            Reach = VoiceReach.Nearby;
            Channel = "";
            Bubble = null;
        }

        public PlayerState State => new(
            Profile.PlayerId, Profile.DisplayName, Profile.JobTitle, Profile.StatusMessage,
            Profile.Appearance, Presence, X, Y, Facing, Pose, Voice,
            Group is not null, IsAnnouncing, IsRecording, IsMuted, IsAdmin, IsIt, Reach, Channel, HasHandUp, Bubble, IsSharing, Watching);
    }
}

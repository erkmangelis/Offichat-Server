using Offichat.Application.Games;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>
/// Rock paper scissors, anywhere in the office. Whoever shows a hand first starts a round with the people
/// around them, and the hands stay secret until everyone has chosen or the time is up.
/// </summary>
public sealed partial class OfficeWorld
{
    private readonly List<HandRound> _rounds = [];

    public void ShowHand(int playerId, IClientLink link, Hand hand)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant))
                return;
            Touch(occupant);
            // Someone busy isn't asked, but may still join by showing a hand.
            var round = occupant.Round ?? _rounds.Find(r => CanHear(r.Host, occupant));
            if (round is null)
            {
                round = new HandRound(occupant, time.GetTimestamp());
                if (!_occupants.Values.Any(o => o != occupant && o.Round is null && IsInvited(o, round)))
                {
                    Send(occupant, new ErrorMessage(ErrorCodes.NobodyNear));
                    return;
                }
                _rounds.Add(round);
            }
            if (!round.Hands.TryAdd(occupant, hand))
                return;
            occupant.Round = round;
            Invite();
            foreach (var viewer in ViewersOf(round))
                SendRound(viewer, round);
        }
    }

    /// <summary>Call often: asks people who come near, lets go of those who leave, and ends rounds.</summary>
    private void UpdateRounds()
    {
        if (_rounds.Count == 0)
            return;
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.Round is { } round && !round.Hands.ContainsKey(occupant) && !IsInvited(occupant, round))
                CloseRound(occupant);
        }
        foreach (var occupant in Invite())
            SendRound(occupant, occupant.Round!);

        foreach (var round in _rounds.ToList())
        {
            // Nobody has to wait for someone who is away.
            var isComplete = round.Hands.Count > 1 && !ViewersOf(round).Any(
                o => !round.Hands.ContainsKey(o) && o.Presence == Presence.Available);
            if (isComplete || time.GetElapsedTime(round.Since) >= options.HandRoundFor)
                EndRound(round);
        }
    }

    /// <summary>Gives everyone near a round who isn't in one yet their round, and returns them.</summary>
    private List<Occupant> Invite()
    {
        var invited = new List<Occupant>();
        foreach (var occupant in _occupants.Values.Where(o => o.Round is null))
        {
            occupant.Round = _rounds.Find(r => IsInvited(occupant, r));
            if (occupant.Round is not null)
                invited.Add(occupant);
        }
        return invited;
    }

    private bool IsInvited(Occupant occupant, HandRound round) =>
        occupant.Presence != Presence.Busy && CanHear(round.Host, occupant);

    private List<Occupant> ViewersOf(HandRound round) => [.. _occupants.Values.Where(o => o.Round == round)];

    private void SendRound(Occupant viewer, HandRound round)
    {
        var left = options.HandRoundFor - time.GetElapsedTime(round.Since);
        Send(viewer, new HandRoundMessage(
            round.Host.Profile.PlayerId,
            [.. round.Hands.Keys.Select(o => o.Profile.PlayerId)],
            (float)Math.Max(0, left.TotalSeconds)));
    }

    /// <summary>Shows the hands to the players and to everyone who is near one of them.</summary>
    private void EndRound(HandRound round)
    {
        if (round.Hands.Count < 2)
        {
            CancelRound(round);
            Send(round.Host, new ErrorMessage(ErrorCodes.NobodyPlayed));
            return;
        }

        var winning = RockPaperScissors.WinningHand(round.Hands.Values);
        var result = ProtocolJson.Serialize(new HandResultMessage(
            round.Host.Profile.PlayerId,
            [.. round.Hands.Select(h => new ShownHand(
                h.Key.Profile.PlayerId,
                h.Value,
                winning is null ? HandOutcome.Draw : h.Value == winning ? HandOutcome.Win : HandOutcome.Lose))]));
        _rounds.Remove(round);
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.Round == round)
                occupant.Round = null;
            else if (!round.Hands.Keys.Any(player => CanHear(player, occupant)))
                continue;
            occupant.Link.Send(result);
        }
    }

    private void CancelRound(HandRound round)
    {
        _rounds.Remove(round);
        foreach (var viewer in ViewersOf(round))
            CloseRound(viewer);
    }

    /// <summary>For someone who goes away. Without the person who started it there is no round.</summary>
    private void LeaveRound(Occupant occupant)
    {
        if (occupant.Round is not { } round)
            return;
        if (round.Host == occupant)
        {
            CancelRound(round);
            return;
        }
        CloseRound(occupant);
        if (round.Hands.Remove(occupant))
        {
            foreach (var viewer in ViewersOf(round))
                SendRound(viewer, round);
        }
    }

    private static void CloseRound(Occupant occupant)
    {
        occupant.Round = null;
        Send(occupant, new HandRoundClosedMessage());
    }

    private sealed record HandRound(Occupant Host, long Since)
    {
        public OrderedDictionary<Occupant, Hand> Hands { get; } = [];
    }
}

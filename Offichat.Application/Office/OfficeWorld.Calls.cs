using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>Calls between two or more people, wherever they are.</summary>
public sealed partial class OfficeWorld
{
    private const int MostInCall = 8;

    /// <summary>
    /// Nobody else hears a call, and those in it don't hear the people around them. Someone who is in a call
    /// already brings the other person into it.
    /// </summary>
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
            if (caller.Partner is not null
                || (caller.Group is { } group && (!_lab.Contains(LabFeature.GroupCalls) || group.Count >= MostInCall)))
                return;
            if (receiver.Partner is not null || receiver.Group is not null || receiver.Presence == Presence.Busy)
            {
                Send(caller, new ErrorMessage(ErrorCodes.PersonBusy));
                return;
            }

            caller.RingingSince = time.GetTimestamp();
            caller.IsCaller = true;
            caller.Partner = receiver;
            receiver.IsCaller = false;
            receiver.Partner = caller;
            SendCall(caller, receiver);
            SendCall(receiver, caller);
        }
    }

    public void AnswerCall(int playerId, IClientLink link, bool accept)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant) || occupant.Partner is not { } caller || occupant.IsCaller)
                return;
            Touch(occupant);
            if (!accept)
            {
                StopRinging(occupant);
                Send(caller, new ErrorMessage(ErrorCodes.CallDeclined));
                return;
            }

            occupant.Partner = null;
            caller.Partner = null;
            var isNew = caller.Group is null;
            var group = caller.Group ??= [caller];
            group.Add(occupant);
            occupant.Group = group;
            foreach (var member in group)
                SendCall(member, occupant);
            if (isNew)
                Broadcast(new PlayerUpdatedMessage(caller.State));
            Broadcast(new PlayerUpdatedMessage(occupant.State));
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

    /// <summary>Takes someone out of their call, and ends it when one person is left. Also stops any ringing.</summary>
    private void EndCall(Occupant occupant)
    {
        if (occupant.Partner is not null)
            StopRinging(occupant);
        if (occupant.Group is not { } group)
            return;

        group.Remove(occupant);
        occupant.Group = null;
        var other = group[0];
        if (group.Count == 1)
        {
            other.Group = null;
            Broadcast(new PlayerUpdatedMessage(other.State));
        }
        foreach (var member in group)
            SendCall(member, occupant);
        SendCall(occupant, other);
        Broadcast(new PlayerUpdatedMessage(occupant.State));
        _hearingMayHaveChanged = true;
    }

    /// <summary>For either side.</summary>
    private static void StopRinging(Occupant occupant)
    {
        var partner = occupant.Partner!;
        occupant.Partner = null;
        partner.Partner = null;
        SendCall(occupant, partner);
        SendCall(partner, occupant);
    }

    private void StopRinging()
    {
        foreach (var caller in _occupants.Values)
        {
            if (caller.Partner is null || !caller.IsCaller || time.GetElapsedTime(caller.RingingSince) < options.RingFor)
                continue;
            StopRinging(caller);
            Send(caller, new ErrorMessage(ErrorCodes.CallMissed));
        }
    }

    /// <summary>Tells someone where their call stands now.</summary>
    private static void SendCall(Occupant occupant, Occupant about)
    {
        CallMessage message;
        if (occupant.Group is { } group)
        {
            List<int> others = [.. group.Where(o => o != occupant).Select(o => o.Profile.PlayerId)];
            message = new CallMessage(CallState.Active, others[0], others, occupant.Partner?.Profile.PlayerId);
        }
        else if (occupant.Partner is { } partner)
            message = new CallMessage(
                occupant.IsCaller ? CallState.Calling : CallState.Ringing, partner.Profile.PlayerId);
        else
            message = new CallMessage(CallState.Ended, about.Profile.PlayerId);
        Send(occupant, message);
    }
}

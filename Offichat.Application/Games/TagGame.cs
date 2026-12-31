using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

/// <summary>
/// Tag through the whole office. Whoever is "it" is a little faster and passes it on by touching somebody.
/// The score is how many seconds someone was it, so the lowest one wins.
/// </summary>
public sealed class TagGame(Random random) : Game(GameKind.Tag, 2, 20)
{
    public const double Seconds = 120;

    /// <summary>In pixels, a little less than a tile.</summary>
    public const float Reach = 14;

    // Whoever just passed it on can't get it straight back.
    private const double SafeSeconds = 2.5;

    private int? _it;
    private int? _safe;
    private double _safeFor;
    private double _secondsLeft;
    private double _itFor;

    public override bool Roams => true;
    public override int? Marked => Phase == GamePhase.Playing ? _it : null;
    protected override bool StartsWhenFull => false;

    public override bool Tick(double seconds, Func<int, (float X, float Y)?> where)
    {
        if (Phase != GamePhase.Playing || _it is not { } it)
            return false;
        _secondsLeft -= seconds;
        _safeFor -= seconds;
        _itFor += seconds;
        var changed = false;
        // One message a second is enough to show the time.
        if (_itFor >= 1)
        {
            _itFor -= 1;
            AddScore(it, 1);
            changed = true;
        }
        if (_secondsLeft <= 0)
        {
            Phase = GamePhase.Over;
            return true;
        }
        if (Touched(it, where) is { } next)
        {
            _safe = it;
            _safeFor = SafeSeconds;
            _it = next;
            changed = true;
        }
        return changed;
    }

    public override GameView ViewFor(int id) => base.ViewFor(id) with
    {
        Turn = Marked,
        Winner = Phase == GamePhase.Over ? Best(highest: false) : null,
        SecondsLeft = Phase == GamePhase.Playing ? (int)Math.Ceiling(_secondsLeft) : null,
    };

    protected override void OnStart()
    {
        _secondsLeft = Seconds;
        _itFor = 0;
        // Time to run.
        _safe = null;
        _safeFor = SafeSeconds;
        _it = Players[random.Next(Players.Count)].Id;
    }

    protected override void OnPlayerLeft(int id)
    {
        if (id == _it)
            _it = Players[random.Next(Players.Count)].Id;
    }

    private int? Touched(int it, Func<int, (float X, float Y)?> where)
    {
        if (where(it) is not { } from)
            return null;
        foreach (var player in Players)
        {
            if (player.Id == it || (_safeFor > 0 && (_safe is null || _safe == player.Id)))
                continue;
            if (where(player.Id) is { } to && MathF.Sqrt(Square(to.X - from.X) + Square(to.Y - from.Y)) <= Reach)
                return player.Id;
        }
        return null;
    }

    private static float Square(float value) => value * value;
}

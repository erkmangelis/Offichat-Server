using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

/// <summary>
/// Pong. The ball moves here, and the clients guess where it goes between two frames. Players only say where
/// they want their bat, which then moves there no faster than allowed.
/// </summary>
public sealed class PongGame(Random random) : Game(GameKind.Pong, 2, 2)
{
    public const float Width = 160;
    public const float Height = 100;
    public const float BatHeight = 22;
    public const float BatSpeed = 130;
    /// <summary>How far the front of a bat is from the edge.</summary>
    public const float BatX = 8;
    public const float BallSize = 3;
    public const int PointsToWin = 5;

    private const float FirstSpeed = 75;
    private const float MostSpeed = 170;
    private const float SpeedUp = 1.06f;
    private const double SecondsToServe = 1.2;

    // Left and right.
    private readonly float[] _bats = [Height / 2, Height / 2];
    private readonly float[] _targets = [Height / 2, Height / 2];
    private float _x;
    private float _y;
    private float _speedX;
    private float _speedY;
    private double _serveIn;

    public override bool Play(int id, GameActionMessage action)
    {
        if (Phase == GamePhase.Playing && action is { Action: GameAction.Bat, Position: { } position } && HasPlayer(id))
            _targets[Players[0].Id == id ? 0 : 1] = Math.Clamp(position, BatHeight / 2, Height - (BatHeight / 2));
        return false;
    }

    public override bool Tick(double seconds, Func<int, (float X, float Y)?> where)
    {
        if (Phase != GamePhase.Playing)
            return false;
        for (var i = 0; i < 2; i++)
        {
            var most = BatSpeed * (float)seconds;
            _bats[i] += Math.Clamp(_targets[i] - _bats[i], -most, most);
        }

        var scored = false;
        _serveIn -= seconds;
        if (_serveIn <= 0)
            scored = MoveBall((float)seconds);
        Emit(new GameEvent(GameEventKind.Frame)
        {
            Values =
            [
                Round(_x), Round(_y),
                _serveIn > 0 ? 0 : Round(_speedX), _serveIn > 0 ? 0 : Round(_speedY),
                Round(_bats[0]), Round(_bats[1]),
            ],
        });
        return scored;
    }

    public override GameView ViewFor(int id) => base.ViewFor(id) with
    {
        Winner = Phase == GamePhase.Over ? Best(highest: true) : null,
    };

    protected override void OnStart() => Serve(random.Next(2) == 0 ? 1 : -1);

    private void Serve(int direction)
    {
        _serveIn = SecondsToServe;
        (_x, _y) = (Width / 2, Height / 2);
        _speedX = FirstSpeed * direction;
        _speedY = FirstSpeed * ((random.NextSingle() * 1.2f) - 0.6f);
    }

    /// <summary>Answers whether somebody scored.</summary>
    private bool MoveBall(float seconds)
    {
        var before = _x;
        _x += _speedX * seconds;
        _y += _speedY * seconds;
        const float edge = BallSize / 2;
        if ((_y < edge && _speedY < 0) || (_y > Height - edge && _speedY > 0))
        {
            _speedY = -_speedY;
            _y = Math.Clamp(_y, edge, Height - edge);
        }

        // Compared with where it was, so that a fast ball can't jump over a bat.
        const float left = BatX + edge;
        const float right = Width - BatX - edge;
        if (_speedX < 0 && before >= left && _x < left)
            Hit(0, left);
        else if (_speedX > 0 && before <= right && _x > right)
            Hit(1, right);

        if (_x is >= 0 and <= Width)
            return false;
        var scorer = _x < 0 ? 1 : 0;
        AddScore(Players[scorer].Id, 1);
        if (Players[scorer].Score >= PointsToWin)
            Phase = GamePhase.Over;
        else
            Serve(scorer == 0 ? 1 : -1);
        return true;
    }

    private void Hit(int bat, float x)
    {
        // From -1 at the top of the bat to 1 at its bottom.
        var place = (_y - _bats[bat]) / ((BatHeight + BallSize) / 2);
        if (Math.Abs(place) > 1)
            return;
        _x = x;
        _speedX = -Math.Clamp(_speedX * SpeedUp, -MostSpeed, MostSpeed);
        // Hitting it with the end of the bat sends it off at an angle.
        _speedY = Math.Abs(_speedX) * place;
    }

    private static float Round(float value) => MathF.Round(value, 1);
}

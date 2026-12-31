using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

/// <summary>One person draws a word and the others guess it. Everyone draws once.</summary>
public sealed class DrawingGame(Random random) : Game(GameKind.Drawing, 2, 8)
{
    public const double SecondsToDraw = 80;
    public const double SecondsToLook = 6;

    /// <summary>The picture is this wide and three fifths as high.</summary>
    public const int Width = 1000;
    private const int Height = 600;
    private const int MostPoints = 20_000;
    private const int MostPointsAtOnce = 200;
    private const int MostLetters = 60;

    private readonly Queue<int> _toDraw = [];
    private readonly HashSet<int> _guessed = [];
    private readonly List<GameEvent> _picture = [];
    private int _points;
    private int? _drawer;
    private (string Turkish, string English) _word;
    /// <summary>The turn is over and everyone sees the word.</summary>
    private bool _isRevealed;
    private double _secondsLeft;

    protected override bool StartsWhenFull => false;

    public override IEnumerable<GameEvent> Replay() => _picture;

    public override bool Play(int id, GameActionMessage action)
    {
        if (Phase != GamePhase.Playing || _isRevealed)
            return false;
        switch (action.Action)
        {
            case GameAction.Draw when id == _drawer:
                Draw(action);
                return false;
            case GameAction.Clear when id == _drawer:
                ClearPicture();
                return false;
            case GameAction.Guess when id != _drawer && HasPlayer(id) && !_guessed.Contains(id):
                return Guess(id, action.Text ?? "");
            default:
                return false;
        }
    }

    public override bool Tick(double seconds, Func<int, (float X, float Y)?> where)
    {
        if (Phase != GamePhase.Playing)
            return false;
        _secondsLeft -= seconds;
        if (_secondsLeft > 0)
            return false;
        if (_isRevealed)
            NextTurn();
        else
            Reveal();
        return true;
    }

    public override GameView ViewFor(int id)
    {
        var view = base.ViewFor(id);
        if (Phase != GamePhase.Playing)
            return view with { Winner = Phase == GamePhase.Over ? Best(highest: true) : null };
        var isKnown = _isRevealed || id == _drawer;
        return view with
        {
            Turn = _drawer,
            Word = isKnown ? $"{_word.Turkish} / {_word.English}" : $"{Hide(_word.Turkish)} / {Hide(_word.English)}",
            Revealed = _isRevealed,
            SecondsLeft = (int)Math.Ceiling(_secondsLeft),
            Guessed = [.. _guessed],
        };
    }

    protected override void OnStart()
    {
        _toDraw.Clear();
        foreach (var player in Players)
            _toDraw.Enqueue(player.Id);
        NextTurn();
    }

    protected override void OnPlayerLeft(int id)
    {
        if (id == _drawer || (!_isRevealed && HaveAllGuessed()))
            Reveal();
    }

    protected override void Reset()
    {
        base.Reset();
        ClearPicture();
    }

    private void NextTurn()
    {
        ClearPicture();
        _guessed.Clear();
        _isRevealed = false;
        _drawer = null;
        while (_drawer is null && _toDraw.TryDequeue(out var next))
        {
            if (HasPlayer(next))
                _drawer = next;
        }
        if (_drawer is null)
        {
            Phase = GamePhase.Over;
            return;
        }
        _word = Words.All[random.Next(Words.All.Length)];
        _secondsLeft = SecondsToDraw;
    }

    private void Reveal()
    {
        _isRevealed = true;
        _secondsLeft = SecondsToLook;
    }

    private void Draw(GameActionMessage action)
    {
        if (action.Points is not { Count: >= 2 and <= MostPointsAtOnce } points
            || points.Count % 2 != 0
            || _points + points.Count > MostPoints)
            return;
        _points += points.Count;
        var line = new GameEvent(GameEventKind.Line)
        {
            Values = [.. points.Select((value, i) => (float)Math.Clamp(value, 0, i % 2 == 0 ? Width : Height))],
            Color = Math.Clamp(action.Color ?? 0, 0, 15),
            Size = Math.Clamp(action.Size ?? 6, 1, 60),
        };
        _picture.Add(line);
        Emit(line);
    }

    private void ClearPicture()
    {
        _picture.Clear();
        _points = 0;
        Emit(new GameEvent(GameEventKind.Clear));
    }

    private bool Guess(int id, string text)
    {
        text = text.Trim();
        if (text.Length is 0 or > MostLetters)
            return false;
        if (!Words.IsSame(text, _word.Turkish) && !Words.IsSame(text, _word.English))
        {
            Emit(new GameEvent(GameEventKind.Guess) { Player = id, Text = text });
            return false;
        }

        // Without the text, so that the others still have to find it.
        Emit(new GameEvent(GameEventKind.Guess) { Player = id });
        _guessed.Add(id);
        AddScore(id, 2 + (int)(_secondsLeft / 10));
        AddScore(_drawer!.Value, 3);
        if (HaveAllGuessed())
            Reveal();
        return true;
    }

    private bool HaveAllGuessed() => Players.All(p => p.Id == _drawer || _guessed.Contains(p.Id));

    private static string Hide(string word) => string.Concat(word.Select(letter => letter == ' ' ? ' ' : '_'));
}

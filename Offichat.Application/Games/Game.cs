using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

/// <summary>
/// What all games at a table share: seats, starting and ending. Each game adds its rules. Games know nothing
/// about the office or the network. Every method answers whether something changed that people should see.
/// </summary>
public abstract class Game(GameKind kind, int minPlayers, int maxPlayers)
{
    private readonly List<GamePlayer> _players = [];
    private readonly List<GameEvent> _events = [];

    protected IReadOnlyList<GamePlayer> Players => _players;

    public GamePhase Phase { get; protected set; } = GamePhase.Waiting;

    /// <summary>Whether the players may walk away from the table while they play.</summary>
    public virtual bool Roams => false;

    /// <summary>Someone whom the whole office should notice: whoever is "it".</summary>
    public virtual int? Marked => null;

    /// <summary>Whether the game begins by itself as soon as every seat is taken.</summary>
    protected virtual bool StartsWhenFull => true;

    /// <summary>Returns null for a game that runs in the client alone.</summary>
    public static Game? Create(GameKind kind, Random random) => kind switch
    {
        GameKind.TicTacToe => new LineGame(kind, columns: 3, rows: 3, inARow: 3, falls: false),
        GameKind.ConnectFour => new LineGame(kind, columns: 7, rows: 6, inARow: 4, falls: true),
        GameKind.Drawing => new DrawingGame(random),
        GameKind.Tag => new TagGame(random),
        GameKind.Pong => new PongGame(random),
        GameKind.Web2048 => null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This game has no rules here."),
    };

    public bool HasPlayer(int id) => _players.Exists(p => p.Id == id);

    public bool Sit(int id, string name)
    {
        if (Phase == GamePhase.Playing || HasPlayer(id) || _players.Count == maxPlayers)
            return false;
        // The result of the last game stays until somebody new sits down.
        if (Phase == GamePhase.Over)
            Reset();
        _players.Add(new GamePlayer(id, name, 0));
        if (StartsWhenFull && _players.Count == maxPlayers)
            Begin();
        return true;
    }

    public bool StandUp(int id)
    {
        var index = _players.FindIndex(p => p.Id == id);
        if (index < 0)
            return false;
        _players.RemoveAt(index);
        if (Phase != GamePhase.Playing)
            return true;
        if (_players.Count < minPlayers)
            Reset();
        else
            OnPlayerLeft(id);
        return true;
    }

    /// <summary>Starts the first game, or another one with the same people.</summary>
    public bool Start(int id)
    {
        if (Phase == GamePhase.Playing || !HasPlayer(id) || _players.Count < minPlayers)
            return false;
        // Somebody else goes first this time.
        if (Phase == GamePhase.Over)
        {
            _players.Add(_players[0]);
            _players.RemoveAt(0);
        }
        Begin();
        return true;
    }

    /// <summary>Something that only this game knows. Ignores what the rules don't allow.</summary>
    public virtual bool Play(int id, GameActionMessage action) => false;

    /// <summary>Time went by. The function tells where in the office a player is.</summary>
    public virtual bool Tick(double seconds, Func<int, (float X, float Y)?> where) => false;

    /// <summary>What happened so far that isn't in <see cref="ViewFor"/>, for someone who only starts to watch.</summary>
    public virtual IEnumerable<GameEvent> Replay() => [];

    /// <summary>What happened since the last call, for everyone who watches.</summary>
    public IReadOnlyList<GameEvent> TakeEvents()
    {
        if (_events.Count == 0)
            return [];
        GameEvent[] taken = [.. _events];
        _events.Clear();
        return taken;
    }

    /// <summary>What this person may know about the game.</summary>
    public virtual GameView ViewFor(int id) => new(kind, Phase, [.. _players], minPlayers, maxPlayers);

    /// <summary>Sets up a new game. The phase is already <see cref="GamePhase.Playing"/>.</summary>
    protected abstract void OnStart();

    /// <summary>Enough people are left to go on.</summary>
    protected virtual void OnPlayerLeft(int id)
    {
    }

    protected virtual void Reset() => Phase = GamePhase.Waiting;

    protected void AddScore(int id, int points)
    {
        var index = _players.FindIndex(p => p.Id == id);
        if (index >= 0)
            _players[index] = _players[index] with { Score = _players[index].Score + points };
    }

    protected void Emit(GameEvent happened) => _events.Add(happened);

    /// <summary>The id of the only player with the best score, or null when there are more.</summary>
    protected int? Best(bool highest)
    {
        if (_players.Count == 0)
            return null;
        var score = highest ? _players.Max(p => p.Score) : _players.Min(p => p.Score);
        var best = _players.Where(p => p.Score == score).ToList();
        return best.Count == 1 ? best[0].Id : null;
    }

    private void Begin()
    {
        for (var i = 0; i < _players.Count; i++)
            _players[i] = _players[i] with { Score = 0 };
        Phase = GamePhase.Playing;
        OnStart();
    }
}

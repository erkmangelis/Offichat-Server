using Offichat.Application.Accounts;
using Offichat.Application.Games;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

public class GameTests
{
    private static GameActionMessage Place(int cell) => new(GameAction.Place, cell);

    private static Game NewGame(GameKind kind)
    {
        var game = Game.Create(kind, new Random(1))!;
        Assert.True(game.Sit(1, "Ali"));
        Assert.Equal(GamePhase.Waiting, game.Phase);
        Assert.True(game.Sit(2, "Veli"));
        Assert.Equal(GamePhase.Playing, game.Phase);
        return game;
    }

    /// <summary>The two players take turns, the first one first.</summary>
    private static void PlayAll(Game game, params int[] cells)
    {
        for (var i = 0; i < cells.Length; i++)
            Assert.True(game.Play((i % 2) + 1, Place(cells[i])), $"move {i}");
    }

    [Theory]
    [InlineData(new[] { 0, 3, 1, 4, 2 }, new[] { 0, 1, 2 })]
    [InlineData(new[] { 0, 1, 3, 4, 6 }, new[] { 0, 3, 6 })]
    [InlineData(new[] { 0, 1, 4, 2, 8 }, new[] { 0, 4, 8 })]
    [InlineData(new[] { 2, 0, 4, 1, 6 }, new[] { 6, 4, 2 })]
    public void Three_in_a_row_wins_tic_tac_toe(int[] moves, int[] line)
    {
        var game = NewGame(GameKind.TicTacToe);
        PlayAll(game, moves);
        var view = game.ViewFor(3);
        Assert.Equal((GamePhase.Over, 1), (view.Phase, view.Winner));
        Assert.Equal(line.Order(), view.Line!.Order());
        Assert.Null(view.Turn);
        Assert.False(game.Play(2, Place(5)));
    }

    [Fact]
    public void A_full_board_is_a_draw_and_the_other_starts_the_next_game()
    {
        var game = NewGame(GameKind.TicTacToe);
        PlayAll(game, 0, 1, 2, 4, 3, 5, 7, 6, 8);
        Assert.Equal((GamePhase.Over, null), (game.Phase, game.ViewFor(1).Winner));

        Assert.False(game.Start(3));
        Assert.True(game.Start(1));
        Assert.Equal((2, "........."), (game.ViewFor(1).Turn, game.ViewFor(1).Board));
    }

    [Fact]
    public void Moves_against_the_rules_do_nothing()
    {
        var game = NewGame(GameKind.TicTacToe);
        Assert.False(game.Play(2, Place(0)));
        Assert.False(game.Play(1, Place(-1)));
        Assert.False(game.Play(1, Place(9)));
        Assert.False(game.Play(1, new GameActionMessage(GameAction.Place)));
        Assert.True(game.Play(1, Place(0)));
        Assert.False(game.Play(2, Place(0)));
        Assert.False(game.Sit(3, "Third"));
    }

    [Fact]
    public void Pieces_fall_in_connect_four()
    {
        var game = NewGame(GameKind.ConnectFour);
        PlayAll(game, 3, 3, 3);
        var board = game.ViewFor(1).Board!;
        Assert.Equal(('0', '1', '0'), (board[38], board[31], board[24]));
        PlayAll(NewGame(GameKind.ConnectFour), 0, 0, 0, 0, 0, 0);
        var full = NewGame(GameKind.ConnectFour);
        PlayAll(full, 0, 0, 0, 0, 0, 0);
        Assert.False(full.Play(1, Place(0)));
    }

    [Theory]
    [InlineData(new[] { 0, 0, 1, 1, 2, 2, 3 })] // Across.
    [InlineData(new[] { 0, 1, 0, 1, 0, 1, 0 })] // Down.
    [InlineData(new[] { 0, 1, 1, 2, 2, 3, 2, 3, 3, 6, 3 })] // Up to the right.
    [InlineData(new[] { 6, 5, 5, 4, 4, 3, 4, 3, 3, 0, 3 })] // Up to the left.
    public void Four_in_a_row_wins_connect_four(int[] moves)
    {
        var game = NewGame(GameKind.ConnectFour);
        PlayAll(game, moves);
        Assert.Equal(1, game.ViewFor(2).Winner);
        Assert.Equal(4, game.ViewFor(2).Line!.Count);
    }

    private static (float X, float Y)? Nowhere(int id) => null;

    private static List<GameEvent> EventsOf(Game game) => [.. game.TakeEvents()];

    /// <summary>The Turkish and the English word, as the drawer sees them.</summary>
    private static string[] WordOf(Game game) => game.ViewFor(game.ViewFor(0).Turn!.Value).Word!.Split(" / ");

    private static DrawingGame StartDrawing(int players)
    {
        var game = new DrawingGame(new Random(1));
        for (var id = 1; id <= players; id++)
            game.Sit(id, $"Player {id}");
        Assert.True(game.Start(1));
        game.TakeEvents();
        return game;
    }

    [Fact]
    public void Only_the_drawer_knows_the_word_until_it_is_guessed()
    {
        var game = StartDrawing(3);
        Assert.Equal(1, game.ViewFor(1).Turn);
        var words = WordOf(game);
        Assert.Equal(new string('_', words[0].Length), game.ViewFor(2).Word!.Split(" / ")[0].Replace(' ', '_'));

        Assert.False(game.Play(1, new GameActionMessage(GameAction.Guess, Text: words[0])));
        Assert.False(game.Play(2, new GameActionMessage(GameAction.Guess, Text: "something else")));
        Assert.Equal("something else", Assert.Single(EventsOf(game)).Text);
        Assert.True(game.Play(2, new GameActionMessage(GameAction.Guess, Text: $" {words[1].ToUpperInvariant()} ")));
        Assert.Null(Assert.Single(EventsOf(game)).Text);
        Assert.Contains("_", game.ViewFor(3).Word, StringComparison.Ordinal);
        Assert.True(game.Play(3, new GameActionMessage(GameAction.Guess, Text: words[0])));

        Assert.True(game.ViewFor(3).Revealed);
        Assert.Equal(string.Join(" / ", words), game.ViewFor(3).Word);
        Assert.Equal([6, 10, 10], game.ViewFor(3).Players.Select(p => p.Score));
    }

    [Theory]
    [InlineData("KOPEKBALIGI", "köpekbalığı", true)]
    [InlineData("Icecream", "ice cream", true)]
    [InlineData("İnek", "inek", true)]
    [InlineData("ice", "ice cream", false)]
    public void Accents_and_case_do_not_matter(string guess, string word, bool same) =>
        Assert.Equal(same, Words.IsSame(guess, word));

    [Fact]
    public void The_words_are_complete()
    {
        Assert.True(Words.All.Length > 100);
        Assert.All(Words.All, word => Assert.True(word.Turkish.Length > 1 && word.English.Length > 1));
        Assert.Distinct(Words.All.Select(word => word.English));
    }

    [Fact]
    public void Lines_reach_everyone_also_those_who_come_later()
    {
        var game = StartDrawing(2);
        game.Play(2, new GameActionMessage(GameAction.Draw, Points: [1, 1, 5, 5]));
        game.Play(1, new GameActionMessage(GameAction.Draw, Points: [1, 1, 5]));
        Assert.Empty(EventsOf(game));
        game.Play(1, new GameActionMessage(GameAction.Draw, Points: [10, -5, 2000, 2000], Color: 3, Size: 8));
        var line = Assert.Single(EventsOf(game));
        Assert.Equal([10f, 0f, 1000f, 600f], line.Values);
        Assert.Equal(line, Assert.Single(game.Replay()));
        game.Play(1, new GameActionMessage(GameAction.Clear));
        Assert.Empty(game.Replay());
    }

    [Fact]
    public void Everyone_draws_once_and_then_it_is_over()
    {
        var game = StartDrawing(3);
        var drawers = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            drawers.Add(game.ViewFor(0).Turn!.Value);
            Assert.True(game.Tick(DrawingGame.SecondsToDraw + 1, Nowhere));
            Assert.True(game.ViewFor(2).Revealed);
            Assert.True(game.Tick(DrawingGame.SecondsToLook + 1, Nowhere));
        }
        Assert.Equal([1, 2, 3], drawers);
        Assert.Equal((GamePhase.Over, null), (game.Phase, game.ViewFor(1).Winner));
    }

    [Fact]
    public void A_drawer_who_leaves_ends_their_turn()
    {
        var game = StartDrawing(3);
        Assert.True(game.StandUp(1));
        Assert.True(game.ViewFor(2).Revealed);
        game.Tick(DrawingGame.SecondsToLook + 1, Nowhere);
        Assert.Equal(2, game.ViewFor(2).Turn);
        game.StandUp(3);
        Assert.Equal(GamePhase.Waiting, game.Phase);
    }

    [Fact]
    public void Tag_passes_on_by_touching_and_the_one_who_was_it_the_least_wins()
    {
        var game = new TagGame(new Random(1));
        for (var id = 1; id <= 3; id++)
            game.Sit(id, $"Player {id}");
        game.Start(1);
        var first = game.Marked!.Value;
        var others = Enumerable.Range(1, 3).Where(id => id != first).ToArray();
        var places = new Dictionary<int, (float, float)> { [first] = (0, 0), [others[0]] = (10, 0), [others[1]] = (500, 0) };
        (float X, float Y)? Where(int id) => places[id];

        game.Tick(0.5, Where);
        Assert.Equal(first, game.Marked); // There is a moment to run first.
        game.Tick(2.5, Where);
        Assert.Equal(others[0], game.Marked);
        game.Tick(1, Where);
        Assert.Equal(others[0], game.Marked); // It doesn't go straight back.

        places[first] = (900, 0);
        for (var i = 0; i < 130; i++)
            game.Tick(1, Where);
        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Null(game.Marked);
        Assert.Equal(others[1], game.ViewFor(1).Winner);
    }

    [Fact]
    public void The_ball_comes_back_from_a_bat_and_scores_without_one()
    {
        var game = NewGame(GameKind.Pong);
        game.TakeEvents();
        var frames = new List<IReadOnlyList<float>>();
        // Both follow the ball, so nobody scores.
        for (var i = 0; i < 1000; i++)
        {
            game.Tick(0.033, Nowhere);
            var frame = Assert.Single(EventsOf(game)).Values!;
            frames.Add(frame);
            for (var id = 1; id <= 2; id++)
                game.Play(id, new GameActionMessage(GameAction.Bat, Position: frame[1]));
        }
        Assert.Equal([0, 0], game.ViewFor(1).Players.Select(p => p.Score));
        Assert.Contains(frames, f => f[2] > 0);
        Assert.Contains(frames, f => f[2] < 0);
        var most = PongGame.BatSpeed * 0.033f + 0.11f;
        Assert.All(frames.Zip(frames.Skip(1)), pair => Assert.InRange(Math.Abs(pair.Second[4] - pair.First[4]), 0, most));

        // The left one lets go.
        for (var i = 0; i < 5000 && game.Phase == GamePhase.Playing; i++)
        {
            game.Tick(0.033, Nowhere);
            var frame = Assert.Single(EventsOf(game)).Values!;
            game.Play(1, new GameActionMessage(GameAction.Bat, Position: frame[1] > 50 ? 0 : 100));
            game.Play(2, new GameActionMessage(GameAction.Bat, Position: frame[1]));
        }
        Assert.Equal((GamePhase.Over, 2), (game.Phase, game.ViewFor(1).Winner));
        Assert.Equal(PongGame.PointsToWin, game.ViewFor(1).Players[1].Score);
    }

    // --- In the office ---

    // The table is in the middle, at 4,1, and its object index is 1.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        ["####################", "#..................#", "#..................#", "####################"],
        [],
        new Dictionary<string, ObjectType>
        {
            ["plant"] = new(1, 1, true),
            ["table"] = new(2, 1, true, Game: GameKind.TicTacToe),
            ["flag"] = new(1, 1, true, Game: GameKind.Tag),
        },
        [new MapObject("plant", 18, 1), new MapObject("table", 4, 1), new MapObject("flag", 7, 1)],
        [new TilePoint(4, 2)]);

    private readonly FakeTime _time = new();

    private static FakeLink Join(OfficeWorld world, int id)
    {
        var link = new FakeLink();
        world.Join(new Profile(id, $"Player {id}", "", "", Appearance.DefaultFor(id)), link, []);
        return link;
    }

    private static GameView Seen(FakeLink link) => link.All<GameMessage>().Last().Game;

    [Fact]
    public void People_at_a_table_play_and_others_watch()
    {
        var world = new OfficeWorld(Map, new OfficeOptions(), _time);
        var ali = Join(world, 1);
        var veli = Join(world, 2);
        var watcher = Join(world, 3);
        var elsewhere = Join(world, 4);

        world.OpenTable(1, ali, 0); // A plant.
        Assert.Empty(ali.All<GameMessage>());
        foreach (var (id, link) in new[] { (1, ali), (2, veli), (3, watcher) })
            world.OpenTable(id, link, 1);
        world.PlayGame(1, ali, new GameActionMessage(GameAction.Sit));
        world.PlayGame(2, veli, new GameActionMessage(GameAction.Sit));
        world.PlayGame(3, watcher, Place(0));
        world.PlayGame(1, ali, Place(4));

        Assert.Equal("....0....", Seen(watcher).Board);
        Assert.Equal(["Player 1", "Player 2"], Seen(watcher).Players.Select(p => p.Name));
        Assert.Empty(elsewhere.All<GameMessage>());
    }

    [Theory]
    [InlineData("close")]
    [InlineData("walk away")]
    [InlineData("leave")]
    [InlineData("other device")]
    public void Going_away_gives_up_the_seat(string how)
    {
        var world = new OfficeWorld(Map, new OfficeOptions(), _time);
        var ali = Join(world, 1);
        var veli = Join(world, 2);
        foreach (var (id, link) in new[] { (1, ali), (2, veli) })
        {
            world.OpenTable(id, link, 1);
            world.PlayGame(id, link, new GameActionMessage(GameAction.Sit));
        }
        Assert.Equal(GamePhase.Playing, Seen(veli).Phase);

        switch (how)
        {
            case "close":
                world.CloseTable(1, ali);
                break;
            case "walk away":
                for (var x = 5.5f; x < 10; x += 1)
                {
                    _time.Advance(TimeSpan.FromSeconds(0.5));
                    world.Move(1, ali, new MoveMessage(x * 16, 2.5f * 16, Facing.Right, Pose.Walk));
                    world.FlushMoves();
                }
                Assert.Equal(1, Assert.Single(ali.All<GameClosedMessage>()).Table);
                break;
            case "leave":
                world.Leave(1, ali);
                break;
            default:
                Join(world, 1);
                break;
        }

        Assert.Equal(GamePhase.Waiting, Seen(veli).Phase);
        Assert.Equal(2, Assert.Single(Seen(veli).Players).Id);
    }

    [Fact]
    public void Everyone_sees_who_is_it_and_the_players_may_walk_away()
    {
        var world = new OfficeWorld(Map, new OfficeOptions(), _time);
        var links = new Dictionary<int, FakeLink> { [1] = Join(world, 1), [2] = Join(world, 2) };
        var elsewhere = Join(world, 3);
        foreach (var (id, link) in links)
        {
            world.OpenTable(id, link, 2);
            world.PlayGame(id, link, new GameActionMessage(GameAction.Sit));
        }
        world.PlayGame(1, links[1], new GameActionMessage(GameAction.Start));
        var it = Assert.Single(elsewhere.All<PlayerUpdatedMessage>()).Player;
        Assert.True(it.It);

        // A fifth faster than walking, which nobody else may do.
        var step = 90 * OfficeWorld.ItSpeed * 0.5f / 16;
        for (var x = 4.5f + step; x < 17; x += step)
        {
            _time.Advance(TimeSpan.FromSeconds(0.5));
            world.Move(it.Id, links[it.Id], new MoveMessage(x * 16, 2.5f * 16, Facing.Right, Pose.Walk));
            world.FlushMoves();
        }
        Assert.Empty(links[it.Id].All<CorrectMessage>());
        Assert.Empty(links[it.Id].All<GameClosedMessage>());

        world.Leave(it.Id, links[it.Id]);
        Assert.Equal(GamePhase.Waiting, Seen(links[3 - it.Id]).Phase);
    }

    [Fact]
    public void Every_game_on_the_real_map_has_rules_and_can_be_reached()
    {
        var map = OfficeMap.Load(Path.Combine(AppContext.BaseDirectory, "Maps", "office.json"));
        var world = new OfficeWorld(map, new OfficeOptions(), _time);
        Assert.NotNull(world);
        Assert.Equal(
            Enum.GetValues<GameKind>(),
            map.Objects.Select(o => map.ObjectTypes[o.Type].Game).OfType<GameKind>().Order());
    }
}

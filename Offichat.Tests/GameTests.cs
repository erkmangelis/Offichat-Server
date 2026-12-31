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
        var game = Game.Create(kind);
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
        },
        [new MapObject("plant", 18, 1), new MapObject("table", 4, 1)],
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

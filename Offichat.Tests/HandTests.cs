using Offichat.Application.Accounts;
using Offichat.Application.Games;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

public class HandTests
{
    // One long hall, in which people hear each other up to 2.5 tiles away.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        ["############", "#..........#", "############"],
        [], new Dictionary<string, ObjectType>(), [], [new TilePoint(1, 1)]);

    private readonly FakeTime _time = new();
    private readonly OfficeWorld _world;

    public HandTests() => _world = new OfficeWorld(Map, new OfficeOptions { NearbyRadius = 40 }, _time);

    private FakeLink Join(int id, int tileX = 1)
    {
        var link = new FakeLink();
        _world.Join(new Profile(id, $"Player {id}", "", "", Appearance.DefaultFor(id)), link, []);
        Walk(id, link, 1, tileX);
        return link;
    }

    private void Walk(int id, FakeLink link, int from, int to)
    {
        for (var x = from; x != to;)
        {
            x += Math.Sign(to - x);
            _time.Advance(TimeSpan.FromSeconds(0.25));
            _world.Move(id, link, new MoveMessage((x + 0.5f) * 16, 24, Facing.Right, Pose.Walk));
        }
        Assert.Empty(link.All<CorrectMessage>());
    }

    private static string[] ResultOf(FakeLink link) =>
        [.. Assert.Single(link.All<HandResultMessage>()).Hands.Select(h => $"{h.Id} {h.Hand} {h.Outcome}")];

    [Theory]
    [InlineData(new[] { Hand.Rock, Hand.Scissors }, Hand.Rock)]
    [InlineData(new[] { Hand.Rock, Hand.Paper }, Hand.Paper)]
    [InlineData(new[] { Hand.Paper, Hand.Scissors }, Hand.Scissors)]
    [InlineData(new[] { Hand.Scissors, Hand.Rock, Hand.Rock, Hand.Scissors }, Hand.Rock)]
    [InlineData(new[] { Hand.Paper, Hand.Paper, Hand.Paper }, null)]
    [InlineData(new[] { Hand.Rock, Hand.Paper, Hand.Scissors }, null)]
    public void Winning_hands(Hand[] hands, Hand? winner) =>
        Assert.Equal(winner, RockPaperScissors.WinningHand(hands));

    [Fact]
    public void Hands_stay_secret_until_everyone_has_chosen()
    {
        var (first, second, third) = (Join(1), Join(2), Join(3));

        _world.ShowHand(1, first, Hand.Rock);
        var asked = Assert.Single(second.All<HandRoundMessage>());
        Assert.Equal((1, 10f), (asked.By, asked.SecondsLeft));
        Assert.Equal([1], asked.Chosen);

        _world.ShowHand(2, second, Hand.Scissors);
        _world.ShowHand(2, second, Hand.Paper);
        _world.FlushMoves();
        Assert.Equal([1, 2], third.All<HandRoundMessage>().Last().Chosen);
        Assert.Empty(first.All<HandResultMessage>());

        _world.ShowHand(3, third, Hand.Rock);
        _world.FlushMoves();
        foreach (var link in new[] { first, second, third })
            Assert.Equal(["1 Rock Win", "2 Scissors Lose", "3 Rock Win"], ResultOf(link));
    }

    [Fact]
    public void The_round_ends_without_those_who_do_not_choose()
    {
        var (first, second, third) = (Join(1), Join(2), Join(3));
        _world.ShowHand(1, first, Hand.Rock);
        _world.ShowHand(2, second, Hand.Rock);
        _time.Advance(TimeSpan.FromSeconds(9));
        _world.FlushMoves();
        Assert.Empty(third.All<HandResultMessage>());

        _time.Advance(TimeSpan.FromSeconds(1));
        _world.FlushMoves();
        Assert.Equal(["1 Rock Draw", "2 Rock Draw"], ResultOf(third));

        _world.ShowHand(3, third, Hand.Paper);
        Assert.Equal(3, first.All<HandRoundMessage>().Last().By);
    }

    [Fact]
    public void A_round_that_nobody_joins_is_closed()
    {
        var (first, second) = (Join(1), Join(2));
        _world.ShowHand(1, first, Hand.Rock);
        _time.Advance(TimeSpan.FromSeconds(10));
        _world.FlushMoves();

        Assert.Single(second.All<HandRoundClosedMessage>());
        Assert.Equal(ErrorCodes.NobodyPlayed, Assert.Single(first.All<ErrorMessage>()).Code);
        Assert.Empty(first.All<HandResultMessage>());
    }

    [Fact]
    public void Only_people_nearby_play_and_they_may_come_and_go()
    {
        var (first, second, far) = (Join(1), Join(2), Join(3, tileX: 8));
        _world.ShowHand(3, far, Hand.Rock);
        Assert.Equal(ErrorCodes.NobodyNear, Assert.Single(far.All<ErrorMessage>()).Code);

        _world.ShowHand(1, first, Hand.Rock);
        _world.FlushMoves();
        Assert.Empty(far.All<HandRoundMessage>());

        Walk(3, far, 8, 3);
        _world.FlushMoves();
        Assert.Equal(1, Assert.Single(far.All<HandRoundMessage>()).By);
        Walk(2, second, 1, 5);
        _world.FlushMoves();
        Assert.Single(second.All<HandRoundClosedMessage>());

        _world.ShowHand(3, far, Hand.Paper);
        _world.FlushMoves();
        Assert.Equal(["1 Rock Lose", "3 Paper Win"], ResultOf(first));
        // Too far from the first player, but next to the other one.
        Assert.Single(second.All<HandResultMessage>());
    }

    [Fact]
    public void Busy_people_are_not_asked_but_may_join()
    {
        var (first, second, busy) = (Join(1), Join(2), Join(3));
        _world.SetPresence(3, busy, Presence.Busy);
        _world.ShowHand(1, first, Hand.Rock);
        _world.FlushMoves();
        Assert.Empty(busy.All<HandRoundMessage>());

        _world.ShowHand(3, busy, Hand.Paper);
        _world.ShowHand(2, second, Hand.Rock);
        _world.FlushMoves();
        Assert.Equal(["1 Rock Lose", "3 Paper Win", "2 Rock Lose"], ResultOf(busy));
    }

    [Fact]
    public void Leaving_takes_the_hand_along_and_the_starter_takes_the_round()
    {
        var (first, second, third) = (Join(1), Join(2), Join(3));
        _world.ShowHand(1, first, Hand.Rock);
        _world.ShowHand(2, second, Hand.Paper);
        _world.Leave(2, second);
        Assert.Equal([1], third.All<HandRoundMessage>().Last().Chosen);

        _world.Leave(1, first);
        Assert.Single(third.All<HandRoundClosedMessage>());
        _time.Advance(TimeSpan.FromSeconds(10));
        _world.FlushMoves();
        Assert.Empty(third.All<HandResultMessage>());
    }
}

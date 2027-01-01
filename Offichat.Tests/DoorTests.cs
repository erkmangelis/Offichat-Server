using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

/// <summary>Coming in and going out, and the text channels.</summary>
public class DoorTests
{
    // The office is above the door at 2,3, and the street is below it.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        [
            "######",
            "#....#",
            "#....#",
            "##.###",
            "______",
        ],
        [new Zone("outside", "Outside", 0, 3, 6, 2, Private: false), new Zone("office", "Office", 1, 1, 4, 2, Private: false)],
        new Dictionary<string, ObjectType>(),
        [],
        [new TilePoint(2, 4)],
        [new TilePoint(2, 2)]);

    private readonly FakeTime _time = new();
    private readonly OfficeWorld _world;

    public DoorTests() => _world = new OfficeWorld(Map, new OfficeOptions { TextChannels = "general, design" }, _time);

    private FakeLink Join(int id)
    {
        var link = new FakeLink();
        _world.Join(new Profile(id, "Someone", "", "", Appearance.DefaultFor(id)), link, []);
        return link;
    }

    private void Walk(int id, FakeLink link, params (int X, int Y)[] tiles)
    {
        foreach (var (x, y) in tiles)
        {
            _time.Advance(TimeSpan.FromSeconds(0.5));
            var (toX, toY) = Map.CenterOf(new TilePoint(x, y));
            _world.Move(id, link, new MoveMessage(toX, toY, Facing.Up, Pose.Walk));
        }
        Assert.Empty(link.All<CorrectMessage>());
    }

    private static (TilePoint At, TilePoint? WalkTo) Start(FakeLink link, int id)
    {
        var welcome = Assert.Single(link.All<WelcomeMessage>());
        var self = welcome.Players.Single(p => p.Id == id);
        return (Map.TileAt(self.X, self.Y), welcome.WalkTo);
    }

    [Fact]
    public void New_people_start_outside_and_walk_to_the_entrance()
    {
        var other = Join(1);
        Assert.Equal((new TilePoint(2, 4), new TilePoint(2, 2)), Start(Join(2), 2));
        Assert.False(Assert.Single(other.All<JoinedMessage>()).Back);
    }

    [Fact]
    public void Whoever_left_comes_through_the_door_again_and_walks_to_their_old_place()
    {
        var other = Join(1);
        var link = Join(2);
        Walk(2, link, (2, 3), (2, 2), (2, 1), (4, 1));
        _world.Leave(2, link);

        Assert.False(Assert.Single(other.All<LeftMessage>()).Lost);
        Assert.Equal((new TilePoint(2, 4), new TilePoint(4, 1)), Start(Join(2), 2));
    }

    [Fact]
    public void Whoever_lost_the_connection_goes_on_in_place_for_a_while()
    {
        var other = Join(1);
        var link = Join(2);
        Walk(2, link, (2, 3), (2, 2), (4, 1));
        _world.Leave(2, link, lost: true);
        Assert.True(Assert.Single(other.All<LeftMessage>()).Lost);

        link = Join(2);
        Assert.Equal((new TilePoint(4, 1), null), Start(link, 2));
        Assert.True(other.All<JoinedMessage>().Last().Back);

        _world.Leave(2, link, lost: true);
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal((new TilePoint(2, 4), new TilePoint(4, 1)), Start(Join(2), 2));
        Assert.False(other.All<JoinedMessage>().Last().Back);
    }

    [Fact]
    public void Whoever_left_from_the_street_walks_to_the_entrance()
    {
        var link = Join(1);
        _world.Leave(1, link);
        Assert.Equal(new TilePoint(2, 2), Start(Join(1), 1).WalkTo);
    }

    [Fact]
    public void Office_messages_go_to_a_text_channel()
    {
        var sender = Join(1);
        Assert.Equal(["general", "design"], Assert.Single(sender.All<WelcomeMessage>()).TextChannels);

        Assert.Null(_world.Chat(1, sender, new SendChatMessage(ChatScope.Office, "hi"))!.Channel);
        Assert.Null(_world.Chat(1, sender, new SendChatMessage(ChatScope.Office, "hi", Channel: "general"))!.Channel);
        Assert.Equal("design", _world.Chat(1, sender, new SendChatMessage(ChatScope.Office, "hi", Channel: "design"))!.Channel);
        Assert.Null(_world.Chat(1, sender, new SendChatMessage(ChatScope.Office, "hi", Channel: "nothing")));
        Assert.Equal(ErrorCodes.InvalidMessage, Assert.Single(sender.All<ErrorMessage>()).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a, a")]
    [InlineData("a name that is too long")]
    public void Text_channels_need_good_names(string names) =>
        Assert.Throws<InvalidDataException>(() => new OfficeOptions { TextChannels = names }.TextChannelNames);
}

using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

public class OfficeWorldTests
{
    // Tiles are 16 pixels. The room on the right is private; its door is at 6,2.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        [
            "############",
            "#.....#....#",
            "#..........#",
            "#.....#....#",
            "############",
        ],
        [new Zone("room", "Room", 7, 1, 4, 3, Private: true)],
        new Dictionary<string, ObjectType> { ["chair"] = new(1, 1, Solid: false, Seat: true) },
        [new MapObject("chair", 2, 1)],
        [new TilePoint(1, 1)]);

    private readonly FakeTime _time = new();
    private readonly OfficeWorld _world;

    public OfficeWorldTests() => _world = new OfficeWorld(Map, new OfficeOptions { NearbyRadius = 40 }, _time);

    private FakeLink Join(int id, string name = "Someone")
    {
        var link = new FakeLink();
        _world.Join(ProfileOf(id, name), link, []);
        return link;
    }

    private static Profile ProfileOf(int id, string name = "Someone") =>
        new(id, name, "", "", Appearance.DefaultFor(id));

    private static MoveMessage At(int tileX, int tileY, Pose pose = Pose.Walk) =>
        new((tileX + 0.5f) * 16, (tileY + 0.5f) * 16, Facing.Right, pose);

    /// <summary>Walks one tile at a time, at a speed the server accepts.</summary>
    private void Walk(int id, FakeLink link, params (int X, int Y)[] tiles)
    {
        foreach (var (x, y) in tiles)
        {
            _time.Advance(TimeSpan.FromSeconds(0.5));
            _world.Move(id, link, At(x, y));
        }
        Assert.Empty(link.All<CorrectMessage>());
    }

    private void WalkIntoRoom(int id, FakeLink link) =>
        Walk(id, link, (1, 2), (2, 2), (3, 2), (4, 2), (5, 2), (6, 2), (7, 2), (8, 2));

    [Fact]
    public void Joining_sends_everyone_who_is_here_and_tells_the_others()
    {
        var first = Join(1);
        var second = Join(2);

        var welcome = Assert.Single(second.All<WelcomeMessage>());
        Assert.Equal(2, welcome.SelfId);
        Assert.Equal([1, 2], welcome.Players.Select(p => p.Id));
        Assert.Equal(2, Assert.Single(first.All<JoinedMessage>()).Player.Id);
        Assert.Empty(second.All<JoinedMessage>());
    }

    [Fact]
    public void Leaving_tells_the_others()
    {
        var first = Join(1);
        var second = Join(2);

        _world.Leave(2, second);

        Assert.Equal(2, Assert.Single(first.All<LeftMessage>()).Id);
        Assert.Equal(1, _world.OnlineCount);
    }

    [Fact]
    public void A_second_device_takes_over_and_the_first_one_leaving_changes_nothing()
    {
        var other = Join(1);
        var laptop = Join(2);
        var phone = Join(2);

        Assert.Equal(CloseCodes.SignedInElsewhere, laptop.ClosedWith);
        _world.Leave(2, laptop);

        Assert.Equal(2, _world.OnlineCount);
        Assert.Empty(other.All<LeftMessage>());
        Assert.Null(phone.ClosedWith);
    }

    [Fact]
    public void People_come_back_to_where_they_were()
    {
        var link = Join(1);
        Walk(1, link, (2, 1), (3, 1));
        _world.Leave(1, link);

        var self = Assert.Single(Assert.Single(Join(1).All<WelcomeMessage>()).Players);

        Assert.Equal((At(3, 1).X, At(3, 1).Y), (self.X, self.Y));
    }

    [Fact]
    public void Moves_are_sent_together_once_per_tick()
    {
        var first = Join(1);
        var second = Join(2);
        Walk(1, first, (2, 1), (3, 1));
        Walk(2, second, (1, 2));

        _world.FlushMoves();
        _world.FlushMoves();

        var moves = Assert.Single(first.All<MovesMessage>()).Moves;
        Assert.Equal([1, 2], moves.Select(m => m.Id));
        Assert.Equal(At(3, 1).X, moves[0].X);
    }

    [Theory]
    [InlineData(1, 0)] // A wall.
    [InlineData(500, 500)] // Outside the map.
    [InlineData(9, 1)] // On the other side of a wall.
    public void Moves_through_walls_are_corrected(int x, int y)
    {
        var link = Join(1);
        _time.Advance(TimeSpan.FromMinutes(1));

        _world.Move(1, link, At(x, y));
        _world.FlushMoves();

        var correct = Assert.Single(link.All<CorrectMessage>());
        Assert.Equal((At(1, 1).X, At(1, 1).Y), (correct.X, correct.Y));
        Assert.Empty(link.All<MovesMessage>());
    }

    [Fact]
    public void Moving_faster_than_walking_is_corrected()
    {
        var link = Join(1);
        for (var i = 0; i < 20; i++)
            _world.Move(1, link, At(i % 2 == 0 ? 3 : 1, 2));

        Assert.NotEmpty(link.All<CorrectMessage>());
    }

    [Fact]
    public void Only_one_person_can_sit_on_a_chair()
    {
        var first = Join(1);
        var second = Join(2);
        _world.Move(1, first, At(2, 1, Pose.Sit));
        _world.Move(2, second, At(2, 1, Pose.Sit));

        Assert.Empty(first.All<CorrectMessage>());
        Assert.Single(second.All<CorrectMessage>());
    }

    [Fact]
    public void Sitting_needs_a_chair()
    {
        var link = Join(1);
        _world.Move(1, link, At(1, 1, Pose.Sit));
        Assert.Single(link.All<CorrectMessage>());
    }

    [Fact]
    public void Nearby_chat_reaches_only_people_who_are_close()
    {
        var speaker = Join(1, "Ali");
        var close = Join(2);
        var far = Join(3);
        Walk(3, far, (2, 1), (3, 1), (4, 1), (5, 1));

        var stored = _world.Chat(1, speaker, new SendChatMessage(ChatScope.Nearby, "hi"));

        Assert.Null(stored);
        Assert.Equal("Ali", Assert.Single(speaker.All<ChatMessage>()).Name);
        Assert.Equal("hi", Assert.Single(close.All<ChatMessage>()).Text);
        Assert.Empty(far.All<ChatMessage>());
    }

    [Fact]
    public void What_is_said_in_a_private_room_stays_there()
    {
        var inside = Join(1);
        var alsoInside = Join(2);
        var atTheDoor = Join(3);
        WalkIntoRoom(1, inside);
        WalkIntoRoom(2, alsoInside);
        Walk(3, atTheDoor, (1, 2), (2, 2), (3, 2), (4, 2), (5, 2), (6, 2));

        _world.Chat(1, inside, new SendChatMessage(ChatScope.Nearby, "secret"));
        _world.Chat(3, atTheDoor, new SendChatMessage(ChatScope.Nearby, "hello?"));

        Assert.Equal("secret", Assert.Single(alsoInside.All<ChatMessage>()).Text);
        Assert.Equal("hello?", Assert.Single(atTheDoor.All<ChatMessage>()).Text);
    }

    [Fact]
    public void Office_chat_reaches_everyone_and_is_returned_for_storage()
    {
        var first = Join(1);
        var second = Join(2);
        WalkIntoRoom(2, second);

        var stored = _world.Chat(1, first, new SendChatMessage(ChatScope.Office, "  lunch\n\nat 12? "));

        Assert.Equal("lunch at 12?", stored?.Text);
        Assert.Equal(stored, Assert.Single(second.All<ChatMessage>()));
    }

    [Fact]
    public void A_whisper_reaches_one_person_and_is_never_stored()
    {
        var sender = Join(1);
        var receiver = Join(2);
        var other = Join(3);

        var stored = _world.Chat(1, sender, new SendChatMessage(ChatScope.Whisper, "psst", To: 2));

        Assert.Null(stored);
        Assert.Equal(2, Assert.Single(sender.All<ChatMessage>()).To);
        Assert.Equal("psst", Assert.Single(receiver.All<ChatMessage>()).Text);
        Assert.Empty(other.All<ChatMessage>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(99)]
    public void Whispering_to_nobody_is_an_error(int? to)
    {
        var sender = Join(1);
        _world.Chat(1, sender, new SendChatMessage(ChatScope.Whisper, "psst", to));
        Assert.Equal(ErrorCodes.PlayerOffline, Assert.Single(sender.All<ErrorMessage>()).Code);
    }

    [Fact]
    public void Long_messages_are_refused()
    {
        var sender = Join(1);
        Assert.Null(_world.Chat(1, sender, new SendChatMessage(ChatScope.Office, new string('a', 501))));
        Assert.Equal(ErrorCodes.MessageTooLong, Assert.Single(sender.All<ErrorMessage>()).Code);
    }

    [Fact]
    public void Idle_people_become_away_but_stay_connected_and_return_when_they_move()
    {
        var link = Join(1);
        _time.Advance(TimeSpan.FromHours(3));
        _world.MarkIdleAsAway();
        Assert.Equal(Presence.Away, Assert.Single(link.All<PlayerUpdatedMessage>()).Player.Presence);
        Assert.Null(link.ClosedWith);

        _world.Move(1, link, At(2, 1));
        Assert.Equal(Presence.Available, link.All<PlayerUpdatedMessage>().Last().Player.Presence);
    }

    [Fact]
    public void A_presence_that_someone_chose_is_not_changed_for_them()
    {
        var link = Join(1);
        _world.SetPresence(1, link, Presence.Busy);
        _time.Advance(TimeSpan.FromHours(3));
        _world.MarkIdleAsAway();
        _world.Move(1, link, At(2, 1));

        Assert.Equal(Presence.Busy, Assert.Single(link.All<PlayerUpdatedMessage>()).Player.Presence);
    }
}

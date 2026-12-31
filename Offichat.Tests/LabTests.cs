using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

/// <summary>The new ways of talking, see OfficeWorld.Lab.cs.</summary>
public class LabTests
{
    // Tiles are 16 pixels. The hall on the left has a stage at its left end. The room on the right is private,
    // and its door is at 27,2.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        [
            "################################",
            "#..........................#...#",
            "#..............................#",
            "################################",
        ],
        [
            new Zone("stage", "Stage", 1, 1, 2, 2, Private: false, StageOf: "hall"),
            new Zone("hall", "Hall", 1, 1, 14, 2, Private: false),
            new Zone("room", "Room", 28, 1, 3, 2, Private: true),
        ],
        new Dictionary<string, ObjectType>(),
        [],
        [new TilePoint(20, 2)]);

    private readonly FakeTime _time = new();
    private readonly Dictionary<int, int> _tileOf = [];
    private readonly OfficeWorld _world;

    public LabTests() => _world = NewWorld();

    private sealed class FakePasses : IVoicePasses
    {
        public VoicePassMessage Create(int playerId) => new("ws://media", "pass", "key");
    }

    private OfficeWorld NewWorld(string off = "") =>
        new(Map, new OfficeOptions { NearbyRadius = 96, Admins = "boss", LabOff = off }, _time, new FakePasses());

    private FakeLink Join(int id, int tile, string username = "")
    {
        var link = new FakeLink();
        _world.Join(new Profile(id, "Someone", "", "", Appearance.DefaultFor(id)) { Username = username }, link, []);
        _tileOf[id] = 20;
        _world.SetVoice(id, link, VoiceState.Live);
        Walk(id, link, tile);
        Assert.Equal(tile, _tileOf[id]);
        return link;
    }

    /// <summary>Stops where the server refuses to let them go on.</summary>
    private void Walk(int id, FakeLink link, int tile)
    {
        while (_tileOf[id] != tile)
        {
            var refused = link.All<CorrectMessage>().Count();
            var next = _tileOf[id] + Math.Sign(tile - _tileOf[id]);
            _time.Advance(TimeSpan.FromSeconds(0.5));
            _world.Move(id, link, new MoveMessage((next + 0.5f) * 16, 2.5f * 16, Facing.Right, Pose.Walk));
            if (link.All<CorrectMessage>().Count() > refused)
                break;
            _tileOf[id] = next;
        }
        _world.FlushMoves();
    }

    private int[] WhoHears(FakeLink speaker)
    {
        _world.FlushMoves();
        return [.. speaker.All<HearingMessage>().Last().HeardBy.Order()];
    }

    private static PlayerState StateOf(int id, FakeLink seenBy) =>
        seenBy.All<PlayerUpdatedMessage>().Last(m => m.Player.Id == id).Player;

    [Theory]
    [InlineData(VoiceReach.Whisper, new[] { 2 })]
    [InlineData(VoiceReach.Nearby, new[] { 2, 3 })]
    [InlineData(VoiceReach.Shout, new[] { 2, 3, 4 })]
    [InlineData(VoiceReach.Room, new[] { 2, 3, 4 })]
    [InlineData(VoiceReach.Office, new[] { 2, 3, 4, 5 })]
    public void A_voice_goes_as_far_as_its_speaker_chose_but_not_into_a_private_room(VoiceReach reach, int[] expected)
    {
        var speaker = Join(1, 3);
        Join(2, 5);
        Join(3, 8);
        Join(4, 14);
        Join(5, 25);
        Join(6, 29);

        _world.SetReach(1, speaker, reach);
        Assert.Equal(expected, WhoHears(speaker));
        Assert.Equal(reach, StateOf(1, speaker).Reach);
    }

    [Fact]
    public void Nothing_gets_out_of_a_private_room()
    {
        var inside = Join(1, 28);
        Join(2, 30);
        Join(3, 26);

        _world.SetReach(1, inside, VoiceReach.Office);
        Assert.Equal([2], WhoHears(inside));
    }

    [Fact]
    public void Leaving_voice_forgets_how_far_someone_was_heard()
    {
        var ali = Join(1, 3);
        _world.SetReach(1, ali, VoiceReach.Office);
        _world.SetVoice(1, ali, VoiceState.Off);
        Assert.Equal(VoiceReach.Nearby, StateOf(1, ali).Reach);
    }

    [Fact]
    public void People_in_a_channel_hear_each_other_from_anywhere()
    {
        var ali = Join(1, 3);
        var veli = Join(2, 29);
        Join(3, 4);

        _world.SetChannel(1, ali, " Team ");
        _world.SetChannel(2, veli, "team");
        Assert.Equal("Team", StateOf(2, ali).Channel);
        Assert.Equal([2, 3], WhoHears(ali));
        Assert.Equal([1], WhoHears(veli));

        _world.SetReach(1, ali, VoiceReach.Channel);
        Assert.Equal([2], WhoHears(ali));

        _world.SetChannel(1, ali, "");
        Assert.Equal(VoiceReach.Nearby, StateOf(1, ali).Reach);
        Assert.Equal([3], WhoHears(ali));
    }

    [Fact]
    public void A_call_can_have_more_people_and_goes_on_until_one_is_left()
    {
        var ali = Join(1, 3);
        var veli = Join(2, 14);
        var ayse = Join(3, 29);

        _world.Call(1, ali, 2);
        _world.AnswerCall(2, veli, true);
        _world.Call(1, ali, 3);
        Assert.Equal(3, ali.All<CallMessage>().Last().Inviting);
        _world.AnswerCall(3, ayse, false);
        Assert.Equal(CallState.Active, ali.All<CallMessage>().Last().State);
        Assert.Null(ali.All<CallMessage>().Last().Inviting);

        _world.Call(2, veli, 3);
        _world.AnswerCall(3, ayse, true);
        Assert.Equal([1, 2], ayse.All<CallMessage>().Last().People!);
        Assert.Equal([2, 3], WhoHears(ali));

        _world.HangUp(1, ali);
        Assert.Equal(CallState.Ended, ali.All<CallMessage>().Last().State);
        Assert.Equal([3], WhoHears(veli));
        _world.HangUp(2, veli);
        Assert.Equal(new CallMessage(CallState.Ended, 2), ayse.All<CallMessage>().Last());
        Assert.False(StateOf(3, ali).InCall);
    }

    [Fact]
    public void A_bubble_takes_in_who_stands_next_to_it_and_nobody_else_hears_it()
    {
        var ali = Join(1, 5);
        var veli = Join(2, 6);
        var ayse = Join(3, 10);

        _world.SetBubble(1, ali, true);
        Assert.Equal([2], WhoHears(ali));
        Assert.Empty(WhoHears(ayse));

        var bubble = StateOf(1, ayse).Bubble;
        _world.Knock(3, ayse, null, bubble);
        Assert.Equal(new KnockMessage(3, null, bubble), Assert.Single(veli.All<KnockMessage>()));
        _world.LetIn(2, veli, 3, true);
        Assert.True(Assert.Single(ayse.All<KnockEndedMessage>()).Allowed);
        Assert.Equal([2, 3], WhoHears(ali));

        Walk(3, ayse, 20);
        Assert.Null(StateOf(3, ali).Bubble);
        Assert.Equal([2], WhoHears(ali));
        _world.SetBubble(2, veli, false);
        Assert.Empty(WhoHears(ali));
    }

    [Fact]
    public void Nobody_walks_into_a_locked_room_without_a_yes()
    {
        var inside = Join(1, 29);
        var outside = Join(2, 26);

        _world.LockRoom(2, outside, true); // Not in a room.
        Assert.Empty(outside.All<RoomsMessage>());
        _world.LockRoom(1, inside, true);
        Assert.Equal(["room"], outside.All<RoomsMessage>().Last().Locked);
        Walk(2, outside, 29);
        Assert.Equal(27, _tileOf[2]);

        _world.Knock(2, outside, "room", null);
        _world.LetIn(2, outside, 2, true); // Not theirs to decide.
        Walk(2, outside, 29);
        Assert.Equal(27, _tileOf[2]);
        _world.LetIn(1, inside, 2, false);
        Assert.False(outside.All<KnockEndedMessage>().Last().Allowed);
        _world.Knock(2, outside, "room", null);
        _world.LetIn(1, inside, 2, true);
        Walk(2, outside, 29);
        Assert.Equal(29, _tileOf[2]);

        // The yes was for one visit.
        Walk(2, outside, 26);
        Walk(2, outside, 29);
        Assert.Equal(27, _tileOf[2]);

        Walk(1, inside, 28);
        _world.Leave(1, inside);
        Assert.Empty(outside.All<RoomsMessage>().Last().Locked);
        Walk(2, outside, 29);
        Assert.Equal(29, _tileOf[2]);
    }

    [Fact]
    public void Coming_back_to_the_office_does_not_lead_into_a_locked_room()
    {
        var ali = Join(1, 29);
        var veli = Join(2, 29);
        _world.Leave(2, veli);
        _world.LockRoom(1, ali, true);

        var back = new FakeLink();
        _world.Join(new Profile(2, "Someone", "", "", Appearance.DefaultFor(2)), back, []);
        var welcome = Assert.Single(back.All<WelcomeMessage>());
        Assert.Equal(["room"], welcome.LockedRooms);
        Assert.Equal(20.5f * 16, welcome.Players.Single(p => p.Id == 2).X);
    }

    [Fact]
    public void A_knock_that_nobody_answers_ends()
    {
        var inside = Join(1, 29);
        var outside = Join(2, 26);
        _world.LockRoom(1, inside, true);
        _world.Knock(2, outside, "room", null);
        _time.Advance(TimeSpan.FromSeconds(31));
        _world.FlushMoves();
        Assert.False(Assert.Single(outside.All<KnockEndedMessage>()).Allowed);
        Assert.Single(inside.All<KnockEndedMessage>());
    }

    [Fact]
    public void The_hall_hears_who_is_on_its_stage()
    {
        var onStage = Join(1, 1);
        var farAway = Join(2, 14);
        Join(3, 22);
        Assert.Equal([2], WhoHears(onStage));
        Assert.Empty(WhoHears(farAway));

        _world.RaiseHand(2, farAway, true);
        Assert.True(StateOf(2, onStage).Hand);
    }

    [Fact]
    public void An_admin_switches_a_way_of_talking_off_for_everyone()
    {
        var boss = Join(1, 3, "Boss");
        var veli = Join(2, 25);
        var ayse = Join(3, 29);
        _world.SetReach(2, veli, VoiceReach.Office);
        _world.SetChannel(3, ayse, "Team");
        _world.LockRoom(3, ayse, true);

        _world.SetLab(2, veli, LabFeature.OfficeVoice, false);
        Assert.Equal(ErrorCodes.NotAllowed, Assert.Single(veli.All<ErrorMessage>()).Code);
        Assert.Equal([1], WhoHears(veli));

        foreach (var feature in new[] { LabFeature.OfficeVoice, LabFeature.Channels, LabFeature.Knocking })
            _world.SetLab(1, boss, feature, false);
        Assert.DoesNotContain(LabFeature.Channels, veli.All<LabMessage>().Last().On);
        Assert.Empty(WhoHears(veli));
        Assert.Equal("", StateOf(3, veli).Channel);
        Assert.Empty(veli.All<RoomsMessage>().Last().Locked);

        _world.SetReach(2, veli, VoiceReach.Office);
        Assert.Empty(WhoHears(veli));
        _world.SetLab(1, boss, LabFeature.OfficeVoice, true);
        _world.SetReach(2, veli, VoiceReach.Office);
        Assert.Equal([1], WhoHears(veli));
    }

    [Fact]
    public void Settings_say_what_starts_switched_off()
    {
        var link = new FakeLink();
        NewWorld("shout, Bubbles").Join(new Profile(1, "Someone", "", "", Appearance.DefaultFor(1)), link, []);
        var on = Assert.Single(link.All<WelcomeMessage>()).Lab;
        Assert.DoesNotContain(LabFeature.Shout, on);
        Assert.DoesNotContain(LabFeature.Bubbles, on);
        Assert.Contains(LabFeature.Whisper, on);
        Assert.Throws<InvalidDataException>(() => NewWorld("nonsense"));
    }
}

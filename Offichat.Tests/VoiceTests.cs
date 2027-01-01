using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Offichat.Api.Realtime;
using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

public class VoiceTests(ServerFixture server) : IClassFixture<ServerFixture>
{
    // Tiles are 16 pixels. The room on the right is private; its door is at 9,2.
    private static readonly OfficeMap Map = new(
        "Test", 16,
        [
            "##############",
            "#........#...#",
            "#............#",
            "##############",
        ],
        [new Zone("room", "Room", 10, 1, 3, 2, Private: true)],
        new Dictionary<string, ObjectType>(),
        [],
        [new TilePoint(1, 2)]);

    private readonly FakeTime _time = new();
    private readonly Dictionary<int, int> _tileOf = [];

    private sealed class FakePasses : IVoicePasses
    {
        public VoicePassMessage Create(int playerId) => new("ws://media", $"pass {playerId}", "key");
    }

    private OfficeWorld NewWorld(IVoicePasses? passes = null) =>
        new(Map, new OfficeOptions { NearbyRadius = 96, Admins = "boss, Other" }, _time, passes);

    private FakeLink Join(OfficeWorld world, int id, VoiceState voice = VoiceState.Off, int tile = 1, string username = "")
    {
        var link = new FakeLink();
        world.Join(new Profile(id, "Someone", "", "", Appearance.DefaultFor(id)) { Username = username }, link, []);
        _tileOf[id] = 1;
        world.SetVoice(id, link, voice);
        WalkTo(world, id, link, tile);
        return link;
    }

    private void WalkTo(OfficeWorld world, int id, FakeLink link, int tile)
    {
        while (_tileOf[id] != tile)
        {
            _tileOf[id] += Math.Sign(tile - _tileOf[id]);
            _time.Advance(TimeSpan.FromSeconds(0.5));
            world.Move(id, link, new MoveMessage((_tileOf[id] + 0.5f) * 16, 2.5f * 16, Facing.Right, Pose.Walk));
        }
        Assert.Empty(link.All<CorrectMessage>());
        world.FlushMoves();
    }

    private static IReadOnlyList<int> HeardBy(FakeLink link) => link.All<HearingMessage>().Last().HeardBy;

    private static IReadOnlyList<HeardPerson> Heard(FakeLink link) => link.All<HearingMessage>().Last().People;

    [Fact]
    public void Joining_voice_gives_one_pass_and_tells_everyone()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1);
        var veli = Join(world, 2);

        world.SetVoice(1, ali, VoiceState.Muted);
        world.SetVoice(1, ali, VoiceState.Live);

        Assert.Equal("pass 1", Assert.Single(ali.All<VoicePassMessage>()).Token);
        Assert.Empty(veli.All<VoicePassMessage>());
        Assert.Equal([VoiceState.Muted, VoiceState.Live], veli.All<PlayerUpdatedMessage>().Select(m => m.Player.Voice));
        Assert.True(Assert.Single(ali.All<WelcomeMessage>()).Voice);
    }

    [Fact]
    public void A_server_without_voice_says_so()
    {
        var world = NewWorld();
        var link = Join(world, 1);
        world.SetVoice(1, link, VoiceState.Live);

        Assert.False(Assert.Single(link.All<WelcomeMessage>()).Voice);
        Assert.All(link.All<ErrorMessage>(), e => Assert.Equal(ErrorCodes.VoiceUnavailable, e.Code));
        Assert.Empty(link.All<PlayerUpdatedMessage>());
    }

    [Theory]
    [InlineData(1, 1f, 0f)] // On the same tile.
    [InlineData(3, 1f, 0.25f)] // A third of the way.
    [InlineData(4, 0.8f, 0.5f)]
    [InlineData(7, 0.1f, 1f)] // Where nearby chat ends.
    public void Voices_fade_with_distance_and_have_a_side(int tile, float volume, float pan)
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Muted, tile);

        // The same both ways: Veli's list also tells his client who may have his sound.
        Assert.Equal([new HeardPerson(2, volume, pan)], Heard(ali));
        Assert.Equal([new HeardPerson(1, volume, -pan)], Heard(veli));
    }

    [Fact]
    public void Walking_away_ends_it_and_only_changes_are_sent()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Live);
        world.FlushMoves();
        var before = ali.All<HearingMessage>().Count();

        world.Move(2, veli, new MoveMessage(1.8f * 16, 2.5f * 16, Facing.Right, Pose.Walk));
        world.FlushMoves();
        Assert.Equal(before, ali.All<HearingMessage>().Count());

        WalkTo(world, 2, veli, 8);
        Assert.Empty(Heard(ali));
        Assert.Empty(Heard(veli));
    }

    [Fact]
    public void A_private_room_is_heard_at_full_volume_inside_and_not_at_all_outside()
    {
        var world = NewWorld(new FakePasses());
        var inside = Join(world, 1, VoiceState.Live, 10);
        var alsoInside = Join(world, 2, VoiceState.Live, 12);
        var atTheDoor = Join(world, 3, VoiceState.Live, 9);

        Assert.Equal((2, 1f), (Assert.Single(Heard(inside)).Id, Heard(inside)[0].Volume));
        Assert.Equal((1, 1f), (Assert.Single(Heard(alsoInside)).Id, Heard(alsoInside)[0].Volume));
        Assert.Empty(Heard(atTheDoor));
    }

    [Fact]
    public void Only_people_in_voice_who_are_not_deafened_are_heard()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        Join(world, 2);
        var deafened = Join(world, 3, VoiceState.Deafened);
        world.FlushMoves();

        Assert.Empty(Heard(ali));
        Assert.Empty(Heard(deafened));

        world.SetVoice(3, deafened, VoiceState.Muted);
        world.FlushMoves();
        Assert.Equal(3, Assert.Single(Heard(ali)).Id);
    }

    [Fact]
    public void Leaving_voice_or_the_office_or_changing_device_ends_it()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Live);
        world.FlushMoves();
        Assert.Single(Heard(ali));

        world.SetVoice(2, veli, VoiceState.Off);
        world.FlushMoves();
        Assert.Empty(Heard(ali));

        world.SetVoice(2, veli, VoiceState.Live);
        world.FlushMoves();
        Assert.Equal(2, veli.All<VoicePassMessage>().Count());
        Assert.Single(Heard(veli));

        var phone = Join(world, 2);
        world.FlushMoves();
        Assert.Empty(Heard(ali));
        Assert.Equal(VoiceState.Off, phone.All<WelcomeMessage>().Single().Players.Single(p => p.Id == 2).Voice);

        world.SetVoice(2, phone, VoiceState.Live);
        world.FlushMoves();
        Assert.Single(Heard(ali));
        world.Leave(2, phone);
        world.FlushMoves();
        Assert.Empty(Heard(ali));
    }

    [Fact]
    public void A_call_is_only_between_two_people_wherever_they_are()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Live, 12);
        var ayse = Join(world, 3, VoiceState.Live);

        world.Call(1, ali, 2);
        Assert.Equal(new CallMessage(CallState.Calling, 2), Assert.Single(ali.All<CallMessage>()));
        Assert.Equal(new CallMessage(CallState.Ringing, 1), Assert.Single(veli.All<CallMessage>()));
        world.Call(3, ayse, 2);
        Assert.Equal(ErrorCodes.PersonBusy, Assert.Single(ayse.All<ErrorMessage>()).Code);
        world.FlushMoves();
        Assert.Equal(3, Assert.Single(Heard(ali)).Id);

        world.AnswerCall(2, veli, true);
        world.FlushMoves();
        Assert.Equal([new HeardPerson(2, 1, 0)], Heard(ali));
        Assert.Equal([1], HeardBy(veli));
        Assert.Empty(Heard(ayse));
        Assert.Empty(HeardBy(ayse));

        world.HangUp(2, veli);
        world.FlushMoves();
        Assert.Equal(new CallMessage(CallState.Ended, 2), ali.All<CallMessage>().Last());
        Assert.Equal(3, Assert.Single(Heard(ali)).Id);
        Assert.False(ayse.All<PlayerUpdatedMessage>().Last(m => m.Player.Id == 1).Player.InCall);
    }

    [Fact]
    public void A_call_can_be_declined_missed_or_refused()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2);

        world.Call(1, ali, 2);
        world.AnswerCall(1, ali, true); // Only the other side can answer.
        world.AnswerCall(2, veli, false);
        world.Call(1, ali, 2);
        _time.Advance(TimeSpan.FromSeconds(31));
        world.FlushMoves();
        world.SetPresence(2, veli, Presence.Busy);
        world.Call(1, ali, 2);
        world.Call(1, ali, 99);

        Assert.Equal(
            [ErrorCodes.CallDeclined, ErrorCodes.CallMissed, ErrorCodes.PersonBusy, ErrorCodes.PlayerOffline],
            ali.All<ErrorMessage>().Select(m => m.Code));
        Assert.Equal(
            [CallState.Ringing, CallState.Ended, CallState.Ringing, CallState.Ended],
            veli.All<CallMessage>().Select(m => m.State));
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("voice off")]
    [InlineData("other device")]
    public void A_call_ends_when_one_side_is_gone(string how)
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Live);
        world.Call(1, ali, 2);
        world.AnswerCall(2, veli, true);

        if (how == "leave")
            world.Leave(2, veli);
        else if (how == "voice off")
            world.SetVoice(2, veli, VoiceState.Off);
        else
            Join(world, 2);
        Assert.Equal(new CallMessage(CallState.Ended, 2), ali.All<CallMessage>().Last());
        world.FlushMoves();
        Assert.Empty(Heard(ali));
    }

    [Fact]
    public void Everyone_hears_an_announcement_but_not_the_other_way_round()
    {
        var world = NewWorld(new FakePasses());
        var boss = Join(world, 1, VoiceState.Live, username: "Boss");
        var inRoom = Join(world, 2, VoiceState.Live, 12);
        var deafened = Join(world, 3, VoiceState.Deafened);

        world.Announce(2, inRoom, true);
        Assert.Equal(ErrorCodes.NotAllowed, Assert.Single(inRoom.All<ErrorMessage>()).Code);
        world.Announce(1, boss, true);
        world.FlushMoves();
        Assert.Equal([new HeardPerson(1, 1, 0)], Heard(inRoom));
        Assert.Empty(HeardBy(inRoom));
        Assert.Equal([2], HeardBy(boss));
        Assert.Empty(Heard(boss));
        Assert.Empty(Heard(deafened));

        world.Announce(1, boss, false);
        world.FlushMoves();
        Assert.Empty(Heard(inRoom));
    }

    [Fact]
    public void Captions_go_to_those_who_hear_the_speaker()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var near = Join(world, 2, VoiceState.Muted);
        var far = Join(world, 3, VoiceState.Muted, 12);
        var notInVoice = Join(world, 4);

        world.Caption(1, ali, new SendCaptionMessage(" Good morning ", true));
        world.Caption(4, notInVoice, new SendCaptionMessage("Hello", true));

        Assert.Equal(new CaptionMessage(1, "Good morning", true), Assert.Single(near.All<CaptionMessage>()));
        Assert.All([ali, far, notInVoice], link => Assert.Empty(link.All<CaptionMessage>()));
    }

    [Fact]
    public void A_recording_is_seen_by_all_and_asks_each_person()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Live);

        world.AllowRecording(2, veli, 1, true); // Nothing is recorded yet, so this must not count later.
        world.Record(1, ali, true);
        Assert.True(veli.All<PlayerUpdatedMessage>().Last().Player.Recording);
        Assert.Empty(ali.All<RecordingAllowedMessage>());
        world.AllowRecording(2, veli, 1, true);
        world.AllowRecording(2, veli, 1, false);
        Assert.Equal([true, false], ali.All<RecordingAllowedMessage>().Select(m => m.Allow));

        world.SetVoice(1, ali, VoiceState.Off);
        Assert.False(veli.All<PlayerUpdatedMessage>().Last().Player.Recording);
    }

    [Fact]
    public void Everyone_sees_who_shares_their_screen_until_they_leave_voice()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Off);

        world.ShareScreen(2, veli, true); // Not in voice, so there is nothing to share.
        Assert.DoesNotContain(ali.All<PlayerUpdatedMessage>(), m => m.Player.Sharing);
        world.ShareScreen(1, ali, true);
        Assert.True(veli.All<PlayerUpdatedMessage>().Last().Player.Sharing);

        world.SetVoice(1, ali, VoiceState.Off);
        Assert.False(veli.All<PlayerUpdatedMessage>().Last().Player.Sharing);
    }

    [Fact]
    public void Everyone_sees_who_watches_a_screen()
    {
        var world = NewWorld(new FakePasses());
        var ali = Join(world, 1, VoiceState.Live);
        var veli = Join(world, 2, VoiceState.Muted);

        world.WatchScreen(2, veli, 1); // There is no screen yet.
        Assert.DoesNotContain(ali.All<PlayerUpdatedMessage>(), m => m.Player.Watching is not null);
        world.ShareScreen(1, ali, true);
        world.WatchScreen(2, veli, 1);
        Assert.Equal(1, ali.All<PlayerUpdatedMessage>().Last().Player.Watching);
        world.WatchScreen(2, veli, null);
        Assert.Null(ali.All<PlayerUpdatedMessage>().Last().Player.Watching);

        world.WatchScreen(2, veli, 1);
        world.SetVoice(2, veli, VoiceState.Off);
        Assert.Null(ali.All<PlayerUpdatedMessage>().Last().Player.Watching);
    }

    [Fact]
    public void An_admin_can_mute_someone_even_after_they_come_back()
    {
        var world = NewWorld(new FakePasses());
        var boss = Join(world, 1, VoiceState.Live, username: "boss");
        var ali = Join(world, 2, VoiceState.Live);

        world.Moderate(2, ali, 1, ModerationAction.Mute);
        Assert.Equal(ErrorCodes.NotAllowed, Assert.Single(ali.All<ErrorMessage>()).Code);
        world.Moderate(1, boss, 2, ModerationAction.Mute);
        world.FlushMoves();
        Assert.Empty(Heard(boss));
        Assert.Empty(HeardBy(ali));
        Assert.Equal(1, Assert.Single(Heard(ali)).Id);

        world.Leave(2, ali);
        ali = Join(world, 2, VoiceState.Live);
        Assert.Empty(HeardBy(ali));
        world.Moderate(1, boss, 2, ModerationAction.Unmute);
        world.FlushMoves();
        Assert.Equal([1], HeardBy(ali));
    }

    [Fact]
    public void An_admin_can_remove_someone_for_a_while()
    {
        var world = NewWorld(new FakePasses());
        var boss = Join(world, 1, username: "boss");
        var other = Join(world, 2, username: "other");
        var ali = Join(world, 3);

        world.Moderate(1, boss, 2, ModerationAction.Remove);
        Assert.Null(other.ClosedWith);
        world.Moderate(1, boss, 3, ModerationAction.Remove);
        Assert.Equal(CloseCodes.Removed, ali.ClosedWith);
        Assert.Equal(3, Assert.Single(boss.All<LeftMessage>()).Id);
        Assert.True(world.IsRemoved(3));
        Assert.False(world.IsRemoved(2));
        _time.Advance(TimeSpan.FromMinutes(11));
        Assert.False(world.IsRemoved(3));
    }

    [Fact]
    public void Someone_with_the_microphone_on_is_not_away()
    {
        var world = NewWorld(new FakePasses());
        var talking = Join(world, 1, VoiceState.Live);
        Join(world, 2, VoiceState.Muted);
        _time.Advance(TimeSpan.FromHours(1));
        world.MarkIdleAsAway();

        Assert.Equal(2, talking.All<PlayerUpdatedMessage>().Single(m => m.Player.Presence == Presence.Away).Player.Id);
    }

    [Fact]
    public void A_pass_names_the_person_expires_and_is_signed()
    {
        var options = new VoiceOptions { Url = "wss://media.example", ApiKey = "key", ApiSecret = "secret" };
        var passes = new LiveKitPasses(options, _time);
        var pass = passes.Create(42);

        // Everyone needs the same key, and a server that starts again takes a new one.
        Assert.Equal(32, Convert.FromBase64String(pass.Key).Length);
        Assert.Equal(pass.Key, passes.Create(7).Key);
        Assert.NotEqual(pass.Key, new LiveKitPasses(options, _time).Create(42).Key);
        Assert.DoesNotContain(pass.Key, pass.Token, StringComparison.Ordinal);

        Assert.Equal("wss://media.example", pass.Url);
        var parts = pass.Token.Split('.');
        Assert.Equal(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes("secret"), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}")),
            Base64Url.DecodeFromChars(parts[2]));
        var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1])).RootElement;
        Assert.Equal(("key", "42"), (claims.GetProperty("iss").GetString(), claims.GetProperty("sub").GetString()));
        var now = _time.GetUtcNow().ToUnixTimeSeconds();
        Assert.InRange(claims.GetProperty("exp").GetInt64(), now + 1, now + 600);
        var grant = claims.GetProperty("video");
        Assert.Equal("offichat", grant.GetProperty("room").GetString());
        Assert.False(grant.GetProperty("canPublishData").GetBoolean());
        Assert.Equal(
            ["microphone", "camera", "screen_share", "screen_share_audio"],
            grant.GetProperty("canPublishSources").EnumerateArray().Select(source => source.GetString()));
    }

    [Theory]
    [InlineData("", "", "", false)]
    [InlineData("wss://media.example", "key", "secret", true)]
    public void Voice_is_on_when_it_is_set_up(string url, string key, string secret, bool on) =>
        Assert.Equal(on, new VoiceOptions { Url = url, ApiKey = key, ApiSecret = secret }.IsOn());

    [Theory]
    [InlineData("wss://media.example", "key", "")]
    [InlineData("", "key", "secret")]
    [InlineData("https://media.example", "key", "secret")]
    public void Half_a_setup_stops_the_server(string url, string key, string secret) =>
        Assert.Throws<InvalidOperationException>(
            () => new VoiceOptions { Url = url, ApiKey = key, ApiSecret = secret }.IsOn());

    [Fact]
    public async Task Two_people_find_each_other_in_voice()
    {
        await using var withVoice = server.WithWebHostBuilder(b => b
            .UseSetting("Voice:Url", "ws://media")
            .UseSetting("Voice:ApiKey", "key")
            .UseSetting("Voice:ApiSecret", "secret"));

        async Task<(TestClient Client, int Id)> JoinAsync()
        {
            var account = await server.RegisterAsync();
            var client = new TestClient(await withVoice.Server.CreateWebSocketClient()
                .ConnectAsync(new Uri(withVoice.Server.BaseAddress, "ws"), CancellationToken.None));
            await client.SendAsync(new HelloMessage(ProtocolJson.Version, account.Token));
            Assert.True((await client.NextAsync<WelcomeMessage>()).Voice);
            await client.SendAsync(new SetVoiceMessage(VoiceState.Live));
            Assert.Equal("ws://media", (await client.NextAsync<VoicePassMessage>()).Url);
            return (client, account.Profile.PlayerId);
        }

        var (ali, _) = await JoinAsync();
        using var first = ali;
        Assert.Empty((await ali.NextAsync<HearingMessage>()).People);
        var (veli, veliId) = await JoinAsync();
        using var second = veli;
        Assert.Equal(veliId, Assert.Single((await ali.NextAsync<HearingMessage>()).People).Id);
    }

    [Fact]
    public async Task An_admin_from_the_settings_can_remove_someone()
    {
        var username = ServerFixture.NewName();
        var admin = await server.RegisterAsync(username);
        var guest = await server.RegisterAsync();
        await using var office = server.WithWebHostBuilder(b => b.UseSetting("Office:Admins", username));

        async Task<TestClient> ConnectAsync(string token)
        {
            var client = new TestClient(await office.Server.CreateWebSocketClient()
                .ConnectAsync(new Uri(office.Server.BaseAddress, "ws"), CancellationToken.None));
            await client.SendAsync(new HelloMessage(ProtocolJson.Version, token));
            return client;
        }

        using var boss = await ConnectAsync(admin.Token);
        Assert.True(Assert.Single((await boss.NextAsync<WelcomeMessage>()).Players).Admin);
        using var client = await ConnectAsync(guest.Token);
        await client.NextAsync<WelcomeMessage>();
        await boss.SendAsync(new ModerateMessage(guest.Profile.PlayerId, ModerationAction.Remove));
        Assert.Equal(CloseCodes.Removed, await client.CloseCodeAsync());
        using var again = await ConnectAsync(guest.Token);
        Assert.Equal(CloseCodes.Removed, await again.CloseCodeAsync());
    }
}

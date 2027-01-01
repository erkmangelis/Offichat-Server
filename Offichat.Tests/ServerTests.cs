using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Offichat.Application.Accounts;
using Offichat.Application.Protocol;
using Offichat.Domain.Entities;
using Offichat.Infrastructure.Persistence;

namespace Offichat.Tests;

public class ServerTests(ServerFixture server) : IClassFixture<ServerFixture>
{
    private async Task<(HttpStatusCode Status, string? Code)> PostAsync(string path, object body)
    {
        using var http = server.CreateClient();
        var response = await http.PostAsJsonAsync(path, body);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (response.StatusCode, json.TryGetProperty("code", out var code) ? code.GetString() : null);
    }

    [Fact]
    public async Task Health_check_passes()
    {
        using var http = server.CreateClient();
        Assert.Equal("Healthy", await http.GetStringAsync(new Uri("/health", UriKind.Relative)));
    }

    [Theory]
    [InlineData("x", "long enough", null, "invalid_username")]
    [InlineData(null, null, null, "invalid_username")]
    [InlineData("someone", "short", null, "invalid_password")]
    [InlineData("someone", "long enough", "a display name that is far too long", "invalid_display_name")]
    public async Task Registering_with_bad_details_says_which(
        string? username, string? password, string? displayName, string code) =>
        Assert.Equal(
            (HttpStatusCode.BadRequest, code),
            await PostAsync("/api/auth/register", new { username, password, displayName }));

    [Fact]
    public async Task A_failed_registration_does_not_break_the_next_one()
    {
        await PostAsync("/api/auth/register",
            new { username = "someone", password = ServerFixture.Password, displayName = new string('x', 40) });
        await server.RegisterAsync();
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("system")]
    public async Task Official_sounding_names_are_reserved(string username) =>
        Assert.Equal(
            (HttpStatusCode.Conflict, "username_taken"),
            await PostAsync("/api/auth/register", new { username, password = ServerFixture.Password }));

    [Fact]
    public async Task Usernames_ignore_case()
    {
        var name = ServerFixture.NewName();
        await server.RegisterAsync(name);
        var shouted = name.ToUpperInvariant();

        Assert.Equal(
            (HttpStatusCode.Conflict, "username_taken"),
            await PostAsync("/api/auth/register", new { username = shouted, password = ServerFixture.Password }));
        Assert.Equal(
            (HttpStatusCode.OK, null),
            await PostAsync("/api/auth/login", new { username = shouted, password = ServerFixture.Password }));
    }

    [Fact]
    public async Task Two_people_racing_for_a_name_get_one_account()
    {
        var body = new { username = ServerFixture.NewName(), password = ServerFixture.Password };
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAsync("/api/auth/register", body)));

        Assert.Single(results, r => r.Status == HttpStatusCode.Created);
        Assert.Equal(5, results.Count(r => r.Code == "username_taken"));
    }

    [Fact]
    public async Task Many_people_can_sign_in_at_once()
    {
        var name = ServerFixture.NewName();
        await server.RegisterAsync(name);
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            PostAsync("/api/auth/login", new { username = name, password = ServerFixture.Password })));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.Status));
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_name_look_the_same()
    {
        var name = ServerFixture.NewName();
        await server.RegisterAsync(name);
        var expected = (HttpStatusCode.Unauthorized, "wrong_credentials");

        Assert.Equal(expected, await PostAsync("/api/auth/login", new { username = name, password = "wrong one" }));
        Assert.Equal(expected, await PostAsync("/api/auth/login", new { username = "nobody.here", password = "x" }));
    }

    [Fact]
    public async Task An_account_left_without_a_character_by_the_first_version_is_repaired()
    {
        var name = ServerFixture.NewName();
        await using (var scope = server.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OffichatDbContext>();
            db.Users.Add(new User
            {
                Username = name,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(ServerFixture.Password),
                RoleId = Role.UserId,
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        using var http = server.CreateClient();
        var response = await http.PostAsJsonAsync("/api/auth/login",
            new { username = name, password = ServerFixture.Password });
        var signedIn = await response.Content.ReadFromJsonAsync<SignedIn>(ProtocolJson.Options);
        Assert.Equal(name, signedIn!.Profile.DisplayName);
    }

    [Fact]
    public async Task Signing_out_ends_the_token()
    {
        var account = await server.RegisterAsync();
        using (var http = server.CreateClient())
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
            var response = await http.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var client = await server.JoinAsync(account);
        Assert.Equal(CloseCodes.Unauthorized, await client.CloseCodeAsync());
    }

    [Theory]
    [InlineData("""{"t":"hello","version":1,"token":"made up"}""", CloseCodes.Unauthorized)]
    [InlineData("""{"t":"chat","scope":"office","text":"I am the system"}""", CloseCodes.Unauthorized)]
    [InlineData("""{"t":"hello","version":999,"token":"x"}""", CloseCodes.UnsupportedVersion)]
    public async Task Nothing_works_without_signing_in(string firstMessage, int closeCode)
    {
        using var client = await server.ConnectAsync();
        await client.SendRawAsync(firstMessage);
        Assert.Equal(closeCode, await client.CloseCodeAsync());
    }

    [Fact]
    public async Task Two_people_meet_talk_and_part()
    {
        var ali = await server.RegisterAsync();
        var veli = await server.RegisterAsync();
        using var aliClient = await server.JoinAsync(ali);
        await aliClient.NextAsync<WelcomeMessage>();
        using var veliClient = await server.JoinAsync(veli);
        var welcome = await veliClient.NextAsync<WelcomeMessage>();
        Assert.Contains(welcome.Players, p => p.Id == ali.Profile.PlayerId);
        await aliClient.NextAsync<JoinedMessage>();

        await aliClient.SendAsync(new SendChatMessage(ChatScope.Office, "Günaydın!"));
        Assert.Equal("Günaydın!", (await veliClient.NextAsync<ChatMessage>()).Text);

        var self = welcome.Players.Single(p => p.Id == veli.Profile.PlayerId);
        await veliClient.SendAsync(new MoveMessage(self.X + 8, self.Y, Facing.Right, Pose.Walk));
        var move = Assert.Single((await aliClient.NextAsync<MovesMessage>()).Moves);
        Assert.Equal((self.Id, self.X + 8), (move.Id, move.X));

        await veliClient.LeaveAsync();
        Assert.Equal(new LeftMessage(veli.Profile.PlayerId, Lost: false), await aliClient.NextAsync<LeftMessage>());
    }

    [Fact]
    public async Task A_broken_connection_is_not_the_same_as_leaving()
    {
        using var ali = await server.JoinAsync(await server.RegisterAsync());
        await ali.NextAsync<WelcomeMessage>();
        var veli = await server.RegisterAsync();
        using (var veliClient = await server.JoinAsync(veli))
        {
            await veliClient.NextAsync<WelcomeMessage>();
            veliClient.Abort();
        }
        Assert.Equal(new LeftMessage(veli.Profile.PlayerId, Lost: true), await ali.NextAsync<LeftMessage>());

        using var again = await server.JoinAsync(veli);
        Assert.Null((await again.NextAsync<WelcomeMessage>()).WalkTo);
    }

    [Fact]
    public async Task Office_chat_is_there_for_people_who_come_later()
    {
        var text = Guid.NewGuid().ToString();
        using var early = await server.JoinAsync(await server.RegisterAsync());
        await early.NextAsync<WelcomeMessage>();
        await early.SendAsync(new SendChatMessage(ChatScope.Nearby, "not this " + text));
        await early.SendAsync(new SendChatMessage(ChatScope.Office, text));
        await early.SendAsync(new SendChatMessage(ChatScope.Office, "in a channel " + text, Channel: "tasarım"));
        await early.SendAsync(new SendEmoteMessage(EmoteKind.Wave));
        await early.NextAsync<EmoteMessage>(); // Handled after the chat was stored.

        using var late = await server.JoinAsync(await server.RegisterAsync());
        var history = (await late.NextAsync<WelcomeMessage>()).History;
        Assert.Equal(
            [(text, null), ("in a channel " + text, "tasarım")],
            history.Where(m => m.Text.Contains(text, StringComparison.Ordinal)).Select(m => (m.Text, m.Channel)));
    }

    [Fact]
    public async Task A_profile_change_is_seen_and_kept()
    {
        var account = await server.RegisterAsync();
        var look = new Appearance(1, 8, 3, 4, 5, Outfit: 4, Accessory: 3);
        using (var client = await server.JoinAsync(account))
        {
            await client.SendAsync(new UpdateProfileMessage("Yeni İsim", "Tasarımcı", "Kahve molası", look));
            Assert.Equal("Yeni İsim", (await client.NextAsync<PlayerUpdatedMessage>()).Player.DisplayName);
            await client.SendAsync(new UpdateProfileMessage("", "", "", look));
            Assert.Equal(ErrorCodes.InvalidProfile, (await client.NextAsync<ErrorMessage>()).Code);
        }

        using var again = await server.JoinAsync(account);
        var self = (await again.NextAsync<WelcomeMessage>()).Players.Single(p => p.Id == account.Profile.PlayerId);
        Assert.Equal(("Yeni İsim", "Tasarımcı", "Kahve molası"), (self.DisplayName, self.JobTitle, self.StatusMessage));
        Assert.Equal(look, self.Appearance);
    }

    [Fact]
    public async Task Signing_in_elsewhere_closes_the_first_device_with_a_reason()
    {
        var account = await server.RegisterAsync();
        using var first = await server.JoinAsync(account);
        await first.NextAsync<WelcomeMessage>();
        using var second = await server.JoinAsync(account);
        await second.NextAsync<WelcomeMessage>();
        Assert.Equal(CloseCodes.SignedInElsewhere, await first.CloseCodeAsync());
    }

    [Fact]
    public async Task Flooding_chat_is_limited_and_garbage_is_survived()
    {
        using var client = await server.JoinAsync(await server.RegisterAsync());
        await client.SendRawAsync("not json");
        Assert.Equal(ErrorCodes.InvalidMessage, (await client.NextAsync<ErrorMessage>()).Code);
        for (var i = 0; i < 12; i++)
            await client.SendAsync(new SendChatMessage(ChatScope.Nearby, "spam"));
        Assert.Equal(ErrorCodes.RateLimited, (await client.NextAsync<ErrorMessage>()).Code);
    }

    [Fact]
    public async Task A_ping_is_answered_with_what_the_server_has_counted()
    {
        using var client = await server.JoinAsync(await server.RegisterAsync());
        await client.NextAsync<WelcomeMessage>();
        await client.SendAsync(new PingMessage(1));
        var first = await client.NextAsync<PongMessage>();
        await client.SendAsync(new PingMessage(2));
        var second = await client.NextAsync<PongMessage>();

        Assert.Equal((1, 2), (first.Id, second.Id));
        // The hello and the ping came in, the welcome went out.
        Assert.True(first.Server.MessagesIn >= 2 && first.Server.MessagesOut >= 1);
        Assert.True(second.Server.MessagesIn > first.Server.MessagesIn);
        Assert.True(second.Server.MessagesOut > first.Server.MessagesOut);
        Assert.True(second.Server.BytesIn > first.Server.BytesIn);
        Assert.True(second.Server.BytesOut > first.Server.BytesOut);
    }

    [Fact]
    public async Task A_huge_message_closes_the_connection()
    {
        using var client = await server.JoinAsync(await server.RegisterAsync());
        await client.SendRawAsync(new string('x', 20_000));
        Assert.Equal((int)WebSocketCloseStatus.MessageTooBig, await client.CloseCodeAsync());
    }

    [Fact]
    public async Task Password_guessing_is_rate_limited()
    {
        await using var strict = server.WithWebHostBuilder(b => b.UseSetting("RateLimits:AuthPerMinute", "2"));
        using var http = strict.CreateClient();
        var body = new { username = "nobody.here", password = "guess" };
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync("/api/auth/login", body)).StatusCode);

        var response = await http.PostAsJsonAsync("/api/auth/login", body);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Contains("rate_limited", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}

using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Offichat.Application.Accounts;
using Offichat.Application.Protocol;
using Offichat.Infrastructure.Persistence;

namespace Offichat.Tests;

/// <summary>
/// The real server on a new, empty database, which is dropped afterwards. Set OFFICHAT_TEST_DB to use
/// another PostgreSQL server.
/// </summary>
public sealed class ServerFixture : WebApplicationFactory<Program>
{
    private const string DefaultServer = "Host=localhost;Username=postgres;Password=12345";
    public const string Password = "correct horse";

    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("OFFICHAT_TEST_DB") ?? DefaultServer)
    {
        Database = $"offichat_test_{Guid.NewGuid():N}",
        Pooling = false,
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", _connectionString);
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
    }

    public override async ValueTask DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<OffichatDbContext>().Database.EnsureDeletedAsync();
        await base.DisposeAsync();
    }

    public static string NewName() => $"u{Guid.NewGuid():N}"[..16];

    public async Task<SignedIn> RegisterAsync(string? username = null)
    {
        using var http = CreateClient();
        var response = await http.PostAsJsonAsync("/api/auth/register",
            new { username = username ?? NewName(), password = Password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SignedIn>(ProtocolJson.Options))!;
    }

    public async Task<TestClient> ConnectAsync()
    {
        var socket = await Server.CreateWebSocketClient()
            .ConnectAsync(new Uri(Server.BaseAddress, "ws"), CancellationToken.None);
        return new TestClient(socket);
    }

    public async Task<TestClient> JoinAsync(SignedIn account)
    {
        var client = await ConnectAsync();
        await client.SendAsync(new HelloMessage(ProtocolJson.Version, account.Token));
        return client;
    }
}

public sealed class TestClient(WebSocket socket) : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private readonly byte[] _buffer = new byte[256 * 1024];

    public Task SendAsync(ClientMessage message) =>
        SendRawAsync(JsonSerializer.Serialize(message, ProtocolJson.Options));

    public Task SendRawAsync(string text) => socket.SendAsync(
        Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    /// <summary>Skips other messages until one of this type arrives.</summary>
    public async Task<T> NextAsync<T>() where T : ServerMessage
    {
        while (true)
        {
            var message = await ReceiveAsync()
                ?? throw new InvalidOperationException($"Closed with {socket.CloseStatus} before a {typeof(T).Name}.");
            if (message is T match)
                return match;
        }
    }

    public async Task<int> CloseCodeAsync()
    {
        while (await ReceiveAsync() is not null)
        {
            // Skip what was sent before the close.
        }
        return (int)socket.CloseStatus!.Value;
    }

    public Task LeaveAsync() =>
        socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);

    /// <summary>Breaks the connection, like a phone that goes out of reach.</summary>
    public void Abort() => socket.Abort();

    public void Dispose() => socket.Dispose();

    private async Task<ServerMessage?> ReceiveAsync()
    {
        using var timeout = new CancellationTokenSource(Patience);
        var length = 0;
        while (true)
        {
            var result = await socket.ReceiveAsync(_buffer.AsMemory(length), timeout.Token);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            length += result.Count;
            if (result.EndOfMessage)
                return JsonSerializer.Deserialize<ServerMessage>(_buffer.AsSpan(0, length), ProtocolJson.Options);
        }
    }
}

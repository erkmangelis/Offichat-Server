using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Offichat.Application.Accounts;
using Offichat.Application.Protocol;
using Offichat.Domain.Entities;
using Offichat.Infrastructure.Persistence;

namespace Offichat.Infrastructure.Accounts;

public sealed class AccountService(OffichatDbContext db, TimeProvider time) : IAccountService
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private const int TokenBytes = 32;

    public async Task<AccountResult> RegisterAsync(
        string? username, string? password, string? displayName, CancellationToken ct)
    {
        username = username?.Trim();
        if (!AccountRules.IsValidUsername(username))
            return AccountError.InvalidUsername;
        if (!AccountRules.IsValidPassword(password))
            return AccountError.InvalidPassword;

        displayName = AccountRules.CleanText(displayName);
        if (displayName.Length == 0)
            displayName = username!;
        if (displayName.Length > AccountRules.DisplayNameMaxLength)
            return AccountError.InvalidDisplayName;

        if (AccountRules.IsReservedUsername(username!) || await FindUserAsync(username!, ct) is not null)
            return AccountError.UsernameTaken;

        var user = new User
        {
            Username = username!,
            PasswordHash = PasswordHasher.Hash(password!),
            RoleId = Role.UserId,
            CreatedAt = time.GetUtcNow().UtcDateTime,
        };
        var player = NewPlayer(displayName);
        user.Players.Add(player);
        db.Users.Add(user);

        try
        {
            // One save, so an account can never exist without its character.
            var (token, expiresAt) = AddSession(user);
            await db.SaveChangesAsync(ct);
            return new SignedIn(token, expiresAt, ToProfile(player));
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        })
        {
            return AccountError.UsernameTaken;
        }
    }

    public async Task<AccountResult> LoginAsync(string? username, string? password, CancellationToken ct)
    {
        var user = await FindUserAsync(username?.Trim() ?? "", ct);
        if (!PasswordHasher.Verify(password ?? "", user?.PasswordHash))
            return AccountError.WrongCredentials;

        var now = time.GetUtcNow().UtcDateTime;
        await db.AuthSessions.Where(s => s.UserId == user!.Id && s.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        var player = await db.Players.Where(p => p.UserId == user!.Id).OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        if (player is null)
        {
            // The first version of the server could create an account and then fail to create its character.
            player = NewPlayer(Truncate(user!.Username, AccountRules.DisplayNameMaxLength));
            user.Players.Add(player);
        }

        var (token, expiresAt) = AddSession(user!);
        await db.SaveChangesAsync(ct);
        return new SignedIn(token, expiresAt, ToProfile(player));
    }

    public async Task LogoutAsync(string token, CancellationToken ct)
    {
        var hash = HashToken(token);
        await db.AuthSessions.Where(s => s.TokenHash == hash).ExecuteDeleteAsync(ct);
    }

    public async Task<Profile?> AuthenticateAsync(string token, CancellationToken ct)
    {
        var hash = HashToken(token);
        var now = time.GetUtcNow().UtcDateTime;
        var player = await db.AuthSessions
            .Where(s => s.TokenHash == hash && s.ExpiresAt > now)
            .SelectMany(s => s.User!.Players)
            .OrderBy(p => p.Id)
            .Include(p => p.User)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
        return player is null ? null : ToProfile(player) with { Username = player.User!.Username };
    }

    public async Task SaveProfileAsync(Profile profile, CancellationToken ct)
    {
        var appearance = JsonSerializer.Serialize(profile.Appearance, ProtocolJson.Options);
        await db.Players.Where(p => p.Id == profile.PlayerId).ExecuteUpdateAsync(
            set => set
                .SetProperty(p => p.DisplayName, profile.DisplayName)
                .SetProperty(p => p.JobTitle, profile.JobTitle)
                .SetProperty(p => p.StatusMessage, profile.StatusMessage)
                .SetProperty(p => p.AppearanceData, appearance),
            ct);
    }

    /// <summary>
    /// Usernames ignore case. An exact match wins, because the first version allowed two accounts
    /// that differ only in case.
    /// </summary>
    private Task<User?> FindUserAsync(string username, CancellationToken ct)
    {
#pragma warning disable CA1304, CA1311, CA1862 // Translated to SQL lower(), where culture doesn't apply.
        return db.Users
            .Where(u => u.Username.ToLower() == username.ToLower())
            .OrderByDescending(u => u.Username == username)
            .ThenBy(u => u.Id)
            .FirstOrDefaultAsync(ct);
#pragma warning restore CA1304, CA1311, CA1862
    }

    private (string Token, DateTime ExpiresAt) AddSession(User user)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var now = time.GetUtcNow().UtcDateTime;
        var expiresAt = now + SessionLifetime;
        user.Sessions.Add(new AuthSession { TokenHash = HashToken(token), CreatedAt = now, ExpiresAt = expiresAt });
        return (token, expiresAt);
    }

    private static Player NewPlayer(string displayName) => new()
    {
        DisplayName = displayName,
        JobTitle = "",
        StatusMessage = "",
        AppearanceData = "{}",
    };

    private static Profile ToProfile(Player player) => new(
        player.Id,
        player.DisplayName,
        player.JobTitle,
        player.StatusMessage,
        ParseAppearance(player.AppearanceData) ?? Appearance.DefaultFor(player.Id));

    /// <summary>Returns null for "{}" and for the placeholder data that the first version stored.</summary>
    private static Appearance? ParseAppearance(string json)
    {
        try
        {
            var appearance = JsonSerializer.Deserialize<Appearance>(json, ProtocolJson.Options);
            return appearance is { IsValid: true } ? appearance : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];
}

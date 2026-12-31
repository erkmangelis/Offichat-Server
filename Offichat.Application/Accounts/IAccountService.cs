using System.Text.Json.Serialization;

namespace Offichat.Application.Accounts;

/// <summary>What other people see about someone.</summary>
public sealed record Profile(
    int PlayerId,
    string DisplayName,
    string JobTitle,
    string StatusMessage,
    Appearance Appearance)
{
    /// <summary>What they sign in with. Only for the server itself.</summary>
    [JsonIgnore]
    public string Username { get; init; } = "";
}

public sealed record SignedIn(string Token, DateTime ExpiresAt, Profile Profile);

public enum AccountError
{
    InvalidUsername,
    InvalidPassword,
    InvalidDisplayName,
    UsernameTaken,
    WrongCredentials,
}

public readonly record struct AccountResult(SignedIn? Value, AccountError? Error)
{
    public static implicit operator AccountResult(SignedIn value) => new(value, null);
    public static implicit operator AccountResult(AccountError error) => new(null, error);
}

public interface IAccountService
{
    Task<AccountResult> RegisterAsync(string? username, string? password, string? displayName, CancellationToken ct);
    Task<AccountResult> LoginAsync(string? username, string? password, CancellationToken ct);
    Task LogoutAsync(string token, CancellationToken ct);

    /// <summary>Returns the owner of a token, or null when the token is unknown, expired or signed out.</summary>
    Task<Profile?> AuthenticateAsync(string token, CancellationToken ct);

    Task SaveProfileAsync(Profile profile, CancellationToken ct);
}

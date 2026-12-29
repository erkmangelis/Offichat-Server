namespace Offichat.Infrastructure.Accounts;

internal static class PasswordHasher
{
    // Verified against when a username doesn't exist, so that both cases take the same time and
    // the response doesn't reveal which usernames are real.
    private static readonly string DummyHash = Hash("no such user");

    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public static bool Verify(string password, string? hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash ?? DummyHash) && hash is not null;
        }
        catch (Exception e) when (e is BCrypt.Net.SaltParseException or ArgumentException)
        {
            return false;
        }
    }
}

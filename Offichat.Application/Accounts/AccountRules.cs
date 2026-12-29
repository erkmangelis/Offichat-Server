using System.Text;
using System.Text.RegularExpressions;

namespace Offichat.Application.Accounts;

/// <summary>The limits on what people may type. The database column sizes match them.</summary>
public static partial class AccountRules
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 20;
    public const int PasswordMinLength = 8;

    /// <summary>BCrypt ignores everything after 72 bytes, so a longer password would be silently cut.</summary>
    public const int PasswordMaxBytes = 72;

    public const int DisplayNameMaxLength = 30;
    public const int JobTitleMaxLength = 50;
    public const int StatusMessageMaxLength = 100;

    // Names that would let someone pass as the people who run the office.
    private static readonly HashSet<string> ReservedUsernames =
        new(["admin", "administrator", "moderator", "offichat", "system"], StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\A[a-zA-Z0-9_.-]+\z")]
    private static partial Regex UsernamePattern();

    public static bool IsValidUsername(string? username) =>
        username is { Length: >= UsernameMinLength and <= UsernameMaxLength }
        && UsernamePattern().IsMatch(username);

    public static bool IsReservedUsername(string username) => ReservedUsernames.Contains(username);

    public static bool IsValidPassword(string? password) =>
        password is { Length: >= PasswordMinLength }
        && Encoding.UTF8.GetByteCount(password) <= PasswordMaxBytes;

    /// <summary>Trims the text and turns line breaks and other control characters into single spaces.</summary>
    public static string CleanText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        var result = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                pendingSpace = result.Length > 0;
                continue;
            }
            if (pendingSpace)
                result.Append(' ');
            pendingSpace = false;
            result.Append(rune.ToString());
        }
        return result.ToString();
    }
}

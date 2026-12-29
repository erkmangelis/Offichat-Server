using System.Text.Json.Serialization;

namespace Offichat.Application.Accounts;

/// <summary>Indexes into the palettes and hair styles that the client draws an avatar with.</summary>
public sealed record Appearance(int Skin, int HairStyle, int Hair, int Shirt, int Pants)
{
    public const int SkinCount = 6;
    public const int HairStyleCount = 4;
    public const int HairCount = 8;
    public const int ShirtCount = 10;
    public const int PantsCount = 6;

    [JsonIgnore]
    public bool IsValid =>
        InRange(Skin, SkinCount)
        && InRange(HairStyle, HairStyleCount)
        && InRange(Hair, HairCount)
        && InRange(Shirt, ShirtCount)
        && InRange(Pants, PantsCount);

    /// <summary>A stable look for someone who hasn't chosen one, so that new people don't all look alike.</summary>
    public static Appearance DefaultFor(int seed)
    {
        var n = (int)((uint)seed * 2654435761u >> 8);
        return new Appearance(
            n % SkinCount,
            n / 7 % HairStyleCount,
            n / 31 % HairCount,
            n / 127 % ShirtCount,
            n / 509 % PantsCount);
    }

    private static bool InRange(int value, int count) => value >= 0 && value < count;
}

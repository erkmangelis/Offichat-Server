using System.Text.Json.Serialization;

namespace Offichat.Application.Accounts;

/// <summary>
/// Indexes into the palettes, hair styles and clothes that the client draws an avatar with. Looks from before there
/// were outfits and accessories have none saved, and get the first ones.
/// </summary>
public sealed record Appearance(
    int Skin,
    int HairStyle,
    int Hair,
    int Shirt,
    int Pants,
    int Outfit = 0,
    int Accessory = 0)
{
    public const int SkinCount = 6;
    public const int HairStyleCount = 9;
    public const int HairCount = 8;
    public const int ShirtCount = 10;
    public const int PantsCount = 6;
    public const int OutfitCount = 5;

    /// <summary>The first one is none.</summary>
    public const int AccessoryCount = 5;

    [JsonIgnore]
    public bool IsValid =>
        InRange(Skin, SkinCount)
        && InRange(HairStyle, HairStyleCount)
        && InRange(Hair, HairCount)
        && InRange(Shirt, ShirtCount)
        && InRange(Pants, PantsCount)
        && InRange(Outfit, OutfitCount)
        && InRange(Accessory, AccessoryCount);

    /// <summary>A stable look for someone who hasn't chosen one, so that new people don't all look alike.</summary>
    public static Appearance DefaultFor(int seed)
    {
        var n = (int)((uint)seed * 2654435761u >> 8);
        return new Appearance(
            n % SkinCount,
            n / 7 % HairStyleCount,
            n / 31 % HairCount,
            n / 127 % ShirtCount,
            n / 509 % PantsCount,
            n / 2003 % OutfitCount,
            n / 4001 % 3 == 0 ? n / 8009 % AccessoryCount : 0);
    }

    private static bool InRange(int value, int count) => value >= 0 && value < count;
}

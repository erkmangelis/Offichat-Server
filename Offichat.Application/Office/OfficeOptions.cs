namespace Offichat.Application.Office;

public sealed class OfficeOptions
{
    public const string Section = "Office";

    public string MapPath { get; set; } = "Maps/office.json";

    /// <summary>Pixels per second.</summary>
    public float WalkSpeed { get; set; } = 90;

    /// <summary>How far, in pixels, nearby chat carries outside private rooms.</summary>
    public float NearbyRadius { get; set; } = 96;

    /// <summary>Someone who does nothing for this long is shown as away. They are never disconnected for it.</summary>
    public TimeSpan AwayAfter { get; set; } = TimeSpan.FromMinutes(5);

    public int ChatHistorySize { get; set; } = 50;
    public int ChatMaxLength { get; set; } = 500;
}

using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

public sealed class OfficeOptions
{
    public const string Section = "Office";

    /// <summary>As long as the database has room for.</summary>
    private const int LongestTextChannel = 19;

    public string MapPath { get; set; } = "Maps/office.json";

    /// <summary>Pixels per second.</summary>
    public float WalkSpeed { get; set; } = 90;

    /// <summary>How far, in pixels, nearby chat carries outside private rooms.</summary>
    public float NearbyRadius { get; set; } = 96;

    /// <summary>Someone who does nothing for this long is shown as away. They are never disconnected for it.</summary>
    public TimeSpan AwayAfter { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The usernames of the people who may announce, mute and remove, with commas in between.</summary>
    public string Admins { get; set; } = "";

    /// <summary>
    /// The new ways of talking that start switched off, like "shout, bubbles", with commas in between. Admins
    /// can switch each one while the office is open.
    /// </summary>
    public string LabOff { get; set; } = "";

    /// <summary>An unanswered call rings this long, and so does a knock on a door.</summary>
    public TimeSpan RingFor { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How long people have to choose in rock paper scissors.</summary>
    public TimeSpan HandRoundFor { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Someone whom an admin removed can't come back for this long.</summary>
    public TimeSpan RemovedFor { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Someone who lost the connection goes on in place when they are back within this time. Everyone else
    /// comes in through the door.</summary>
    public TimeSpan BackInPlaceWithin { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The channels that messages to the whole office go to, with commas in between. Only clients that show
    /// channels tell them apart. Messages from before there were channels are in the first one.
    /// </summary>
    public string TextChannels { get; set; } = "genel, tasarım, kahve-molası";

    /// <summary>For each text channel.</summary>
    public int ChatHistorySize { get; set; } = 50;
    public int ChatMaxLength { get; set; } = 500;

    public IEnumerable<LabFeature> SwitchedOff => LabOff
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(name => Enum.TryParse<LabFeature>(name, ignoreCase: true, out var feature)
            ? feature
            : throw new InvalidDataException($"Office:LabOff has '{name}', which doesn't exist."));

    public IReadOnlyList<string> TextChannelNames => field ??= ReadTextChannels();

    public bool IsAdmin(string username) => Admins
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Contains(username, StringComparer.OrdinalIgnoreCase);

    private string[] ReadTextChannels()
    {
        var names = TextChannels.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0 || names.Distinct().Count() < names.Length || names.Any(n => n.Length > LongestTextChannel))
        {
            throw new InvalidDataException(
                $"Office:TextChannels needs different names of up to {LongestTextChannel} characters.");
        }
        return names;
    }
}

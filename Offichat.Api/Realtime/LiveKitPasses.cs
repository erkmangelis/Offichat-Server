using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Api.Realtime;

/// <summary>Where the LiveKit media server is. Voice is off while the URL is empty.</summary>
public sealed class VoiceOptions
{
    public const string Section = "Voice";

    /// <summary>Starts with wss://, or with ws:// for a server on the same computer.</summary>
    public string Url { get; set; } = "";

    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";

    /// <summary>Offices that share a media server need different names.</summary>
    public string Room { get; set; } = "offichat";

    /// <summary>Throws when the settings are half filled in, so that a typo doesn't quietly turn voice off.</summary>
    public bool IsOn()
    {
        string[] settings = [Url, ApiKey, ApiSecret];
        if (settings.All(string.IsNullOrWhiteSpace))
            return false;
        if (settings.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(Room))
            throw new InvalidOperationException("Voice needs Url, ApiKey, ApiSecret and Room. See docs/voice.md.");
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var url) || url.Scheme is not ("ws" or "wss"))
            throw new InvalidOperationException("Voice:Url must start with wss:// or ws://.");
        return true;
    }
}

/// <summary>
/// Signs LiveKit access tokens: a JSON Web Token that names the person, so nobody can pose as someone else.
/// The whole office is one LiveKit room. Who hears whom is decided by <see cref="OfficeWorld"/>, and each
/// speaker's client tells LiveKit to give its sound and pictures only to those people.
/// </summary>
public sealed class LiveKitPasses(VoiceOptions options, TimeProvider time) : IVoicePasses
{
    // Only for getting in. LiveKit keeps people who are connected supplied with new ones.
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(1);

    private static readonly string[] AllowedSources = ["microphone", "camera", "screen_share", "screen_share_audio"];

    // A new one each time this server starts. Everyone gets a new pass then anyway.
    private readonly string _key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public VoicePassMessage Create(int playerId)
    {
        var now = time.GetUtcNow();
        var header = Encode(new { alg = "HS256", typ = "JWT" });
        var claims = Encode(new
        {
            iss = options.ApiKey,
            sub = playerId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            nbf = (now - ClockDifference).ToUnixTimeSeconds(),
            exp = (now + Lifetime).ToUnixTimeSeconds(),
            video = new
            {
                room = options.Room,
                roomJoin = true,
                canSubscribe = true,
                canPublish = true,
                canPublishSources = AllowedSources,
                canPublishData = false,
            },
        });
        var signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.ApiSecret), Encoding.ASCII.GetBytes($"{header}.{claims}"));
        return new VoicePassMessage(options.Url, $"{header}.{claims}.{Base64Url.EncodeToString(signature)}", _key);
    }

    private static string Encode<T>(T value) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value));
}

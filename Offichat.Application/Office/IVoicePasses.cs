using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>Makes passes for the media server. Missing when the server has no voice.</summary>
public interface IVoicePasses
{
    VoicePassMessage Create(int playerId);
}

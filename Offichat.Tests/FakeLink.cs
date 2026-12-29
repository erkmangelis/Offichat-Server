using System.Text.Json;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

/// <summary>Remembers what the office sent to one person.</summary>
internal sealed class FakeLink : IClientLink
{
    public List<ServerMessage> Received { get; } = [];
    public int? ClosedWith { get; private set; }

    public void Send(ReadOnlyMemory<byte> message) =>
        Received.Add(JsonSerializer.Deserialize<ServerMessage>(message.Span, ProtocolJson.Options)!);

    public void Close(int closeCode) => ClosedWith ??= closeCode;

    public IEnumerable<T> All<T>() where T : ServerMessage => Received.OfType<T>();
}

internal sealed class FakeTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
    public override long GetTimestamp() => _now.UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public void Advance(TimeSpan by) => _now += by;
}

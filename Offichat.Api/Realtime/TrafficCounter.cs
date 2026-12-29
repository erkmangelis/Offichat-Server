using Offichat.Application.Protocol;

namespace Offichat.Api.Realtime;

/// <summary>Counts what goes over all WebSockets together since the server started.</summary>
public sealed class TrafficCounter(TimeProvider time)
{
    private readonly long _startedAt = time.GetTimestamp();
    private long _messagesIn;
    private long _messagesOut;
    private long _bytesIn;
    private long _bytesOut;

    public void Received(int bytes)
    {
        Interlocked.Increment(ref _messagesIn);
        Interlocked.Add(ref _bytesIn, bytes);
    }

    public void Sent(int bytes)
    {
        Interlocked.Increment(ref _messagesOut);
        Interlocked.Add(ref _bytesOut, bytes);
    }

    public ServerTraffic Read() => new(
        (long)time.GetElapsedTime(_startedAt).TotalSeconds,
        Interlocked.Read(ref _messagesIn),
        Interlocked.Read(ref _messagesOut),
        Interlocked.Read(ref _bytesIn),
        Interlocked.Read(ref _bytesOut));
}

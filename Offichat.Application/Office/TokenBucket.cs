namespace Offichat.Application.Office;

/// <summary>Allows short bursts up to a capacity while limiting the average rate.</summary>
public sealed class TokenBucket
{
    private readonly double _capacity;
    private readonly double _refillPerSecond;
    private readonly TimeProvider _time;
    private double _tokens;
    private long _updatedAt;

    public TokenBucket(double capacity, double refillPerSecond, TimeProvider time)
    {
        _capacity = capacity;
        _refillPerSecond = refillPerSecond;
        _time = time;
        _tokens = capacity;
        _updatedAt = time.GetTimestamp();
    }

    public bool TryTake(double amount = 1)
    {
        var now = _time.GetTimestamp();
        var elapsed = _time.GetElapsedTime(_updatedAt, now).TotalSeconds;
        _tokens = Math.Min(_capacity, _tokens + elapsed * _refillPerSecond);
        _updatedAt = now;

        if (_tokens < amount)
            return false;
        _tokens -= amount;
        return true;
    }
}

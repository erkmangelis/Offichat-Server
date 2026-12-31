using Offichat.Application.Office;

namespace Offichat.Api.Realtime;

/// <summary>Sends movement ten times a second, moves the games thirty times a second, and looks for idle people every few seconds.</summary>
public sealed class OfficeTicker(OfficeWorld world, TimeProvider time) : BackgroundService
{
    private static readonly TimeSpan MovePeriod = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan GamePeriod = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan IdlePeriod = TimeSpan.FromSeconds(5);

    private const double LongestGameTick = 0.1;

    private long _lastGameTick = time.GetTimestamp();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(
        RepeatAsync(MovePeriod, world.FlushMoves, stoppingToken),
        RepeatAsync(GamePeriod, TickGames, stoppingToken),
        RepeatAsync(IdlePeriod, world.MarkIdleAsAway, stoppingToken));

    private void TickGames()
    {
        // A timer is never exact, and after a hiccup the games shouldn't jump.
        var seconds = time.GetElapsedTime(_lastGameTick).TotalSeconds;
        _lastGameTick = time.GetTimestamp();
        world.TickGames(Math.Min(seconds, LongestGameTick));
    }

    private async Task RepeatAsync(TimeSpan period, Action action, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(period, time);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                action();
        }
        catch (OperationCanceledException)
        {
            // The server is stopping.
        }
    }
}

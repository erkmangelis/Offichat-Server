using Offichat.Application.Office;

namespace Offichat.Api.Realtime;

/// <summary>Sends movement ten times a second and looks for idle people every few seconds.</summary>
public sealed class OfficeTicker(OfficeWorld world, TimeProvider time) : BackgroundService
{
    private static readonly TimeSpan MovePeriod = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan IdlePeriod = TimeSpan.FromSeconds(5);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(
        RepeatAsync(MovePeriod, world.FlushMoves, stoppingToken),
        RepeatAsync(IdlePeriod, world.MarkIdleAsAway, stoppingToken));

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

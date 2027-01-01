using Offichat.Application.Office;

namespace Offichat.Tests;

/// <summary>Checks the map that ships with the server, so that an edit can't wall off a room.</summary>
public class OfficeMapTests
{
    private readonly OfficeMap _map = OfficeMap.Load(Path.Combine(AppContext.BaseDirectory, "Maps", "office.json"));

    [Fact]
    public void Every_zone_and_seat_can_be_reached_from_every_spawn_point()
    {
        foreach (var spawn in _map.Spawns)
        {
            var reachable = Reachable(spawn);
            foreach (var zone in _map.Zones)
                Assert.True(reachable.Any(t => InZone(t, zone)), $"{zone.Id} can't be reached from {spawn}");
            foreach (var seat in _map.Objects.Where(o => _map.ObjectTypes[o.Type].Seat))
                Assert.Contains(new TilePoint(seat.X, seat.Y), reachable);
        }
    }

    [Fact]
    public void People_start_outside_and_walk_to_the_entrance()
    {
        Assert.All(_map.Spawns, s => Assert.True(_map.IsOutside(_map.CenterOf(s).X, _map.CenterOf(s).Y)));
        Assert.True(_map.HasDoor);
        Assert.All(_map.Arrivals!, a => Assert.Equal("entrance", _map.ZoneAt(_map.CenterOf(a).X, _map.CenterOf(a).Y)?.Id));
    }

    [Fact]
    public void Private_rooms_do_not_overlap()
    {
        var privateZones = _map.Zones.Where(z => z.Private).ToList();
        Assert.NotEmpty(privateZones);
        for (var y = 0; y < _map.Height; y++)
        {
            for (var x = 0; x < _map.Width; x++)
                Assert.True(privateZones.Count(z => InZone(new TilePoint(x, y), z)) <= 1);
        }
    }

    [Fact]
    public void Solid_objects_do_not_overlap()
    {
        var taken = new HashSet<TilePoint>();
        foreach (var item in _map.Objects)
        {
            var type = _map.ObjectTypes[item.Type];
            if (!type.Solid && !type.Seat)
                continue;
            for (var y = item.Y; y < item.Y + type.Height; y++)
            {
                for (var x = item.X; x < item.X + type.Width; x++)
                    Assert.True(taken.Add(new TilePoint(x, y)), $"{item.Type} overlaps something at {x},{y}");
            }
        }
    }

    private static bool InZone(TilePoint t, Zone z) =>
        t.X >= z.X && t.X < z.X + z.Width && t.Y >= z.Y && t.Y < z.Y + z.Height;

    private HashSet<TilePoint> Reachable(TilePoint start)
    {
        var seen = new HashSet<TilePoint> { start };
        var queue = new Queue<TilePoint>(seen);
        while (queue.TryDequeue(out var t))
        {
            foreach (var next in new TilePoint[] { new(t.X + 1, t.Y), new(t.X - 1, t.Y), new(t.X, t.Y + 1), new(t.X, t.Y - 1) })
            {
                if (!_map.IsSolidTile(next.X, next.Y) && seen.Add(next))
                    queue.Enqueue(next);
            }
        }
        return seen;
    }
}

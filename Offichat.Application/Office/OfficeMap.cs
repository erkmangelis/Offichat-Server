using System.Text.Json;
using System.Text.Json.Serialization;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>An area of the map, in tiles. What is said in a private zone stays in it. Everyone in the zone
/// <see cref="StageOf"/> hears who stands in this one. Where zones overlap, the first one counts.</summary>
public sealed record Zone(
    string Id, string Name, int X, int Y, int Width, int Height, bool Private, string? StageOf = null);

/// <summary>Where <see cref="Game"/> is set, people near the object can play it.</summary>
public sealed record ObjectType(int Width, int Height, bool Solid, bool Seat = false, GameKind? Game = null);

public sealed record MapObject(string Type, int X, int Y, Facing Facing = Facing.Down);

public sealed record TilePoint(int X, int Y);

/// <summary>
/// The office layout. The server is its only owner: it checks moves against the map and sends the
/// map to clients, so both sides always agree on where the walls are.
/// </summary>
public sealed class OfficeMap
{
    private const char Wall = '#';
    private const char Void = ' ';
    private const string OutsideZone = "outside";

    private readonly bool[] _solid;

    [JsonConstructor]
    public OfficeMap(
        string name,
        int tileSize,
        IReadOnlyList<string> rows,
        IReadOnlyList<Zone> zones,
        IReadOnlyDictionary<string, ObjectType> objectTypes,
        IReadOnlyList<MapObject> objects,
        IReadOnlyList<TilePoint> spawns,
        IReadOnlyList<TilePoint>? arrivals = null)
    {
        Name = name;
        TileSize = tileSize;
        Rows = rows;
        Zones = zones;
        ObjectTypes = objectTypes;
        Objects = objects;
        Spawns = spawns;
        Arrivals = arrivals;

        if (tileSize <= 0 || rows.Count == 0 || rows.Any(r => r.Length != rows[0].Length))
            throw new InvalidDataException("Every map row must have the same length.");
        if (spawns.Count == 0)
            throw new InvalidDataException("The map needs at least one spawn point.");

        Height = rows.Count;
        Width = rows[0].Length;
        _solid = BuildSolidGrid();

        if (spawns.Concat(arrivals ?? []).FirstOrDefault(s => IsSolidTile(s.X, s.Y)) is { } blocked)
            throw new InvalidDataException($"Spawn point {blocked.X},{blocked.Y} is blocked.");
    }

    public string Name { get; }
    public int TileSize { get; }
    public IReadOnlyList<string> Rows { get; }
    public IReadOnlyList<Zone> Zones { get; }
    public IReadOnlyDictionary<string, ObjectType> ObjectTypes { get; }
    public IReadOnlyList<MapObject> Objects { get; }
    /// <summary>Where people appear. With <see cref="Arrivals"/> this is outside, in front of the door.</summary>
    public IReadOnlyList<TilePoint> Spawns { get; }
    /// <summary>Where new people walk to after coming in through the door. Null for a map without a door.</summary>
    public IReadOnlyList<TilePoint>? Arrivals { get; }

    [JsonIgnore] public int Width { get; }
    [JsonIgnore] public int Height { get; }
    [JsonIgnore] public bool HasDoor => Arrivals is { Count: > 0 };

    public static OfficeMap Load(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<OfficeMap>(stream, ProtocolJson.Options)
            ?? throw new InvalidDataException($"{path} is empty.");
    }

    public bool IsSolidTile(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height || _solid[y * Width + x];

    public bool IsSolidAt(float x, float y) =>
        IsSolidTile((int)MathF.Floor(x / TileSize), (int)MathF.Floor(y / TileSize));

    /// <summary>True when the straight line between two points crosses no wall or furniture.</summary>
    public bool IsClearPath(float fromX, float fromY, float toX, float toY)
    {
        var distance = Distance(fromX, fromY, toX, toY);
        var steps = Math.Max(1, (int)MathF.Ceiling(distance / (TileSize / 4f)));
        for (var i = 1; i <= steps; i++)
        {
            var t = (float)i / steps;
            if (IsSolidAt(fromX + (toX - fromX) * t, fromY + (toY - fromY) * t))
                return false;
        }
        return true;
    }

    public Zone? ZoneAt(float x, float y)
    {
        var tileX = (int)MathF.Floor(x / TileSize);
        var tileY = (int)MathF.Floor(y / TileSize);
        return Zones.FirstOrDefault(z =>
            tileX >= z.X && tileX < z.X + z.Width && tileY >= z.Y && tileY < z.Y + z.Height);
    }

    public bool IsOutside(float x, float y) => ZoneAt(x, y)?.Id == OutsideZone;

    public TilePoint TileAt(float x, float y) =>
        new((int)MathF.Floor(x / TileSize), (int)MathF.Floor(y / TileSize));

    public (float X, float Y) CenterOf(TilePoint tile) =>
        ((tile.X + 0.5f) * TileSize, (tile.Y + 0.5f) * TileSize);

    public bool IsSeatAt(float x, float y)
    {
        var tileX = (int)MathF.Floor(x / TileSize);
        var tileY = (int)MathF.Floor(y / TileSize);
        return Objects.Any(o => ObjectTypes[o.Type] is { Seat: true } type
            && tileX >= o.X && tileX < o.X + type.Width
            && tileY >= o.Y && tileY < o.Y + type.Height);
    }

    public static float Distance(float x1, float y1, float x2, float y2) =>
        MathF.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));

    private bool[] BuildSolidGrid()
    {
        var solid = new bool[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
                solid[y * Width + x] = Rows[y][x] is Wall or Void;
        }

        foreach (var item in Objects)
        {
            if (!ObjectTypes.TryGetValue(item.Type, out var type))
                throw new InvalidDataException($"Unknown object type '{item.Type}'.");
            if (item.X < 0 || item.Y < 0 || item.X + type.Width > Width || item.Y + type.Height > Height)
                throw new InvalidDataException($"Object '{item.Type}' at {item.X},{item.Y} is outside the map.");
            if (!type.Solid)
                continue;
            for (var y = item.Y; y < item.Y + type.Height; y++)
            {
                for (var x = item.X; x < item.X + type.Width; x++)
                    solid[y * Width + x] = true;
            }
        }
        return solid;
    }
}

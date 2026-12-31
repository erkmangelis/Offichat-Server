using Offichat.Application.Games;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>The game tables. Someone who opens one watches it, and may take a seat if one is free.</summary>
public sealed partial class OfficeWorld
{
    // In tiles, from the middle of the table.
    private const float TableReach = 3.5f;

    /// <summary>Whoever is "it" walks this much faster, or they would never catch anyone.</summary>
    public const float ItSpeed = 1.2f;

    private readonly IReadOnlyList<GameTable> _tables = FindTables(map);

    /// <summary>The table is the index of the object on the map.</summary>
    public void OpenTable(int playerId, IClientLink link, int table)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant)
                || _tables.FirstOrDefault(t => t.Id == table) is not { } opened
                || !IsNear(occupant, opened))
                return;
            Touch(occupant);
            if (occupant.Table != opened)
                CloseTable(occupant);
            occupant.Table = opened;
            Send(occupant, new GameMessage(opened.Id, opened.Game.ViewFor(playerId)));
            foreach (var happened in opened.Game.Replay())
                Send(occupant, new GameEventMessage(opened.Id, happened));
        }
    }

    public void CloseTable(int playerId, IClientLink link)
    {
        lock (_lock)
        {
            if (TryGet(playerId, link, out var occupant))
                CloseTable(occupant);
        }
    }

    /// <summary>Sitting down, standing up, starting, or something that only that game knows.</summary>
    public void PlayGame(int playerId, IClientLink link, GameActionMessage action)
    {
        lock (_lock)
        {
            if (!TryGet(playerId, link, out var occupant) || occupant.Table is not { } table)
                return;
            Touch(occupant);
            var changed = action.Action switch
            {
                GameAction.Sit => table.Game.Sit(playerId, occupant.Profile.DisplayName),
                GameAction.StandUp => table.Game.StandUp(playerId),
                GameAction.Start => table.Game.Start(playerId),
                _ => table.Game.Play(playerId, action),
            };
            Show(table, changed);
        }
    }

    /// <summary>Call often: games with a clock or a ball move in here.</summary>
    public void TickGames(double seconds)
    {
        lock (_lock)
        {
            foreach (var table in _tables)
            {
                if (table.Game.Phase == GamePhase.Playing)
                    Show(table, table.Game.Tick(seconds, WhereIs));
            }
        }
    }

    private (float X, float Y)? WhereIs(int playerId) =>
        _occupants.TryGetValue(playerId, out var occupant) ? (occupant.X, occupant.Y) : null;

    private static List<GameTable> FindTables(OfficeMap map)
    {
        var tables = new List<GameTable>();
        for (var i = 0; i < map.Objects.Count; i++)
        {
            var item = map.Objects[i];
            var type = map.ObjectTypes[item.Type];
            if (type.Game is { } kind && Game.Create(kind, Random.Shared) is { } game)
            {
                tables.Add(new GameTable(
                    i,
                    game,
                    (item.X + (type.Width / 2f)) * map.TileSize,
                    (item.Y + (type.Height / 2f)) * map.TileSize));
            }
        }
        return tables;
    }

    private bool IsNear(Occupant occupant, GameTable table) =>
        OfficeMap.Distance(occupant.X, occupant.Y, table.X, table.Y) <= TableReach * map.TileSize;

    /// <summary>Sends what happened, and the whole game when it changed, to everyone at the table.</summary>
    private void Show(GameTable table, bool changed)
    {
        var events = table.Game.TakeEvents().Select(e => ProtocolJson.Serialize(new GameEventMessage(table.Id, e))).ToList();
        foreach (var viewer in _occupants.Values.Where(o => o.Table == table))
        {
            foreach (var bytes in events)
                viewer.Link.Send(bytes);
            if (changed)
                Send(viewer, new GameMessage(table.Id, table.Game.ViewFor(viewer.Profile.PlayerId)));
        }
        if (changed)
            Mark(table);
    }

    private void Mark(GameTable table)
    {
        if (table.Marked == table.Game.Marked)
            return;
        foreach (var id in new[] { table.Marked, table.Game.Marked })
        {
            if (id is not { } marked || !_occupants.TryGetValue(marked, out var occupant))
                continue;
            occupant.IsIt = marked == table.Game.Marked;
            occupant.MoveBudget = NewMoveBudget(occupant.IsIt ? ItSpeed : 1);
            Broadcast(new PlayerUpdatedMessage(occupant.State));
        }
        table.Marked = table.Game.Marked;
    }

    /// <summary>Whoever walks away gives up their seat, except in games that go through the whole office.</summary>
    private void CloseTablesLeftBehind()
    {
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.Table is not { } table || IsNear(occupant, table))
                continue;
            if (table.Game is { Roams: true, Phase: not GamePhase.Waiting } && table.Game.HasPlayer(occupant.Profile.PlayerId))
                continue;
            CloseTable(occupant);
        }
    }

    private void CloseTable(Occupant occupant)
    {
        if (occupant.Table is not { } table)
            return;
        occupant.Table = null;
        Send(occupant, new GameClosedMessage(table.Id));
        if (table.Game.StandUp(occupant.Profile.PlayerId))
            Show(table, changed: true);
    }

    private sealed record GameTable(int Id, Game Game, float X, float Y)
    {
        /// <summary>Whom the office sees as <see cref="Game.Marked"/> right now.</summary>
        public int? Marked { get; set; }
    }
}

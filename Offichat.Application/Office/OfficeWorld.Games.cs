using Offichat.Application.Games;
using Offichat.Application.Protocol;

namespace Offichat.Application.Office;

/// <summary>The game tables. Someone who opens one watches it, and may take a seat if one is free.</summary>
public sealed partial class OfficeWorld
{
    // In tiles, from the middle of the table.
    private const float TableReach = 3.5f;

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
            if (changed)
                ShowTable(table);
        }
    }

    private static List<GameTable> FindTables(OfficeMap map)
    {
        var tables = new List<GameTable>();
        for (var i = 0; i < map.Objects.Count; i++)
        {
            var item = map.Objects[i];
            var type = map.ObjectTypes[item.Type];
            if (type.Game is { } kind)
            {
                tables.Add(new GameTable(
                    i,
                    Game.Create(kind),
                    (item.X + (type.Width / 2f)) * map.TileSize,
                    (item.Y + (type.Height / 2f)) * map.TileSize));
            }
        }
        return tables;
    }

    private bool IsNear(Occupant occupant, GameTable table) =>
        OfficeMap.Distance(occupant.X, occupant.Y, table.X, table.Y) <= TableReach * map.TileSize;

    private void ShowTable(GameTable table)
    {
        foreach (var viewer in _occupants.Values.Where(o => o.Table == table))
            Send(viewer, new GameMessage(table.Id, table.Game.ViewFor(viewer.Profile.PlayerId)));
    }

    /// <summary>Whoever walks away gives up their seat, except in games that go through the whole office.</summary>
    private void CloseTablesLeftBehind()
    {
        foreach (var occupant in _occupants.Values)
        {
            if (occupant.Table is not { } table || IsNear(occupant, table))
                continue;
            if (table.Game is { Roams: true, Phase: GamePhase.Playing } && table.Game.HasPlayer(occupant.Profile.PlayerId))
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
            ShowTable(table);
    }

    private sealed record GameTable(int Id, Game Game, float X, float Y);
}

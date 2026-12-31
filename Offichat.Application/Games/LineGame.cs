using Offichat.Application.Protocol;

namespace Offichat.Application.Games;

/// <summary>Two people take turns and whoever gets enough in a row wins: tic-tac-toe and connect four.</summary>
public sealed class LineGame(GameKind kind, int columns, int rows, int inARow, bool falls) : Game(kind, 2, 2)
{
    private const char Empty = '.';
    private static readonly (int X, int Y)[] Directions = [(1, 0), (0, 1), (1, 1), (1, -1)];

    /// <summary>The first player is 0 and the second is 1, row after row.</summary>
    private readonly char[] _cells = [.. Enumerable.Repeat(Empty, columns * rows)];
    private int _turn;
    private int? _winner;
    private int[]? _line;

    public override bool Play(int id, GameActionMessage action)
    {
        if (Phase != GamePhase.Playing || Players[_turn].Id != id || action.Cell is not { } cell)
            return false;
        if (cell < 0 || cell >= _cells.Length)
            return false;
        if (falls)
            cell = LowestFree(cell % columns);
        if (cell < 0 || _cells[cell] != Empty)
            return false;

        _cells[cell] = (char)('0' + _turn);
        _line = FindLine(cell);
        if (_line is not null)
        {
            _winner = id;
            AddScore(id, 1);
        }
        if (_line is not null || !_cells.Contains(Empty))
            Phase = GamePhase.Over;
        _turn = 1 - _turn;
        return true;
    }

    public override GameView ViewFor(int id) => base.ViewFor(id) with
    {
        Columns = columns,
        Board = new string(_cells),
        Turn = Phase == GamePhase.Playing ? Players[_turn].Id : null,
        Winner = _winner,
        Line = _line,
    };

    protected override void OnStart() => Clear();

    protected override void Reset()
    {
        base.Reset();
        Clear();
    }

    private void Clear()
    {
        Array.Fill(_cells, Empty);
        _turn = 0;
        _winner = null;
        _line = null;
    }

    /// <summary>Returns -1 when the column is full.</summary>
    private int LowestFree(int column)
    {
        for (var y = rows - 1; y >= 0; y--)
        {
            if (_cells[(y * columns) + column] == Empty)
                return (y * columns) + column;
        }
        return -1;
    }

    /// <summary>Returns the cells of a finished line through this cell, or null.</summary>
    private int[]? FindLine(int cell)
    {
        foreach (var (stepX, stepY) in Directions)
        {
            var line = new List<int>();
            for (var i = 1 - inARow; i < inARow; i++)
            {
                var x = (cell % columns) + (i * stepX);
                var y = (cell / columns) + (i * stepY);
                if (x >= 0 && x < columns && y >= 0 && y < rows && _cells[(y * columns) + x] == _cells[cell])
                    line.Add((y * columns) + x);
                else if (i < 0)
                    line.Clear();
                else
                    break;
            }
            if (line.Count >= inARow)
                return [.. line];
        }
        return null;
    }
}

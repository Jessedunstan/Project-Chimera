using System;

namespace Chimera.Core.Macro.Settlements;

/// <summary>
/// Follows one elf by its stable id (not by its index, which moves when another elf dies) and records the stair cells
/// of each of its trips down or up the stair. Zero allocation after construction.
/// </summary>
public sealed class ElvenStairTripTracker
{
    private readonly ElvenCanopySettlement _settlement;
    private readonly int[] _cells = new int[ElvenCanopySettlement.MaxStairSteps];
    private readonly int[] _lastCells = new int[ElvenCanopySettlement.MaxStairSteps];
    private int _count;

    public ElvenStairTripTracker(ElvenCanopySettlement settlement)
    {
        _settlement = settlement ?? throw new ArgumentNullException(nameof(settlement));
    }

    /// <summary>Stable id of the followed elf, or -1.</summary>
    public int TrackedElfId { get; private set; } = -1;

    /// <summary>Completed trips of the followed elves.</summary>
    public int TripCount { get; private set; }

    public int LastTripElfId { get; private set; } = -1;
    public bool LastTripWentDown { get; private set; }
    public int LastTripCellCount { get; private set; }

    /// <summary>Stair cells of the last completed trip, in walking order.</summary>
    public ReadOnlySpan<int> LastTripCells => _lastCells.AsSpan(0, LastTripCellCount);

    /// <summary>Call once per simulation tick. Returns true when the followed elf completed a trip in this tick.</summary>
    public bool Step(ElvenSettlementEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        int top = _settlement.StairStepCount - 1;
        if (TrackedElfId < 0)
        {
            // Follow the first elf that steps onto the top cell on its way down.
            for (int e = 0; e < engine.Population; e++)
            {
                if (engine.GetElfStairCell(e) == top && engine.GetElfNode(e) != _settlement.StairGroundNode)
                {
                    TrackedElfId = engine.GetElfId(e);
                    _count = 0;
                    _cells[_count++] = top;
                    break;
                }
            }
            return false;
        }

        int index = engine.FindElfIndex(TrackedElfId);
        if (index < 0)
        {
            // The followed elf died. Follow the next one.
            TrackedElfId = -1;
            _count = 0;
            return false;
        }

        int cell = engine.GetElfStairCell(index);
        if (cell >= 0)
        {
            if ((_count == 0 || _cells[_count - 1] != cell) && _count < _cells.Length)
            {
                _cells[_count++] = cell;
            }
            return false;
        }

        if (_count == 0)
        {
            return false;
        }

        Array.Copy(_cells, _lastCells, _count);
        LastTripCellCount = _count;
        LastTripElfId = TrackedElfId;
        LastTripWentDown = engine.GetElfNode(index) == _settlement.StairGroundNode;
        TripCount++;
        _count = 0;
        return true;
    }
}

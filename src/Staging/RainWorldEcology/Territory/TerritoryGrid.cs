using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.RainWorldEcology.Territory;

/// <summary>
/// Flat spatial territorial grid tracking creature scent deposits, territory bounds,
/// and scent decay across 3D voxel space with zero heap allocations during simulation ticks.
/// </summary>
public sealed class TerritoryGrid
{
    private readonly int _sizeX;
    private readonly int _sizeY;
    private readonly int _sizeZ;
    private readonly TerritoryCell[] _cells;

    public int SizeX => _sizeX;
    public int SizeY => _sizeY;
    public int SizeZ => _sizeZ;

    public TerritoryGrid(int sizeX = 64, int sizeY = 32, int sizeZ = 64)
    {
        _sizeX = sizeX;
        _sizeY = sizeY;
        _sizeZ = sizeZ;
        _cells = new TerritoryCell[sizeX * sizeY * sizeZ];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetIndex(int x, int y, int z)
    {
        if ((uint)x >= (uint)_sizeX || (uint)y >= (uint)_sizeY || (uint)z >= (uint)_sizeZ)
        {
            return -1;
        }
        return (y * _sizeZ + z) * _sizeX + x;
    }

    /// <summary>
    /// Deposits or strengthens creature territorial scent at coordinates (x, y, z).
    /// </summary>
    public void DepositScent(int x, int y, int z, ulong entityId, float strength, ulong currentTick)
    {
        int index = GetIndex(x, y, z);
        if (index < 0) return;

        ref var cell = ref _cells[index];
        if (cell.OwnerEntityId == entityId)
        {
            float updated = Math.Clamp(cell.ScentStrength + strength, 0.0f, 1.0f);
            cell = new TerritoryCell(entityId, updated, currentTick);
        }
        else
        {
            // Rival deposit: if new strength exceeds current scent, take over
            if (strength > cell.ScentStrength)
            {
                cell = new TerritoryCell(entityId, Math.Clamp(strength - cell.ScentStrength, 0.0f, 1.0f), currentTick);
            }
            else
            {
                cell = new TerritoryCell(cell.OwnerEntityId, cell.ScentStrength - strength, cell.LastMarkedTick);
            }
        }
    }

    /// <summary>
    /// Queries the scent and owner at coordinates (x, y, z).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetScent(int x, int y, int z, out ulong ownerEntityId, out float scentStrength)
    {
        int index = GetIndex(x, y, z);
        if (index < 0)
        {
            ownerEntityId = 0;
            scentStrength = 0.0f;
            return false;
        }

        var cell = _cells[index];
        ownerEntityId = cell.OwnerEntityId;
        scentStrength = cell.ScentStrength;
        return scentStrength > 0.01f;
    }

    /// <summary>
    /// Decays territorial scent across all active cells over discrete time.
    /// </summary>
    public void StepDecay(ulong currentTick, float decayRatePerSecond = 0.005f)
    {
        for (int i = 0; i < _cells.Length; i++)
        {
            ref var cell = ref _cells[i];
            if (cell.ScentStrength <= 0.001f) continue;

            ulong elapsedTicks = currentTick > cell.LastMarkedTick ? currentTick - cell.LastMarkedTick : 0;
            float elapsedSeconds = elapsedTicks / 60.0f;

            if (elapsedSeconds > 1.0f)
            {
                float decay = MathF.Exp(-decayRatePerSecond * elapsedSeconds);
                float newStrength = cell.ScentStrength * decay;

                cell = newStrength > 0.01f
                    ? new TerritoryCell(cell.OwnerEntityId, newStrength, currentTick)
                    : default;
            }
        }
    }
}

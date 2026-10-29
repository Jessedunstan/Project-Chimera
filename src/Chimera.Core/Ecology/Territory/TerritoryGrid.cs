using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Ecology.Territory;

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
    /// Deposits organic blood scent from severed tissue or open arterial wounds,
    /// diffusing radially across neighboring cells to attract carnivores and scavengers.
    /// </summary>
    public void DepositBloodScent(int centerX, int centerY, int centerZ, ulong sourceEntityId, float bloodVolumeMl, ulong currentTick, int radius = 2)
    {
        if (bloodVolumeMl <= 0.001f) return;

        float baseStrength = Math.Clamp(bloodVolumeMl * 0.05f, 0.05f, 1.0f);
        int rad = Math.Clamp(radius, 1, 3);

        for (int dy = -rad; dy <= rad; dy++)
        {
            int py = centerY + dy;
            if ((uint)py >= (uint)_sizeY) continue;

            for (int dz = -rad; dz <= rad; dz++)
            {
                int pz = centerZ + dz;
                if ((uint)pz >= (uint)_sizeZ) continue;

                for (int dx = -rad; dx <= rad; dx++)
                {
                    int px = centerX + dx;
                    if ((uint)px >= (uint)_sizeX) continue;

                    float distSq = dx * dx + dy * dy + dz * dz;
                    float dist = MathF.Sqrt(distSq);
                    if (dist > rad) continue;

                    float falloff = 1.0f - (dist / (rad + 0.5f));
                    float depositStrength = baseStrength * falloff;

                    DepositScent(px, py, pz, sourceEntityId, depositStrength, currentTick);
                }
            }
        }
    }

    /// <summary>
    /// Evaluates the 3D scent concentration gradient vector at (x, y, z).
    /// Returns true if a perceptible scent gradient exists pointing towards blood/prey.
    /// </summary>
    public bool EvaluateScentGradient(int x, int y, int z, out System.Numerics.Vector3 gradient)
    {
        float sX1 = 0f, sX2 = 0f, sY1 = 0f, sY2 = 0f, sZ1 = 0f, sZ2 = 0f;

        if (x > 0) TryGetScent(x - 1, y, z, out _, out sX1);
        if (x < _sizeX - 1) TryGetScent(x + 1, y, z, out _, out sX2);

        if (y > 0) TryGetScent(x, y - 1, z, out _, out sY1);
        if (y < _sizeY - 1) TryGetScent(x, y + 1, z, out _, out sY2);

        if (z > 0) TryGetScent(x, y, z - 1, out _, out sZ1);
        if (z < _sizeZ - 1) TryGetScent(x, y, z + 1, out _, out sZ2);

        gradient = new System.Numerics.Vector3(
            (sX2 - sX1) * 0.5f,
            (sY2 - sY1) * 0.5f,
            (sZ2 - sZ1) * 0.5f);

        return gradient.LengthSquared() > 1e-4f;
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

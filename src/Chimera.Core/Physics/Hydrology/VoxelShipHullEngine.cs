using System;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics.Hydrology;

/// <summary>
/// Pure C# 60Hz 0-allocation destructible voxel ship hull &amp; buoyancy/flooding engine.
/// Computes hull mass m = sum(V_i * rho_i), 4-point wave pitch/roll/heave from SpectralOceanField,
/// and waterline breach flooding.
/// </summary>
public sealed class VoxelShipHullEngine
{
    public const int SizeX = 7;
    public const int SizeY = 5;
    public const int SizeZ = 13;
    public const float CellSizeMeters = 0.75f;

    private readonly MaterialId[] _cells = new MaterialId[SizeX * SizeY * SizeZ];
    private int _intactCellCount;
    private int _breachedWaterlineCount;
    private float _hullMassKg;
    private float _floodWaterKg;

    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }
    public float VelY { get; private set; }
    public float PitchRad { get; private set; }
    public float RollRad { get; private set; }
    public bool IsDirty { get; private set; } = true;

    public float HullMassKg => _hullMassKg;
    public float FloodWaterKg => _floodWaterKg;
    public int IntactCellCount => _intactCellCount;
    public int BreachedWaterlineCount => _breachedWaterlineCount;
    public bool IsSinking => _floodWaterKg > _hullMassKg * 0.65f || _intactCellCount < 20;

    public VoxelShipHullEngine(float startX, float startY, float startZ)
    {
        PosX = startX;
        PosY = startY;
        PosZ = startZ;
        BuildDefaultOakHull();
    }

    public MaterialId GetCell(int x, int y, int z)
    {
        if ((uint)x >= SizeX || (uint)y >= SizeY || (uint)z >= SizeZ) return MaterialId.None;
        return _cells[(y * SizeZ + z) * SizeX + x];
    }

    public void SetCell(int x, int y, int z, MaterialId mat)
    {
        if ((uint)x >= SizeX || (uint)y >= SizeY || (uint)z >= SizeZ) return;
        _cells[(y * SizeZ + z) * SizeX + x] = mat;
        IsDirty = true;
    }

    public void ClearDirty() => IsDirty = false;

    public void BuildDefaultOakHull()
    {
        Array.Fill(_cells, MaterialId.None);
        _floodWaterKg = 0.0f;

        for (int z = 0; z < SizeZ; z++)
        {
            // Tapered bow (z = 0..2) and stern (z = 11..12)
            int halfW = (z <= 1 || z >= 11) ? 1 : (z == 2 || z == 10 ? 2 : 3);
            int cx = SizeX / 2;

            for (int x = cx - halfW; x <= cx + halfW; x++)
            {
                // Keel (y = 0)
                _cells[(0 * SizeZ + z) * SizeX + x] = MaterialId.WoodOak;

                // Lower & upper hull sides (y = 1..2)
                bool isSide = (x == cx - halfW || x == cx + halfW || z == 0 || z == SizeZ - 1);
                if (isSide)
                {
                    _cells[(1 * SizeZ + z) * SizeX + x] = MaterialId.WoodOak;
                    _cells[(2 * SizeZ + z) * SizeX + x] = MaterialId.WoodOak;
                }
            }
        }

        // Central Pine mast (y = 1..4)
        int mx = SizeX / 2;
        int mz = SizeZ / 2;
        for (int y = 1; y < SizeY; y++)
        {
            _cells[(y * SizeZ + mz) * SizeX + mx] = MaterialId.WoodPine;
        }

        RecomputeMassProperties();
        IsDirty = true;
    }

    public void RecomputeMassProperties()
    {
        float cellVol = CellSizeMeters * CellSizeMeters * CellSizeMeters;
        float mass = 0.0f;
        int intact = 0;
        int breached = 0;

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    var mat = GetCell(x, y, z);
                    if (mat != MaterialId.None)
                    {
                        intact++;
                        var props = MaterialRegistry.GetProperties(mat);
                        mass += cellVol * MathF.Max(150.0f, props.SolidDensity);
                    }
                    else if (y == 1 && (x == 0 || x == SizeX - 1) && z >= 3 && z <= 9)
                    {
                        breached++;
                    }
                }
            }
        }

        _hullMassKg = MathF.Max(100.0f, mass);
        _intactCellCount = intact;
        _breachedWaterlineCount = breached;
    }

    /// <summary>
    /// Punches a physical voxel hole in the hull; breaches at waterline (y &lt;= 1) admit seawater.
    /// </summary>
    public int ApplyCannonBreach(int centerX, int centerY, int centerZ, int radiusCells = 1)
    {
        int destroyed = 0;
        int r2 = radiusCells * radiusCells;
        for (int dy = -radiusCells; dy <= radiusCells; dy++)
        {
            for (int dz = -radiusCells; dz <= radiusCells; dz++)
            {
                for (int dx = -radiusCells; dx <= radiusCells; dx++)
                {
                    if (dx * dx + dy * dy + dz * dz > r2) continue;
                    int x = centerX + dx;
                    int y = centerY + dy;
                    int z = centerZ + dz;
                    if (GetCell(x, y, z) != MaterialId.None)
                    {
                        SetCell(x, y, z, MaterialId.None);
                        destroyed++;
                    }
                }
            }
        }

        if (destroyed > 0)
        {
            RecomputeMassProperties();
        }
        return destroyed;
    }

    /// <summary>
    /// 60Hz 0-allocation wave coupling &amp; flooding step.
    /// </summary>
    public void Step(
        float dt,
        float seaLevelY,
        double timeSeconds,
        float windSpeedMs,
        float windDirX,
        float windDirZ,
        float waterDepthMeters,
        float openFetchMeters)
    {
        float halfLen = (SizeZ * CellSizeMeters) * 0.42f;
        float halfBeam = (SizeX * CellSizeMeters) * 0.42f;

        var sBow = SpectralOceanField.EvaluateSurface(PosX, PosZ - halfLen, timeSeconds, windSpeedMs, windDirX, windDirZ, waterDepthMeters, openFetchMeters);
        var sStern = SpectralOceanField.EvaluateSurface(PosX, PosZ + halfLen, timeSeconds, windSpeedMs, windDirX, windDirZ, waterDepthMeters, openFetchMeters);
        var sPort = SpectralOceanField.EvaluateSurface(PosX - halfBeam, PosZ, timeSeconds, windSpeedMs, windDirX, windDirZ, waterDepthMeters, openFetchMeters);
        var sStbd = SpectralOceanField.EvaluateSurface(PosX + halfBeam, PosZ, timeSeconds, windSpeedMs, windDirX, windDirZ, waterDepthMeters, openFetchMeters);

        float avgWaveY = seaLevelY + 0.25f * (sBow.HeightOffsetMeters + sStern.HeightOffsetMeters + sPort.HeightOffsetMeters + sStbd.HeightOffsetMeters);
        float avgOrbitalVy = 0.25f * (sBow.OrbitalVelY + sStern.OrbitalVelY + sPort.OrbitalVelY + sStbd.OrbitalVelY);

        // Torricelli orifice flooding through breached waterline cells: Q = Cd * A * sqrt(2 * g * h) * rho
        if (_breachedWaterlineCount > 0)
        {
            const float dischargeCoeff = 0.62f;
            float cellAreaM2 = CellSizeMeters * CellSizeMeters;
            float headMeters = 0.85f;
            float inflowKgPerCellPerSec = dischargeCoeff * cellAreaM2 * MathF.Sqrt(2.0f * SpectralOceanField.GravityMs2 * headMeters) * SpectralOceanField.SeawaterDensityKgM3;
            _floodWaterKg = MathF.Min(_hullMassKg * 2.5f, _floodWaterKg + _breachedWaterlineCount * inflowKgPerCellPerSec * dt);
        }

        float totalMass = _hullMassKg + _floodWaterKg;
        // Max displaced volume of intact hull envelope (~14.5 m^3)
        float maxDisplacedVol = MathF.Max(1.0f, _intactCellCount * 0.24f);
        float submergence = Math.Clamp((avgWaveY - PosY + 0.85f) / 1.8f, 0.0f, 1.0f);

        float accelY = SpectralOceanField.ComputeVerticalBuoyancyAcceleration(
            maxDisplacedVol * submergence,
            totalMass,
            avgOrbitalVy,
            VelY,
            verticalDragCoeff: 2.8f);

        VelY += accelY * dt;
        PosY += VelY * dt;

        // Target pitch & roll from wave slope + flooding list
        float targetPitch = MathF.Atan2(sBow.HeightOffsetMeters - sStern.HeightOffsetMeters, halfLen * 2.0f);
        float listRoll = (_breachedWaterlineCount > 0 ? 0.22f * MathF.Min(1.0f, _floodWaterKg / _hullMassKg) : 0.0f);
        float targetRoll = MathF.Atan2(sPort.HeightOffsetMeters - sStbd.HeightOffsetMeters, halfBeam * 2.0f) + listRoll;

        float blend = Math.Clamp(dt * 4.5f, 0.0f, 1.0f);
        PitchRad += (targetPitch - PitchRad) * blend;
        RollRad += (targetRoll - RollRad) * blend;
    }
}

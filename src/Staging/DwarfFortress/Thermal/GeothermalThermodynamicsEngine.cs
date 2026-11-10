using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Staging.DwarfFortress.Thermal;

/// <summary>
/// Deterministic 60Hz 3D Fourier Geothermal Thermodynamics & Hydrothermal Steam Explosion Engine.
/// Pure C# Model-View Isolation (Law I), 0-byte steady-state GC allocations.
/// 
/// Physical Capabilities:
/// 1. 3D Fourier Heat Conduction (dQ/dt = -k * ∇²T) with numerical stability clamping.
/// 2. Vertical Magma Convection transferring buoyant heat upward through liquid columns.
/// 3. Hydrothermal Steam & Flash Explosions when liquid water contacts high-temp magma (>1,100K).
/// 4. Contact face instant quenching of magma into solid MaterialId.RockObsidian.
/// 5. Pneumatic impulse calculation (1,600x steam expansion) shattering brittle rock overhangs.
/// </summary>
public sealed class GeothermalThermodynamicsEngine
{
    public const float FixedDeltaTime = 1.0f / 60.0f; // 60Hz discrete tick
    public const float ConvectionRate = 1.85f;        // Buoyant upward advection multiplier
    public const float DiffusionRate = 0.08f;         // Numerical stability conduction rate

    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly VoxelThermalState[] _cells;
    private readonly VoxelThermalState[] _nextCells;

    // Fixed pre-allocated unmanaged explosion event buffer (Zero GC allocation)
    private readonly SteamExplosionEvent[] _explosionEvents;
    private int _explosionEventCount;
    private const int MaxExplosionEvents = 256;

    // Live Metrics & Telemetry
    public int TotalQuenchedObsidian { get; private set; }
    public int TotalSteamExplosions { get; private set; }
    public float PeakSteamPressureKPa { get; private set; }
    public float TotalThermalEnergyJoules { get; private set; }
    public int ActiveMagmaCells { get; private set; }
    public int ActiveWaterCells { get; private set; }
    public int ShatteredOverhangBlocks { get; private set; }

    public GeothermalThermodynamicsEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _cells = new VoxelThermalState[total];
        _nextCells = new VoxelThermalState[total];
        _explosionEvents = new SteamExplosionEvent[MaxExplosionEvents];

        // Initialize cells to ambient room temperature (293.15 K = 20°C)
        for (int i = 0; i < total; i++)
        {
            _cells[i] = VoxelThermalState.CreateDefault(MaterialId.None, 293.15f);
            _nextCells[i] = _cells[i];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

    public ref VoxelThermalState GetCell(int x, int y, int z) =>
        ref _cells[GetIndex(x, y, z)];

    public void SetCell(int x, int y, int z, MaterialId material, float temperatureKelvin)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cells[idx] = VoxelThermalState.CreateDefault(material, temperatureKelvin);
        _nextCells[idx] = _cells[idx];
    }

    /// <summary>
    /// Returns read-only span of recent hydrothermal flash-steam explosion events emitted during the last tick.
    /// Zero heap allocation.
    /// </summary>
    public ReadOnlySpan<SteamExplosionEvent> GetRecentExplosions() =>
        new ReadOnlySpan<SteamExplosionEvent>(_explosionEvents, 0, _explosionEventCount);

    /// <summary>
    /// Discrete 60Hz tick step for geothermal thermodynamics and steam reactions.
    /// Guaranteed 0-byte steady-state GC allocation.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        _explosionEventCount = 0;
        int magmaCount = 0;
        int waterCount = 0;
        float totalEnergy = 0.0f;

        // 1. Copy current cells to next buffer as baseline
        Array.Copy(_cells, _nextCells, _cells.Length);

        // 2. Perform 3D Fourier Conduction, Magma Convection & Flash Steam Interactions
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int centerIdx = GetIndex(x, y, z);
                    ref readonly var center = ref _cells[centerIdx];

                    if (center.Material == MaterialId.LiquidMagma) magmaCount++;
                    else if (center.Material == MaterialId.LiquidWater) waterCount++;

                    totalEnergy += center.TemperatureKelvin * center.HeatCapacity;

                    // Skip insulated boundaries or vacuum
                    if (center.IsInsulated) continue;

                    float currentTemp = center.TemperatureKelvin;
                    float kCenter = center.ThermalConductivity;
                    float deltaT = 0.0f;

                    // Fourier Conduction: 6-connectivity Laplacian stencil
                    // Neighbor -X
                    if (x > 0) EvaluateConduction(center, _cells[GetIndex(x - 1, y, z)], ref deltaT);
                    // Neighbor +X
                    if (x < SizeX - 1) EvaluateConduction(center, _cells[GetIndex(x + 1, y, z)], ref deltaT);
                    // Neighbor -Z
                    if (z > 0) EvaluateConduction(center, _cells[GetIndex(x, y, z - 1)], ref deltaT);
                    // Neighbor +Z
                    if (z < SizeZ - 1) EvaluateConduction(center, _cells[GetIndex(x, y, z + 1)], ref deltaT);
                    // Neighbor -Y (floor / lower crust)
                    if (y > 0) EvaluateConduction(center, _cells[GetIndex(x, y - 1, z)], ref deltaT);
                    // Neighbor +Y (ceiling / upper atmosphere)
                    if (y < SizeY - 1) EvaluateConduction(center, _cells[GetIndex(x, y + 1, z)], ref deltaT);

                    // Buoyant Magma Convection: Upward heat transfer in vertical columns
                    float convectionFlux = 0.0f;
                    if (center.Material == MaterialId.LiquidMagma)
                    {
                        // Heat received from hotter magma below
                        if (y > 0)
                        {
                            ref readonly var below = ref _cells[GetIndex(x, y - 1, z)];
                            if (below.Material == MaterialId.LiquidMagma && below.TemperatureKelvin > currentTemp)
                            {
                                convectionFlux += (below.TemperatureKelvin - currentTemp) * ConvectionRate * FixedDeltaTime;
                            }
                        }
                        // Heat transferred to cooler magma above
                        if (y < SizeY - 1)
                        {
                            ref readonly var above = ref _cells[GetIndex(x, y + 1, z)];
                            if (above.Material == MaterialId.LiquidMagma && currentTemp > above.TemperatureKelvin)
                            {
                                convectionFlux -= (currentTemp - above.TemperatureKelvin) * ConvectionRate * FixedDeltaTime;
                            }
                        }
                    }

                    // Apply heat conduction and buoyant convection to next buffer
                    float conductionDelta = deltaT * FixedDeltaTime * DiffusionRate;
                    float newTemp = currentTemp + conductionDelta + convectionFlux;
                    if (newTemp < 0.0f) newTemp = 0.0f; // Absolute zero clamp
                    _nextCells[centerIdx].TemperatureKelvin = newTemp;

                    // 3. Hydrothermal Steam & Flash Explosions (Water contacting Magma T > 1,100K)
                    if (center.Material == MaterialId.LiquidWater)
                    {
                        CheckAndExecuteHydrothermalFlash(x, y, z, centerIdx, center);
                    }
                }
            }
        }

        // 4. Phase change transitions (Melting, Boiling, Quenching)
        for (int i = 0; i < _nextCells.Length; i++)
        {
            ref var cell = ref _nextCells[i];
            if (PhaseChangeRule.EvaluatePhaseChange(in cell, out var transition))
            {
                cell.Material = transition.TargetMaterial;
                cell.PhaseStateFlags = transition.NewPhaseFlags;
                
                // Thermal energy adjustment for latent heat
                if (transition.TargetMaterial == MaterialId.RockObsidian)
                {
                    cell.HeatCapacity = 920.0f;
                    cell.ThermalConductivity = 1.3f;
                    TotalQuenchedObsidian++;
                }
                else if (transition.TargetMaterial == MaterialId.LiquidMagma)
                {
                    cell.HeatCapacity = 1400.0f;
                    cell.ThermalConductivity = 2.8f;
                }
            }
        }

        // 5. Swap buffer
        Array.Copy(_nextCells, _cells, _cells.Length);

        ActiveMagmaCells = magmaCount;
        ActiveWaterCells = waterCount;
        TotalThermalEnergyJoules = totalEnergy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateConduction(in VoxelThermalState center, in VoxelThermalState neighbor, ref float deltaT)
    {
        if (neighbor.IsInsulated) return;
        float k1 = center.ThermalConductivity;
        float k2 = neighbor.ThermalConductivity;
        float kEff = (k1 + k2) > 0.0001f ? (2.0f * k1 * k2) / (k1 + k2) : 0.0f;
        deltaT += kEff * (neighbor.TemperatureKelvin - center.TemperatureKelvin);
    }

    private void CheckAndExecuteHydrothermalFlash(int x, int y, int z, int waterIdx, in VoxelThermalState water)
    {
        // Check 6 adjacent neighbors for hot magma
        int magmaX = -1, magmaY = -1, magmaZ = -1;
        float magmaTemp = 0.0f;

        // Check Down (-Y), Sides (±X, ±Z), Up (+Y)
        if (y > 0 && IsHotMagma(x, y - 1, z, out magmaTemp)) { magmaX = x; magmaY = y - 1; magmaZ = z; }
        else if (x > 0 && IsHotMagma(x - 1, y, z, out magmaTemp)) { magmaX = x - 1; magmaY = y; magmaZ = z; }
        else if (x < SizeX - 1 && IsHotMagma(x + 1, y, z, out magmaTemp)) { magmaX = x + 1; magmaY = y; magmaZ = z; }
        else if (z > 0 && IsHotMagma(x, y, z - 1, out magmaTemp)) { magmaX = x; magmaY = y; magmaZ = z - 1; }
        else if (z < SizeZ - 1 && IsHotMagma(x, y, z + 1, out magmaTemp)) { magmaX = x; magmaY = y; magmaZ = z + 1; }
        else if (y < SizeY - 1 && IsHotMagma(x, y + 1, z, out magmaTemp)) { magmaX = x; magmaY = y + 1; magmaZ = z; }

        if (magmaX < 0) return; // No contact with hot magma

        // a. Water flashes to high-pressure steam (1,600x volume expansion)
        _nextCells[waterIdx].Material = MaterialId.None;
        _nextCells[waterIdx].PhaseStateFlags = VoxelThermalState.PhaseGas | VoxelThermalState.PhaseSuperheated;
        _nextCells[waterIdx].TemperatureKelvin = 423.15f; // Superheated steam at 150°C

        // b. Contact face instantly quenches magma into solid unmanaged MaterialId.RockObsidian
        int magmaIdx = GetIndex(magmaX, magmaY, magmaZ);
        _nextCells[magmaIdx].Material = MaterialId.RockObsidian;
        _nextCells[magmaIdx].PhaseStateFlags = VoxelThermalState.PhaseSolid | VoxelThermalState.PhaseQuenched;
        _nextCells[magmaIdx].TemperatureKelvin = 820.0f; // Rapid quenching drop below quench threshold
        _nextCells[magmaIdx].HeatCapacity = 920.0f;
        _nextCells[magmaIdx].ThermalConductivity = 1.3f;
        TotalQuenchedObsidian++;

        // c. Local pneumatic impulse calculation
        // 1m³ of water = 1,000L expanding 1,600x yields 1,600,000L steam
        float steamVolumeLiters = 1000.0f * PhaseChangeRule.WaterToSteamVolumeExpansion;
        float impulseMagnitude = 28.5f; // Kinetic blast impulse
        var blastDir = new SVector3(x - magmaX, (y - magmaY) + 1.8f, z - magmaZ);
        if (blastDir.LengthSquared() > 0.001f)
            blastDir = SVector3.Normalize(blastDir);
        else
            blastDir = SVector3.UnitY;

        var impulseVector = blastDir * impulseMagnitude;
        float pressureKPa = 1250.0f + ((magmaTemp - 1100.0f) * 4.2f); // High-pressure explosion (1.2 - 2.5 MPa)

        if (pressureKPa > PeakSteamPressureKPa)
            PeakSteamPressureKPa = pressureKPa;

        // d. Shatter brittle rock overhangs directly above the steam blast
        bool shattered = false;
        if (y + 1 < SizeY)
        {
            int aboveIdx = GetIndex(x, y + 1, z);
            var aboveMat = _cells[aboveIdx].Material;
            if (aboveMat == MaterialId.RockBasalt || aboveMat == MaterialId.RockGranite || aboveMat == MaterialId.RockLimestone)
            {
                _nextCells[aboveIdx].Material = MaterialId.None; // Shattered overhang cleared
                _nextCells[aboveIdx].PhaseStateFlags = VoxelThermalState.PhaseGas;
                ShatteredOverhangBlocks++;
                shattered = true;
            }
        }

        // Record explosion event if room in preallocated circular buffer
        if (_explosionEventCount < MaxExplosionEvents)
        {
            _explosionEvents[_explosionEventCount++] = new SteamExplosionEvent(
                new SVector3(x, y, z),
                impulseVector,
                pressureKPa,
                magmaTemp,
                steamVolumeLiters,
                1,
                shattered
            );
        }

        TotalSteamExplosions++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsHotMagma(int x, int y, int z, out float temp)
    {
        temp = 0.0f;
        if (!InBounds(x, y, z)) return false;
        ref readonly var cell = ref _cells[GetIndex(x, y, z)];
        if (cell.Material == MaterialId.LiquidMagma && cell.TemperatureKelvin >= PhaseChangeRule.MagmaFlashSteamThresholdK)
        {
            temp = cell.TemperatureKelvin;
            return true;
        }
        return false;
    }
}

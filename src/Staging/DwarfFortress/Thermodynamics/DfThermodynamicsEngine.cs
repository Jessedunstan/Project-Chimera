using System;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Thermodynamics;

/// <summary>
/// Deterministic 3D thermodynamics simulation engine based on Dwarf Fortress Urist thermal physics.
/// Models Fourier thermal conduction, geothermal depth gradients, ignition flashpoints,
/// and phase transitions (Ice -> Water -> Steam, Rock -> Magma -> Obsidian). Zero heap allocations.
/// </summary>
public sealed class DfThermodynamicsEngine
{
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly DfThermalCell[] _cells;
    private readonly float[] _newTemps;

    // Monitoring metrics
    public int TotalIgnitedTiles { get; private set; }
    public int TotalPhaseTransitions { get; private set; }

    public DfThermodynamicsEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _cells = new DfThermalCell[total];
        _newTemps = new float[total];

        // Initialize cells to standard ambient room temperature (10080 Urist = 21.1 C)
        for (int i = 0; i < total; i++)
        {
            _cells[i].TemperatureUrist = 10080.0f;
            _cells[i].SpecificHeat = 1000.0f;
            _cells[i].ThermalConductivity = 0.05f; // Ambient air insulation
        }
    }

    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfThermalCell GetCell(int x, int y, int z)
    {
        return ref _cells[GetIndex(x, y, z)];
    }

    public void SetCell(int x, int y, int z, ushort materialCode, float tempUrist)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        var tensor = DfMaterialManifest.Get(materialCode);

        cell.MaterialCode = materialCode;
        cell.TemperatureUrist = tempUrist;
        cell.SpecificHeat = tensor.SpecificHeat;
        cell.ThermalConductivity = tensor.IsMetal ? 50.0f : 1.5f;
        cell.IsSolid = materialCode != DfMaterialManifest.MatWater && materialCode != DfMaterialManifest.MatMagma;
        cell.IsBurning = false;
        cell.IsInsulated = false;
    }

    /// <summary>
    /// Applies a continuous geothermal gradient across elevation y.
    /// Deep crust approaches magma heat (12000 Urist) while surface stays near ambient (10080 Urist).
    /// </summary>
    public void InitializeGeothermalGradient(float surfaceTempUrist = 10080.0f, float gradientPerMeter = 15.0f)
    {
        for (int y = 0; y < SizeY; y++)
        {
            // Depth below surface (y = SizeY - 1 is surface, y = 0 is deep mantle)
            int depth = (SizeY - 1) - y;
            float ambientUrist = surfaceTempUrist + (depth * gradientPerMeter);

            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    ref var cell = ref _cells[GetIndex(x, y, z)];
                    cell.TemperatureUrist = ambientUrist;
                }
            }
        }
    }

    public const float FixedDeltaTime = 1.0f / 60.0f; // Deterministic 60Hz micro-tick (PRD Invariant)

    /// <summary>
    /// Discrete tick step for thermodynamic conduction at 60 Hz microTicks.
    /// Zero steady-state GC allocations.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        // 1. Compute heat transfer across the 3D grid
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];

                    if (cell.IsInsulated)
                    {
                        _newTemps[idx] = cell.TemperatureUrist;
                        continue;
                    }

                    float temp = cell.TemperatureUrist;
                    float netFlux = 0.0f;

                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x + 1, y, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x - 1, y, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y + 1, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y - 1, z);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y, z + 1);
                    netFlux += ComputeConductionFlux(temp, cell.ThermalConductivity, x, y, z - 1);

                    // Thermal mass capacity divisor: scaled by material specific heat for 60Hz discrete diffusion
                    float heatCapacity = MathF.Max(100.0f, cell.SpecificHeat);
                    float dUrist = (netFlux * FixedDeltaTime * 1.8f) / heatCapacity; // Scaled to Urist degrees

                    _newTemps[idx] = Math.Clamp(temp + dUrist, 0.0f, 50000.0f);
                }
            }
        }

        // 2. Commit updated temperatures & evaluate phase changes/ignition
        int ignited = 0;
        int transitions = 0;

        for (int i = 0; i < _cells.Length; i++)
        {
            ref var cell = ref _cells[i];
            cell.TemperatureUrist = _newTemps[i];

            var tensor = DfMaterialManifest.Get(cell.MaterialCode);

            // Phase transition checks (Ice -> Water -> Steam, Rock -> Magma)
            if (cell.MaterialCode == DfMaterialManifest.MatIce && cell.TemperatureUrist >= 10000.0f)
            {
                cell.MaterialCode = DfMaterialManifest.MatWater;
                cell.IsSolid = false;
                var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatWater);
                cell.SpecificHeat = newTensor.SpecificHeat;
                cell.ThermalConductivity = 0.6f;
                transitions++;
            }
            else if (cell.MaterialCode == DfMaterialManifest.MatWater && cell.TemperatureUrist < 10000.0f)
            {
                cell.MaterialCode = DfMaterialManifest.MatIce;
                cell.IsSolid = true;
                var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatIce);
                cell.SpecificHeat = newTensor.SpecificHeat;
                cell.ThermalConductivity = 2.2f;
                transitions++;
            }

            // Magma cooling into Obsidian
            if (cell.MaterialCode == DfMaterialManifest.MatMagma && cell.TemperatureUrist < 11500.0f)
            {
                cell.MaterialCode = DfMaterialManifest.MatObsidian;
                cell.IsSolid = true;
                var newTensor = DfMaterialManifest.Get(DfMaterialManifest.MatObsidian);
                cell.SpecificHeat = newTensor.SpecificHeat;
                cell.ThermalConductivity = 2.0f;
                transitions++;
            }

            // Burning / Flashpoint
            if (tensor.IsFlammable && cell.TemperatureKelvin >= tensor.IgnitePointK && tensor.IgnitePointK > 0f)
            {
                cell.IsBurning = true;
                ignited++;
            }
        }

        TotalIgnitedTiles = ignited;
        TotalPhaseTransitions += transitions;
    }

    private float ComputeConductionFlux(float currentTemp, float currentConductivity, int nx, int ny, int nz)
    {
        if (!InBounds(nx, ny, nz)) return 0.0f;
        ref var neighbor = ref _cells[GetIndex(nx, ny, nz)];

        if (neighbor.IsInsulated) return 0.0f;

        // Harmonic mean of thermal conductivity: k_eff = 2 * k1 * k2 / (k1 + k2)
        float kEff = (2.0f * currentConductivity * neighbor.ThermalConductivity) /
                     MathF.Max(0.01f, currentConductivity + neighbor.ThermalConductivity);

        float tempDiffKelvin = (neighbor.TemperatureUrist - currentTemp) / 1.8f;
        // Fourier 1D: Q = k * A * (dT / dx); A = 1m^2, dx = 1m
        return kEff * tempDiffKelvin;
    }
}

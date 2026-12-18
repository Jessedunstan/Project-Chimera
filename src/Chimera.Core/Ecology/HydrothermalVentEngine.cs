using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Ecology;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HydrothermalVentState
{
    public uint VentId;
    public Vector3 BasePosition;
    public float PlumeHeightMeters;
    public float CoreTemperatureKelvin;
    public float MineralFluxRateKgPerSec;
    public float AccumulatedSulfideOreKg;
    public float EruptionPhaseRad;
    public MaterialId PrecipitatedMaterial;
}

/// <summary>
/// Pure C# 60Hz Abyssal Hydrothermal Vent ("Black Smoker") Engine.
/// Warms local cold abyssal water, drives chemosynthetic mineral plumes, and precipitates
/// rare Vent Sulfide / Pyrite / Obsidian deposits on the deep seafloor. Zero heap allocations.
/// </summary>
public sealed class HydrothermalVentEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    private readonly HydrothermalVentState[] _vents;
    private int _count;

    public int VentCount => _count;
    public ReadOnlySpan<HydrothermalVentState> Vents => _vents.AsSpan(0, _count);

    public HydrothermalVentEngine(int capacity = 16)
    {
        _vents = new HydrothermalVentState[Math.Max(4, capacity)];
    }

    public void SpawnDefaultVents(Vector3 oceanOrigin, float seaLevelY, ulong seed)
    {
        _count = 0;
        uint rng = (uint)(seed ^ 0x517CC1B7UL);
        if (rng == 0) rng = 0xDEADBEEF;

        for (int i = 0; i < 4 && _count < _vents.Length; i++)
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            float ang = ((rng & 0xFFFF) / 65535.0f) * MathF.PI * 2.0f;
            float dist = 16.0f + i * 14.0f;
            float depth = 48.0f + i * 24.0f;
            _vents[_count++] = new HydrothermalVentState
            {
                VentId = (uint)(8000 + i),
                BasePosition = new Vector3(oceanOrigin.X + MathF.Cos(ang) * dist, seaLevelY - depth, oceanOrigin.Z + MathF.Sin(ang) * dist),
                PlumeHeightMeters = 10.0f + (i % 3) * 4.0f,
                CoreTemperatureKelvin = 620.0f + i * 35.0f,
                MineralFluxRateKgPerSec = 0.08f + i * 0.02f,
                AccumulatedSulfideOreKg = 0.0f,
                EruptionPhaseRad = i * 1.2f,
                PrecipitatedMaterial = (i % 2 == 0) ? MaterialId.OreHematite : MaterialId.RockObsidian
            };
        }
    }

    public void StepMicroTick(ulong microTickIndex)
    {
        for (int i = 0; i < _count; i++)
        {
            ref var v = ref _vents[i];
            v.EruptionPhaseRad = (v.EruptionPhaseRad + 1.8f * FixedDt) % (MathF.PI * 2.0f);
            float pulse = 0.7f + 0.3f * MathF.Sin(v.EruptionPhaseRad);
            v.AccumulatedSulfideOreKg += v.MineralFluxRateKgPerSec * pulse * FixedDt;
        }
    }

    /// <summary>
    /// Evaluates thermal warmth (Kelvin delta) at any underwater coordinate from nearby black smokers.
    /// Zero allocations.
    /// </summary>
    public float SampleThermalWarmthKelvin(Vector3 worldPos)
    {
        float warmth = 0f;
        for (int i = 0; i < _count; i++)
        {
            ref readonly var v = ref _vents[i];
            float dx = worldPos.X - v.BasePosition.X;
            float dz = worldPos.Z - v.BasePosition.Z;
            float dy = worldPos.Y - v.BasePosition.Y;
            if (dy < -2f || dy > v.PlumeHeightMeters + 6f) continue;
            float r2 = dx * dx + dz * dz;
            if (r2 < 144f)
            {
                warmth += (v.CoreTemperatureKelvin - 276f) * MathF.Exp(-r2 * 0.045f) * 0.12f;
            }
        }
        return warmth;
    }

    /// <summary>
    /// Harvests precipitated sulfide/obsidian ore from the nearest hydrothermal vent within range.
    /// Zero allocations.
    /// </summary>
    public bool TryHarvestNearestVent(Vector3 harvesterPos, float maxRangeMeters, out MaterialId material, out float harvestedKg)
    {
        float bestDistSq = maxRangeMeters * maxRangeMeters;
        int bestIdx = -1;
        for (int i = 0; i < _count; i++)
        {
            float dSq = Vector3.DistanceSquared(harvesterPos, _vents[i].BasePosition);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0 || _vents[bestIdx].AccumulatedSulfideOreKg < 0.05f)
        {
            material = MaterialId.None;
            harvestedKg = 0f;
            return false;
        }

        material = _vents[bestIdx].PrecipitatedMaterial;
        harvestedKg = _vents[bestIdx].AccumulatedSulfideOreKg;
        _vents[bestIdx].AccumulatedSulfideOreKg = 0f;
        return true;
    }
}

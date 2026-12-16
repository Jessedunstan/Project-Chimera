using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.MathEngine.Thermodynamics;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged per-cell state for the unified 2.5D GPU/CPU FluidFlux (SWE) + FluidNinja (2D Navier-Stokes)
/// emergent VFX clipmap. Match 1:1 with unified_fluid_vfx_compute.glsl (13 floats = 52 bytes padded to 16 floats/cell if needed).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FluidVfxCell
{
    public float VelocityX;
    public float VelocityZ;
    public float WaterDepthH;
    public float TemperatureK;
    public float MoistureM;
    public float LooseSedimentS;
    public float SuspendedSilt;
    public float DeformationD;
    public float TurfRootLock01;
    public float TerrainHeightY;
    public float AirborneDust;
    public float SteamIntensity;
    public float FrostIntensity;
}

/// <summary>
/// Unmanaged 32-byte impulse descriptor shared identically between CPU simulation and Vulkan GLSL Compute SSBO.
/// Kind: 0 = SliderImpulse (spells/blasts), 1 = PhysicalGroundContact (p=F/A vs bearing yield).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FluidVfxImpulseGpu
{
    public float WorldX;
    public float WorldZ;
    public float RadiusOrArea;     // Radius (m) for Kind=0, ContactArea (m^2) for Kind=1
    public float ForceOrDeltaH;    // DeltaWaterH (m) for Kind=0, NormalForce (N) for Kind=1
    public float DeltaTempK;
    public float VelX;             // RadialSpeed (m/s) for Kind=0, TangentVelX (m/s) for Kind=1
    public float VelZ;             // Unused for Kind=0, TangentVelZ (m/s) for Kind=1
    public float Kind;             // 0.0 = SliderImpulse, 1.0 = PhysicalGroundContact
}

/// <summary>
/// Zero-allocation summary telemetry of active emergent fluid &amp; VFX phenomena.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct FluidVfxTelemetrySnapshot
{
    public readonly int GridSize;
    public readonly int WetCellCount;
    public readonly int SiltRunoffCells;
    public readonly int FrostCells;
    public readonly int SteamCells;
    public readonly int DustCells;
    public readonly int DeformedCells;
    public readonly float MeanTemperatureK;
    public readonly float PeakWaterDepthM;
    public readonly float PeakDustIntensity;
    public readonly float PeakSteamIntensity;

    public FluidVfxTelemetrySnapshot(
        int gridSize,
        int wetCellCount,
        int siltRunoffCells,
        int frostCells,
        int steamCells,
        int dustCells,
        int deformedCells,
        float meanTemperatureK,
        float peakWaterDepthM,
        float peakDustIntensity,
        float peakSteamIntensity)
    {
        GridSize = gridSize;
        WetCellCount = wetCellCount;
        SiltRunoffCells = siltRunoffCells;
        FrostCells = frostCells;
        SteamCells = steamCells;
        DustCells = dustCells;
        DeformedCells = deformedCells;
        MeanTemperatureK = meanTemperatureK;
        PeakWaterDepthM = peakWaterDepthM;
        PeakDustIntensity = peakDustIntensity;
        PeakSteamIntensity = peakSteamIntensity;
    }
}

/// <summary>
/// Pure C# Core Unified 2.5D Fluid &amp; Emergent VFX Field Engine.
/// Combines:
/// 1. FluidFlux 2.0-style Shallow Water Equations (heightfield flow + terrain slope gravity).
/// 2. FluidNinja-style 2D velocity advection + real soil bearing-pressure ground contacts (P = F_n / A).
/// 3. Continuous HeatSlider stacking via SpellPhysicsMath (cold + moisture -> frost; hot + moisture -> steam).
/// 4. Rain Silt Erosion vs Turf Root Lock: bare dirt yields visible mud/silt runoff; grass holds soil fast.
/// 5. Wind &amp; Tangential Shear Dust: high tangential shear over dry sediment lifts dust clouds &amp; carves sand ripples.
///
/// Strictly zero Godot dependencies, deterministic fixed-grid stepping, 0-byte steady-state GC allocation.
/// </summary>
public sealed class UnifiedFluidVfxFieldEngine
{
    public const int DefaultGridSize = 64;
    public const float DefaultCellSpacingMeters = 0.5f;
    public const float AmbientTempK = 293.15f; // 20 C

    private readonly int _size;
    private readonly float _cellSpacing;
    private FluidVfxCell[] _front;
    private FluidVfxCell[] _back;
    private float _originWorldX;
    private float _originWorldZ;

    public int GridSize => _size;
    public float CellSpacingMeters => _cellSpacing;
    public float OriginWorldX => _originWorldX;
    public float OriginWorldZ => _originWorldZ;

    public UnifiedFluidVfxFieldEngine(int gridSize = DefaultGridSize, float cellSpacingMeters = DefaultCellSpacingMeters)
    {
        _size = Math.Clamp(gridSize, 16, 512);
        _cellSpacing = Math.Clamp(cellSpacingMeters, 0.10f, 2.0f);
        int total = _size * _size;
        _front = new FluidVfxCell[total];
        _back = new FluidVfxCell[total];

        for (int i = 0; i < total; i++)
        {
            _front[i].TemperatureK = AmbientTempK;
            _back[i].TemperatureK = AmbientTempK;
        }
    }

    public void ConfigureOrigin(float centerWorldX, float centerWorldZ)
    {
        float halfSpan = (_size * _cellSpacing) * 0.5f;
        _originWorldX = centerWorldX - halfSpan;
        _originWorldZ = centerWorldZ - halfSpan;
    }

    public ref FluidVfxCell GetCellRef(int gx, int gz)
    {
        int x = Math.Clamp(gx, 0, _size - 1);
        int z = Math.Clamp(gz, 0, _size - 1);
        return ref _front[z * _size + x];
    }

    public ReadOnlySpan<FluidVfxCell> Cells => _front;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWorldToCell(float worldX, float worldZ, out int gx, out int gz)
    {
        gx = (int)MathF.Floor((worldX - _originWorldX) / _cellSpacing);
        gz = (int)MathF.Floor((worldZ - _originWorldZ) / _cellSpacing);
        return gx >= 0 && gx < _size && gz >= 0 && gz < _size;
    }

    /// <summary>
    /// First-principles ground contact physics (ZERO pre-programmed footprint cheats).
    /// Evaluates contact pressure P = NormalForce / ContactArea against local soil bearing yield
    /// (determined continuously by MoistureM, TurfRootLock01, and LooseSedimentS).
    /// Carves real footprints/roll grooves only where P &gt; BearingYieldKpa, and kicks up dust
    /// proportionally to tangential shear work over dry unrooted sediment.
    /// </summary>
    public void ApplyPhysicalGroundContact(
        float contactX,
        float contactZ,
        float contactAreaM2,
        float normalForceNewtons,
        float tangentVelX,
        float tangentVelZ)
    {
        if (!TryWorldToCell(contactX, contactZ, out int cx, out int cz)) return;
        if (normalForceNewtons <= 0.1f && MathF.Abs(tangentVelX) + MathF.Abs(tangentVelZ) <= 0.05f) return;

        float safeAreaM2 = MathF.Max(0.002f, contactAreaM2);
        float pressureKpa = normalForceNewtons / (safeAreaM2 * 1000.0f);
        float contactRadiusM = MathF.Max(_cellSpacing * 0.65f, MathF.Sqrt(safeAreaM2 / MathF.PI));
        float tangentSpeed = MathF.Sqrt(tangentVelX * tangentVelX + tangentVelZ * tangentVelZ);

        int radCells = Math.Clamp((int)MathF.Ceiling(contactRadiusM / _cellSpacing), 1, 8);

        for (int dz = -radCells; dz <= radCells; dz++)
        {
            int z = cz + dz;
            if (z < 0 || z >= _size) continue;
            for (int dx = -radCells; dx <= radCells; dx++)
            {
                int x = cx + dx;
                if (x < 0 || x >= _size) continue;

                float dist = MathF.Sqrt(dx * dx + dz * dz) * _cellSpacing;
                if (dist > contactRadiusM) continue;

                float falloff = 1.0f - (dist / MathF.Max(0.01f, contactRadiusM));
                ref var cell = ref _front[z * _size + x];

                // Tangential fluid/air boundary drag
                cell.VelocityX = Math.Clamp(cell.VelocityX + tangentVelX * 0.35f * falloff, -14.0f, 14.0f);
                cell.VelocityZ = Math.Clamp(cell.VelocityZ + tangentVelZ * 0.35f * falloff, -14.0f, 14.0f);

                // Soil mechanics bearing yield (kPa): dry sand yields ~24 kPa, moist loam ~14-20 kPa,
                // grass-root turf jumps to ~150+ kPa, solid rock/zero sediment adds +500 kPa
                float rockResist = cell.LooseSedimentS < 0.04f ? 500.0f : 0.0f;
                float bearingYieldKpa = 14.0f + (1.0f - cell.MoistureM) * 10.0f + cell.TurfRootLock01 * 135.0f + rockResist;

                if (pressureKpa > bearingYieldKpa && cell.LooseSedimentS > 0.04f)
                {
                    float overPressure01 = Math.Clamp((pressureKpa - bearingYieldKpa) / 45.0f, 0.0f, 1.0f);
                    cell.DeformationD = Math.Clamp(cell.DeformationD + 0.14f * overPressure01 * falloff * cell.LooseSedimentS, 0.0f, 1.0f);
                }

                // Tangential frictional shear work lifts dry dust when loose sediment is unrooted
                float shearWork = pressureKpa * tangentSpeed;
                if (shearWork > 6.0f && cell.LooseSedimentS > 0.10f && cell.MoistureM < 0.25f && cell.WaterDepthH < 0.02f && cell.TurfRootLock01 < 0.55f)
                {
                    float dustDelta = Math.Clamp(shearWork * 0.0022f * falloff * cell.LooseSedimentS * (1.0f - cell.TurfRootLock01), 0.0f, 0.45f);
                    cell.AirborneDust = Math.Clamp(cell.AirborneDust + dustDelta, 0.0f, 1.0f);
                }
            }
        }
    }

    /// <summary>
    /// Generic slider-driven impulse hook (spells, blasts, cloudbursts, gusts):
    /// routes thermal impulses through SpellPhysicsMath.ApplyThermodynamicImpulse so ambient humidity
    /// naturally quenches heat and intensifies cryogenic cooling.
    /// </summary>
    public void InjectSliderImpulse(
        float worldX,
        float worldZ,
        float radiusMeters,
        float deltaTempK,
        float deltaWaterH,
        float radialSpeedMs,
        float deltaSediment = 0.0f,
        float deltaDeformation = 0.0f)
    {
        if (!TryWorldToCell(worldX, worldZ, out int cx, out int cz)) return;

        int radCells = Math.Clamp((int)MathF.Ceiling(radiusMeters / _cellSpacing), 1, 24);
        for (int dz = -radCells; dz <= radCells; dz++)
        {
            int z = cz + dz;
            if (z < 0 || z >= _size) continue;
            for (int dx = -radCells; dx <= radCells; dx++)
            {
                int x = cx + dx;
                if (x < 0 || x >= _size) continue;

                float dist = MathF.Sqrt(dx * dx + dz * dz) * _cellSpacing;
                if (dist > radiusMeters) continue;

                float falloff = 1.0f - (dist / MathF.Max(0.01f, radiusMeters));
                ref var cell = ref _front[z * _size + x];

                cell.WaterDepthH = Math.Clamp(cell.WaterDepthH + deltaWaterH * falloff, 0.0f, 4.0f);
                if (deltaWaterH > 0.0f)
                {
                    cell.MoistureM = Math.Clamp(cell.MoistureM + deltaWaterH * 2.5f * falloff, 0.0f, 1.0f);
                }

                // Thermodynamic coupling via authoritative SpellPhysicsMath
                float effectiveTemp = SpellPhysicsMath.ApplyThermodynamicImpulse(
                    cell.TemperatureK,
                    deltaTempK * falloff,
                    Math.Clamp(cell.MoistureM + cell.WaterDepthH, 0.0f, 1.0f),
                    thermalInertia: 1.0f);
                cell.TemperatureK = Math.Clamp(effectiveTemp, 150.0f, 1650.0f);

                if (MathF.Abs(deltaSediment) > 1e-4f)
                {
                    cell.LooseSedimentS = Math.Clamp(cell.LooseSedimentS + deltaSediment * falloff, 0.0f, 1.0f);
                }
                if (deltaDeformation > 0.0f)
                {
                    cell.DeformationD = Math.Clamp(cell.DeformationD + deltaDeformation * falloff, 0.0f, 1.0f);
                }

                if (MathF.Abs(radialSpeedMs) > 0.01f && dist > 0.01f)
                {
                    float invD = 1.0f / dist;
                    float nx = (dx * _cellSpacing) * invD;
                    float nz = (dz * _cellSpacing) * invD;
                    cell.VelocityX = Math.Clamp(cell.VelocityX + nx * radialSpeedMs * falloff, -16.0f, 16.0f);
                    cell.VelocityZ = Math.Clamp(cell.VelocityZ + nz * radialSpeedMs * falloff, -16.0f, 16.0f);
                }
            }
        }
    }

    public void Step(float dt, float ambientWindX, float ambientWindZ, float rainRateMPerSec = 0.0f)
    {
        float clampedDt = Math.Clamp(dt, 0.001f, 0.05f);
        const float Gravity = 9.81f;
        float invSpacing = 1.0f / _cellSpacing;

        for (int z = 0; z < _size; z++)
        {
            int zm = z > 0 ? z - 1 : 0;
            int zp = z < _size - 1 ? z + 1 : _size - 1;

            for (int x = 0; x < _size; x++)
            {
                int xm = x > 0 ? x - 1 : 0;
                int xp = x < _size - 1 ? x + 1 : _size - 1;

                int idx = z * _size + x;
                ref readonly var c = ref _front[idx];
                ref readonly var l = ref _front[z * _size + xm];
                ref readonly var r = ref _front[z * _size + xp];
                ref readonly var d = ref _front[zm * _size + x];
                ref readonly var u = ref _front[zp * _size + x];

                FluidVfxCell next = c;

                // 1. FluidFlux Shallow Water Equations
                float hL = l.TerrainHeightY + l.WaterDepthH;
                float hR = r.TerrainHeightY + r.WaterDepthH;
                float hD = d.TerrainHeightY + d.WaterDepthH;
                float hU = u.TerrainHeightY + u.WaterDepthH;
                float surfC = c.TerrainHeightY + c.WaterDepthH;

                float accelX = 0.0f;
                float accelZ = 0.0f;
                if (c.WaterDepthH > 0.002f || l.WaterDepthH > 0.002f || r.WaterDepthH > 0.002f)
                    accelX = -Gravity * 0.5f * (hR - hL) * invSpacing;
                if (c.WaterDepthH > 0.002f || d.WaterDepthH > 0.002f || u.WaterDepthH > 0.002f)
                    accelZ = -Gravity * 0.5f * (hU - hD) * invSpacing;

                next.VelocityX = (next.VelocityX + accelX * clampedDt) * (1.0f - 1.6f * clampedDt) + ambientWindX * 0.45f * clampedDt;
                next.VelocityZ = (next.VelocityZ + accelZ * clampedDt) * (1.0f - 1.6f * clampedDt) + ambientWindZ * 0.45f * clampedDt;
                next.VelocityX = Math.Clamp(next.VelocityX, -15.0f, 15.0f);
                next.VelocityZ = Math.Clamp(next.VelocityZ, -15.0f, 15.0f);

                float fluxL = (l.WaterDepthH > 0.0005f && hL > surfC) ? MathF.Min(l.WaterDepthH * 0.22f, (hL - surfC) * 0.14f) : 0.0f;
                float fluxR = (r.WaterDepthH > 0.0005f && hR > surfC) ? MathF.Min(r.WaterDepthH * 0.22f, (hR - surfC) * 0.14f) : 0.0f;
                float fluxD = (d.WaterDepthH > 0.0005f && hD > surfC) ? MathF.Min(d.WaterDepthH * 0.22f, (hD - surfC) * 0.14f) : 0.0f;
                float fluxU = (u.WaterDepthH > 0.0005f && hU > surfC) ? MathF.Min(u.WaterDepthH * 0.22f, (hU - surfC) * 0.14f) : 0.0f;

                float outSum = 0.0f;
                if (c.WaterDepthH > 0.0005f)
                {
                    if (surfC > hL) outSum += MathF.Min(c.WaterDepthH * 0.22f, (surfC - hL) * 0.14f);
                    if (surfC > hR) outSum += MathF.Min(c.WaterDepthH * 0.22f, (surfC - hR) * 0.14f);
                    if (surfC > hD) outSum += MathF.Min(c.WaterDepthH * 0.22f, (surfC - hD) * 0.14f);
                    if (surfC > hU) outSum += MathF.Min(c.WaterDepthH * 0.22f, (surfC - hU) * 0.14f);
                    outSum = MathF.Min(outSum, c.WaterDepthH * 0.90f);
                }

                float waterAfterFlux = c.WaterDepthH + (fluxL + fluxR + fluxD + fluxU - outSum) * MathF.Min(1.0f, clampedDt * 24.0f);

                if (rainRateMPerSec > 0.0f)
                {
                    waterAfterFlux += rainRateMPerSec * clampedDt;
                    next.MoistureM = Math.Clamp(next.MoistureM + rainRateMPerSec * 12.0f * clampedDt, 0.0f, 1.0f);
                }

                next.MoistureM = waterAfterFlux > 0.01f
                    ? Math.Clamp(next.MoistureM + 0.65f * clampedDt, 0.0f, 1.0f)
                    : MathF.Max(0.0f, next.MoistureM - 0.02f * clampedDt);
                next.WaterDepthH = Math.Clamp(waterAfterFlux, 0.0f, 4.0f);

                // 2. FluidNinja 2D Upwind Advection + Diffusion
                float flowSpeed = MathF.Sqrt(c.VelocityX * c.VelocityX + c.VelocityZ * c.VelocityZ);
                float tempNeighborMean = 0.25f * (l.TemperatureK + r.TemperatureK + d.TemperatureK + u.TemperatureK);
                float advectTemp = (c.VelocityX >= 0 ? (c.TemperatureK - l.TemperatureK) : (r.TemperatureK - c.TemperatureK)) * c.VelocityX
                                 + (c.VelocityZ >= 0 ? (c.TemperatureK - d.TemperatureK) : (u.TemperatureK - c.TemperatureK)) * c.VelocityZ;
                float tempNew = c.TemperatureK - advectTemp * invSpacing * 0.20f * clampedDt + (tempNeighborMean - c.TemperatureK) * 1.4f * clampedDt;
                tempNew += (AmbientTempK - tempNew) * 0.04f * clampedDt;

                float siltInflow = (c.VelocityX >= 0 ? (c.SuspendedSilt - l.SuspendedSilt) : (r.SuspendedSilt - c.SuspendedSilt)) * c.VelocityX
                                 + (c.VelocityZ >= 0 ? (c.SuspendedSilt - d.SuspendedSilt) : (u.SuspendedSilt - c.SuspendedSilt)) * c.VelocityZ;
                float siltNew = Math.Clamp(c.SuspendedSilt - siltInflow * invSpacing * 0.35f * clampedDt, 0.0f, 1.0f);

                // 3. Rain Silt Erosion vs Grass Root Lock
                float flowSlopeSpeed = MathF.Sqrt(accelX * accelX + accelZ * accelZ) * 0.15f + flowSpeed;
                float rootShield = 1.0f - Math.Clamp(c.TurfRootLock01, 0.0f, 1.0f);
                if (next.WaterDepthH > 0.008f && flowSlopeSpeed > 0.12f && c.LooseSedimentS > 0.02f && rootShield > 0.20f)
                {
                    float erodeAmount = MathF.Min(c.LooseSedimentS, 0.35f * flowSlopeSpeed * rootShield * clampedDt);
                    next.LooseSedimentS = MathF.Max(0.0f, c.LooseSedimentS - erodeAmount);
                    siltNew = Math.Clamp(siltNew + erodeAmount * 1.35f, 0.0f, 1.0f);
                }
                else if (siltNew > 0.005f && flowSlopeSpeed < 0.25f)
                {
                    float deposit = MathF.Min(siltNew, 0.18f * clampedDt);
                    siltNew -= deposit;
                    next.LooseSedimentS = Math.Clamp(next.LooseSedimentS + deposit * 0.75f, 0.0f, 1.0f);
                }
                next.SuspendedSilt = siltNew;

                // 4. Emergent HeatSlider Stacking
                float availableMoisture = Math.Clamp(next.MoistureM + next.WaterDepthH * 2.0f, 0.0f, 1.0f);
                if (tempNew < SpellPhysicsMath.FreezingThresholdK && availableMoisture > 0.05f)
                {
                    float coldFactor = Math.Clamp((SpellPhysicsMath.FreezingThresholdK - tempNew) / 38.0f, 0.0f, 1.0f);
                    next.FrostIntensity = Math.Clamp(next.FrostIntensity + coldFactor * availableMoisture * 1.4f * clampedDt, 0.0f, 1.0f);
                    next.SteamIntensity = MathF.Max(0.0f, next.SteamIntensity - 2.0f * clampedDt);
                }
                else if (tempNew > 373.15f && availableMoisture > 0.04f)
                {
                    float hotFactor = Math.Clamp((tempNew - 373.15f) / 140.0f, 0.0f, 1.5f);
                    float steamGen = hotFactor * availableMoisture * 1.85f * clampedDt;
                    next.SteamIntensity = Math.Clamp(next.SteamIntensity + steamGen, 0.0f, 1.0f);
                    next.FrostIntensity = MathF.Max(0.0f, next.FrostIntensity - 3.5f * clampedDt);
                    tempNew = MathF.Max(310.0f, tempNew - steamGen * 28.0f);
                    next.MoistureM = MathF.Max(0.0f, next.MoistureM - steamGen * 0.22f);
                    if (next.WaterDepthH > 0.0f)
                        next.WaterDepthH = MathF.Max(0.0f, next.WaterDepthH - steamGen * 0.06f);
                }
                else
                {
                    next.FrostIntensity = MathF.Max(0.0f, next.FrostIntensity - 0.18f * clampedDt);
                    next.SteamIntensity = MathF.Max(0.0f, next.SteamIntensity - 0.45f * clampedDt);
                }
                next.TemperatureK = Math.Clamp(tempNew, 150.0f, 1650.0f);

                // 5. Wind Over Dry Sediment -> Airborne Dust Plumes & Micro-Ripples
                if (flowSpeed > 0.35f && c.LooseSedimentS > 0.15f && next.MoistureM < 0.28f && next.WaterDepthH < 0.02f && rootShield > 0.35f)
                {
                    float dustLift = Math.Clamp((flowSpeed - 0.35f) * 0.28f * c.LooseSedimentS * rootShield * clampedDt, 0.0f, 0.45f);
                    next.AirborneDust = Math.Clamp(next.AirborneDust + dustLift, 0.0f, 1.0f);
                    if (flowSpeed > 1.2f)
                        next.DeformationD = Math.Clamp(next.DeformationD + 0.05f * c.LooseSedimentS * clampedDt, 0.0f, 1.0f);
                }
                else
                {
                    next.AirborneDust = MathF.Max(0.0f, next.AirborneDust - 0.55f * clampedDt);
                }

                if (next.WaterDepthH > 0.04f && flowSpeed > 0.30f)
                {
                    next.DeformationD = Math.Max(0.0f, next.DeformationD - 0.35f * clampedDt);
                }

                _back[idx] = next;
            }
        }

        (_front, _back) = (_back, _front);
    }

    public void PackGpuTextures(Span<byte> fieldRgba8, Span<byte> thermalRgba8)
    {
        int total = _size * _size;
        int needed = total * 4;
        if (fieldRgba8.Length < needed || thermalRgba8.Length < needed)
            throw new ArgumentException("GPU pack buffer too small.");

        for (int i = 0; i < total; i++)
        {
            ref readonly var c = ref _front[i];
            int b = i * 4;

            fieldRgba8[b + 0] = ToByte(c.WaterDepthH / 0.55f);
            fieldRgba8[b + 1] = ToByte(c.SuspendedSilt);
            fieldRgba8[b + 2] = ToByte(c.DeformationD);
            fieldRgba8[b + 3] = ToByte(c.LooseSedimentS);

            float heatNorm = Math.Clamp((c.TemperatureK - 220.0f) / 680.0f, 0.0f, 1.0f);
            thermalRgba8[b + 0] = ToByte(heatNorm);
            thermalRgba8[b + 1] = ToByte(c.FrostIntensity);
            thermalRgba8[b + 2] = ToByte(c.SteamIntensity);
            thermalRgba8[b + 3] = ToByte(c.AirborneDust);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ToByte(float v01)
    {
        int scaled = (int)(Math.Clamp(v01, 0.0f, 1.0f) * 255.0f + 0.5f);
        return (byte)Math.Clamp(scaled, 0, 255);
    }

    public FluidVfxTelemetrySnapshot ComputeTelemetry()
    {
        int total = _size * _size;
        int wet = 0, silt = 0, frost = 0, steam = 0, dust = 0, deformed = 0;
        double sumTemp = 0.0;
        float maxH = 0.0f, maxDust = 0.0f, maxSteam = 0.0f;

        for (int i = 0; i < total; i++)
        {
            ref readonly var c = ref _front[i];
            sumTemp += c.TemperatureK;
            if (c.WaterDepthH > 0.01f) wet++;
            if (c.SuspendedSilt > 0.05f) silt++;
            if (c.FrostIntensity > 0.08f) frost++;
            if (c.SteamIntensity > 0.08f) steam++;
            if (c.AirborneDust > 0.06f) dust++;
            if (c.DeformationD > 0.05f) deformed++;
            if (c.WaterDepthH > maxH) maxH = c.WaterDepthH;
            if (c.AirborneDust > maxDust) maxDust = c.AirborneDust;
            if (c.SteamIntensity > maxSteam) maxSteam = c.SteamIntensity;
        }

        return new FluidVfxTelemetrySnapshot(
            _size, wet, silt, frost, steam, dust, deformed,
            (float)(sumTemp / total), maxH, maxDust, maxSteam);
    }
}

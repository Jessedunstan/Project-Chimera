using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Dormant macro-surface state for one 1m x 1m ground cell.
/// Tracks grass turf wear -> bare compacted path -> wet mud rutting, plus aggregated settled rock/pebble mass
/// so millions of resting clasts across the world cost zero per-pebble physics CPU.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct GroundSurfaceCell
{
    public float BaseElevationM;
    public float TurfCover01;         // 1.0 = lush intact grass, 0.0 = worn bare dirt path
    public float CompactionRutDepthM; // Persistent foot/wheel depression in meters [0..0.35]
    public float Moisture01;          // 0.0 = bone dry, 1.0 = saturated slurry
    public float MudSlurry01;         // Emergent mud index from trampled bare soil + high moisture
    public float SettledClastMassKg;  // Aggregated resting pebble/rock mass on this cell
    public ushort SettledClastCount;  // Number of dormant clasts resting on this cell
    public byte SurfaceKind;          // 0 = Loam/Soil, 1 = Sand/Scree, 2 = Exposed Bedrock
}

/// <summary>
/// Awakened 3D pebble/rock/mud-clump rigid body active inside an actor/flood physics bubble.
/// Goes back to sleep into <see cref="GroundSurfaceCell.SettledClastMassKg"/> once kinetic energy settles.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ActiveClastBody
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float RadiusMeters;
    public float MassKg;
    public float SpinAngleRad;
    public float SpinRateRadSec;
    public float RestTimerSec;
    public byte MaterialKind; // 0 = Granite Pebble, 1 = Sandstone Scree, 2 = Mud Clod
    public byte Active;       // 1 = awake rigid body, 0 = free slot
}

/// <summary>
/// Hybrid AAA Ground Detail, Erosion, Grass->Path->Mud Wear &amp; Active-Bubble Sleep-on-Settle Clast Engine.
/// - Globally, pebbles/rocks and surface wear persist cheaply in 2D <see cref="GroundSurfaceCell"/> state.
/// - Locally (within an actor's physics bubble or under flood shear/rockfall), dormant clasts awaken into
///   <see cref="ActiveClastBody"/> physics bodies that can be kicked, washed downhill, and settled back to sleep.
/// - Grass degrades under repeated foot pressure + shear into a bare compacted path, and mixes with water into mud ruts.
/// Strictly pure C# (<see cref="System.Numerics"/>), zero Godot refs, 0-byte steady-state GC allocation.
/// </summary>
public sealed class GroundClastAndTurfWearEngine
{
    public const int DefaultGridSize = 48;
    public const int MaxActiveClasts = 512;
    public const float GravityMs2 = 9.81f;
    private const float SleepSpeedThresholdSq = 0.0144f; // (0.12 m/s)^2
    private const float SleepSettleDelaySec = 0.45f;

    public int GridSize { get; }
    public float CellSpacingMeters { get; }
    public float OriginX { get; private set; }
    public float OriginZ { get; private set; }
    public float BubbleRadiusMeters { get; set; } = 22.0f;

    private readonly GroundSurfaceCell[] _cells;
    private readonly ActiveClastBody[] _clasts = new ActiveClastBody[MaxActiveClasts];
    private int _activeClastCount;
    private int _clastSpawnCursor;
    private ulong _rngState = 0x517CC1B727220A95UL;

    public int ActiveClastCount => _activeClastCount;
    public ReadOnlySpan<GroundSurfaceCell> Cells => _cells;
    public ReadOnlySpan<ActiveClastBody> Clasts => _clasts;

    public GroundClastAndTurfWearEngine(int gridSize = DefaultGridSize, float cellSpacingMeters = 1.0f)
    {
        GridSize = Math.Clamp(gridSize, 8, 256);
        CellSpacingMeters = Math.Clamp(cellSpacingMeters, 0.25f, 4.0f);
        _cells = new GroundSurfaceCell[GridSize * GridSize];
    }

    public void ConfigureOrigin(float centerX, float centerZ)
    {
        float halfSpan = GridSize * CellSpacingMeters * 0.5f;
        OriginX = centerX - halfSpan;
        OriginZ = centerZ - halfSpan;
    }

    public void InitializeCell(
        int gx,
        int gz,
        float baseElevationM,
        float turfCover01,
        float moisture01,
        ushort settledClastCount,
        float avgClastMassKg,
        byte surfaceKind)
    {
        if ((uint)gx >= (uint)GridSize || (uint)gz >= (uint)GridSize) return;
        int idx = (gz * GridSize) + gx;
        _cells[idx] = new GroundSurfaceCell
        {
            BaseElevationM = baseElevationM,
            TurfCover01 = Math.Clamp(turfCover01, 0.0f, 1.0f),
            CompactionRutDepthM = 0.0f,
            Moisture01 = Math.Clamp(moisture01, 0.0f, 1.0f),
            MudSlurry01 = 0.0f,
            SettledClastCount = settledClastCount,
            SettledClastMassKg = settledClastCount * Math.Max(0.05f, avgClastMassKg),
            SurfaceKind = surfaceKind
        };
    }

    public void ClearActiveClasts()
    {
        Array.Clear(_clasts, 0, _clasts.Length);
        _activeClastCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float NextHash01()
    {
        _rngState = (_rngState ^ (_rngState >> 30)) * 0xBF58476D1CE4E5B9UL;
        _rngState = (_rngState ^ (_rngState >> 27)) * 0x94D049BB133111EBUL;
        _rngState ^= _rngState >> 31;
        return (_rngState >> 40) * (1.0f / 16777216.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryWorldToCell(float worldX, float worldZ, out int gx, out int gz)
    {
        gx = (int)MathF.Floor((worldX - OriginX) / CellSpacingMeters);
        gz = (int)MathF.Floor((worldZ - OriginZ) / CellSpacingMeters);
        return (uint)gx < (uint)GridSize && (uint)gz < (uint)GridSize;
    }

    public float SampleEffectiveHeight(float worldX, float worldZ)
    {
        if (!TryWorldToCell(worldX, worldZ, out int gx, out int gz))
            return 0.0f;
        ref readonly var c = ref _cells[(gz * GridSize) + gx];
        return c.BaseElevationM - c.CompactionRutDepthM;
    }

    /// <summary>
    /// Applies real physical foot/wheel contact load (P = F_n / A) and tangential scuffing shear.
    /// Wears grass -> bare compacted path -> wet mud slurry, and awakens dormant pebbles within the actor's physics bubble.
    /// </summary>
    public int ApplyActorFootstepOrKick(
        float worldX,
        float worldZ,
        float contactAreaM2,
        float normalForceNewtons,
        float tangentVelX,
        float tangentVelZ,
        bool isInsideActiveBubble,
        float dt)
    {
        if (!float.IsFinite(worldX) || !float.IsFinite(worldZ) || !float.IsFinite(contactAreaM2) ||
            !float.IsFinite(normalForceNewtons) || !float.IsFinite(tangentVelX) || !float.IsFinite(tangentVelZ) ||
            !float.IsFinite(dt))
            return 0;

        if (!TryWorldToCell(worldX, worldZ, out int gx, out int gz))
            return 0;

        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        float safeArea = MathF.Max(0.004f, contactAreaM2);
        float safeForceN = MathF.Max(0.0f, normalForceNewtons);
        float pressureKpa = safeForceN / (safeArea * 1000.0f);
        float horizSpeed = MathF.Sqrt((tangentVelX * tangentVelX) + (tangentVelZ * tangentVelZ));

        ref var cell = ref _cells[(gz * GridSize) + gx];

        // 1. Grass -> Bare Path wear: shear + contact pressure abrades blades and root mat
        float grassWearRate = ((pressureKpa * 0.0085f) + (horizSpeed * 0.09f)) * MathF.Max(0.016f, safeDt);
        if (cell.SurfaceKind != 2 && cell.TurfCover01 > 0.0f)
        {
            cell.TurfCover01 = Math.Clamp(cell.TurfCover01 - grassWearRate, 0.0f, 1.0f);
        }

        // 2. Bare soil compaction & wet mud rutting (Spintires/SnowRunner viscosity yield)
        float rootReinforcement = cell.TurfCover01 * 120.0f;
        float drySoilYieldKpa = cell.SurfaceKind == 2 ? 2500.0f : (16.0f + ((1.0f - cell.Moisture01) * 14.0f) + rootReinforcement);
        if (pressureKpa > drySoilYieldKpa && cell.SurfaceKind != 2)
        {
            float excessRatio = Math.Clamp((pressureKpa - drySoilYieldKpa) / Math.Max(8.0f, drySoilYieldKpa), 0.0f, 3.0f);
            float wetSinkBoost = 1.0f + (cell.Moisture01 * 2.4f);
            cell.CompactionRutDepthM = Math.Clamp(cell.CompactionRutDepthM + (excessRatio * wetSinkBoost * 0.018f), 0.0f, 0.35f);
        }

        // Exposed trampled soil + moisture naturally becomes MudSlurry01
        float bareExposure = 1.0f - cell.TurfCover01;
        float targetMud = cell.SurfaceKind == 2 ? 0.0f : Math.Clamp(bareExposure * cell.Moisture01 * 1.25f, 0.0f, 1.0f);
        cell.MudSlurry01 = cell.MudSlurry01 + ((targetMud - cell.MudSlurry01) * Math.Clamp(safeDt * 4.0f + 0.15f, 0.0f, 1.0f));

        // 3. Kick/awaken resting pebbles if inside active simulation bubble (or headless NPC bubble)
        int awakened = 0;
        if (isInsideActiveBubble && cell.SettledClastCount > 0 && (horizSpeed > 0.25f || pressureKpa > 18.0f))
        {
            int toWake = Math.Min((int)cell.SettledClastCount, horizSpeed > 2.5f ? 4 : 2);
            awakened += AwakenCellClasts(gx, gz, toWake, new Vector3(tangentVelX * 0.65f, 1.15f + (horizSpeed * 0.25f), tangentVelZ * 0.65f));
        }

        // Also impart direct kick impulses to any already-awake nearby clasts
        if (isInsideActiveBubble && horizSpeed > 0.2f)
        {
            for (int i = 0; i < MaxActiveClasts; i++)
            {
                ref var b = ref _clasts[i];
                if (b.Active == 0) continue;
                float dx = b.Position.X - worldX;
                float dz = b.Position.Z - worldZ;
                float distSq = (dx * dx) + (dz * dz);
                if (distSq < 1.35f)
                {
                    float invD = 1.0f / MathF.Max(0.15f, MathF.Sqrt(distSq));
                    b.Velocity.X += (tangentVelX * 0.55f) + (dx * invD * 1.6f);
                    b.Velocity.Y += 0.9f + (horizSpeed * 0.2f);
                    b.Velocity.Z += (tangentVelZ * 0.55f) + (dz * invD * 1.6f);
                    b.RestTimerSec = 0.0f;
                }
            }
        }

        return awakened;
    }

    /// <summary>
    /// Simulates natural rainfall/flood erosion: washes loose sediment down-slope, strips topsoil into exposed scree,
    /// raises cell moisture, and hydraulically entrains loose pebbles when flow shear exceeds critical threshold.
    /// </summary>
    public int StepErosionAndRecovery(float rainIntensity01, Vector2 floodFlowVelMs, float observerX, float observerZ, float dt)
    {
        if (!float.IsFinite(rainIntensity01) || !float.IsFinite(floodFlowVelMs.X) || !float.IsFinite(floodFlowVelMs.Y) ||
            !float.IsFinite(observerX) || !float.IsFinite(observerZ) || !float.IsFinite(dt))
            return 0;
        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        if (safeDt <= 0.0f) return 0;
        float safeRain = Math.Clamp(rainIntensity01, 0.0f, 1.0f);

        int awakenedByFlood = 0;
        float flowSpeed = floodFlowVelMs.Length();
        float bubbleSq = BubbleRadiusMeters * BubbleRadiusMeters;

        for (int gz = 0; gz < GridSize; gz++)
        {
            for (int gx = 0; gx < GridSize; gx++)
            {
                int idx = (gz * GridSize) + gx;
                ref var c = ref _cells[idx];

                // Moisture gain from rain/flood vs evaporation/drainage
                if (safeRain > 0.01f)
                {
                    c.Moisture01 = Math.Clamp(c.Moisture01 + (safeRain * 0.22f * safeDt), 0.0f, 1.0f);
                }
                else
                {
                    c.Moisture01 = Math.Clamp(c.Moisture01 - (0.045f * safeDt), 0.0f, 1.0f);
                }

                // Grass regrows slowly when moisture is favorable and bare rut isn't flooded
                if (c.SurfaceKind == 0 && c.Moisture01 >= 0.15f && c.Moisture01 <= 0.78f && safeRain < 0.5f)
                {
                    c.TurfCover01 = Math.Clamp(c.TurfCover01 + (0.015f * safeDt), 0.0f, 1.0f);
                    c.CompactionRutDepthM = MathF.Max(0.0f, c.CompactionRutDepthM - (0.008f * safeDt));
                }

                // Update MudSlurry01 from current bare soil & moisture
                float bare = 1.0f - c.TurfCover01;
                float targetMud = c.SurfaceKind == 2 ? 0.0f : Math.Clamp(bare * c.Moisture01 * 1.25f, 0.0f, 1.0f);
                c.MudSlurry01 = c.MudSlurry01 + ((targetMud - c.MudSlurry01) * Math.Clamp(safeDt * 2.5f, 0.0f, 1.0f));

                // Hydraulic Shields-stress pebble entrainment inside active bubble
                if (flowSpeed > 2.2f && c.SettledClastCount > 0)
                {
                    float wx = OriginX + ((gx + 0.5f) * CellSpacingMeters);
                    float wz = OriginZ + ((gz + 0.5f) * CellSpacingMeters);
                    float dx = wx - observerX;
                    float dz = wz - observerZ;
                    if ((dx * dx) + (dz * dz) <= bubbleSq && NextHash01() < (0.12f * safeDt * flowSpeed))
                    {
                        awakenedByFlood += AwakenCellClasts(gx, gz, 1, new Vector3(floodFlowVelMs.X * 0.7f, 0.35f, floodFlowVelMs.Y * 0.7f));
                    }
                }
            }
        }

        return awakenedByFlood;
    }

    /// <summary>
    /// Spawns a fresh dynamic rockfall / fractured clast directly into the active physics ring buffer.
    /// When it settles, it sleeps into the landing terrain cell automatically.
    /// </summary>
    public bool SpawnDynamicClast(Vector3 worldPos, Vector3 initialVel, float radiusMeters, float massKg, byte materialKind)
    {
        if (!float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Y) || !float.IsFinite(worldPos.Z) ||
            !float.IsFinite(initialVel.X) || !float.IsFinite(initialVel.Y) || !float.IsFinite(initialVel.Z) ||
            !float.IsFinite(radiusMeters) || !float.IsFinite(massKg))
            return false;
        for (int attempt = 0; attempt < MaxActiveClasts; attempt++)
        {
            int slot = (_clastSpawnCursor + attempt) % MaxActiveClasts;
            if (_clasts[slot].Active == 0)
            {
                _clastSpawnCursor = (slot + 1) % MaxActiveClasts;
                _clasts[slot] = new ActiveClastBody
                {
                    Position = worldPos,
                    Velocity = initialVel,
                    RadiusMeters = Math.Clamp(radiusMeters, 0.03f, 0.22f),
                    MassKg = Math.Clamp(massKg, 0.05f, 25.0f),
                    SpinAngleRad = NextHash01() * 6.283f,
                    SpinRateRadSec = (NextHash01() - 0.5f) * 8.0f,
                    RestTimerSec = 0.0f,
                    MaterialKind = materialKind,
                    Active = 1
                };
                _activeClastCount++;
                return true;
            }
        }
        return false;
    }

    private int AwakenCellClasts(int gx, int gz, int count, Vector3 baseImpulseVel)
    {
        ref var cell = ref _cells[(gz * GridSize) + gx];
        int actual = Math.Min(count, (int)cell.SettledClastCount);
        if (actual <= 0) return 0;

        float avgMass = cell.SettledClastMassKg / cell.SettledClastCount;
        int spawned = 0;
        for (int i = 0; i < actual; i++)
        {
            float wx = OriginX + ((gx + 0.15f + (NextHash01() * 0.7f)) * CellSpacingMeters);
            float wz = OriginZ + ((gz + 0.15f + (NextHash01() * 0.7f)) * CellSpacingMeters);
            float wy = (cell.BaseElevationM - cell.CompactionRutDepthM) + 0.08f;

            Vector3 jitterVel = new Vector3(
                (NextHash01() - 0.5f) * 1.4f,
                NextHash01() * 0.6f,
                (NextHash01() - 0.5f) * 1.4f);

            byte matKind = cell.MudSlurry01 > 0.55f ? (byte)2 : (cell.SurfaceKind == 1 ? (byte)1 : (byte)0);
            float r = Math.Clamp(0.045f + (MathF.Cbrt(avgMass / 2500.0f) * 0.4f), 0.04f, 0.16f);

            if (!SpawnDynamicClast(new Vector3(wx, wy, wz), baseImpulseVel + jitterVel, r, avgMass, matKind))
                break;

            cell.SettledClastCount--;
            cell.SettledClastMassKg = MathF.Max(0.0f, cell.SettledClastMassKg - avgMass);
            spawned++;
        }

        return spawned;
    }

    /// <summary>
    /// Advances active clast rigid bodies with gravity, terrain bounce, mud damping, and Sleep-on-Settle compression.
    /// Returns the number of clasts that went back to sleep this tick.
    /// </summary>
    public int StepActiveClasts(Vector2 windVelMs, float observerX, float observerZ, float dt)
    {
        if (!float.IsFinite(windVelMs.X) || !float.IsFinite(windVelMs.Y) ||
            !float.IsFinite(observerX) || !float.IsFinite(observerZ) || !float.IsFinite(dt))
            return 0;

        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        if (safeDt <= 0.0f || _activeClastCount == 0) return 0;

        int sleptThisTick = 0;
        float maxGridHalfSpan = MathF.Max(2.0f, (GridSize * CellSpacingMeters * 0.5f) - 0.25f);
        float effectiveBubbleLimit = MathF.Min(BubbleRadiusMeters * 1.35f, maxGridHalfSpan);
        float bubbleLimitSq = effectiveBubbleLimit * effectiveBubbleLimit;

        for (int i = 0; i < MaxActiveClasts; i++)
        {
            ref var b = ref _clasts[i];
            if (b.Active == 0) continue;

            // Sleep immediately if actor left the expanded bubble or clast reached grid boundary (freeing active rigid-body slot globally!)
            float dxObs = b.Position.X - observerX;
            float dzObs = b.Position.Z - observerZ;
            if ((dxObs * dxObs) + (dzObs * dzObs) > bubbleLimitSq || !TryWorldToCell(b.Position.X, b.Position.Z, out _, out _))
            {
                PutClastToSleep(ref b);
                sleptThisTick++;
                continue;
            }

            b.Velocity.Y -= GravityMs2 * safeDt;
            // Subtle aerodynamic drag for small clasts in strong wind
            b.Velocity.X += (windVelMs.X - b.Velocity.X) * (0.06f * safeDt);
            b.Velocity.Z += (windVelMs.Y - b.Velocity.Z) * (0.06f * safeDt);

            b.Position += b.Velocity * safeDt;
            b.SpinAngleRad += b.SpinRateRadSec * safeDt;

            float groundY = SampleEffectiveHeight(b.Position.X, b.Position.Z);
            float bottomY = b.Position.Y - b.RadiusMeters;
            if (bottomY <= groundY)
            {
                b.Position.Y = groundY + b.RadiusMeters;
                float mudDamp = 0.0f;
                if (TryWorldToCell(b.Position.X, b.Position.Z, out int gx, out int gz))
                {
                    mudDamp = _cells[(gz * GridSize) + gx].MudSlurry01;
                }

                float restitution = Math.Clamp(0.32f - (mudDamp * 0.28f), 0.02f, 0.35f);
                if (b.Velocity.Y < 0.0f)
                {
                    b.Velocity.Y = -b.Velocity.Y * restitution;
                    if (MathF.Abs(b.Velocity.Y) < 0.25f) b.Velocity.Y = 0.0f;
                }

                float groundDrag = Math.Clamp(1.0f - ((4.5f + mudDamp * 8.0f) * safeDt), 0.1f, 1.0f);
                b.Velocity.X *= groundDrag;
                b.Velocity.Z *= groundDrag;
                b.SpinRateRadSec *= groundDrag;

                if (b.Velocity.LengthSquared() <= SleepSpeedThresholdSq)
                {
                    b.RestTimerSec += safeDt;
                    if (b.RestTimerSec >= SleepSettleDelaySec)
                    {
                        PutClastToSleep(ref b);
                        sleptThisTick++;
                    }
                }
                else
                {
                    b.RestTimerSec = 0.0f;
                }
            }
            else
            {
                b.RestTimerSec = 0.0f;
            }
        }

        return sleptThisTick;
    }

    private void PutClastToSleep(ref ActiveClastBody clast)
    {
        // Clamp to nearest boundary cell if clast exited grid bounds so mass & clast count are strictly conserved
        int gx = Math.Clamp((int)MathF.Floor((clast.Position.X - OriginX) / CellSpacingMeters), 0, GridSize - 1);
        int gz = Math.Clamp((int)MathF.Floor((clast.Position.Z - OriginZ) / CellSpacingMeters), 0, GridSize - 1);
        ref var cell = ref _cells[(gz * GridSize) + gx];
        if (cell.SettledClastCount < ushort.MaxValue)
        {
            cell.SettledClastCount++;
            cell.SettledClastMassKg += clast.MassKg;
        }

        clast.Active = 0;
        _activeClastCount = Math.Max(0, _activeClastCount - 1);
    }

    /// <summary>
    /// Emits real falling/bouncing rockfall clasts from a <see cref="DfCaveInEvent"/> inside the active physics bubble.
    /// Fragments scatter with continuous kinetic velocity, bounce at impact, and sleep into resting terrain cells.
    /// Zero heap allocations.
    /// </summary>
    public int EmitCaveInRockfallClasts(in DfCaveInEvent caveIn, float observerX, float observerZ)
    {
        if (!caveIn.TriggeredCollapse || !float.IsFinite(observerX) || !float.IsFinite(observerZ) ||
            !float.IsFinite(caveIn.KineticEnergyJoules) || !float.IsFinite(caveIn.FallDistanceMeters))
            return 0;

        float dxObs = (caveIn.X + 0.5f) - observerX;
        float dzObs = (caveIn.Z + 0.5f) - observerZ;
        if ((dxObs * dxObs) + (dzObs * dzObs) > (BubbleRadiusMeters * BubbleRadiusMeters * 1.6f))
            return 0;

        var mat = (MaterialId)caveIn.MaterialCode;
        var props = MaterialRegistry.GetProperties(mat);
        float density = MathF.Max(400.0f, props.SolidDensity);
        byte matKind = props.Category == MaterialCategory.Soil
            ? (byte)2
            : (props.Category == MaterialCategory.SedimentaryRock ? (byte)1 : (byte)0);

        float energyNorm = Math.Clamp(caveIn.KineticEnergyJoules / 250000.0f, 0.0f, 1.0f);
        int clastCount = 2 + (int)MathF.Round(energyNorm * 8.0f);
        float fallSpeed = MathF.Sqrt(2.0f * GravityMs2 * MathF.Max(1.0f, caveIn.FallDistanceMeters));
        float clastRadius = Math.Clamp(0.06f + (energyNorm * 0.09f), 0.05f, 0.18f);
        float volumeM3 = (4.0f / 3.0f) * MathF.PI * clastRadius * clastRadius * clastRadius;
        float clastMass = Math.Clamp(volumeM3 * density, 0.25f, 20.0f);

        int spawned = 0;
        for (int i = 0; i < clastCount; i++)
        {
            float sx = (caveIn.X + 0.2f) + (NextHash01() * 0.6f);
            float sy = (caveIn.Y + 0.2f) + (NextHash01() * 0.6f);
            float sz = (caveIn.Z + 0.2f) + (NextHash01() * 0.6f);
            Vector3 vel = new Vector3(
                (NextHash01() - 0.5f) * (2.5f + (fallSpeed * 0.35f)),
                -MathF.Min(12.0f, fallSpeed * 0.35f) + (NextHash01() * 1.4f),
                (NextHash01() - 0.5f) * (2.5f + (fallSpeed * 0.35f)));

            if (!SpawnDynamicClast(new Vector3(sx, sy, sz), vel, clastRadius, clastMass, matKind))
                break;
            spawned++;
        }

        return spawned;
    }

    /// <summary>
    /// Synchronizes this cell's emergent TurfCover01, Moisture01, and MudSlurry01 back into a persistent
    /// <see cref="Voxel"/> in <see cref="VoxelWorld"/>. Returns 1 if the voxel changed, 0 otherwise.
    /// Zero heap allocation.
    /// </summary>
    public int SyncWearToVoxelCell(float worldX, float worldZ, ref Voxel surfaceVoxel)
    {
        if (surfaceVoxel.IsAir || surfaceVoxel.Material == MaterialId.None) return 0;
        if (!TryWorldToCell(worldX, worldZ, out int gx, out int gz)) return 0;

        ref readonly var cell = ref _cells[(gz * GridSize) + gx];
        if (cell.SurfaceKind == 2) return 0;

        byte oldTurf = surfaceVoxel.Sliders.FloraTurfGrowthByte;
        byte oldMoist = surfaceVoxel.Sliders.MoistureByte;
        byte oldSilt = (byte)((surfaceVoxel.Sliders.StructuralStrainAndSiltByte & VoxelSliderVector.SiltMask) >> VoxelSliderVector.SiltShift);

        byte targetSilt = (byte)Math.Clamp((int)MathF.Round(cell.MudSlurry01 * 3.0f), 0, 3);
        Voxel updated = surfaceVoxel
            .WithFloraTurfGrowth(cell.TurfCover01)
            .WithMoisture(cell.Moisture01)
            .WithMudSiltLevel(targetSilt);

        byte newSilt = (byte)((updated.Sliders.StructuralStrainAndSiltByte & VoxelSliderVector.SiltMask) >> VoxelSliderVector.SiltShift);
        if (updated.Sliders.FloraTurfGrowthByte == oldTurf &&
            updated.Sliders.MoistureByte == oldMoist &&
            newSilt == oldSilt)
        {
            return 0;
        }

        surfaceVoxel = updated;
        return 1;
    }
}

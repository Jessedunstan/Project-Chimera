using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Geological resistance stratum classification used by <see cref="HollowSphereErosion"/>
/// to enforce causal <c>soil -&gt; clay -&gt; bedrock</c> fluvial incision and cave breakthrough routing.
/// </summary>
public enum ErosionStratumKind : byte
{
    Void = 0,
    Topsoil = 1,
    Clay = 2,
    SoftSedimentary = 3,
    DenseBedrock = 4,
    ImpermeableBedrock = 5
}

/// <summary>
/// Gravity domain selector unifying radial Hollow Earth shell gravity and planar Overworld -Y gravity.
/// </summary>
public enum ErosionGravityMode : byte
{
    RadialHollowEarth = 0,
    OverworldPlanarDownY = 1
}

/// <summary>
/// Unmanaged per-tick receipt emitted by <see cref="HollowSphereErosion"/>.
/// Allocates 0 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowErosionStepReceipt
{
    public readonly int ActiveCellsEvaluated;
    public readonly int ReachesRouted;
    public readonly int TopsoilVoxelsCarved;
    public readonly int ClayVoxelsExposed;
    public readonly int ClayVoxelsCarved;
    public readonly int SoftRockVoxelsCarved;
    public readonly int BedrockContacts;
    public readonly int CaveBreakthroughs;
    public readonly int AlluvialClayDeposited;
    public readonly int FanConesFormed;
    public readonly float TotalErodedMassKg;
    public readonly float TotalDepositedMassKg;
    public readonly float MeanViscosityPaS;
    public readonly float PeakSuspensionRatio;
    public readonly SlurryTelemetry Telemetry;

    public bool MutatedWorld =>
        TopsoilVoxelsCarved > 0 ||
        ClayVoxelsExposed > 0 ||
        ClayVoxelsCarved > 0 ||
        SoftRockVoxelsCarved > 0 ||
        AlluvialClayDeposited > 0;

    public HollowErosionStepReceipt(
        int activeCellsEvaluated,
        int reachesRouted,
        int topsoilVoxelsCarved,
        int clayVoxelsExposed,
        int clayVoxelsCarved,
        int softRockVoxelsCarved,
        int bedrockContacts,
        int caveBreakthroughs,
        int alluvialClayDeposited,
        int fanConesFormed,
        float totalErodedMassKg,
        float totalDepositedMassKg,
        float meanViscosityPaS,
        float peakSuspensionRatio,
        in SlurryTelemetry telemetry)
    {
        ActiveCellsEvaluated = activeCellsEvaluated;
        ReachesRouted = reachesRouted;
        TopsoilVoxelsCarved = topsoilVoxelsCarved;
        ClayVoxelsExposed = clayVoxelsExposed;
        ClayVoxelsCarved = clayVoxelsCarved;
        SoftRockVoxelsCarved = softRockVoxelsCarved;
        BedrockContacts = bedrockContacts;
        CaveBreakthroughs = caveBreakthroughs;
        AlluvialClayDeposited = alluvialClayDeposited;
        FanConesFormed = fanConesFormed;
        TotalErodedMassKg = totalErodedMassKg;
        TotalDepositedMassKg = totalDepositedMassKg;
        MeanViscosityPaS = meanViscosityPaS;
        PeakSuspensionRatio = peakSuspensionRatio;
        Telemetry = telemetry;
    }
}

/// <summary>
/// Pre-allocated fixed-buffer workspace for <see cref="HollowSphereErosion"/>.
/// Guarantees 0-byte steady-state GC allocation across 60Hz ticks in both Hollow Earth and Overworld.
/// </summary>
public sealed class HollowSphereErosionWorkspace
{
    public const int DefaultReachLength = 6;
    public const int DefaultSlotTableCapacity = 4096; // Power of 2
    public const int DefaultSampleCapacity = 128;

    internal readonly SlurryCellState[] ReachCells;
    internal readonly int[] ReachFloorX;
    internal readonly int[] ReachFloorY;
    internal readonly int[] ReachFloorZ;
    internal readonly byte[] ReachFloorValid;
    internal readonly AlluvialFanConeDescriptor[] FanBuffer;
    internal readonly RadialActiveFluidCellSample[] FluidSampleScratch;

    internal readonly int[] SlotX;
    internal readonly int[] SlotY;
    internal readonly int[] SlotZ;
    internal readonly byte[] SlotOccupied;
    internal readonly float[] SlotErosionKg;
    internal readonly float[] SlotDepositionKg;
    internal readonly ulong[] SlotLastTick;
    internal readonly int SlotMask;

    internal int ScanCursor;
    internal float LastCarriedSiltKg;
    internal float LastViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS;

    public SlurryCellState RepresentativeSample;
    public SlurryTelemetry CumulativeTelemetry;
    public int TotalTopsoilCarved { get; internal set; }
    public int TotalClayExposed { get; internal set; }
    public int TotalClayCarved { get; internal set; }
    public int TotalSoftRockCarved { get; internal set; }
    public int TotalBedrockContacts { get; internal set; }
    public int TotalCaveBreakthroughs { get; internal set; }
    public int TotalAlluvialDeposited { get; internal set; }

    public HollowSphereErosionWorkspace(
        int reachLength = DefaultReachLength,
        int slotTableCapacityPowerOf2 = DefaultSlotTableCapacity,
        int sampleCapacity = DefaultSampleCapacity)
    {
        int clampedReach = Math.Clamp(reachLength, 2, 16);
        int cap = 256;
        while (cap < slotTableCapacityPowerOf2 && cap < 65536)
        {
            cap <<= 1;
        }
        int clampedSamples = Math.Clamp(sampleCapacity, 16, 2048);

        ReachCells = new SlurryCellState[clampedReach];
        ReachFloorX = new int[clampedReach];
        ReachFloorY = new int[clampedReach];
        ReachFloorZ = new int[clampedReach];
        ReachFloorValid = new byte[clampedReach];
        FanBuffer = new AlluvialFanConeDescriptor[16];
        FluidSampleScratch = new RadialActiveFluidCellSample[clampedSamples];

        SlotX = new int[cap];
        SlotY = new int[cap];
        SlotZ = new int[cap];
        SlotOccupied = new byte[cap];
        SlotErosionKg = new float[cap];
        SlotDepositionKg = new float[cap];
        SlotLastTick = new ulong[cap];
        SlotMask = cap - 1;

        RepresentativeSample = new SlurryCellState
        {
            FluidVolumeMeters3 = 0.0f,
            SuspendedSiltMassKg = 0.0f,
            BedrockElevationMeters = 0.0f,
            FlowVelocityMps = 0.0f,
            DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS,
            SedimentCategory = 1,
            IsSaturated = 0
        };
    }

    public void Reset()
    {
        Array.Clear(ReachCells, 0, ReachCells.Length);
        Array.Clear(ReachFloorX, 0, ReachFloorX.Length);
        Array.Clear(ReachFloorY, 0, ReachFloorY.Length);
        Array.Clear(ReachFloorZ, 0, ReachFloorZ.Length);
        Array.Clear(ReachFloorValid, 0, ReachFloorValid.Length);
        Array.Clear(FanBuffer, 0, FanBuffer.Length);
        Array.Clear(SlotOccupied, 0, SlotOccupied.Length);
        Array.Clear(SlotErosionKg, 0, SlotErosionKg.Length);
        Array.Clear(SlotDepositionKg, 0, SlotDepositionKg.Length);
        Array.Clear(SlotLastTick, 0, SlotLastTick.Length);
        ScanCursor = 0;
        LastCarriedSiltKg = 0.0f;
        LastViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS;
        CumulativeTelemetry = default;
        TotalTopsoilCarved = 0;
        TotalClayExposed = 0;
        TotalClayCarved = 0;
        TotalSoftRockCarved = 0;
        TotalBedrockContacts = 0;
        TotalCaveBreakthroughs = 0;
        TotalAlluvialDeposited = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int AcquireOrReuseSlot(int wx, int wy, int wz, ulong microTick)
    {
        int hash = HashCoords(wx, wy, wz) & SlotMask;
        int oldestIdx = hash;
        ulong oldestTick = ulong.MaxValue;

        // Bounded 8-probe linear lookup; evicts stalest slot if full (0B GC, bounded O(1)).
        for (int probe = 0; probe < 8; probe++)
        {
            int idx = (hash + probe) & SlotMask;
            if (SlotOccupied[idx] == 0)
            {
                SlotOccupied[idx] = 1;
                SlotX[idx] = wx;
                SlotY[idx] = wy;
                SlotZ[idx] = wz;
                SlotErosionKg[idx] = 0.0f;
                SlotDepositionKg[idx] = 0.0f;
                SlotLastTick[idx] = microTick;
                return idx;
            }

            if (SlotX[idx] == wx && SlotY[idx] == wy && SlotZ[idx] == wz)
            {
                SlotLastTick[idx] = microTick;
                return idx;
            }

            if (SlotLastTick[idx] < oldestTick)
            {
                oldestTick = SlotLastTick[idx];
                oldestIdx = idx;
            }
        }

        SlotOccupied[oldestIdx] = 1;
        SlotX[oldestIdx] = wx;
        SlotY[oldestIdx] = wy;
        SlotZ[oldestIdx] = wz;
        SlotErosionKg[oldestIdx] = 0.0f;
        SlotDepositionKg[oldestIdx] = 0.0f;
        SlotLastTick[oldestIdx] = microTick;
        return oldestIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ClearSlot(int idx)
    {
        SlotErosionKg[idx] = 0.0f;
        SlotDepositionKg[idx] = 0.0f;
        SlotOccupied[idx] = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int HashCoords(int x, int y, int z)
    {
        unchecked
        {
            int h = x * 73856093;
            h ^= y * 19349663;
            h ^= z * 83492791;
            h ^= h >> 16;
            return h;
        }
    }
}

/// <summary>
/// Pure C# multi-step hydrological routing &amp; <see cref="FluidSlurryErosionEngine"/> integration
/// for both Hollow Earth radial gravity and Overworld planar <c>-Y</c> gravity.
/// Carves fractally through topsoil, exposes/erodes cohesive clay, breaches into subterranean caves,
/// deflects on denser bedrock, and precipitates alluvial clay cones in deceleration basins at 0-byte steady-state GC.
/// </summary>
public static class HollowSphereErosion
{
    private const float ReferenceSoilShearYieldKPa = 100.0f;
    private const float AlluvialDepositThresholdKg = 1.25f;
    private const float ProtectedPlayerRadiusSq = 9.0f;

    private static readonly int[] CardinalDx = { 1, -1, 0, 0, 0, 0 };
    private static readonly int[] CardinalDy = { 0, 0, 1, -1, 0, 0 };
    private static readonly int[] CardinalDz = { 0, 0, 0, 0, 1, -1 };

    /// <summary>
    /// Classifies a <see cref="MaterialId"/> into its hydrological erosion stratum
    /// (<c>Topsoil -&gt; Clay -&gt; SoftSedimentary -&gt; DenseBedrock -&gt; ImpermeableBedrock</c>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ErosionStratumKind ClassifyMaterial(MaterialId material)
    {
        if (material == MaterialId.None)
        {
            return ErosionStratumKind.Void;
        }
        if (material == MaterialId.SoilClay)
        {
            return ErosionStratumKind.Clay;
        }
        if (material == MaterialId.RockSlade)
        {
            return ErosionStratumKind.ImpermeableBedrock;
        }

        MaterialCategory cat = MaterialRegistry.GetCategory(material);
        if (cat == MaterialCategory.Liquid || cat == MaterialCategory.Gas)
        {
            return ErosionStratumKind.Void;
        }
        if (cat == MaterialCategory.Soil)
        {
            return ErosionStratumKind.Topsoil;
        }
        if (cat == MaterialCategory.SedimentaryRock)
        {
            return ErosionStratumKind.SoftSedimentary;
        }

        return ErosionStratumKind.DenseBedrock;
    }

    /// <summary>
    /// Computes the cumulative detached mass threshold (kg) required to carve one voxel of <paramref name="material"/>,
    /// derived directly from <see cref="MaterialRegistry"/> shear yield tensors (Law V).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeVoxelDetachmentThresholdKg(MaterialId material)
    {
        ErosionStratumKind stratum = ClassifyMaterial(material);
        if (stratum == ErosionStratumKind.Void)
        {
            return 0.0f;
        }
        if (stratum == ErosionStratumKind.ImpermeableBedrock)
        {
            return float.PositiveInfinity;
        }

        float shearYield = MaterialRegistry.GetProperties(material).ShearYield;
        if (!float.IsFinite(shearYield) || shearYield <= 0.0f)
        {
            shearYield = ReferenceSoilShearYieldKPa;
        }

        return stratum switch
        {
            ErosionStratumKind.Topsoil => Math.Clamp(shearYield * 0.015f, 0.45f, 1.80f),
            ErosionStratumKind.Clay => Math.Clamp(shearYield * 0.028f, 2.50f, 6.00f),
            ErosionStratumKind.SoftSedimentary => Math.Clamp(shearYield * 0.012f, 15.0f, 65.0f),
            _ => Math.Clamp(shearYield * 0.045f, 160.0f, 1200.0f)
        };
    }

    /// <summary>
    /// Resolves the unit downward gravity vector at <paramref name="worldPos"/> for either
    /// radial Hollow Earth or planar Overworld (-Y) mode. Never returns NaN or zero.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ResolveGravityDirection(
        Vector3 gravityCenter,
        Vector3 worldPos,
        ErosionGravityMode mode,
        float gravitySign = 1.0f)
    {
        if (mode == ErosionGravityMode.OverworldPlanarDownY)
        {
            return new Vector3(0.0f, -1.0f, 0.0f);
        }

        float sign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        Vector3 offset = worldPos - gravityCenter;
        float lenSq = offset.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq <= 1e-8f)
        {
            return new Vector3(0.0f, -sign, 0.0f);
        }

        return (offset / MathF.Sqrt(lenSq)) * sign;
    }

    /// <summary>
    /// Executes one 60Hz multi-step hydrological routing &amp; <see cref="FluidSlurryErosionEngine"/> pass
    /// over active <see cref="RadialFluidSimulator"/> cells in Hollow Earth, carving fractally through
    /// soil -&gt; clay -&gt; caves/bedrock and synchronizing carved voids back into both <paramref name="world"/>
    /// and <paramref name="fluidSim"/>. Strictly 0-byte steady-state GC.
    /// </summary>
    public static HollowErosionStepReceipt StepHollowEarthErosion(
        VoxelWorld world,
        RadialFluidSimulator fluidSim,
        in HollowSphereConfig config,
        HollowSphereErosionWorkspace workspace,
        ulong microTickIndex,
        Vector3 protectedOrigin,
        float dtSeconds = 1.0f / 60.0f,
        float particleRadiusMeters = 0.0001f,
        int maxReachesPerTick = 8)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(fluidSim);
        ArgumentNullException.ThrowIfNull(workspace);

        int activeCount = fluidSim.ActiveCellCount;
        if (activeCount <= 0 || maxReachesPerTick <= 0)
        {
            return new HollowErosionStepReceipt(
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0.0f, 0.0f, workspace.LastViscosityPaS, 0.0f, workspace.CumulativeTelemetry);
        }

        int collected = fluidSim.CollectActiveFluidCells(workspace.FluidSampleScratch.AsSpan());
        if (collected <= 0)
        {
            return new HollowErosionStepReceipt(
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0.0f, 0.0f, workspace.LastViscosityPaS, 0.0f, workspace.CumulativeTelemetry);
        }

        float safeDt = SanitizePositive(dtSeconds, 1.0f / 60.0f, 0.001f, 0.1f);
        float safeRadius = SanitizePositive(particleRadiusMeters, 0.0001f, 0.00001f, 0.01f);
        int budget = Math.Min(maxReachesPerTick, collected);

        int totalEvaluated = 0;
        int reachesRouted = 0;
        int topsoilCarved = 0;
        int clayExposed = 0;
        int clayCarved = 0;
        int softRockCarved = 0;
        int bedrockContacts = 0;
        int caveBreakthroughs = 0;
        int alluvialDeposited = 0;
        int fansFormed = 0;
        float stepErodedKg = 0.0f;
        float stepDepositedKg = 0.0f;
        float viscositySum = 0.0f;
        float peakSuspension = 0.0f;

        for (int b = 0; b < budget; b++)
        {
            int sampleIdx = (workspace.ScanCursor + b) % collected;
            ref readonly RadialActiveFluidCellSample sample = ref workspace.FluidSampleScratch[sampleIdx];
            if (sample.WaterDepth == 0)
            {
                continue;
            }

            Vector3 startCenter = new(sample.WorldX + 0.5f, sample.WorldY + 0.5f, sample.WorldZ + 0.5f);
            if (IsWithinProtectedRadius(startCenter, protectedOrigin))
            {
                continue;
            }

            float flowSpeed = 1.15f + (sample.WaterDepth * 0.25f);
            if (fluidSim.TryGetCellSample(sample.WorldX, sample.WorldY, sample.WorldZ, out DfPressurizedFluidCell fCell))
            {
                float mag = fCell.VelocityMagnitude;
                if (float.IsFinite(mag) && mag > 0.05f)
                {
                    flowSpeed = MathF.Max(mag, flowSpeed * 0.85f);
                }
            }

            float fluidVolM3 = Math.Clamp(sample.WaterDepth / 7.0f, 0.05f, 1.5f);
            float siltMassKg = MathF.Max(workspace.LastCarriedSiltKg, sample.MudSilt * 8.0f);

            StepRoutedReachCore(
                world,
                fluidSim,
                fluvialEngine: null,
                fluvialOriginX: 0,
                fluvialOriginY: 0,
                fluvialOriginZ: 0,
                gravityCenter: fluidSim.SphereCenter,
                outerElevationRef: config.EffectiveOuterRadius,
                ErosionGravityMode.RadialHollowEarth,
                fluidSim.GravitySign,
                config.Seed,
                workspace,
                sample.WorldX,
                sample.WorldY,
                sample.WorldZ,
                fluidVolM3,
                flowSpeed,
                siltMassKg,
                protectedOrigin,
                microTickIndex,
                safeDt,
                safeRadius,
                ref totalEvaluated,
                ref reachesRouted,
                ref topsoilCarved,
                ref clayExposed,
                ref clayCarved,
                ref softRockCarved,
                ref bedrockContacts,
                ref caveBreakthroughs,
                ref alluvialDeposited,
                ref fansFormed,
                ref stepErodedKg,
                ref stepDepositedKg,
                ref viscositySum,
                ref peakSuspension);
        }

        workspace.ScanCursor = (workspace.ScanCursor + budget) % Math.Max(1, collected);
        return FinalizeReceipt(
            workspace,
            totalEvaluated,
            reachesRouted,
            topsoilCarved,
            clayExposed,
            clayCarved,
            softRockCarved,
            bedrockContacts,
            caveBreakthroughs,
            alluvialDeposited,
            fansFormed,
            stepErodedKg,
            stepDepositedKg,
            viscositySum,
            peakSuspension);
    }

    /// <summary>
    /// Executes one 60Hz multi-step hydrological routing &amp; <see cref="FluidSlurryErosionEngine"/> pass
    /// over Overworld <see cref="FluvialHydrologyEngine"/> active water cells and <see cref="VoxelWorld"/>,
    /// carving fractally through soil -&gt; clay -&gt; caves/bedrock with planar <c>-Y</c> gravity (0B GC).
    /// </summary>
    public static HollowErosionStepReceipt StepOverworldErosion(
        VoxelWorld world,
        FluvialHydrologyEngine fluvialEngine,
        int originX,
        int originY,
        int originZ,
        HollowSphereErosionWorkspace workspace,
        ulong microTickIndex,
        Vector3 protectedOrigin,
        ulong worldSeed = HollowEarthSeedMirror.CanonicalTestSeed,
        float dtSeconds = 1.0f / 60.0f,
        float particleRadiusMeters = 0.0001f,
        int maxReachesPerTick = 8)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(fluvialEngine);
        ArgumentNullException.ThrowIfNull(workspace);

        int dimX = fluvialEngine.DimX;
        int dimY = fluvialEngine.DimY;
        int dimZ = fluvialEngine.DimZ;
        int totalGrid = dimX * dimY * dimZ;
        if (totalGrid <= 0 || maxReachesPerTick <= 0)
        {
            return new HollowErosionStepReceipt(
                0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0.0f, 0.0f, workspace.LastViscosityPaS, 0.0f, workspace.CumulativeTelemetry);
        }

        float safeDt = SanitizePositive(dtSeconds, 1.0f / 60.0f, 0.001f, 0.1f);
        float safeRadius = SanitizePositive(particleRadiusMeters, 0.0001f, 0.00001f, 0.01f);

        int totalEvaluated = 0;
        int reachesRouted = 0;
        int topsoilCarved = 0;
        int clayExposed = 0;
        int clayCarved = 0;
        int softRockCarved = 0;
        int bedrockContacts = 0;
        int caveBreakthroughs = 0;
        int alluvialDeposited = 0;
        int fansFormed = 0;
        float stepErodedKg = 0.0f;
        float stepDepositedKg = 0.0f;
        float viscositySum = 0.0f;
        float peakSuspension = 0.0f;

        int scanBudget = Math.Min(totalGrid, Math.Max(maxReachesPerTick * 16, 64));

        for (int s = 0; s < scanBudget && reachesRouted < maxReachesPerTick; s++)
        {
            int flat = (workspace.ScanCursor + s) % totalGrid;
            int lx = flat % dimX;
            int lz = (flat / dimX) % dimZ;
            int ly = flat / (dimX * dimZ);

            ref readonly FluvialVoxelState fVox = ref fluvialEngine.GetVoxel(lx, ly, lz);
            if (!fVox.IsWater || fVox.FluidDepthByte == 0)
            {
                continue;
            }

            int wx = originX + lx;
            int wy = originY + ly;
            int wz = originZ + lz;
            Vector3 startCenter = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
            if (IsWithinProtectedRadius(startCenter, protectedOrigin))
            {
                continue;
            }

            float speed = MathF.Sqrt((fVox.VelocityX * fVox.VelocityX) + (fVox.VelocityZ * fVox.VelocityZ));
            if (!float.IsFinite(speed) || speed < 0.8f)
            {
                speed = 1.25f + (fVox.FluidDepth * 1.1f);
            }

            float fluidVolM3 = Math.Clamp(fVox.FluidDepth, 0.08f, 1.5f);
            float siltMassKg = MathF.Max(workspace.LastCarriedSiltKg, fVox.SuspendedSilt * 40.0f);

            StepRoutedReachCore(
                world,
                fluidSim: null,
                fluvialEngine,
                originX,
                originY,
                originZ,
                gravityCenter: Vector3.Zero,
                outerElevationRef: 0.0f,
                ErosionGravityMode.OverworldPlanarDownY,
                gravitySign: 1.0f,
                worldSeed,
                workspace,
                wx,
                wy,
                wz,
                fluidVolM3,
                speed,
                siltMassKg,
                protectedOrigin,
                microTickIndex,
                safeDt,
                safeRadius,
                ref totalEvaluated,
                ref reachesRouted,
                ref topsoilCarved,
                ref clayExposed,
                ref clayCarved,
                ref softRockCarved,
                ref bedrockContacts,
                ref caveBreakthroughs,
                ref alluvialDeposited,
                ref fansFormed,
                ref stepErodedKg,
                ref stepDepositedKg,
                ref viscositySum,
                ref peakSuspension);
        }

        workspace.ScanCursor = (workspace.ScanCursor + scanBudget) % totalGrid;
        return FinalizeReceipt(
            workspace,
            totalEvaluated,
            reachesRouted,
            topsoilCarved,
            clayExposed,
            clayCarved,
            softRockCarved,
            bedrockContacts,
            caveBreakthroughs,
            alluvialDeposited,
            fansFormed,
            stepErodedKg,
            stepDepositedKg,
            viscositySum,
            peakSuspension);
    }

    /// <summary>
    /// Traces and erodes a single Overworld (<c>-Y</c>) hydrological slurry reach starting at
    /// (<paramref name="startX"/>, <paramref name="startY"/>, <paramref name="startZ"/>) through
    /// <see cref="VoxelWorld"/> using <see cref="FluidSlurryErosionEngine"/> (0B GC).
    /// </summary>
    public static HollowErosionStepReceipt StepOverworldWaterColumn(
        VoxelWorld world,
        int startX,
        int startY,
        int startZ,
        float fluidVolumeM3,
        float flowVelocityMps,
        HollowSphereErosionWorkspace workspace,
        ulong microTickIndex,
        ulong worldSeed = HollowEarthSeedMirror.CanonicalTestSeed,
        float dtSeconds = 1.0f / 60.0f,
        float particleRadiusMeters = 0.0001f)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(workspace);

        float safeDt = SanitizePositive(dtSeconds, 1.0f / 60.0f, 0.001f, 0.1f);
        float safeRadius = SanitizePositive(particleRadiusMeters, 0.0001f, 0.00001f, 0.01f);
        float safeVol = SanitizeNonNegative(fluidVolumeM3, 0.0f, 7.0f);
        float safeVel = SanitizeNonNegative(flowVelocityMps, 0.0f, 35.0f);

        int totalEvaluated = 0;
        int reachesRouted = 0;
        int topsoilCarved = 0;
        int clayExposed = 0;
        int clayCarved = 0;
        int softRockCarved = 0;
        int bedrockContacts = 0;
        int caveBreakthroughs = 0;
        int alluvialDeposited = 0;
        int fansFormed = 0;
        float stepErodedKg = 0.0f;
        float stepDepositedKg = 0.0f;
        float viscositySum = 0.0f;
        float peakSuspension = 0.0f;

        Vector3 noProtect = new(float.NaN, float.NaN, float.NaN);

        StepRoutedReachCore(
            world,
            fluidSim: null,
            fluvialEngine: null,
            fluvialOriginX: 0,
            fluvialOriginY: 0,
            fluvialOriginZ: 0,
            gravityCenter: Vector3.Zero,
            outerElevationRef: 0.0f,
            ErosionGravityMode.OverworldPlanarDownY,
            gravitySign: 1.0f,
            worldSeed,
            workspace,
            startX,
            startY,
            startZ,
            safeVol,
            safeVel,
            workspace.LastCarriedSiltKg,
            noProtect,
            microTickIndex,
            safeDt,
            safeRadius,
            ref totalEvaluated,
            ref reachesRouted,
            ref topsoilCarved,
            ref clayExposed,
            ref clayCarved,
            ref softRockCarved,
            ref bedrockContacts,
            ref caveBreakthroughs,
            ref alluvialDeposited,
            ref fansFormed,
            ref stepErodedKg,
            ref stepDepositedKg,
            ref viscositySum,
            ref peakSuspension);

        return FinalizeReceipt(
            workspace,
            totalEvaluated,
            reachesRouted,
            topsoilCarved,
            clayExposed,
            clayCarved,
            softRockCarved,
            bedrockContacts,
            caveBreakthroughs,
            alluvialDeposited,
            fansFormed,
            stepErodedKg,
            stepDepositedKg,
            viscositySum,
            peakSuspension);
    }

    private static void StepRoutedReachCore(
        VoxelWorld world,
        RadialFluidSimulator? fluidSim,
        FluvialHydrologyEngine? fluvialEngine,
        int fluvialOriginX,
        int fluvialOriginY,
        int fluvialOriginZ,
        Vector3 gravityCenter,
        float outerElevationRef,
        ErosionGravityMode mode,
        float gravitySign,
        ulong worldSeed,
        HollowSphereErosionWorkspace workspace,
        int startX,
        int startY,
        int startZ,
        float initialFluidVolumeM3,
        float initialFlowVelocityMps,
        float initialSiltKg,
        Vector3 protectedOrigin,
        ulong microTickIndex,
        float dtSeconds,
        float particleRadiusMeters,
        ref int totalEvaluated,
        ref int reachesRouted,
        ref int topsoilCarved,
        ref int clayExposed,
        ref int clayCarved,
        ref int softRockCarved,
        ref int bedrockContacts,
        ref int caveBreakthroughs,
        ref int alluvialDeposited,
        ref int fansFormed,
        ref float stepErodedKg,
        ref float stepDepositedKg,
        ref float viscositySum,
        ref float peakSuspension)
    {
        int reachCap = workspace.ReachCells.Length;
        Span<float> prevElevations = stackalloc float[reachCap];

        int cx = startX;
        int cy = startY;
        int cz = startZ;
        float curVol = SanitizeNonNegative(initialFluidVolumeM3, 0.0f, 7.0f);
        float curVel = SanitizeNonNegative(initialFlowVelocityMps, 0.0f, 35.0f);
        float curSilt = SanitizeNonNegative(initialSiltKg, 0.0f, 5000.0f);

        int reachLen = 0;

        for (int k = 0; k < reachCap; k++)
        {
            if (world.StreamsChunks && !IsChunkLoaded(world, cx, cy, cz))
            {
                break;
            }

            Vector3 cellCenter = new(cx + 0.5f, cy + 0.5f, cz + 0.5f);
            Vector3 gDir = ResolveGravityDirection(gravityCenter, cellCenter, mode, gravitySign);

            // Find primary gravity-aligned step vector (unit integer delta along dominant gravity axis)
            SelectDominantAxisStep(gDir, out int gDx, out int gDy, out int gDz);

            // If the current cell is solid, skip carving from inside rock; descend through air/fluid column first.
            Voxel currVox = world.GetVoxel(cx, cy, cz);
            if (currVox.IsSolid)
            {
                // Probe immediate downward voxel as bed target if starting inside a saturated surface block.
                int fx0 = cx;
                int fy0 = cy;
                int fz0 = cz;
                float elev0 = ComputeElevationMeters(gravityCenter, outerElevationRef, cellCenter, mode);
                ErosionStratumKind stratum0 = ClassifyMaterial(currVox.Material);
                workspace.ReachCells[k] = BuildSanitizedCell(
                    curVol,
                    curVel,
                    curSilt,
                    elev0,
                    workspace.LastViscosityPaS,
                    stratum0);
                workspace.ReachFloorX[k] = fx0;
                workspace.ReachFloorY[k] = fy0;
                workspace.ReachFloorZ[k] = fz0;
                workspace.ReachFloorValid[k] = 1;
                prevElevations[k] = elev0;
                reachLen++;
                break;
            }

            int fx = cx + gDx;
            int fy = cy + gDy;
            int fz = cz + gDz;
            if (world.StreamsChunks && !IsChunkLoaded(world, fx, fy, fz))
            {
                break;
            }

            Voxel floorVox = world.GetVoxel(fx, fy, fz);
            ErosionStratumKind floorStratum = ClassifyMaterial(floorVox.Material);

            // If floor is open void/cave air, water accelerates downward through the shaft/cave until striking a solid bed.
            if (floorStratum == ErosionStratumKind.Void)
            {
                float dropElev = ComputeElevationMeters(gravityCenter, outerElevationRef, new Vector3(fx + 0.5f, fy + 0.5f, fz + 0.5f), mode);
                // Free-fall plunge gains speed via Torricelli / gravity (v' = sqrt(v^2 + 2g*1m)), capped safely
                curVel = MathF.Min(22.0f, MathF.Sqrt((curVel * curVel) + (2.0f * FluidSlurryErosionEngine.Gravity * 0.45f)));
                workspace.ReachCells[k] = BuildSanitizedCell(
                    curVol,
                    curVel,
                    curSilt,
                    dropElev,
                    workspace.LastViscosityPaS,
                    ErosionStratumKind.Topsoil);
                workspace.ReachFloorX[k] = fx;
                workspace.ReachFloorY[k] = fy;
                workspace.ReachFloorZ[k] = fz;
                workspace.ReachFloorValid[k] = 0; // Air shaft; plunge to next voxel
                prevElevations[k] = dropElev;
                reachLen++;

                cx = fx;
                cy = fy;
                cz = fz;
                continue;
            }

            // Solid floor hit: evaluate Schauberger boulder turbulence wake + meander vortex shear vs bedrock resistance
            float stepVel = curVel;
            float vortexFactor = EvaluateSchaubergerVortexAndBoulderWake(
                world,
                worldSeed,
                fx,
                fy,
                fz,
                out int adjacentBoulderCount);
            if (adjacentBoulderCount > 0)
            {
                // Boulder wake turbulence amplifies local vortex plunge-pool scouring velocity
                stepVel *= 1.0f + MathF.Min(0.42f, adjacentBoulderCount * 0.14f);
            }
            if (vortexFactor > 0.15f)
            {
                // Outer meander bend helicoidal vortex increases thalweg shear
                stepVel *= 1.0f + (vortexFactor * 0.22f);
            }
            else if (vortexFactor < -0.20f)
            {
                // Inner point-bar bend decelerates flow and encourages fine silt/clay bed sealing
                stepVel *= 1.0f - (MathF.Abs(vortexFactor) * 0.16f);
            }

            if (floorStratum == ErosionStratumKind.DenseBedrock || floorStratum == ErosionStratumKind.ImpermeableBedrock)
            {
                // Bedrock shelves decelerate normal vertical incision and encourage alluvial fan settling if silt-laden
                stepVel = curSilt > 1.5f ? MathF.Min(stepVel, 0.42f) : MathF.Min(stepVel, 1.35f);
            }

            float elev = ComputeElevationMeters(gravityCenter, outerElevationRef, new Vector3(fx + 0.5f, fy + 0.5f, fz + 0.5f), mode);
            workspace.ReachCells[k] = BuildSanitizedCell(
                curVol,
                stepVel,
                curSilt,
                elev,
                workspace.LastViscosityPaS,
                floorStratum);
            workspace.ReachFloorX[k] = fx;
            workspace.ReachFloorY[k] = fy;
            workspace.ReachFloorZ[k] = fz;
            workspace.ReachFloorValid[k] = 1;
            prevElevations[k] = elev;
            reachLen++;

            // Route tangentially along fractal downslope meander to form dendritic channels across clay/bedrock shelves
            if (!TryAdvanceFractalDownslopeNeighbor(
                world,
                worldSeed,
                microTickIndex,
                cx, cy, cz,
                gDir,
                out int nextX,
                out int nextY,
                out int nextZ))
            {
                break;
            }

            cx = nextX;
            cy = nextY;
            cz = nextZ;
            curVel = MathF.Max(0.25f, stepVel * 0.92f);
            curVol = MathF.Max(0.05f, curVol * 0.95f);
        }

        if (reachLen <= 0)
        {
            return;
        }

        reachesRouted++;
        totalEvaluated += reachLen;

        Span<SlurryCellState> reachSpan = workspace.ReachCells.AsSpan(0, reachLen);
        FluidSlurryErosionEngine.SimulateReaches(
            reachSpan,
            particleRadiusMeters,
            dtSeconds,
            workspace.FanBuffer.AsSpan(),
            out int fanCount,
            out SlurryTelemetry reachTelemetry);

        fansFormed += fanCount;
        if (float.IsFinite(reachTelemetry.PeakSuspensionRatio) && reachTelemetry.PeakSuspensionRatio > peakSuspension)
        {
            peakSuspension = reachTelemetry.PeakSuspensionRatio;
        }

        float carriedSilt = initialSiltKg;
        for (int k = 0; k < reachLen; k++)
        {
            ref SlurryCellState cell = ref reachSpan[k];
            SanitizeSlurryCell(ref cell);

            if (float.IsFinite(cell.DynamicViscosityPaS))
            {
                viscositySum += cell.DynamicViscosityPaS;
            }

            float deltaElev = prevElevations[k] - cell.BedrockElevationMeters;
            float cellErodedKg = deltaElev > 0.0f
                ? deltaElev * FluidSlurryErosionEngine.QuartzSedimentDensityKgM3
                : 0.0f;
            float cellDepositedKg = deltaElev < 0.0f
                ? (-deltaElev) * FluidSlurryErosionEngine.QuartzSedimentDensityKgM3
                : 0.0f;

            stepErodedKg += cellErodedKg;
            stepDepositedKg += cellDepositedKg;
            carriedSilt = MathF.Max(0.0f, cell.SuspendedSiltMassKg);

            if (workspace.ReachFloorValid[k] == 0)
            {
                continue;
            }

            int fx = workspace.ReachFloorX[k];
            int fy = workspace.ReachFloorY[k];
            int fz = workspace.ReachFloorZ[k];

            Vector3 floorCenter = new(fx + 0.5f, fy + 0.5f, fz + 0.5f);
            if (IsWithinProtectedRadius(floorCenter, protectedOrigin))
            {
                continue;
            }

            if (world.StreamsChunks && !IsChunkLoaded(world, fx, fy, fz))
            {
                continue;
            }

            Voxel floorVox = world.GetVoxel(fx, fy, fz);
            ErosionStratumKind stratum = ClassifyMaterial(floorVox.Material);
            if (stratum == ErosionStratumKind.Void)
            {
                continue;
            }

            if (stratum == ErosionStratumKind.ImpermeableBedrock)
            {
                bedrockContacts++;
                continue;
            }

            if (stratum == ErosionStratumKind.DenseBedrock)
            {
                bedrockContacts++;
            }

            int slotIdx = workspace.AcquireOrReuseSlot(fx, fy, fz, microTickIndex);

            if (cellErodedKg > 0.0f)
            {
                float thresholdKg = ComputeVoxelDetachmentThresholdKg(floorVox.Material);
                float resistance = MathF.Max(0.4f, MaterialRegistry.GetProperties(floorVox.Material).ShearYield / ReferenceSoilShearYieldKPa);
                float effectiveIncisionKg = cellErodedKg / resistance;
                workspace.SlotErosionKg[slotIdx] += effectiveIncisionKg;

                if (float.IsFinite(thresholdKg) && workspace.SlotErosionKg[slotIdx] >= thresholdKg)
                {
                    workspace.ClearSlot(slotIdx);

                    Vector3 gDir = ResolveGravityDirection(gravityCenter, floorCenter, mode, gravitySign);
                    SelectDominantAxisStep(gDir, out int gDx, out int gDy, out int gDz);

                    // Carve the voxel to Air
                    if (world.SetVoxel(fx, fy, fz, Voxel.Air))
                    {
                        if (stratum == ErosionStratumKind.Topsoil) topsoilCarved++;
                        else if (stratum == ErosionStratumKind.Clay) clayCarved++;
                        else if (stratum == ErosionStratumKind.SoftSedimentary) softRockCarved++;

                        if (fluidSim != null && fluidSim.InBounds(fx, fy, fz))
                        {
                            fluidSim.SetAir(fx, fy, fz);
                            byte transferDepth = (byte)Math.Clamp((int)MathF.Round(cell.FluidVolumeMeters3 * 4.0f), 1, 7);
                            fluidSim.AddWater(fx, fy, fz, transferDepth);
                        }

                        SyncFluvialCellCarve(fluvialEngine, fluvialOriginX, fluvialOriginY, fluvialOriginZ, fx, fy, fz, isCarved: true);

                        // Inspect voxel beneath along gravity: expose/illuviate Clay or break into subterranean Cave!
                        int subX = fx + gDx;
                        int subY = fy + gDy;
                        int subZ = fz + gDz;
                        if (!world.StreamsChunks || IsChunkLoaded(world, subX, subY, subZ))
                        {
                            Voxel subVox = world.GetVoxel(subX, subY, subZ);
                            ErosionStratumKind subStratum = ClassifyMaterial(subVox.Material);

                            if (subStratum == ErosionStratumKind.Void)
                            {
                                // Breakthrough into subterranean cavern void!
                                caveBreakthroughs++;
                                if (fluidSim != null && fluidSim.InBounds(subX, subY, subZ))
                                {
                                    fluidSim.AddWater(subX, subY, subZ, 4);
                                }
                            }
                            else if (subStratum == ErosionStratumKind.Clay)
                            {
                                clayExposed++;
                            }
                            else if (stratum == ErosionStratumKind.Topsoil && subStratum == ErosionStratumKind.Topsoil)
                            {
                                // Illuvial clay enrichment: stripping topsoil exposes/consolidates the denser clay horizon beneath
                                var claySliders = new VoxelSliderVector(
                                    moisture01: 0.92f,
                                    floraGrowth01: 0.12f,
                                    aggregateGravel01: 0.25f);
                                Voxel clayVoxel = Voxel.CreateSolid(MaterialId.SoilClay, subVox.TemperatureK, 0, claySliders);
                                if (world.SetVoxel(subX, subY, subZ, in clayVoxel))
                                {
                                    clayExposed++;
                                    if (fluidSim != null && fluidSim.InBounds(subX, subY, subZ))
                                    {
                                        fluidSim.SetSolid(subX, subY, subZ, MaterialId.SoilClay);
                                    }
                                }
                            }
                            else if (subStratum == ErosionStratumKind.DenseBedrock || subStratum == ErosionStratumKind.ImpermeableBedrock)
                            {
                                bedrockContacts++;
                            }
                        }
                    }
                }
            }
            else if (cellDepositedKg > 0.0f && (stratum == ErosionStratumKind.DenseBedrock || stratum == ErosionStratumKind.ImpermeableBedrock || stratum == ErosionStratumKind.SoftSedimentary || stratum == ErosionStratumKind.Topsoil))
            {
                // Schauberger fine silt/clay bed sealing + alluvial deposition onto deceleration basin bed
                workspace.SlotDepositionKg[slotIdx] += cellDepositedKg;
                if (stratum == ErosionStratumKind.Topsoil &&
                    floorVox.Material != MaterialId.SoilClay &&
                    cell.SuspendedSiltMassKg > 0.35f &&
                    workspace.SlotDepositionKg[slotIdx] >= AlluvialDepositThresholdKg * 0.5f)
                {
                    // Colloidal fine silt/clay seals porous sand/loam river beds against seepage
                    workspace.SlotDepositionKg[slotIdx] = 0.0f;
                    MaterialId sealMat = cell.FlowVelocityMps < 0.75f ? MaterialId.SoilSilt : MaterialId.SoilClay;
                    var sealSliders = new VoxelSliderVector(moisture01: 0.96f, floraGrowth01: 0.18f, aggregateGravel01: 0.12f);
                    Voxel sealVox = Voxel.CreateSolid(sealMat, floorVox.TemperatureK, 0, sealSliders);
                    if (world.SetVoxel(fx, fy, fz, in sealVox))
                    {
                        alluvialDeposited++;
                        if (sealMat == MaterialId.SoilClay)
                        {
                            clayExposed++;
                        }
                        if (fluidSim != null && fluidSim.InBounds(fx, fy, fz))
                        {
                            fluidSim.SetSolid(fx, fy, fz, sealMat);
                        }
                    }
                }
                else if (workspace.SlotDepositionKg[slotIdx] >= AlluvialDepositThresholdKg)
                {
                    workspace.SlotDepositionKg[slotIdx] = 0.0f;
                    Vector3 gDir = ResolveGravityDirection(gravityCenter, floorCenter, mode, gravitySign);
                    SelectDominantAxisStep(gDir, out int gDx, out int gDy, out int gDz);
                    int aboveX = fx - gDx;
                    int aboveY = fy - gDy;
                    int aboveZ = fz - gDz;
                    if ((!world.StreamsChunks || IsChunkLoaded(world, aboveX, aboveY, aboveZ)) &&
                        !IsWithinProtectedRadius(new Vector3(aboveX + 0.5f, aboveY + 0.5f, aboveZ + 0.5f), protectedOrigin))
                    {
                        Voxel aboveVox = world.GetVoxel(aboveX, aboveY, aboveZ);
                        if (!aboveVox.IsSolid)
                        {
                            var siltSliders = new VoxelSliderVector(moisture01: 0.96f, floraGrowth01: 0.35f, aggregateGravel01: 0.14f);
                            Voxel depositVox = Voxel.CreateSolid(MaterialId.SoilClay, Voxel.StandardRoomTemperatureK, 0, siltSliders);
                            if (world.SetVoxel(aboveX, aboveY, aboveZ, in depositVox))
                            {
                                alluvialDeposited++;
                                if (fluidSim != null && fluidSim.InBounds(aboveX, aboveY, aboveZ))
                                {
                                    fluidSim.SetSolid(aboveX, aboveY, aboveZ, MaterialId.SoilClay);
                                }
                            }
                        }
                    }
                }
            }
        }

        workspace.LastCarriedSiltKg = Math.Clamp(carriedSilt * 0.65f, 0.0f, 500.0f);
        if (reachLen > 0)
        {
            ref readonly SlurryCellState lastCell = ref reachSpan[reachLen - 1];
            workspace.LastViscosityPaS = SanitizePositive(
                lastCell.DynamicViscosityPaS,
                FluidSlurryErosionEngine.WaterBaseViscosityPaS,
                0.0005f,
                50.0f);
            workspace.RepresentativeSample = lastCell;
        }
    }

    private static bool TryAdvanceFractalDownslopeNeighbor(
        VoxelWorld world,
        ulong worldSeed,
        ulong microTickIndex,
        int cx,
        int cy,
        int cz,
        Vector3 gDir,
        out int nextX,
        out int nextY,
        out int nextZ)
    {
        int bestIdx = -1;
        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < 6; i++)
        {
            int nx = cx + CardinalDx[i];
            int ny = cy + CardinalDy[i];
            int nz = cz + CardinalDz[i];
            if (world.StreamsChunks && !IsChunkLoaded(world, nx, ny, nz))
            {
                continue;
            }

            Voxel nv = world.GetVoxel(nx, ny, nz);
            ErosionStratumKind nStratum = ClassifyMaterial(nv.Material);
            if (nStratum == ErosionStratumKind.ImpermeableBedrock || nStratum == ErosionStratumKind.DenseBedrock)
            {
                continue;
            }

            float dotDown = (CardinalDx[i] * gDir.X) + (CardinalDy[i] * gDir.Y) + (CardinalDz[i] * gDir.Z);
            // Bias against moving strictly upward against gravity unless meandering laterally
            if (dotDown < -0.45f)
            {
                continue;
            }

            // Deterministic 3D Schauberger helicoidal meander perturbation so streams curve naturally around resistant boulders
            float fractalBias = DeterministicNoise3D.Noise3D(
                worldSeed ^ 0x9E3779B97F4A7C15UL ^ (microTickIndex & 3UL),
                nx * 0.23f,
                ny * 0.23f,
                nz * 0.23f);
            float vortexCurl = DeterministicNoise3D.Noise3D(
                worldSeed ^ 0x5CA8B316E4F20193UL,
                nx * 0.11f,
                ny * 0.11f,
                nz * 0.11f);

            float softnessBonus = nStratum switch
            {
                ErosionStratumKind.Void => 1.15f,
                ErosionStratumKind.Topsoil => 0.70f,
                ErosionStratumKind.Clay => 0.35f,
                _ => 0.05f
            };

            float score = (dotDown * 1.40f) + softnessBonus + (fractalBias * 0.38f) + (vortexCurl * 0.22f);
            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            nextX = cx;
            nextY = cy;
            nextZ = cz;
            return false;
        }

        nextX = cx + CardinalDx[bestIdx];
        nextY = cy + CardinalDy[bestIdx];
        nextZ = cz + CardinalDz[bestIdx];
        return true;
    }

    /// <summary>
    /// Evaluates deterministic Schauberger helicoidal meander vortex intensity (<c>[-1..1]</c>) and
    /// counts adjacent resistant bedrock boulders that induce downstream wake turbulence plunge pools.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateSchaubergerVortexAndBoulderWake(
        VoxelWorld world,
        ulong worldSeed,
        int wx,
        int wy,
        int wz,
        out int adjacentBoulderCount)
    {
        adjacentBoulderCount = 0;
        for (int i = 0; i < 6; i++)
        {
            int nx = wx + CardinalDx[i];
            int ny = wy + CardinalDy[i];
            int nz = wz + CardinalDz[i];
            if (world.StreamsChunks && !IsChunkLoaded(world, nx, ny, nz))
            {
                continue;
            }

            ErosionStratumKind neighborStratum = ClassifyMaterial(world.GetVoxel(nx, ny, nz).Material);
            if (neighborStratum == ErosionStratumKind.DenseBedrock || neighborStratum == ErosionStratumKind.ImpermeableBedrock)
            {
                adjacentBoulderCount++;
            }
        }

        float meander = DeterministicNoise3D.Noise3D(
            worldSeed ^ 0x5CA8B316E4F20193UL,
            wx * 0.14f,
            wy * 0.14f,
            wz * 0.14f);
        float harmonic = MathF.Sin((wx * 0.21f) + (wz * 0.19f) + (meander * 3.14159f));
        return Math.Clamp((meander * 0.65f) + (harmonic * 0.35f), -1.0f, 1.0f);
    }

    /// <summary>
    /// Executes a deterministic 2,000-year pre-play Schauberger fluvial geomorphology pass on a single chunk:
    /// (1) meander vortex scouring &amp; boulder turbulence plunge-pool carving,
    /// (2) colloidal fine silt/clay sealing of porous river beds,
    /// (3) bedrock reinforcement beneath river beds and river banks to prevent bank collapse, and
    /// (4) slumping steep loose dirt/sand near water toward the angle of repose.
    /// Strictly 0-byte steady-state GC.
    /// </summary>
    public static HollowErosionStepReceipt ApplyPrePlaySchaubergerFluvialErosion(
        VoxelWorld world,
        in HollowSphereConfig config,
        HollowSphereErosionWorkspace workspace,
        ChunkCoord chunkCoord,
        int simulatedCenturies = 20)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(workspace);

        int baseX = chunkCoord.X * VoxelChunk.SizeX;
        int baseY = chunkCoord.Y * VoxelChunk.SizeY;
        int baseZ = chunkCoord.Z * VoxelChunk.SizeZ;
        return ApplyPrePlaySchaubergerRegionErosion(
            world,
            workspace,
            baseX,
            baseY,
            baseZ,
            baseX + VoxelChunk.SizeX - 1,
            baseY + VoxelChunk.SizeY - 1,
            baseZ + VoxelChunk.SizeZ - 1,
            config.Seed,
            config.SphereCenter,
            ErosionGravityMode.RadialHollowEarth,
            simulatedCenturies);
    }

    /// <summary>
    /// Executes a deterministic 2,000-year pre-play Schauberger fluvial geomorphology pass across an arbitrary
    /// voxel bounding box in either radial Hollow Earth or planar Overworld (<c>-Y</c>) mode. Strictly 0-byte GC.
    /// </summary>
    public static HollowErosionStepReceipt ApplyPrePlaySchaubergerRegionErosion(
        VoxelWorld world,
        HollowSphereErosionWorkspace workspace,
        int minX,
        int minY,
        int minZ,
        int maxX,
        int maxY,
        int maxZ,
        ulong worldSeed,
        Vector3 gravityCenter,
        ErosionGravityMode mode = ErosionGravityMode.RadialHollowEarth,
        int simulatedCenturies = 20)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(workspace);

        int centuries = Math.Clamp(simulatedCenturies, 1, 50);
        int evaluated = 0;
        int carved = 0;
        int claySealed = 0;
        int bedrockReinforced = 0;
        int slumped = 0;

        for (int wz = minZ; wz <= maxZ; wz++)
        {
            for (int wy = minY; wy <= maxY; wy++)
            {
                for (int wx = minX; wx <= maxX; wx++)
                {
                    if (world.StreamsChunks && !IsChunkLoaded(world, wx, wy, wz))
                    {
                        continue;
                    }

                    Voxel v = world.GetVoxel(wx, wy, wz);
                    if (v.Material != MaterialId.LiquidWater)
                    {
                        continue;
                    }

                    evaluated++;
                    Vector3 center = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    Vector3 gDir = ResolveGravityDirection(gravityCenter, center, mode, 1.0f);
                    SelectDominantAxisStep(gDir, out int gDx, out int gDy, out int gDz);

                    int bedX = wx + gDx;
                    int bedY = wy + gDy;
                    int bedZ = wz + gDz;
                    if (world.StreamsChunks && !IsChunkLoaded(world, bedX, bedY, bedZ))
                    {
                        continue;
                    }

                    Voxel bedVox = world.GetVoxel(bedX, bedY, bedZ);
                    ErosionStratumKind bedStratum = ClassifyMaterial(bedVox.Material);
                    if (bedStratum == ErosionStratumKind.Void || bedStratum == ErosionStratumKind.ImpermeableBedrock)
                    {
                        continue;
                    }

                    float vortex = EvaluateSchaubergerVortexAndBoulderWake(
                        world,
                        worldSeed,
                        bedX,
                        bedY,
                        bedZ,
                        out int boulderCount);

                    // 1. Meander vortex outer-bend & boulder turbulence plunge-pool scouring
                    float scourIntensity = (vortex * 0.65f) + (boulderCount * 0.25f) + (centuries * 0.02f);
                    if (scourIntensity > 0.85f && (bedStratum == ErosionStratumKind.Topsoil || bedStratum == ErosionStratumKind.SoftSedimentary))
                    {
                        int subX = bedX + gDx;
                        int subY = bedY + gDy;
                        int subZ = bedZ + gDz;
                        if (!world.StreamsChunks || IsChunkLoaded(world, subX, subY, subZ))
                        {
                            ErosionStratumKind subStratum = ClassifyMaterial(world.GetVoxel(subX, subY, subZ).Material);
                            if (subStratum != ErosionStratumKind.Void)
                            {
                                Voxel waterFill = Voxel.CreateFluid(MaterialId.LiquidWater, 294, bioluminescence: 48, fluidVolume: 255);
                                if (world.SetVoxel(bedX, bedY, bedZ, in waterFill))
                                {
                                    carved++;
                                    bedX = subX;
                                    bedY = subY;
                                    bedZ = subZ;
                                    bedVox = world.GetVoxel(bedX, bedY, bedZ);
                                    bedStratum = ClassifyMaterial(bedVox.Material);
                                }
                            }
                        }
                    }

                    // 2. Fine silt/clay colloidal bed sealing directly on river channel floor
                    if (bedStratum == ErosionStratumKind.Topsoil && bedVox.Material != MaterialId.SoilClay)
                    {
                        MaterialId sealMat = vortex < -0.15f ? MaterialId.SoilSilt : MaterialId.SoilClay;
                        var sealSliders = new VoxelSliderVector(moisture01: 0.96f, floraGrowth01: 0.14f, aggregateGravel01: 0.14f);
                        Voxel sealVox = Voxel.CreateSolid(sealMat, bedVox.TemperatureK, 0, sealSliders);
                        if (world.SetVoxel(bedX, bedY, bedZ, in sealVox))
                        {
                            claySealed++;
                        }
                    }

                    // 3. Bedrock reinforcement directly beneath the sealed river bed & river banks
                    int anchorX = bedX + gDx;
                    int anchorY = bedY + gDy;
                    int anchorZ = bedZ + gDz;
                    if (!world.StreamsChunks || IsChunkLoaded(world, anchorX, anchorY, anchorZ))
                    {
                        Voxel anchorVox = world.GetVoxel(anchorX, anchorY, anchorZ);
                        ErosionStratumKind anchorStratum = ClassifyMaterial(anchorVox.Material);
                        if (anchorStratum == ErosionStratumKind.Topsoil || anchorStratum == ErosionStratumKind.Clay || anchorStratum == ErosionStratumKind.SoftSedimentary)
                        {
                            MaterialId reinforceMat = ((wx + wz) & 1) == 0 ? MaterialId.RockBasalt : MaterialId.RockGranite;
                            var rockSliders = new VoxelSliderVector(moisture01: 0.40f, floraGrowth01: 0.0f, aggregateGravel01: 0.72f);
                            Voxel rockVox = Voxel.CreateSolid(reinforceMat, anchorVox.TemperatureK, 0, rockSliders);
                            if (world.SetVoxel(anchorX, anchorY, anchorZ, in rockVox))
                            {
                                bedrockReinforced++;
                            }
                        }
                    }

                    // 4. Lateral bank reinforcement & angle-of-repose slumping of loose dirt/sand near water
                    for (int i = 0; i < 6; i++)
                    {
                        if (CardinalDx[i] == gDx && CardinalDy[i] == gDy && CardinalDz[i] == gDz)
                        {
                            continue;
                        }
                        if (CardinalDx[i] == -gDx && CardinalDy[i] == -gDy && CardinalDz[i] == -gDz)
                        {
                            continue;
                        }

                        int bx = wx + CardinalDx[i];
                        int by = wy + CardinalDy[i];
                        int bz = wz + CardinalDz[i];
                        if (world.StreamsChunks && !IsChunkLoaded(world, bx, by, bz))
                        {
                            continue;
                        }

                        Voxel bankVox = world.GetVoxel(bx, by, bz);
                        ErosionStratumKind bankStratum = ClassifyMaterial(bankVox.Material);
                        if (bankStratum == ErosionStratumKind.Topsoil)
                        {
                            // Slump unsupported steep loose dirt/sand lip above water toward angle of repose
                            int topX = bx - gDx;
                            int topY = by - gDy;
                            int topZ = bz - gDz;
                            if (!world.StreamsChunks || IsChunkLoaded(world, topX, topY, topZ))
                            {
                                Voxel topVox = world.GetVoxel(topX, topY, topZ);
                                if (ClassifyMaterial(topVox.Material) == ErosionStratumKind.Topsoil &&
                                    (topVox.Material == MaterialId.SoilSand || topVox.Material == MaterialId.SoilWhiteSand || topVox.Material == MaterialId.SoilLoam))
                                {
                                    if (world.SetVoxel(topX, topY, topZ, Voxel.Air))
                                    {
                                        slumped++;
                                    }
                                }
                            }

                            // Reinforce bank toe sub-base with hardened bedrock stone so banks don't slide into river
                            int toeX = bx + gDx;
                            int toeY = by + gDy;
                            int toeZ = bz + gDz;
                            if (!world.StreamsChunks || IsChunkLoaded(world, toeX, toeY, toeZ))
                            {
                                Voxel toeVox = world.GetVoxel(toeX, toeY, toeZ);
                                ErosionStratumKind toeStratum = ClassifyMaterial(toeVox.Material);
                                if (toeStratum == ErosionStratumKind.Topsoil || toeStratum == ErosionStratumKind.SoftSedimentary)
                                {
                                    var toeSliders = new VoxelSliderVector(moisture01: 0.45f, floraGrowth01: 0.0f, aggregateGravel01: 0.72f);
                                    Voxel toeRock = Voxel.CreateSolid(MaterialId.RockBasalt, toeVox.TemperatureK, 0, toeSliders);
                                    if (world.SetVoxel(toeX, toeY, toeZ, in toeRock))
                                    {
                                        bedrockReinforced++;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        return FinalizeReceipt(
            workspace,
            evaluated,
            reachesRouted: evaluated > 0 ? 1 : 0,
            topsoilCarved: carved + slumped,
            clayExposed: claySealed,
            clayCarved: 0,
            softRockCarved: 0,
            bedrockContacts: bedrockReinforced,
            caveBreakthroughs: 0,
            alluvialDeposited: claySealed,
            fansFormed: 0,
            stepErodedKg: (carved + slumped) * 1.5f,
            stepDepositedKg: claySealed * 1.2f,
            viscositySum: evaluated * workspace.LastViscosityPaS,
            peakSuspension: workspace.CumulativeTelemetry.PeakSuspensionRatio);
    }

    private static HollowErosionStepReceipt FinalizeReceipt(
        HollowSphereErosionWorkspace workspace,
        int totalEvaluated,
        int reachesRouted,
        int topsoilCarved,
        int clayExposed,
        int clayCarved,
        int softRockCarved,
        int bedrockContacts,
        int caveBreakthroughs,
        int alluvialDeposited,
        int fansFormed,
        float stepErodedKg,
        float stepDepositedKg,
        float viscositySum,
        float peakSuspension)
    {
        float meanVisc = totalEvaluated > 0
            ? viscositySum / totalEvaluated
            : workspace.LastViscosityPaS;
        if (!float.IsFinite(meanVisc) || meanVisc <= 0.0f)
        {
            meanVisc = FluidSlurryErosionEngine.WaterBaseViscosityPaS;
        }

        workspace.TotalTopsoilCarved += topsoilCarved;
        workspace.TotalClayExposed += clayExposed;
        workspace.TotalClayCarved += clayCarved;
        workspace.TotalSoftRockCarved += softRockCarved;
        workspace.TotalBedrockContacts += bedrockContacts;
        workspace.TotalCaveBreakthroughs += caveBreakthroughs;
        workspace.TotalAlluvialDeposited += alluvialDeposited;

        workspace.CumulativeTelemetry.TotalErodedMassKg += SanitizeNonNegative(stepErodedKg, 0.0f, 1e9f);
        workspace.CumulativeTelemetry.TotalDepositedMassKg += SanitizeNonNegative(stepDepositedKg, 0.0f, 1e9f);
        workspace.CumulativeTelemetry.MeanViscosityPaS = meanVisc;
        workspace.CumulativeTelemetry.ActiveFlowCellCount = (ushort)Math.Min(ushort.MaxValue, totalEvaluated);
        workspace.CumulativeTelemetry.DepositionFanCount = (ushort)Math.Min(ushort.MaxValue, workspace.CumulativeTelemetry.DepositionFanCount + fansFormed);
        if (peakSuspension > workspace.CumulativeTelemetry.PeakSuspensionRatio)
        {
            workspace.CumulativeTelemetry.PeakSuspensionRatio = peakSuspension;
        }

        return new HollowErosionStepReceipt(
            totalEvaluated,
            reachesRouted,
            topsoilCarved,
            clayExposed,
            clayCarved,
            softRockCarved,
            bedrockContacts,
            caveBreakthroughs,
            alluvialDeposited,
            fansFormed,
            stepErodedKg,
            stepDepositedKg,
            meanVisc,
            peakSuspension,
            workspace.CumulativeTelemetry);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SyncFluvialCellCarve(
        FluvialHydrologyEngine? fluvialEngine,
        int originX,
        int originY,
        int originZ,
        int wx,
        int wy,
        int wz,
        bool isCarved)
    {
        if (fluvialEngine == null || !isCarved)
        {
            return;
        }

        int lx = wx - originX;
        int ly = wy - originY;
        int lz = wz - originZ;
        if ((uint)lx < (uint)fluvialEngine.DimX &&
            (uint)ly < (uint)fluvialEngine.DimY &&
            (uint)lz < (uint)fluvialEngine.DimZ)
        {
            ref var fCell = ref fluvialEngine.GetVoxel(lx, ly, lz);
            fCell.Flags = (ushort)((fCell.Flags & ~0x01) | 0x02); // Clear Solid, mark Water
            fCell.MaterialCode = 0;
            fCell.FluidDepthByte = Math.Max(fCell.FluidDepthByte, (byte)96);
            fCell.SuspendedSiltByte = (byte)Math.Min(255, fCell.SuspendedSiltByte + 18);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SlurryCellState BuildSanitizedCell(
        float fluidVolM3,
        float flowVelMps,
        float siltMassKg,
        float bedElevM,
        float viscosityPaS,
        ErosionStratumKind stratum)
    {
        byte cat = stratum switch
        {
            ErosionStratumKind.Clay => 0,
            ErosionStratumKind.Topsoil => 1,
            ErosionStratumKind.SoftSedimentary => 2,
            _ => 3
        };

        return new SlurryCellState
        {
            FluidVolumeMeters3 = SanitizeNonNegative(fluidVolM3, 0.0f, 50.0f),
            SuspendedSiltMassKg = SanitizeNonNegative(siltMassKg, 0.0f, 10000.0f),
            BedrockElevationMeters = float.IsFinite(bedElevM) ? bedElevM : 0.0f,
            FlowVelocityMps = SanitizeNonNegative(flowVelMps, 0.0f, 50.0f),
            DynamicViscosityPaS = SanitizePositive(viscosityPaS, FluidSlurryErosionEngine.WaterBaseViscosityPaS, 0.0005f, 50.0f),
            SedimentCategory = cat,
            IsSaturated = fluidVolM3 > 0.01f ? (byte)1 : (byte)0
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SanitizeSlurryCell(ref SlurryCellState cell)
    {
        cell.FluidVolumeMeters3 = SanitizeNonNegative(cell.FluidVolumeMeters3, 0.0f, 50.0f);
        cell.SuspendedSiltMassKg = SanitizeNonNegative(cell.SuspendedSiltMassKg, 0.0f, 10000.0f);
        if (!float.IsFinite(cell.BedrockElevationMeters))
        {
            cell.BedrockElevationMeters = 0.0f;
        }
        cell.FlowVelocityMps = SanitizeNonNegative(cell.FlowVelocityMps, 0.0f, 50.0f);
        cell.DynamicViscosityPaS = SanitizePositive(cell.DynamicViscosityPaS, FluidSlurryErosionEngine.WaterBaseViscosityPaS, 0.0005f, 50.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeElevationMeters(Vector3 gravityCenter, float outerElevationRef, Vector3 pos, ErosionGravityMode mode)
    {
        if (mode == ErosionGravityMode.OverworldPlanarDownY)
        {
            return pos.Y;
        }

        float dist = Vector3.Distance(pos, gravityCenter);
        return float.IsFinite(dist) ? MathF.Max(0.0f, outerElevationRef - dist) : 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SelectDominantAxisStep(Vector3 gDir, out int dx, out int dy, out int dz)
    {
        float ax = MathF.Abs(gDir.X);
        float ay = MathF.Abs(gDir.Y);
        float az = MathF.Abs(gDir.Z);

        if (ay >= ax && ay >= az)
        {
            dx = 0;
            dy = gDir.Y >= 0.0f ? 1 : -1;
            dz = 0;
        }
        else if (ax >= ay && ax >= az)
        {
            dx = gDir.X >= 0.0f ? 1 : -1;
            dy = 0;
            dz = 0;
        }
        else
        {
            dx = 0;
            dy = 0;
            dz = gDir.Z >= 0.0f ? 1 : -1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsChunkLoaded(VoxelWorld world, int wx, int wy, int wz) =>
        world.TryGetChunk(VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _), out _);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWithinProtectedRadius(Vector3 pos, Vector3 protectedOrigin)
    {
        if (!float.IsFinite(protectedOrigin.X) || !float.IsFinite(protectedOrigin.Y) || !float.IsFinite(protectedOrigin.Z))
        {
            return false;
        }

        float dx = pos.X - protectedOrigin.X;
        float dy = pos.Y - protectedOrigin.Y;
        float dz = pos.Z - protectedOrigin.Z;
        return ((dx * dx) + (dy * dy) + (dz * dz)) <= ProtectedPlayerRadiusSq;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizePositive(float value, float fallback, float minVal, float maxVal) =>
        (float.IsFinite(value) && value >= minVal) ? MathF.Min(value, maxVal) : fallback;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeNonNegative(float value, float minVal, float maxVal) =>
        float.IsFinite(value) ? Math.Clamp(value, minVal, maxVal) : minVal;
}

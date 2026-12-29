using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fouling state of a <see cref="AlchemicalBrineCrystallizerNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum AlchemicalBrineCrystallizerStatus : byte
{
    Idle = 0,
    Nucleating = 1,
    Precipitating = 2,
    ScaleFouled = 3,
    Descaled = 4
}

/// <summary>
/// Unmanaged alchemical brine crystallizer and hydrothermal sinter cone unit state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="AlchemicalBrineCrystallizerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AlchemicalBrineCrystallizerNode
{
    public uint NodeId;
    public Vector3 Position;
    public float TargetPh;
    public float LocalPh;
    public float RedoxPotentialMv;
    public float BrineTempK;
    public float DissolvedSoluteGPerL;
    public float EquilibriumSolubilityGPerL;
    public float SupersaturationOmega;
    public float ArrheniusRateFactor;
    public float PhRedoxFactor;
    public float PrecipitationRateKgPerSec;
    public float BrineFlowKgPerSec;
    public float InletPressureKpa;
    public float HydraulicResistanceKpaSecPerKg;
    public float ScaleFouling01;
    public float SinterConeMassKg;
    public float RecoveredOreKg;
    public float TotalHarvestedOreKg;
    public float BaffleSurfaceAreaM2;
    public float EffectiveSurfaceAreaM2;
    public float HeatReleaseKw;
    public int DescaledCooldownTicks;
    public uint DescaleCount;
    public ushort DominantOreMaterialRaw;
    public AlchemicalBrineCrystallizerStatus Status;
    public byte IsActive;

    /// <summary>Brine temperature converted to Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>Dominant precipitated ore or crystal mineral species.</summary>
    public readonly MaterialId DominantOreMaterial => (MaterialId)DominantOreMaterialRaw;

    /// <summary>True when mineral scale has fouled the crystal baffle channels.</summary>
    public readonly bool IsScaleFouled => Status == AlchemicalBrineCrystallizerStatus.ScaleFouled;

    /// <summary>True when active mineral precipitation onto the sinter cone is occurring.</summary>
    public readonly bool IsPrecipitating => Status == AlchemicalBrineCrystallizerStatus.Precipitating;

    /// <summary>True when supersaturated nucleation is seeding crystal baffles.</summary>
    public readonly bool IsNucleating => Status == AlchemicalBrineCrystallizerStatus.Nucleating;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="AlchemicalBrineCrystallizerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AlchemicalBrineCrystallizerSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int NucleatingNodeCount;
    public int PrecipitatingNodeCount;
    public int ScaleFouledNodeCount;
    public int DescaledNodeCount;
    public float MeanBrineTempK;
    public float MeanLocalPh;
    public float MeanRedoxPotentialMv;
    public float MeanSupersaturationOmega;
    public float MaxSupersaturationOmega;
    public float TotalPrecipitationRateKgPerSec;
    public float TotalRecoveredOreKg;
    public float TotalHarvestedOreKg;
    public float TotalSinterConeMassKg;
    public float MeanScaleFouling01;
    public float MeanHydraulicResistanceKpaSecPerKg;
    public float TotalBrineFlowKgPerSec;
    public float TotalHeatReleaseKw;
    public uint TotalDescaleCycles;
    public int CoupledVoxelsSampled;
    public int HydrologyCellsCoupled;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class AlchemicalBrineCrystallizerSnapshotBuffer
{
    public AlchemicalBrineCrystallizerSnapshotFrame Summary;
    public readonly AlchemicalBrineCrystallizerNode[] Nodes =
        new AlchemicalBrineCrystallizerNode[AlchemicalBrineCrystallizerEngine.MaxNodes];
    public int NodeCount;
    public float GlobalTargetPh;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic geochemical mineral precipitator and hydrothermal sinter cone engine.
/// Models Arrhenius solubility-supersaturation kinetics (<c>Omega = C / C_eq(T)</c>),
/// pH and redox (<c>Eh</c>) mineral precipitation rate modulation, hydrothermal sinter cone ore recovery
/// (<see cref="AlchemicalBrineCrystallizerNode.RecoveredOreKg"/>), and scale-clogging hydraulic resistance
/// (<see cref="AlchemicalBrineCrystallizerNode.ScaleFouling01"/> + <see cref="DescaleNode"/>).
/// Couples read-only to <see cref="IVoxelVolume"/>, optionally to <see cref="DfPressurizedHydrologyEngine"/>,
/// bidirectionally to <see cref="UnifiedPotentialField"/> (reading/writing thermal, fluid, and mineral flux
/// without raw <c>SetVoxel</c> bypasses), and to <see cref="CausalFluxBus"/> (<c>Thermal</c> and
/// <c>HydrologyPressure</c>). Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class AlchemicalBrineCrystallizerEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultTargetPh = 8.2f;
    public const float MinPh = 1.0f;
    public const float MaxPh = 13.5f;
    public const float DefaultRedoxPotentialMv = -120.0f;
    public const float MinRedoxMv = -600.0f;
    public const float MaxRedoxMv = 800.0f;
    public const float DefaultInitialSoluteGPerL = 3.2f;
    public const float MaxSoluteGPerL = 45.0f;
    public const float DefaultBaffleSurfaceAreaM2 = 18.0f;
    public const float DefaultBaseHydraulicResistance = 12.0f;
    public const float NucleationOmegaThreshold = 1.02f;
    public const float CriticalPrecipitationOmega = 1.25f;
    public const float ScaleFouledThreshold01 = 0.85f;
    public const int DescaledCooldownDurationTicks = 90;

    private const float AmbientCavernTempK = 293.15f;
    private const float ReferenceTempK = 298.15f;
    private const float ReferenceSolubilityGPerL = 1.25f;
    private const float SolubilityVanTHoffEaOverR = 1650.0f;
    private const float KineticActivationEaOverR = 2400.0f;
    private const float ExothermicCrystallizationKjPerKg = 145.0f;
    private const float MaxRecoveredOrePerNodeKg = 2500.0f;
    private const float MaxSinterConeMassPerNodeKg = 5000.0f;
    private const int SampleRadiusVoxels = 1;
    private const byte SourcePillarId = 14;

    private readonly ContiguousBuffer<AlchemicalBrineCrystallizerNode> _nodes;
    private readonly float[] _nucleationCharge01;
    private readonly AlchemicalBrineCrystallizerSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<AlchemicalBrineCrystallizerSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalTargetPh;
    private uint _nextNodeId;
    private AlchemicalBrineCrystallizerSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public AlchemicalBrineCrystallizerEngine()
    {
        _nodes = new ContiguousBuffer<AlchemicalBrineCrystallizerNode>(MaxNodes);
        _nucleationCharge01 = new float[MaxNodes];
        _globalTargetPh = DefaultTargetPh;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalTargetPh = _globalTargetPh;
        _snapshotBuffer = new DoubleBufferedSnapshot<AlchemicalBrineCrystallizerSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalTargetPh => _globalTargetPh;
    public AlchemicalBrineCrystallizerSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<AlchemicalBrineCrystallizerSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<AlchemicalBrineCrystallizerNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;
    public CausalFluxBus? FluxBus => _fluxBus;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for thermal and hydrology pressure coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches the authoritative <see cref="UnifiedPotentialField"/> for 0B GC
    /// thermal, fluid, and mineral flux coupling without raw <c>SetVoxel</c> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Computes Arrhenius / van 't Hoff equilibrium solubility <c>C_eq(T, pH, Eh)</c> in g/L.
    /// Higher temperature raises hydrothermal solubility; cooling and mild alkaline pH lower <c>C_eq</c>,
    /// driving supersaturation (<c>Omega &gt; 1</c>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeEquilibriumSolubilityGPerL(float tempK, float ph, float redoxEhMv)
    {
        float safeT = float.IsFinite(tempK) ? Math.Clamp(tempK, 240.0f, 1200.0f) : AmbientCavernTempK;
        float safePh = float.IsFinite(ph) ? Math.Clamp(ph, MinPh, MaxPh) : DefaultTargetPh;
        float safeEh = float.IsFinite(redoxEhMv) ? Math.Clamp(redoxEhMv, MinRedoxMv, MaxRedoxMv) : DefaultRedoxPotentialMv;

        // van 't Hoff temperature dependence: C_eq(T) = C_0 * exp(-Ea/R * (1/T - 1/T_ref))
        float invDelta = (1.0f / safeT) - (1.0f / ReferenceTempK);
        float arrheniusExp = Math.Clamp(-SolubilityVanTHoffEaOverR * invDelta, -6.0f, 6.0f);
        float tempTerm = MathF.Exp(arrheniusExp);

        // Amphoteric pH solubility trough around pH ~8.3 (carbonate/hydroxide/sulfide minimum solubility)
        float phOffset = safePh - 8.3f;
        float phFactor = safePh < 8.3f
            ? 1.0f + (0.48f * phOffset * phOffset)
            : 1.0f + (0.14f * phOffset * phOffset);
        phFactor = Math.Clamp(phFactor, 0.55f, 14.0f);

        // Mildly reducing hydrothermal Eh lowers sulfide/metal solubility; strong oxidation increases mobilization slightly
        float ehNorm = (safeEh + 150.0f) / 600.0f;
        float redoxFactor = Math.Clamp(1.0f + (0.22f * ehNorm), 0.72f, 1.45f);

        return Math.Clamp(ReferenceSolubilityGPerL * tempTerm * phFactor * redoxFactor, 0.08f, 120.0f);
    }

    /// <summary>
    /// Computes dimensionless saturation ratio <c>Omega = C / C_eq(T)</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSupersaturationOmega(float dissolvedSoluteGPerL, float equilibriumSolubilityGPerL)
    {
        if (!float.IsFinite(dissolvedSoluteGPerL) || !float.IsFinite(equilibriumSolubilityGPerL) ||
            dissolvedSoluteGPerL <= 0.0f || equilibriumSolubilityGPerL <= 1e-6f)
        {
            return 0.0f;
        }

        return Math.Clamp(dissolvedSoluteGPerL / equilibriumSolubilityGPerL, 0.0f, 64.0f);
    }

    /// <summary>
    /// Computes Arrhenius kinetic crystal-growth rate factor <c>exp(-Ea/R * (1/T - 1/T_ref))</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeArrheniusKineticFactor(float tempK)
    {
        float safeT = float.IsFinite(tempK) ? Math.Clamp(tempK, 240.0f, 1200.0f) : AmbientCavernTempK;
        float invDelta = (1.0f / safeT) - (1.0f / ReferenceTempK);
        float exponent = Math.Clamp(-KineticActivationEaOverR * invDelta, -6.0f, 6.0f);
        return MathF.Exp(exponent);
    }

    /// <summary>
    /// Computes normalized pH and redox (<c>Eh</c>) catalytic precipitation multiplier [0.05..1.40].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePhRedoxRateFactor(float ph, float redoxEhMv)
    {
        float safePh = float.IsFinite(ph) ? Math.Clamp(ph, MinPh, MaxPh) : DefaultTargetPh;
        float safeEh = float.IsFinite(redoxEhMv) ? Math.Clamp(redoxEhMv, MinRedoxMv, MaxRedoxMv) : DefaultRedoxPotentialMv;

        // Optimal precipitation window around pH 8.4 (Gaussian bell)
        float phDelta = (safePh - 8.4f) / 2.2f;
        float phBell = MathF.Exp(-0.5f * phDelta * phDelta);

        // Optimal sulfide/carbonate Eh window around -160 mV
        float ehDelta = (safeEh + 160.0f) / 360.0f;
        float ehBell = MathF.Exp(-0.5f * ehDelta * ehDelta);

        return Math.Clamp((0.12f + (0.95f * phBell)) * (0.35f + (0.78f * ehBell)), 0.04f, 1.45f);
    }

    /// <summary>
    /// Computes Darcy-Forchheimer scale-clogged hydraulic resistance in <c>kPa*s/kg</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHydraulicResistance(float baseResistanceKpaSecPerKg, float scaleFouling01)
    {
        float safeBase = float.IsFinite(baseResistanceKpaSecPerKg)
            ? Math.Clamp(baseResistanceKpaSecPerKg, 1.0f, 200.0f)
            : DefaultBaseHydraulicResistance;
        float fouling = float.IsFinite(scaleFouling01)
            ? Math.Clamp(scaleFouling01, 0.0f, 1.0f)
            : 0.0f;

        float openFraction = MathF.Max(0.12f, 1.0f - (0.88f * fouling));
        return safeBase / (openFraction * openFraction);
    }

    /// <summary>
    /// Registers a geochemical mineral precipitator and hydrothermal sinter cone at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterPrecipitator(
        Vector3 position,
        float targetPh = DefaultTargetPh,
        float initialDissolvedSoluteGPerL = DefaultInitialSoluteGPerL,
        float redoxPotentialMv = DefaultRedoxPotentialMv,
        float baffleSurfaceAreaM2 = DefaultBaffleSurfaceAreaM2)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safePh = float.IsFinite(targetPh)
            ? Math.Clamp(targetPh, MinPh, MaxPh)
            : DefaultTargetPh;

        float safeSolute = float.IsFinite(initialDissolvedSoluteGPerL)
            ? Math.Clamp(initialDissolvedSoluteGPerL, 0.0f, MaxSoluteGPerL)
            : DefaultInitialSoluteGPerL;

        float safeEh = float.IsFinite(redoxPotentialMv)
            ? Math.Clamp(redoxPotentialMv, MinRedoxMv, MaxRedoxMv)
            : DefaultRedoxPotentialMv;

        float safeArea = float.IsFinite(baffleSurfaceAreaM2)
            ? Math.Clamp(baffleSurfaceAreaM2, 2.0f, 120.0f)
            : DefaultBaffleSurfaceAreaM2;

        float initEq = ComputeEquilibriumSolubilityGPerL(AmbientCavernTempK, safePh, safeEh);
        float initOmega = ComputeSupersaturationOmega(safeSolute, initEq);

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _nucleationCharge01[slot] = initOmega >= NucleationOmegaThreshold ? 0.35f : 0.0f;

        _nodes.Add(new AlchemicalBrineCrystallizerNode
        {
            NodeId = id,
            Position = safePos,
            TargetPh = safePh,
            LocalPh = safePh,
            RedoxPotentialMv = safeEh,
            BrineTempK = AmbientCavernTempK + 18.0f,
            DissolvedSoluteGPerL = safeSolute,
            EquilibriumSolubilityGPerL = initEq,
            SupersaturationOmega = initOmega,
            ArrheniusRateFactor = ComputeArrheniusKineticFactor(AmbientCavernTempK + 18.0f),
            PhRedoxFactor = ComputePhRedoxRateFactor(safePh, safeEh),
            PrecipitationRateKgPerSec = 0.0f,
            BrineFlowKgPerSec = 1.45f,
            InletPressureKpa = 125.0f,
            HydraulicResistanceKpaSecPerKg = DefaultBaseHydraulicResistance,
            ScaleFouling01 = 0.0f,
            SinterConeMassKg = 12.0f,
            RecoveredOreKg = 0.0f,
            TotalHarvestedOreKg = 0.0f,
            BaffleSurfaceAreaM2 = safeArea,
            EffectiveSurfaceAreaM2 = safeArea,
            HeatReleaseKw = 0.0f,
            DescaledCooldownTicks = 0,
            DescaleCount = 0u,
            DominantOreMaterialRaw = (ushort)MaterialId.OreMalachite,
            Status = initOmega >= NucleationOmegaThreshold
                ? AlchemicalBrineCrystallizerStatus.Nucleating
                : AlchemicalBrineCrystallizerStatus.Idle,
            IsActive = 1
        });

        return id;
    }

    /// <summary>
    /// Sets the target brine pH across all active geochemical precipitators.
    /// </summary>
    public void SetTargetPh(float targetPh)
    {
        if (!float.IsFinite(targetPh))
        {
            return;
        }

        float clamped = Math.Clamp(targetPh, MinPh, MaxPh);
        _globalTargetPh = clamped;

        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                nodes[i].TargetPh = clamped;
            }
        }
    }

    /// <summary>
    /// Sets the target brine pH for a specific precipitator unit.
    /// </summary>
    public bool SetUnitTargetPh(uint nodeId, float targetPh)
    {
        if (!float.IsFinite(targetPh))
        {
            return false;
        }

        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].TargetPh = Math.Clamp(targetPh, MinPh, MaxPh);
        return true;
    }

    /// <summary>
    /// Sets the oxidation-reduction potential (Eh in mV) for a specific precipitator unit.
    /// </summary>
    public bool SetUnitRedoxPotentialMv(uint nodeId, float redoxMv)
    {
        if (!float.IsFinite(redoxMv))
        {
            return false;
        }

        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].RedoxPotentialMv = Math.Clamp(redoxMv, MinRedoxMv, MaxRedoxMv);
        return true;
    }

    /// <summary>
    /// Injects hydrothermal pregnant brine solute (g/L) and temperature (K) into <paramref name="nodeId"/>.
    /// </summary>
    public bool InjectHydrothermalBrine(uint nodeId, float soluteGPerL, float tempK)
    {
        if (!float.IsFinite(soluteGPerL) || !float.IsFinite(tempK))
        {
            return false;
        }

        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref AlchemicalBrineCrystallizerNode node = ref nodes[idx];
        node.DissolvedSoluteGPerL = Math.Clamp(node.DissolvedSoluteGPerL + MathF.Max(0.0f, soluteGPerL), 0.0f, MaxSoluteGPerL);
        node.BrineTempK = Math.Clamp(tempK, 240.0f, 1200.0f);
        return true;
    }

    /// <summary>
    /// Harvests recovered hydrothermal sinter ore (kg) from <paramref name="nodeId"/>.
    /// </summary>
    public float HarvestRecoveredOre(uint nodeId)
    {
        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return 0.0f;
        }

        float harvested = nodes[idx].RecoveredOreKg;
        nodes[idx].RecoveredOreKg = 0.0f;
        nodes[idx].TotalHarvestedOreKg += harvested;
        return harvested;
    }

    /// <summary>
    /// Harvests recovered hydrothermal sinter ore (kg) across all active precipitators.
    /// </summary>
    public float HarvestAllRecoveredOre()
    {
        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        float total = 0.0f;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            float harvested = nodes[i].RecoveredOreKg;
            nodes[i].RecoveredOreKg = 0.0f;
            nodes[i].TotalHarvestedOreKg += harvested;
            total += harvested;
        }

        return total;
    }

    /// <summary>
    /// Mechanically/chemically descales mineral crust from <paramref name="nodeId"/>'s crystal baffles,
    /// restoring baseline hydraulic resistance and clearing <see cref="AlchemicalBrineCrystallizerStatus.ScaleFouled"/>.
    /// </summary>
    public bool DescaleNode(uint nodeId)
    {
        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref AlchemicalBrineCrystallizerNode node = ref nodes[idx];
        node.ScaleFouling01 = 0.0f;
        node.HydraulicResistanceKpaSecPerKg = DefaultBaseHydraulicResistance;
        node.EffectiveSurfaceAreaM2 = node.BaffleSurfaceAreaM2;
        node.DescaledCooldownTicks = DescaledCooldownDurationTicks;
        node.DescaleCount++;
        node.Status = AlchemicalBrineCrystallizerStatus.Descaled;
        return true;
    }

    /// <summary>
    /// Descales all active geochemical precipitators.
    /// </summary>
    public int DescaleAll()
    {
        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (DescaleNode(nodes[i].NodeId))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Looks up a geochemical precipitator node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetNode(uint nodeId, out AlchemicalBrineCrystallizerNode node)
    {
        ReadOnlySpan<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsReadOnlySpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                node = nodes[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    /// <summary>
    /// Copies active nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<AlchemicalBrineCrystallizerNode> destination)
    {
        ReadOnlySpan<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Reads the latest published <see cref="AlchemicalBrineCrystallizerSnapshotFrame"/> lock-free via <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public AlchemicalBrineCrystallizerSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>
    /// Attempts to read the latest published <see cref="AlchemicalBrineCrystallizerSnapshotFrame"/> lock-free.
    /// </summary>
    public bool TryGetSnapshot(out AlchemicalBrineCrystallizerSnapshotFrame frame)
    {
        AlchemicalBrineCrystallizerSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>
    /// Clears all registered precipitators and telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_nucleationCharge01, 0, _nucleationCharge01.Length);
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all registered geochemical mineral precipitators by one deterministic 60 Hz micro-tick.
    /// Couples read-only to <paramref name="voxelVolume"/>, optionally to <paramref name="pressurizedHydrology"/>,
    /// <paramref name="unifiedField"/> (or attached <see cref="UnifiedField"/>), and <paramref name="fluxBus"/>
    /// (or attached <see cref="FluxBus"/>), publishing an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public AlchemicalBrineCrystallizerSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        DfPressurizedHydrologyEngine? pressurizedHydrology = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        Span<AlchemicalBrineCrystallizerNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int nucleatingCount = 0;
        int precipitatingCount = 0;
        int fouledCount = 0;
        int descaledCount = 0;
        int coupledVoxels = 0;
        int hydroCoupled = 0;

        float sumTempK = 0.0f;
        float sumPh = 0.0f;
        float sumRedoxMv = 0.0f;
        float sumOmega = 0.0f;
        float maxOmega = 0.0f;
        float totalPrecipRate = 0.0f;
        float totalRecoveredOre = 0.0f;
        float totalHarvestedOre = 0.0f;
        float totalSinterCone = 0.0f;
        float sumFouling = 0.0f;
        float sumResistance = 0.0f;
        float totalFlow = 0.0f;
        float totalHeatKw = 0.0f;
        uint totalDescales = 0u;

        for (int i = 0; i < len; i++)
        {
            ref AlchemicalBrineCrystallizerNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // 1. Sample UnifiedPotentialField & read-only IVoxelVolume neighborhood (zero SetVoxel calls)
            SampleEnvironmentAndCoupleUnifiedField(
                ref node,
                voxelVolume,
                unifiedField,
                out float envTempK,
                out float envSoluteRechargeGPerLPerSec,
                out float envFluidAvailability01,
                out MaterialId envDominantOre,
                out int voxelsSampled);
            coupledVoxels += voxelsSampled;

            if (envDominantOre != MaterialId.None)
            {
                node.DominantOreMaterialRaw = (ushort)envDominantOre;
            }

            // 2. Sample CausalFluxBus thermal and hydrology pressure quanta
            float busThermalFlux = 0.0f;
            float busHydroFlux = 0.0f;
            if (fluxBus != null)
            {
                busThermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                busHydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (!float.IsFinite(busThermalFlux)) busThermalFlux = 0.0f;
                if (!float.IsFinite(busHydroFlux)) busHydroFlux = 0.0f;
            }

            // 3. Optional DfPressurizedHydrologyEngine coupling (head pressure, silt solute, flow damping)
            float hydroHeadKpa = 0.0f;
            float hydroVelocityMps = 0.0f;
            float hydroSiltLoad = 0.0f;
            bool hasHydroCell = SampleHydrologyNeighborhood(
                in node,
                pressurizedHydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out hydroHeadKpa,
                out hydroVelocityMps,
                out hydroSiltLoad);

            if (hasHydroCell)
            {
                hydroCoupled++;
            }

            // 4. Thermal, pH, and redox state evolution
            float thermalDriveK = Math.Clamp(busThermalFlux * 8.5f, 0.0f, 140.0f);
            float targetBrineTempK = Math.Clamp(envTempK + thermalDriveK, 255.0f, 900.0f);
            node.BrineTempK += (targetBrineTempK - node.BrineTempK) * Math.Clamp(1.6f * FixedDeltaTime, 0.0f, 1.0f);

            // pH relaxes toward target dosing pH, mildly buffered toward neutral by fresh water inflow
            float bufferPull = (7.2f - node.LocalPh) * 0.12f * envFluidAvailability01;
            node.LocalPh = Math.Clamp(
                node.LocalPh + (((node.TargetPh - node.LocalPh) * 2.4f + bufferPull) * FixedDeltaTime),
                MinPh,
                MaxPh);

            // Redox Eh (mV) drifts slightly oxidizing under high turbulent inflow, reducing near magma/sulfides
            float targetEh = node.RedoxPotentialMv + (busHydroFlux * 4.0f) - (busThermalFlux * 5.0f);
            node.RedoxPotentialMv = Math.Clamp(
                node.RedoxPotentialMv + (Math.Clamp(targetEh - node.RedoxPotentialMv, -25.0f, 25.0f) * FixedDeltaTime),
                MinRedoxMv,
                MaxRedoxMv);

            // 5. Hydraulic resistance & scale-clogged brine throughput
            float resistance = ComputeHydraulicResistance(DefaultBaseHydraulicResistance, node.ScaleFouling01);
            node.HydraulicResistanceKpaSecPerKg = resistance;
            node.EffectiveSurfaceAreaM2 = node.BaffleSurfaceAreaM2 * Math.Clamp(1.0f - (0.65f * node.ScaleFouling01), 0.15f, 1.0f);

            float drivingHeadKpa = 24.0f
                + (envFluidAvailability01 * 18.0f)
                + hydroHeadKpa
                + (hydroVelocityMps * 12.0f)
                + Math.Clamp(busHydroFlux * 16.0f, 0.0f, 140.0f);

            // Scale fouling raises backpressure while throttling flow
            node.InletPressureKpa = 101.325f + drivingHeadKpa * (1.0f + (0.45f * node.ScaleFouling01));
            float targetFlowKgPerSec = Math.Clamp(drivingHeadKpa / MathF.Max(1.0f, resistance), 0.05f, 12.0f);
            node.BrineFlowKgPerSec += (targetFlowKgPerSec - node.BrineFlowKgPerSec) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);

            // Dissolved hydrothermal mineral recharge from strata + pressurized silt + thermal flux
            float soluteRechargeRate = envSoluteRechargeGPerLPerSec
                + (hydroSiltLoad * 0.24f)
                + (Math.Clamp(busHydroFlux * 0.18f + busThermalFlux * 0.22f, 0.0f, 2.5f));
            node.DissolvedSoluteGPerL = Math.Clamp(
                node.DissolvedSoluteGPerL + (soluteRechargeRate * FixedDeltaTime),
                0.0f,
                MaxSoluteGPerL);

            // 6. Arrhenius solubility-supersaturation kinetics: Omega = C / C_eq(T)
            float eqSol = ComputeEquilibriumSolubilityGPerL(node.BrineTempK, node.LocalPh, node.RedoxPotentialMv);
            float omega = ComputeSupersaturationOmega(node.DissolvedSoluteGPerL, eqSol);
            float arrheniusFactor = ComputeArrheniusKineticFactor(node.BrineTempK);
            float phRedoxFactor = ComputePhRedoxRateFactor(node.LocalPh, node.RedoxPotentialMv);

            node.EquilibriumSolubilityGPerL = eqSol;
            node.SupersaturationOmega = omega;
            node.ArrheniusRateFactor = arrheniusFactor;
            node.PhRedoxFactor = phRedoxFactor;

            if (node.DescaledCooldownTicks > 0)
            {
                node.DescaledCooldownTicks--;
            }

            float precipRateKgPerSec = 0.0f;
            float heatReleaseKw = 0.0f;

            if (node.ScaleFouling01 >= ScaleFouledThreshold01)
            {
                // Scale-clogged baffle channels stall crystal harvest until DescaleNode is triggered
                node.Status = AlchemicalBrineCrystallizerStatus.ScaleFouled;
            }
            else if (omega >= NucleationOmegaThreshold && node.BrineFlowKgPerSec >= 0.08f)
            {
                float excessOmega = omega - 1.0f;
                float flowFactor = Math.Clamp(node.BrineFlowKgPerSec / 1.5f, 0.15f, 2.2f);

                // Heterogeneous nucleation induction before full crystal growth
                _nucleationCharge01[i] = Math.Clamp(
                    _nucleationCharge01[i] + (excessOmega * 0.45f * phRedoxFactor * FixedDeltaTime),
                    0.0f,
                    1.0f);

                if (omega >= CriticalPrecipitationOmega && _nucleationCharge01[i] >= 0.20f)
                {
                    // Second-order surface-controlled crystal growth: R = k0 * A_eff * exp(-Ea/RT) * (Omega-1)^1.35 * f(pH,Eh)
                    float supersatDrive = MathF.Pow(MathF.Min(excessOmega, 16.0f), 1.35f);
                    precipRateKgPerSec = Math.Clamp(
                        0.0042f * node.EffectiveSurfaceAreaM2 * arrheniusFactor * supersatDrive * phRedoxFactor * flowFactor,
                        0.0f,
                        2.5f);

                    float deltaOreKg = precipRateKgPerSec * FixedDeltaTime;
                    // Sinter cone structural travertine grows alongside recoverable crystalline ore
                    node.SinterConeMassKg = Math.Clamp(node.SinterConeMassKg + (deltaOreKg * 0.35f), 0.0f, MaxSinterConeMassPerNodeKg);
                    node.RecoveredOreKg = Math.Clamp(node.RecoveredOreKg + (deltaOreKg * 0.65f), 0.0f, MaxRecoveredOrePerNodeKg);

                    // Deplete dissolved mineral solute proportionally to crystal deposition
                    float soluteDepletion = (deltaOreKg * 1000.0f) / MathF.Max(15.0f, node.BrineFlowKgPerSec * 120.0f);
                    node.DissolvedSoluteGPerL = MathF.Max(0.0f, node.DissolvedSoluteGPerL - soluteDepletion);

                    // Silica/carbonate amorphous scale slowly fouls baffle passages
                    float scaleRatePerSec = 0.0085f * MathF.Min(excessOmega, 8.0f) * (0.4f + (0.6f * (1.0f / MathF.Max(0.35f, phRedoxFactor))));
                    node.ScaleFouling01 = Math.Clamp(node.ScaleFouling01 + (scaleRatePerSec * FixedDeltaTime), 0.0f, 1.0f);

                    // Exothermic heat of crystallization
                    heatReleaseKw = precipRateKgPerSec * ExothermicCrystallizationKjPerKg;

                    node.Status = node.ScaleFouling01 >= ScaleFouledThreshold01
                        ? AlchemicalBrineCrystallizerStatus.ScaleFouled
                        : (node.DescaledCooldownTicks > 0
                            ? AlchemicalBrineCrystallizerStatus.Descaled
                            : AlchemicalBrineCrystallizerStatus.Precipitating);
                }
                else
                {
                    // Induction / seed nucleation regime (1.02 <= Omega < 1.25)
                    precipRateKgPerSec = 0.0004f * node.EffectiveSurfaceAreaM2 * arrheniusFactor * excessOmega * phRedoxFactor;
                    node.SinterConeMassKg = Math.Clamp(node.SinterConeMassKg + (precipRateKgPerSec * FixedDeltaTime * 0.5f), 0.0f, MaxSinterConeMassPerNodeKg);
                    node.ScaleFouling01 = Math.Clamp(node.ScaleFouling01 + (0.0012f * excessOmega * FixedDeltaTime), 0.0f, 1.0f);
                    heatReleaseKw = precipRateKgPerSec * ExothermicCrystallizationKjPerKg;

                    node.Status = node.DescaledCooldownTicks > 0
                        ? AlchemicalBrineCrystallizerStatus.Descaled
                        : AlchemicalBrineCrystallizerStatus.Nucleating;
                }
            }
            else
            {
                _nucleationCharge01[i] = MathF.Max(0.0f, _nucleationCharge01[i] - (0.15f * FixedDeltaTime));
                // Undersaturated acidic flush gently dissolves a tiny trace of scale
                if (omega < 0.85f && node.LocalPh < 5.0f)
                {
                    node.ScaleFouling01 = MathF.Max(0.0f, node.ScaleFouling01 - (0.012f * FixedDeltaTime));
                }

                node.Status = node.DescaledCooldownTicks > 0
                    ? AlchemicalBrineCrystallizerStatus.Descaled
                    : AlchemicalBrineCrystallizerStatus.Idle;
            }

            node.PrecipitationRateKgPerSec = precipRateKgPerSec;
            node.HeatReleaseKw = heatReleaseKw;

            // 7. Write thermal, fluid, and mineral flux back into UnifiedPotentialField (zero SetVoxel)
            if (unifiedField != null)
            {
                WriteFluxToUnifiedField(in node, unifiedField, precipRateKgPerSec, heatReleaseKw);
            }

            // 8. Optional feedback into DfPressurizedHydrologyEngine
            if (hasHydroCell && pressurizedHydrology != null)
            {
                ApplyHydrologyBackpressureFeedback(in node, pressurizedHydrology, hydrologyOffsetX, hydrologyOffsetY, hydrologyOffsetZ);
            }

            // 9. Emit Thermal and HydrologyPressure quanta into CausalFluxBus
            if (fluxBus != null && (microTickIndex % 10UL) == 0UL)
            {
                if (heatReleaseKw > 0.05f)
                {
                    float thermalMag = Math.Clamp(heatReleaseKw * 0.45f, 0.1f, 8.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        thermalMag,
                        6.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                }

                if (node.InletPressureKpa > 112.0f || node.IsScaleFouled)
                {
                    float hydroMag = Math.Clamp((node.InletPressureKpa - 101.325f) * 0.06f, 0.2f, 10.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        hydroMag,
                        6.5f,
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        SourcePillarId));
                }
            }

            // Accumulate summary telemetry
            switch (node.Status)
            {
                case AlchemicalBrineCrystallizerStatus.Nucleating:
                    nucleatingCount++;
                    break;
                case AlchemicalBrineCrystallizerStatus.Precipitating:
                    precipitatingCount++;
                    break;
                case AlchemicalBrineCrystallizerStatus.ScaleFouled:
                    fouledCount++;
                    break;
                case AlchemicalBrineCrystallizerStatus.Descaled:
                    descaledCount++;
                    break;
            }

            sumTempK += node.BrineTempK;
            sumPh += node.LocalPh;
            sumRedoxMv += node.RedoxPotentialMv;
            sumOmega += node.SupersaturationOmega;
            if (node.SupersaturationOmega > maxOmega) maxOmega = node.SupersaturationOmega;
            totalPrecipRate += node.PrecipitationRateKgPerSec;
            totalRecoveredOre += node.RecoveredOreKg;
            totalHarvestedOre += node.TotalHarvestedOreKg;
            totalSinterCone += node.SinterConeMassKg;
            sumFouling += node.ScaleFouling01;
            sumResistance += node.HydraulicResistanceKpaSecPerKg;
            totalFlow += node.BrineFlowKgPerSec;
            totalHeatKw += node.HeatReleaseKw;
            totalDescales += node.DescaleCount;
        }

        _latestSnapshot = new AlchemicalBrineCrystallizerSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            NucleatingNodeCount = nucleatingCount,
            PrecipitatingNodeCount = precipitatingCount,
            ScaleFouledNodeCount = fouledCount,
            DescaledNodeCount = descaledCount,
            MeanBrineTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            MeanLocalPh = activeCount > 0 ? sumPh / activeCount : _globalTargetPh,
            MeanRedoxPotentialMv = activeCount > 0 ? sumRedoxMv / activeCount : DefaultRedoxPotentialMv,
            MeanSupersaturationOmega = activeCount > 0 ? sumOmega / activeCount : 0.0f,
            MaxSupersaturationOmega = maxOmega,
            TotalPrecipitationRateKgPerSec = totalPrecipRate,
            TotalRecoveredOreKg = totalRecoveredOre,
            TotalHarvestedOreKg = totalHarvestedOre,
            TotalSinterConeMassKg = totalSinterCone,
            MeanScaleFouling01 = activeCount > 0 ? sumFouling / activeCount : 0.0f,
            MeanHydraulicResistanceKpaSecPerKg = activeCount > 0 ? sumResistance / activeCount : DefaultBaseHydraulicResistance,
            TotalBrineFlowKgPerSec = totalFlow,
            TotalHeatReleaseKw = totalHeatKw,
            TotalDescaleCycles = totalDescales,
            CoupledVoxelsSampled = coupledVoxels,
            HydrologyCellsCoupled = hydroCoupled
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        AlchemicalBrineCrystallizerSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalTargetPh = _globalTargetPh;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<AlchemicalBrineCrystallizerNode> nodes, uint nodeId)
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleEnvironmentAndCoupleUnifiedField(
        ref AlchemicalBrineCrystallizerNode node,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envSoluteRechargeGPerLPerSec,
        out float envFluidAvailability01,
        out MaterialId dominantOre,
        out int voxelsSampled)
    {
        dominantOre = MaterialId.None;

        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK + 18.0f;
            envSoluteRechargeGPerLPerSec = 0.08f;
            envFluidAvailability01 = 0.55f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int waterCount = 0;
        int magmaCount = 0;
        int mineralVeinCount = 0;
        float tempSumK = 0.0f;
        float fluidMassSumKg = 0.0f;
        float siltMassSumKg = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    MaterialId mat = MaterialId.None;
                    float vTempK = AmbientCavernTempK;

                    if (unifiedField != null)
                    {
                        bool inField = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState uCell);
                        if ((!inField || (uCell.Flags & (ushort)UnifiedCellFlags.InitializedFromVoxel) == 0) && voxelVolume != null)
                        {
                            Voxel vSeed = voxelVolume.GetVoxel(vx, vy, vz);
                            uCell = SeedUnifiedCellFromVoxel(in uCell, in vSeed, inField);
                            unifiedField.SetCell(vx, vy, vz, in uCell);
                        }
                        else if (!inField)
                        {
                            uCell = UnifiedCellState.CreateDefault();
                        }

                        count++;
                        vTempK = uCell.TemperatureKelvin > 0.0f ? uCell.TemperatureKelvin : AmbientCavernTempK;
                        tempSumK += vTempK;
                        fluidMassSumKg += uCell.WaterMassKg;
                        siltMassSumKg += uCell.SiltMassKg;
                        mat = (MaterialId)uCell.MaterialIdRaw;

                        if (mat == MaterialId.LiquidWater || uCell.WaterMassKg > 1.0f)
                        {
                            waterCount++;
                        }
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;
                        vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSumK += vTempK;
                        mat = v.Material;
                        if (mat == MaterialId.LiquidWater)
                        {
                            waterCount++;
                            fluidMassSumKg += 1000.0f * Math.Clamp(v.FluidSlider, 0.1f, 1.0f);
                        }
                    }

                    if (mat == MaterialId.LiquidMagma)
                    {
                        magmaCount++;
                        dominantOre = MaterialId.OreNativeGold;
                    }
                    else if (IsOreOrGemMaterial(mat))
                    {
                        mineralVeinCount++;
                        dominantOre = mat;
                    }
                    else if (dominantOre == MaterialId.None && mat != MaterialId.None && mat != MaterialId.LiquidWater)
                    {
                        dominantOre = MapHostRockToPrecipitatedOre(mat);
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        if (magmaCount > 0)
        {
            envTempK = MathF.Max(envTempK, 420.0f);
        }

        envFluidAvailability01 = Math.Clamp((waterCount * 0.28f) + (fluidMassSumKg / 4000.0f) + 0.25f, 0.10f, 1.0f);
        envSoluteRechargeGPerLPerSec = 0.04f
            + (mineralVeinCount * 0.06f)
            + (magmaCount * 0.18f)
            + (waterCount * 0.03f)
            + Math.Clamp(siltMassSumKg * 0.002f, 0.0f, 0.45f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteFluxToUnifiedField(
        in AlchemicalBrineCrystallizerNode node,
        UnifiedPotentialField unifiedField,
        float precipRateKgPerSec,
        float heatReleaseKw)
    {
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        // Write exothermic crystallization thermal enthalpy + flux without raw SetVoxel bypasses
        if (heatReleaseKw > 0.001f)
        {
            float deltaJ = heatReleaseKw * 1000.0f * FixedDeltaTime;
            unifiedField.AddThermalEnthalpy(cx, cy, cz, deltaJ);
            unifiedField.AccumulateThermalFlux(cx, cy, cz, deltaJ);
        }

        // Write mineral/silt precipitation mass flux & gentle water consumption/circulation flux
        if (precipRateKgPerSec > 0.0001f)
        {
            float mineralDeltaKg = precipRateKgPerSec * FixedDeltaTime;
            unifiedField.AccumulateFluidFlux(cx, cy, cz, -mineralDeltaKg);
            unifiedField.AccumulateTrophicFlux(cx, cy, cz, mineralDeltaKg);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SampleHydrologyNeighborhood(
        in AlchemicalBrineCrystallizerNode node,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float headKpa,
        out float velocityMps,
        out float siltLoad)
    {
        headKpa = 0.0f;
        velocityMps = 0.0f;
        siltLoad = 0.0f;
        if (hydrology == null)
        {
            return false;
        }

        int hx = (int)MathF.Floor(node.Position.X) - offsetX;
        int hy = (int)MathF.Floor(node.Position.Y) - offsetY;
        int hz = (int)MathF.Floor(node.Position.Z) - offsetZ;

        bool found = false;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!hydrology.TryGetCellSample(hx + dx, hy + dy, hz + dz, out DfPressurizedFluidCell cell))
                    {
                        continue;
                    }

                    found = true;
                    if (!cell.IsSolid && cell.HasFluid)
                    {
                        headKpa = MathF.Max(headKpa, cell.PressureHeadKPa);
                        velocityMps = MathF.Max(velocityMps, cell.VelocityMagnitude);
                        siltLoad += (cell.MudSilt + cell.SuspendedSilt) * 0.35f;
                    }
                }
            }
        }

        return found;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyHydrologyBackpressureFeedback(
        in AlchemicalBrineCrystallizerNode node,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        int hx = (int)MathF.Floor(node.Position.X) - offsetX;
        int hy = (int)MathF.Floor(node.Position.Y) - offsetY;
        int hz = (int)MathF.Floor(node.Position.Z) - offsetZ;
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return;
        }

        ref DfPressurizedFluidCell cell = ref hydrology.GetCell(hx, hy, hz);
        if (cell.IsSolid || !cell.HasFluid)
        {
            return;
        }

        // Scale fouling induces localized hydraulic velocity damping & elevated backpressure head
        float damping = Math.Clamp(1.0f - (0.35f * node.ScaleFouling01 * FixedDeltaTime * 10.0f), 0.70f, 1.0f);
        cell.FlowVelocityX *= damping;
        cell.FlowVelocityY *= damping;
        cell.FlowVelocityZ *= damping;

        if (node.ScaleFouling01 > 0.25f)
        {
            cell.PressureHeadKPa = Math.Clamp(
                cell.PressureHeadKPa + (node.ScaleFouling01 * 2.5f * FixedDeltaTime),
                0.0f,
                1500.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UnifiedCellState SeedUnifiedCellFromVoxel(in UnifiedCellState existing, in Voxel v, bool hadCell)
    {
        UnifiedCellState uCell = hadCell ? existing : UnifiedCellState.CreateDefault();
        uCell.MaterialIdRaw = (ushort)v.Material;
        uCell.Flags |= (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.InitializedFromVoxel);
        if (v.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (v.IsFluid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (v.Material == MaterialId.LiquidWater && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = MathF.Max(1.0f, v.FluidSlider * 1000.0f);
            uCell.HydrostaticHeadMeters = uCell.WaterMassKg / 1000.0f;
        }

        uCell.SubstrateMoisture01 = Math.Clamp(v.Sliders.MoistureSlider, 0.0f, 1.0f);
        uCell.ThermalConductivityWmk = v.IsFluid ? 0.6f : (v.IsSolid ? 2.5f : 0.8f);

        float tempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = tempK;
        uCell.ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        return uCell;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOreOrGemMaterial(MaterialId mat) =>
        ((ushort)mat >= 300 && (ushort)mat <= 399);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId MapHostRockToPrecipitatedOre(MaterialId hostRock) => hostRock switch
    {
        MaterialId.RockLimestone or MaterialId.RockDolomite or MaterialId.RockMarble => MaterialId.OreMalachite,
        MaterialId.RockSandstone or MaterialId.RockShale or MaterialId.RockMudstone => MaterialId.OreHematite,
        MaterialId.RockBasalt or MaterialId.RockObsidian or MaterialId.RockGranite => MaterialId.OreTetrahedrite,
        MaterialId.RockQuartzite or MaterialId.RockGneiss => MaterialId.GemCrystal,
        MaterialId.RockSlate or MaterialId.RockSchist => MaterialId.OreGalena,
        _ => MaterialId.OreMalachite
    };
}

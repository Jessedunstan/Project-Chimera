using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational ward state of an <see cref="ObsidianPrismGateNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum ObsidianGateSealState : byte
{
    UnsealedDormant = 0,
    Attuning = 1,
    PrismRefracting = 2,
    RuneLocked = 3,
    WardBarrierActive = 4,
    IntrusionDeterring = 5,
    MistSaturated = 6
}

/// <summary>
/// Carved dwarven runic harmonic register governing an obsidian prism archway's refraction band.
/// </summary>
public enum PrismRuneHarmonic : byte
{
    ObsidianLow = 0,
    ShadowUmbra = 1,
    AetherRefract = 2,
    CrystallineWard = 3
}

/// <summary>
/// Unmanaged optical refraction beam linking two coupled <see cref="ObsidianPrismGateNode"/> archways.
/// Pure C#, 4-byte packed for zero-GC contiguous snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianPrismRefractionBeam
{
    public uint SourceGateId;
    public uint TargetGateId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float RefractionClarity01;
    public float BarrierFlux;
    public float BeamLengthMeters;
    public float PhaseOffsetRad;
    public byte IsActive;
    public byte IsTerrainOccluded;
    public ushort Reserved;

    /// <summary>True when solid cavern stone occludes the direct inter-gate refraction chord.</summary>
    public readonly bool HasTerrainOcclusion => IsTerrainOccluded != 0;
}

/// <summary>
/// Unmanaged faceted obsidian prism archway &amp; rune-seal ward node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ObsidianPrismGateEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianPrismGateNode
{
    public uint GateId;
    public Vector3 Position;
    public float FacingYawRad;
    public float ApertureWidthMeters;
    public float ApertureHeightMeters;
    public float FacetedRefractionIndex;
    public float PrismRefractionGain01;
    public float RuneSealThreshold01;
    public float RuneSealCharge01;
    public float ShadowMistDensityKg;
    public float ShadowMistAttenuation01;
    public float LightBarrierIntegrity01;
    public float IntrusionThreatFlux;
    public float DeterrenceImpulseNs;
    public float TotalDeterrenceImpulseNs;
    public float TotalMistClearedKg;
    public float WardRadiusMeters;
    public int CoupledArcCount;
    public int SampledVoxelsCount;
    public ObsidianGateSealState SealState;
    public PrismRuneHarmonic RuneBand;
    public byte IsActive;
    public byte IsRuneSealLocked;
    public byte IsBarrierEngaged;
    public byte HasBasaltGrounding;
    public ushort Reserved;

    /// <summary>True when the cavern light-barrier ward plane is actively sealing the archway.</summary>
    public readonly bool IsWardBarrierActive =>
        IsBarrierEngaged != 0 && LightBarrierIntegrity01 >= ObsidianPrismGateEngine.MinBarrierIntegrity01;

    /// <summary>True when the prism gate is actively repelling subterranean intrusion energy.</summary>
    public readonly bool IsDeterringIntrusion => SealState == ObsidianGateSealState.IntrusionDeterring;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="ObsidianPrismGateEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianPrismGateSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveGateCount;
    public int ActiveRefractionBeamCount;
    public int LockedGateCount;
    public int BarrierActiveCount;
    public int IntrusionDeterringCount;
    public float MeanPrismRefractionGain01;
    public float MeanRuneSealCharge01;
    public float MeanShadowMistAttenuation01;
    public float MeanLightBarrierIntegrity01;
    public float TotalDeterrenceImpulseNs;
    public float TotalMistClearedKg;
    public float GlobalPrismPhaseRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class ObsidianPrismGateSnapshot
{
    public bool Initialized;
    public ObsidianPrismGateSnapshotFrame Frame;
    public readonly ObsidianPrismGateNode[] Gates =
        new ObsidianPrismGateNode[ObsidianPrismGateEngine.MaxGates];
    public readonly ObsidianPrismRefractionBeam[] Beams =
        new ObsidianPrismRefractionBeam[ObsidianPrismGateEngine.MaxRefractionBeams];
    public int GateCount;
    public int BeamCount;

    public void CopyFrom(
        in ObsidianPrismGateSnapshotFrame frame,
        ReadOnlySpan<ObsidianPrismGateNode> sourceGates,
        ReadOnlySpan<ObsidianPrismRefractionBeam> sourceBeams)
    {
        Initialized = true;
        Frame = frame;

        int gCount = Math.Min(sourceGates.Length, Gates.Length);
        sourceGates.Slice(0, gCount).CopyTo(Gates);
        GateCount = gCount;

        int bCount = Math.Min(sourceBeams.Length, Beams.Length);
        sourceBeams.Slice(0, bCount).CopyTo(Beams);
        BeamCount = bCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation faceted obsidian prism gate engine.
/// Models faceted obsidian optical refraction gating, dwarven rune-seal threshold locking,
/// Beer-Lambert shadow-mist attenuation, cavern light-barrier ward seals, and subterranean
/// intrusion deterrence coupled to <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class ObsidianPrismGateEngine
{
    public const int MaxGates = 16;
    public const int MaxRefractionBeams = 32;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float PrismCycleSeconds = 20.0f;
    public const float DefaultApertureWidthMeters = 2.6f;
    public const float DefaultApertureHeightMeters = 3.2f;
    public const float MinApertureMeters = 1.4f;
    public const float MaxApertureMeters = 6.0f;

    public const float DefaultRefractionIndex = 1.78f;
    public const float MinRefractionIndex = 1.38f;
    public const float MaxRefractionIndex = 2.25f;

    public const float DefaultRuneSealThreshold01 = 0.56f;
    public const float MinRuneSealThreshold01 = 0.20f;
    public const float MaxRuneSealThreshold01 = 0.92f;
    public const float MinBarrierIntegrity01 = 0.25f;

    public const float DefaultWardRadiusMeters = 14.0f;
    public const float MinWardRadiusMeters = 4.0f;
    public const float MaxWardRadiusMeters = 28.0f;

    public const float ShadowMistExtinctionCoeff = 0.85f;
    public const float MistPurifyRateKgPerSec = 0.28f;
    public const float IntrusionDampRatePaPerSec = 38.0f;

    private const int ApertureSampleCount = 4;

    private readonly ObsidianPrismGateNode[] _gates = new ObsidianPrismGateNode[MaxGates];
    private readonly ObsidianPrismRefractionBeam[] _beams = new ObsidianPrismRefractionBeam[MaxRefractionBeams];
    private int _gateCount;
    private int _beamCount;
    private uint _nextGateId = 1;
    private float _globalPrismPhaseOffsetRad;
    private ObsidianPrismGateSnapshotFrame _latestFrame;

    private readonly ObsidianPrismGateSnapshot _backBufferA = new();
    private readonly ObsidianPrismGateSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<ObsidianPrismGateSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public ObsidianPrismGateEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<ObsidianPrismGateSnapshot>(_backBufferA);
    }

    public int GateCount => _gateCount;
    public int BeamCount => _beamCount;
    public float GlobalPrismPhaseOffsetRad => _globalPrismPhaseOffsetRad;
    public ref readonly ObsidianPrismGateSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<ObsidianPrismGateNode> Gates => _gates.AsSpan(0, _gateCount);
    public ReadOnlySpan<ObsidianPrismRefractionBeam> Beams => _beams.AsSpan(0, _beamCount);
    public DoubleBufferedSnapshot<ObsidianPrismGateSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_gates, 0, _gates.Length);
        Array.Clear(_beams, 0, _beams.Length);
        _gateCount = 0;
        _beamCount = 0;
        _nextGateId = 1;
        _globalPrismPhaseOffsetRad = 0.0f;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<ObsidianPrismGateNode>.Empty,
            ReadOnlySpan<ObsidianPrismRefractionBeam>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<ObsidianPrismGateNode>.Empty,
            ReadOnlySpan<ObsidianPrismRefractionBeam>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public void SetPhaseOffset(float offsetRad)
    {
        if (!float.IsFinite(offsetRad)) return;
        float wrapped = offsetRad % MathF.Tau;
        if (wrapped < 0.0f) wrapped += MathF.Tau;
        _globalPrismPhaseOffsetRad = wrapped;
    }

    public uint RegisterGate(
        Vector3 position,
        float facingYawRad = 0.0f,
        float apertureWidthMeters = DefaultApertureWidthMeters,
        float apertureHeightMeters = DefaultApertureHeightMeters,
        float runeSealThreshold01 = DefaultRuneSealThreshold01,
        float initialCharge01 = 0.88f,
        float wardRadiusMeters = DefaultWardRadiusMeters,
        PrismRuneHarmonic runeBand = PrismRuneHarmonic.AetherRefract)
    {
        if (_gateCount >= MaxGates) return 0;
        if (!IsFiniteVector(position)) return 0;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeWidth = float.IsFinite(apertureWidthMeters)
            ? Math.Clamp(apertureWidthMeters, MinApertureMeters, MaxApertureMeters)
            : DefaultApertureWidthMeters;
        float safeHeight = float.IsFinite(apertureHeightMeters)
            ? Math.Clamp(apertureHeightMeters, MinApertureMeters, MaxApertureMeters)
            : DefaultApertureHeightMeters;
        float safeThreshold = float.IsFinite(runeSealThreshold01)
            ? Math.Clamp(runeSealThreshold01, MinRuneSealThreshold01, MaxRuneSealThreshold01)
            : DefaultRuneSealThreshold01;
        float safeCharge = float.IsFinite(initialCharge01)
            ? Math.Clamp(initialCharge01, 0.0f, 1.0f)
            : 0.88f;
        float safeRadius = float.IsFinite(wardRadiusMeters)
            ? Math.Clamp(wardRadiusMeters, MinWardRadiusMeters, MaxWardRadiusMeters)
            : DefaultWardRadiusMeters;

        uint id = _nextGateId++;
        bool locked = safeCharge >= safeThreshold;
        ref ObsidianPrismGateNode gate = ref _gates[_gateCount];
        gate = new ObsidianPrismGateNode
        {
            GateId = id,
            Position = position,
            FacingYawRad = safeYaw,
            ApertureWidthMeters = safeWidth,
            ApertureHeightMeters = safeHeight,
            FacetedRefractionIndex = DefaultRefractionIndex,
            PrismRefractionGain01 = ComputeFacetRefractionEfficiency(DefaultRefractionIndex),
            RuneSealThreshold01 = safeThreshold,
            RuneSealCharge01 = safeCharge,
            ShadowMistDensityKg = 0.0f,
            ShadowMistAttenuation01 = 1.0f,
            LightBarrierIntegrity01 = locked ? safeCharge : 0.0f,
            IntrusionThreatFlux = 0.0f,
            DeterrenceImpulseNs = 0.0f,
            TotalDeterrenceImpulseNs = 0.0f,
            TotalMistClearedKg = 0.0f,
            WardRadiusMeters = safeRadius,
            CoupledArcCount = 0,
            SampledVoxelsCount = 0,
            SealState = locked ? ObsidianGateSealState.WardBarrierActive : ObsidianGateSealState.Attuning,
            RuneBand = runeBand,
            IsActive = 1,
            IsRuneSealLocked = locked ? (byte)1 : (byte)0,
            IsBarrierEngaged = locked ? (byte)1 : (byte)0,
            HasBasaltGrounding = 1,
            Reserved = 0
        };

        _gateCount++;
        return id;
    }

    public bool TrySetRuneSealLock(uint gateId, bool locked)
    {
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;

        ref ObsidianPrismGateNode gate = ref _gates[idx];
        gate.IsRuneSealLocked = locked ? (byte)1 : (byte)0;
        if (!locked)
        {
            gate.IsBarrierEngaged = 0;
        }
        else if (gate.RuneSealCharge01 >= gate.RuneSealThreshold01 * 0.65f)
        {
            gate.IsBarrierEngaged = 1;
        }

        return true;
    }

    public bool TrySetRuneSealThreshold(uint gateId, float threshold01)
    {
        if (!float.IsFinite(threshold01)) return false;
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;

        _gates[idx].RuneSealThreshold01 = Math.Clamp(
            threshold01,
            MinRuneSealThreshold01,
            MaxRuneSealThreshold01);
        return true;
    }

    public bool TryAttunePrismFacet(
        uint gateId,
        float refractionIndex,
        PrismRuneHarmonic? runeBand = null)
    {
        if (!float.IsFinite(refractionIndex)) return false;
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;

        float clamped = Math.Clamp(refractionIndex, MinRefractionIndex, MaxRefractionIndex);
        _gates[idx].FacetedRefractionIndex = clamped;
        _gates[idx].RuneBand = runeBand ?? ClassifyRuneBand(clamped);
        return true;
    }

    public bool TryPulseBarrier(uint gateId, float chargeBoost01 = 0.35f)
    {
        if (!float.IsFinite(chargeBoost01)) return false;
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;

        ref ObsidianPrismGateNode gate = ref _gates[idx];
        gate.RuneSealCharge01 = Math.Clamp(
            gate.RuneSealCharge01 + MathF.Abs(chargeBoost01),
            0.0f,
            1.0f);
        if (gate.RuneSealCharge01 >= gate.RuneSealThreshold01)
        {
            gate.IsRuneSealLocked = 1;
            gate.IsBarrierEngaged = 1;
        }
        return true;
    }

    public bool TryGetGate(uint gateId, out ObsidianPrismGateNode gate)
    {
        int idx = FindGateIndex(gateId);
        if (idx < 0)
        {
            gate = default;
            return false;
        }

        gate = _gates[idx];
        return true;
    }

    private int FindGateIndex(uint gateId)
    {
        for (int i = 0; i < _gateCount; i++)
        {
            if (_gates[i].GateId == gateId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Faceted Refraction, Mist Attenuation & Runic Band Harmonics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PrismRuneHarmonic ClassifyRuneBand(float refractionIndex)
    {
        if (refractionIndex < 1.56f) return PrismRuneHarmonic.ObsidianLow;
        if (refractionIndex < 1.74f) return PrismRuneHarmonic.ShadowUmbra;
        if (refractionIndex < 1.96f) return PrismRuneHarmonic.AetherRefract;
        return PrismRuneHarmonic.CrystallineWard;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePrismPhase(ulong microTickIndex, float phaseOffsetRad)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        double raw = (elapsedSec * (Math.PI * 2.0 / PrismCycleSeconds)) + phaseOffsetRad;
        double wrapped = raw % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;
        return (float)wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeFacetRefractionEfficiency(float refractionIndex)
    {
        if (!float.IsFinite(refractionIndex)) return 0.5f;
        float clamped = Math.Clamp(refractionIndex, MinRefractionIndex, MaxRefractionIndex);
        // Faceted obsidian prism peaks at critical internal reflection (~1.78 index)
        float delta = clamped - DefaultRefractionIndex;
        float gaussian = MathF.Exp(-(delta * delta) / (0.42f * 0.42f));
        return Math.Clamp(0.45f + (0.55f * gaussian), 0.35f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeShadowMistAttenuation(float mistDensityKg, float refractionGain01)
    {
        if (!float.IsFinite(mistDensityKg) || mistDensityKg <= 0.0f) return 1.0f;
        float prismPierce = 0.65f + (0.35f * Math.Clamp(refractionGain01, 0.0f, 1.0f));
        float opticalDepth = (mistDensityKg * ShadowMistExtinctionCoeff) / prismPierce;
        return Math.Clamp(MathF.Exp(-opticalDepth), 0.10f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCategoryBasaltResonance(MaterialCategory category)
    {
        return category switch
        {
            MaterialCategory.IgneousExtrusiveRock => 1.16f,
            MaterialCategory.IgneousIntrusiveRock => 1.10f,
            MaterialCategory.Gem => 1.14f,
            MaterialCategory.MetamorphicRock => 1.04f,
            MaterialCategory.SedimentaryRock => 0.96f,
            MaterialCategory.Ore => 1.02f,
            MaterialCategory.Metal => 0.98f,
            MaterialCategory.Soil => 0.84f,
            MaterialCategory.Organic => 0.78f,
            _ => 0.66f
        };
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        float globalPhaseRad = ComputePrismPhase(microTickIndex, _globalPrismPhaseOffsetRad);
        Span<ObsidianPrismGateNode> gates = _gates.AsSpan(0, _gateCount);

        // Pass 1: Basalt/obsidian grounding, shadow-mist sampling & Beer-Lambert attenuation, refraction gating
        for (int i = 0; i < gates.Length; i++)
        {
            ref ObsidianPrismGateNode gate = ref gates[i];
            if (gate.IsActive == 0) continue;

            gate.CoupledArcCount = 0;
            gate.SampledVoxelsCount = 0;

            float groundingFactor = 1.02f;
            bool grounded = true;
            if (voxelWorld != null)
            {
                int gx = (int)MathF.Floor(gate.Position.X);
                int gy = (int)MathF.Floor(gate.Position.Y - 0.65f);
                int gz = (int)MathF.Floor(gate.Position.Z);
                Voxel baseVoxel = voxelWorld.GetVoxel(gx, gy, gz);
                gate.SampledVoxelsCount++;

                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetCategory(baseVoxel.Material);
                    groundingFactor = ComputeCategoryBasaltResonance(cat);
                    grounded = true;
                }
                else
                {
                    groundingFactor = 0.68f;
                    grounded = false;
                }
            }
            gate.HasBasaltGrounding = grounded ? (byte)1 : (byte)0;

            // Sample shadow-mist / steam / mycelial spore density across the archway aperture ring
            float mistDensityKg = 0.0f;
            if (unifiedField != null)
            {
                int baseX = (int)MathF.Floor(gate.Position.X);
                int baseY = (int)MathF.Floor(gate.Position.Y + (gate.ApertureHeightMeters * 0.45f));
                int baseZ = (int)MathF.Floor(gate.Position.Z);
                int spanHalf = Math.Clamp((int)MathF.Round(gate.ApertureWidthMeters * 0.5f), 1, 3);
                uint phaseMix = (uint)(microTickIndex + (ulong)(gate.GateId * 13U));

                for (int s = 0; s < ApertureSampleCount; s++)
                {
                    int slot = (int)((phaseMix + (uint)(s * 2)) & 7U);
                    GetDeterministicApertureOffset(slot, spanHalf, out int ox, out int oz);
                    int wy = baseY + ((s & 1) == 0 ? 0 : 1);
                    if (unifiedField.TryGetCell(baseX + ox, wy, baseZ + oz, out UnifiedCellState cell))
                    {
                        gate.SampledVoxelsCount++;
                        float steam = float.IsFinite(cell.SteamMassKg) ? MathF.Max(0.0f, cell.SteamMassKg) : 0.0f;
                        float mycelial = float.IsFinite(cell.MycelialCharge01) ? Math.Clamp(cell.MycelialCharge01, 0.0f, 1.0f) : 0.0f;
                        float carbon = float.IsFinite(cell.NutrientCarbonMassKg) ? MathF.Max(0.0f, cell.NutrientCarbonMassKg) : 0.0f;
                        mistDensityKg += (steam * 0.35f) + (mycelial * 0.55f) + (carbon * 0.15f);
                    }
                }
                mistDensityKg /= ApertureSampleCount;
            }

            gate.ShadowMistDensityKg = mistDensityKg;

            float facetEff = ComputeFacetRefractionEfficiency(gate.FacetedRefractionIndex);
            float phaseRipple = 0.90f + (0.10f * MathF.Sin(globalPhaseRad + (gate.GateId * 0.72f)));
            float mistAtten = ComputeShadowMistAttenuation(mistDensityKg, facetEff);
            gate.ShadowMistAttenuation01 = mistAtten;

            float targetRefraction = Math.Clamp(facetEff * groundingFactor * mistAtten * phaseRipple, 0.08f, 1.0f);
            gate.PrismRefractionGain01 = Math.Clamp(
                gate.PrismRefractionGain01 + ((targetRefraction - gate.PrismRefractionGain01) * 0.18f),
                0.0f,
                1.0f);

            // Continuous rune-seal charge equilibrium: faceted refraction charges the seal; dense mist drains it
            float chargeInflowPerSec = 0.042f * gate.PrismRefractionGain01;
            float mistDrainPerSec = 0.015f + (0.048f * (1.0f - mistAtten));
            float netChargeDelta = (chargeInflowPerSec - mistDrainPerSec) * FixedDeltaTime;
            gate.RuneSealCharge01 = Math.Clamp(gate.RuneSealCharge01 + netChargeDelta, 0.0f, 1.0f);
        }

        // Pass 2: Inter-gate faceted prism refraction beams
        _beamCount = 0;
        for (int i = 0; i < gates.Length; i++)
        {
            ref ObsidianPrismGateNode a = ref gates[i];
            if (a.IsActive == 0 || a.PrismRefractionGain01 <= 0.15f) continue;

            for (int j = i + 1; j < gates.Length; j++)
            {
                ref ObsidianPrismGateNode b = ref gates[j];
                if (b.IsActive == 0 || b.PrismRefractionGain01 <= 0.15f) continue;

                float maxRange = MathF.Max(a.WardRadiusMeters, b.WardRadiusMeters) * 1.45f;
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxRange * maxRange || distSq < 0.09f) continue;

                float dist = MathF.Sqrt(distSq);
                float proximity01 = Math.Clamp(1.0f - (dist / (maxRange * 1.15f)), 0.15f, 1.0f);
                float indexMatch01 = Math.Clamp(
                    1.0f - (MathF.Abs(a.FacetedRefractionIndex - b.FacetedRefractionIndex) * 0.65f),
                    0.30f,
                    1.0f);

                byte occluded = 0;
                float stoneFactor = 1.0f;
                Vector3 origin = a.Position + new Vector3(0.0f, a.ApertureHeightMeters * 0.78f, 0.0f);
                Vector3 target = b.Position + new Vector3(0.0f, b.ApertureHeightMeters * 0.78f, 0.0f);

                if (voxelWorld != null)
                {
                    Vector3 dir = Vector3.Normalize(target - origin);
                    if (VoxelRaycast.Cast(voxelWorld, origin, dir, dist, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        if (!hit.Voxel.IsTransparent)
                        {
                            occluded = 1;
                            stoneFactor = 0.42f;
                        }
                    }
                    a.SampledVoxelsCount++;
                    b.SampledVoxelsCount++;
                }

                float mistPair01 = 0.5f * (a.ShadowMistAttenuation01 + b.ShadowMistAttenuation01);
                float clarity01 = Math.Clamp(
                    proximity01 * indexMatch01 * mistPair01 * stoneFactor * 1.12f,
                    0.0f,
                    1.0f);
                if (clarity01 <= 0.10f) continue;

                a.CoupledArcCount++;
                b.CoupledArcCount++;

                if (_beamCount < MaxRefractionBeams)
                {
                    ref ObsidianPrismRefractionBeam beam = ref _beams[_beamCount++];
                    beam = new ObsidianPrismRefractionBeam
                    {
                        SourceGateId = a.GateId,
                        TargetGateId = b.GateId,
                        Origin = origin,
                        TerminalPoint = target,
                        RefractionClarity01 = clarity01,
                        BarrierFlux = clarity01 * (a.PrismRefractionGain01 + b.PrismRefractionGain01) * 6.5f,
                        BeamLengthMeters = dist,
                        PhaseOffsetRad = ((a.GateId + b.GateId) * 0.785398f) % MathF.Tau,
                        IsActive = 1,
                        IsTerrainOccluded = occluded,
                        Reserved = 0
                    };
                }
            }
        }

        // Pass 3: Rune-seal threshold locking, cavern light-barrier ward & subterranean intrusion deterrence
        int activeCount = 0;
        int lockedCount = 0;
        int barrierActiveCount = 0;
        int deterringCount = 0;
        float sumRefraction = 0.0f;
        float sumCharge = 0.0f;
        float sumMistAtten = 0.0f;
        float sumBarrier = 0.0f;
        float totalDeterrence = 0.0f;
        float totalMistCleared = 0.0f;
        int totalVoxelsStepped = 0;

        for (int i = 0; i < gates.Length; i++)
        {
            ref ObsidianPrismGateNode gate = ref gates[i];
            if (gate.IsActive == 0) continue;
            activeCount++;

            // 3a. Rune-seal threshold lock with hysteresis band
            if (gate.IsRuneSealLocked == 0 && gate.RuneSealCharge01 >= gate.RuneSealThreshold01)
            {
                gate.IsRuneSealLocked = 1;
            }
            else if (gate.IsRuneSealLocked != 0 && gate.RuneSealCharge01 < gate.RuneSealThreshold01 * 0.55f)
            {
                gate.IsRuneSealLocked = 0;
            }

            bool barrierShouldEngage = gate.IsRuneSealLocked != 0 &&
                                       gate.PrismRefractionGain01 > 0.16f &&
                                       gate.RuneSealCharge01 >= gate.RuneSealThreshold01 * 0.55f;
            gate.IsBarrierEngaged = barrierShouldEngage ? (byte)1 : (byte)0;

            float beamSynergy = 1.0f + MathF.Min(0.28f, gate.CoupledArcCount * 0.10f);
            float targetBarrier = barrierShouldEngage
                ? Math.Clamp(gate.PrismRefractionGain01 * gate.ShadowMistAttenuation01 * beamSynergy, 0.0f, 1.0f)
                : 0.0f;
            gate.LightBarrierIntegrity01 = Math.Clamp(
                gate.LightBarrierIntegrity01 + ((targetBarrier - gate.LightBarrierIntegrity01) * 0.22f),
                0.0f,
                1.0f);

            // 3b. Shadow-mist purification & subterranean intrusion deterrence
            float mistClearedStepKg = 0.0f;
            float intrusionThreat = 0.0f;
            float deterrenceStepNs = 0.0f;

            if (fluxBus != null)
            {
                float shock = fluxBus.Sample(gate.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                float seismic = fluxBus.Sample(gate.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                float caveIn = fluxBus.Sample(gate.Position, CausalFluxKind.StructuralCaveIn, microTickIndex);
                if (float.IsFinite(shock) && shock > 0.0f) intrusionThreat += shock;
                if (float.IsFinite(seismic) && seismic > 0.0f) intrusionThreat += seismic;
                if (float.IsFinite(caveIn) && caveIn > 0.0f) intrusionThreat += caveIn * 1.15f;
            }

            if (unifiedField != null && gate.LightBarrierIntegrity01 > 0.08f)
            {
                int baseX = (int)MathF.Floor(gate.Position.X);
                int baseY = (int)MathF.Floor(gate.Position.Y + 1.0f);
                int baseZ = (int)MathF.Floor(gate.Position.Z);
                int wardRing = Math.Clamp((int)MathF.Round(gate.WardRadiusMeters * 0.30f), 2, 5);
                uint phaseMix = (uint)(microTickIndex + (ulong)(gate.GateId * 19U));

                for (int s = 0; s < ApertureSampleCount; s++)
                {
                    int slot = (int)((phaseMix + (uint)(s * 3)) & 7U);
                    GetDeterministicApertureOffset(slot, wardRing, out int ox, out int oz);
                    int wx = baseX + ox;
                    int wy = baseY + (s & 1);
                    int wz = baseZ + oz;

                    if (unifiedField.TryGetCell(wx, wy, wz, out UnifiedCellState cell))
                    {
                        gate.SampledVoxelsCount++;

                        // Purify shadow-mist / excess mycelial carbon flux within the prism ward
                        float mycelial = float.IsFinite(cell.MycelialCharge01)
                            ? Math.Clamp(cell.MycelialCharge01, 0.0f, 1.0f)
                            : 0.0f;
                        float carbon = float.IsFinite(cell.NutrientCarbonMassKg)
                            ? MathF.Max(0.0f, cell.NutrientCarbonMassKg)
                            : 0.0f;

                        if (mycelial > 0.18f || carbon > 0.05f)
                        {
                            float purifyCap = MistPurifyRateKgPerSec * gate.LightBarrierIntegrity01 * FixedDeltaTime;
                            float purified = MathF.Min((mycelial * 0.30f) + (carbon * 0.18f), purifyCap);
                            if (purified > 1e-6f)
                            {
                                unifiedField.AccumulateTrophicFlux(wx, wy, wz, -purified);
                                mistClearedStepKg += purified;
                            }
                            intrusionThreat += mycelial * 0.65f;
                        }

                        // Subterranean intrusion deterrence: damp seismic wave & elastic intrusion stress
                        float stress = float.IsFinite(cell.ElasticStressPa) ? MathF.Abs(cell.ElasticStressPa) : 0.0f;
                        float waveVel = float.IsFinite(cell.SeismicWaveVelocity) ? MathF.Abs(cell.SeismicWaveVelocity) : 0.0f;
                        if (stress > 1.2f || waveVel > 0.015f)
                        {
                            float dampCap = IntrusionDampRatePaPerSec * gate.LightBarrierIntegrity01 * FixedDeltaTime;
                            float damped = MathF.Min((stress * 0.30f) + (waveVel * 11.0f), dampCap);
                            if (damped > 1e-5f)
                            {
                                unifiedField.AccumulateStressImpulse(wx, wy, wz, -damped);
                                deterrenceStepNs += damped;
                            }
                        }
                    }
                }
            }

            if (intrusionThreat > 0.05f && gate.LightBarrierIntegrity01 > 0.12f)
            {
                float repelled = MathF.Min(
                    intrusionThreat * 0.55f,
                    IntrusionDampRatePaPerSec * gate.LightBarrierIntegrity01 * FixedDeltaTime);
                deterrenceStepNs += repelled;
            }

            gate.IntrusionThreatFlux = intrusionThreat;
            gate.DeterrenceImpulseNs = deterrenceStepNs;
            gate.TotalDeterrenceImpulseNs += deterrenceStepNs;
            gate.TotalMistClearedKg += mistClearedStepKg;

            // Emit counter-ward pulse into CausalFluxBus when barrier actively repels intrusion or anchors ward
            if (fluxBus != null &&
                gate.LightBarrierIntegrity01 > 0.25f &&
                ((microTickIndex % 20UL) == 0UL || deterrenceStepNs > 0.08f))
            {
                float wardMagnitude = Math.Clamp(
                    (gate.LightBarrierIntegrity01 * 2.2f) + (deterrenceStepNs * 0.45f),
                    0.25f,
                    9.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    gate.Position + new Vector3(0.0f, gate.ApertureHeightMeters * 0.5f, 0.0f),
                    wardMagnitude,
                    gate.WardRadiusMeters,
                    microTickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 12));
            }

            // 3c. Classify operational seal state
            if (gate.ShadowMistAttenuation01 < 0.35f && gate.RuneSealCharge01 < gate.RuneSealThreshold01 * 0.55f)
            {
                gate.SealState = ObsidianGateSealState.MistSaturated;
            }
            else if (deterrenceStepNs > 0.05f || intrusionThreat > 0.35f)
            {
                gate.SealState = ObsidianGateSealState.IntrusionDeterring;
                deterringCount++;
            }
            else if (gate.IsWardBarrierActive)
            {
                gate.SealState = ObsidianGateSealState.WardBarrierActive;
                barrierActiveCount++;
            }
            else if (gate.IsRuneSealLocked != 0)
            {
                gate.SealState = ObsidianGateSealState.RuneLocked;
            }
            else if (gate.PrismRefractionGain01 >= 0.45f)
            {
                gate.SealState = ObsidianGateSealState.PrismRefracting;
            }
            else if (gate.RuneSealCharge01 >= 0.10f)
            {
                gate.SealState = ObsidianGateSealState.Attuning;
            }
            else
            {
                gate.SealState = ObsidianGateSealState.UnsealedDormant;
            }

            if (gate.IsRuneSealLocked != 0) lockedCount++;

            sumRefraction += gate.PrismRefractionGain01;
            sumCharge += gate.RuneSealCharge01;
            sumMistAtten += gate.ShadowMistAttenuation01;
            sumBarrier += gate.LightBarrierIntegrity01;
            totalDeterrence += gate.TotalDeterrenceImpulseNs;
            totalMistCleared += gate.TotalMistClearedKg;
            totalVoxelsStepped += gate.SampledVoxelsCount;
        }

        _latestFrame = new ObsidianPrismGateSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveGateCount = activeCount,
            ActiveRefractionBeamCount = _beamCount,
            LockedGateCount = lockedCount,
            BarrierActiveCount = barrierActiveCount,
            IntrusionDeterringCount = deterringCount,
            MeanPrismRefractionGain01 = activeCount > 0 ? sumRefraction / activeCount : 0.0f,
            MeanRuneSealCharge01 = activeCount > 0 ? sumCharge / activeCount : 0.0f,
            MeanShadowMistAttenuation01 = activeCount > 0 ? sumMistAtten / activeCount : 0.0f,
            MeanLightBarrierIntegrity01 = activeCount > 0 ? sumBarrier / activeCount : 0.0f,
            TotalDeterrenceImpulseNs = totalDeterrence,
            TotalMistClearedKg = totalMistCleared,
            GlobalPrismPhaseRad = globalPhaseRad,
            CoupledVoxelsStepped = totalVoxelsStepped
        };

        ObsidianPrismGateSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _gates.AsSpan(0, _gateCount),
            _beams.AsSpan(0, _beamCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(ObsidianPrismGateSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _gates.AsSpan(0, _gateCount),
            _beams.AsSpan(0, _beamCount));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDeterministicApertureOffset(int slot, int radius, out int ox, out int oz)
    {
        switch (slot & 7)
        {
            case 0: ox = radius; oz = 0; break;
            case 1: ox = radius; oz = radius; break;
            case 2: ox = 0; oz = radius; break;
            case 3: ox = -radius; oz = radius; break;
            case 4: ox = -radius; oz = 0; break;
            case 5: ox = -radius; oz = -radius; break;
            case 6: ox = 0; oz = -radius; break;
            default: ox = radius; oz = -radius; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

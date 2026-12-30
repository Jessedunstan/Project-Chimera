using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and spectral-ward state of a <see cref="StarlightPrismaticBeaconNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum StarlightBeaconStatus : byte
{
    Dormant = 0,
    Aligned = 1,
    PrismaticSplit = 2,
    DuskAttenuated = 3,
    Occluded = 4,
    SporePurge = 5
}

/// <summary>
/// Moonstone lunar-starlight phase quadrant tracked by a prismatic beacon lens.
/// </summary>
public enum MoonstonePhaseBand : byte
{
    NewShadow = 0,
    WaxingCrescent = 1,
    FullRadiance = 2,
    WaningDusk = 3
}

/// <summary>
/// Spectral facet ray band emitted when a moonstone prism splits incident starlight.
/// </summary>
public enum PrismaticFacetBand : byte
{
    SilverMoonlight = 0,
    CeruleanStar = 1,
    VioletAstral = 2,
    AmberDawnward = 3
}

/// <summary>
/// Unmanaged split facet beam state produced by <see cref="StarlightPrismaticBeaconEngine"/>.
/// Pure C#, 4-byte packed for zero-GC contiguous storage.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StarlightPrismaticRay
{
    public Vector3 Origin;
    public Vector3 Direction;
    public Vector3 TerminalPoint;
    public float Intensity01;
    public float EffectiveRangeMeters;
    public float HitDistanceMeters;
    public float AttenuationFactor01;
    public float SporesDispersedKg;
    public PrismaticFacetBand FacetBand;
    public byte IsOccluded;
    public byte IsActive;
    public byte Reserved;

    /// <summary>True when this split ray struck a solid voxel before reaching its full range.</summary>
    public readonly bool HasLineOfSightOcclusion => IsOccluded != 0;
}

/// <summary>
/// Unmanaged starlight prismatic beacon &amp; moonstone lens state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="StarlightPrismaticBeaconEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StarlightPrismaticBeaconNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 PrimaryAimDirection;
    public float LensApertureMeters;
    public float CrystalCutAngleRad;
    public float MoonstoneAlignment01;
    public float DuskAttenuation01;
    public float IncidentStarlightLumens;
    public float TransmittedWardFlux;
    public float OcclusionRatio01;
    public float SporesDispersedKg;
    public float LocalShadowSporeDensityKg;
    public float BeamReachMeters;
    public int FacetCount;
    public int CoupledVoxelsSampled;
    public StarlightBeaconStatus Status;
    public MoonstonePhaseBand PhaseBand;
    public byte IsActive;
    public byte HasSkyShaftClearance;

    /// <summary>True when at least one prismatic facet beam is actively dispersing subterranean shadow-spores.</summary>
    public readonly bool IsPurgingSpores => Status == StarlightBeaconStatus.SporePurge;

    /// <summary>True when the moonstone lens has achieved tight celestial phase resonance.</summary>
    public readonly bool IsMoonstoneAligned => MoonstoneAlignment01 >= StarlightPrismaticBeaconEngine.AlignmentThreshold01;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="StarlightPrismaticBeaconEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StarlightPrismaticBeaconSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveBeaconCount;
    public int ActiveRayCount;
    public int OccludedRayCount;
    public int SporePurgeBeaconCount;
    public int PrismaticSplitBeaconCount;
    public float MeanMoonstoneAlignment01;
    public float MeanDuskAttenuation01;
    public float MeanOcclusionRatio01;
    public float TotalTransmittedWardFlux;
    public float TotalSporesDispersedKg;
    public float GlobalMoonstonePhaseRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="Presentation.DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class StarlightPrismaticBeaconSnapshotBuffer
{
    public StarlightPrismaticBeaconSnapshotFrame Frame;
    public readonly StarlightPrismaticBeaconNode[] Beacons =
        new StarlightPrismaticBeaconNode[StarlightPrismaticBeaconEngine.MaxBeacons];
    public readonly StarlightPrismaticRay[] Rays =
        new StarlightPrismaticRay[StarlightPrismaticBeaconEngine.MaxTotalRays];
    public int BeaconCount;
    public int RayCount;

    public void CopyFrom(
        in StarlightPrismaticBeaconSnapshotFrame frame,
        ReadOnlySpan<StarlightPrismaticBeaconNode> sourceBeacons,
        ReadOnlySpan<StarlightPrismaticRay> sourceRays)
    {
        Frame = frame;
        int bCount = Math.Min(sourceBeacons.Length, Beacons.Length);
        sourceBeacons.Slice(0, bCount).CopyTo(Beacons);
        BeaconCount = bCount;

        int rCount = Math.Min(sourceRays.Length, Rays.Length);
        sourceRays.Slice(0, rCount).CopyTo(Rays);
        RayCount = rCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation starlight prismatic beacon engine.
/// Models faceted moonstone crystal beam splitting, celestial phase alignment, dusk-ward atmospheric
/// and subterranean attenuation, <see cref="VoxelWorld"/> line-of-sight occlusion, and shadow-spore
/// dispersal coupled to <see cref="UnifiedPotentialField"/> and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class StarlightPrismaticBeaconEngine
{
    public const int MaxBeacons = 16;
    public const int MaxFacetsPerBeacon = 4;
    public const int MaxTotalRays = MaxBeacons * MaxFacetsPerBeacon;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float MoonstoneCycleSeconds = 120.0f;
    public const float DuskCycleSeconds = 180.0f;
    public const float DefaultBeamRangeMeters = 24.0f;
    public const float MinBeamRangeMeters = 4.0f;
    public const float MaxBeamRangeMeters = 48.0f;

    public const float MinCrystalCutAngleRad = 0.08f;
    public const float MaxCrystalCutAngleRad = 0.65f;
    public const float DefaultCrystalCutAngleRad = 0.28f;
    public const float MinLensApertureMeters = 0.25f;
    public const float MaxLensApertureMeters = 2.00f;
    public const float DefaultLensApertureMeters = 0.75f;

    public const float AlignmentThreshold01 = 0.70f;
    public const float DuskAttenuationAlert01 = 0.55f;
    public const float SporeDispersalRateKgPerSec = 0.45f;
    public const float SkyShaftProbeHeightMeters = 12.0f;

    private readonly StarlightPrismaticBeaconNode[] _beacons = new StarlightPrismaticBeaconNode[MaxBeacons];
    private readonly StarlightPrismaticRay[] _rays = new StarlightPrismaticRay[MaxTotalRays];
    private int _beaconCount;
    private int _rayCount;
    private uint _nextNodeId = 1;
    private float _globalDuskBias01;
    private float _moonstonePhaseOffsetRad;
    private StarlightPrismaticBeaconSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int BeaconCount => _beaconCount;
    public int RayCount => _rayCount;
    public float GlobalDuskBias01 => _globalDuskBias01;
    public float MoonstonePhaseOffsetRad => _moonstonePhaseOffsetRad;
    public ref readonly StarlightPrismaticBeaconSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<StarlightPrismaticBeaconNode> Beacons => _beacons.AsSpan(0, _beaconCount);
    public ReadOnlySpan<StarlightPrismaticRay> Rays => _rays.AsSpan(0, _rayCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_beacons, 0, _beacons.Length);
        Array.Clear(_rays, 0, _rays.Length);
        _beaconCount = 0;
        _rayCount = 0;
        _nextNodeId = 1;
        _globalDuskBias01 = 0.0f;
        _moonstonePhaseOffsetRad = 0.0f;
        _latestFrame = default;
    }

    public void SetDuskBias(float duskBias01)
    {
        if (!float.IsFinite(duskBias01)) return;
        _globalDuskBias01 = Math.Clamp(duskBias01, 0.0f, 1.0f);
    }

    public void SetMoonstonePhaseOffset(float offsetRad)
    {
        if (!float.IsFinite(offsetRad)) return;
        float wrapped = offsetRad % MathF.Tau;
        if (wrapped < 0.0f) wrapped += MathF.Tau;
        _moonstonePhaseOffsetRad = wrapped;
    }

    public uint RegisterBeacon(
        Vector3 position,
        Vector3 aimDirection,
        float lensApertureMeters = DefaultLensApertureMeters,
        float crystalCutAngleRad = DefaultCrystalCutAngleRad,
        int facetCount = 3)
    {
        if (_beaconCount >= MaxBeacons) return 0;
        if (!IsFiniteVector(position)) return 0;

        Vector3 safeAim = SanitizeAimDirection(aimDirection);
        float safeAperture = float.IsFinite(lensApertureMeters)
            ? Math.Clamp(lensApertureMeters, MinLensApertureMeters, MaxLensApertureMeters)
            : DefaultLensApertureMeters;
        float safeCut = float.IsFinite(crystalCutAngleRad)
            ? Math.Clamp(crystalCutAngleRad, MinCrystalCutAngleRad, MaxCrystalCutAngleRad)
            : DefaultCrystalCutAngleRad;
        int safeFacets = Math.Clamp(facetCount, 1, MaxFacetsPerBeacon);

        uint id = _nextNodeId++;
        ref StarlightPrismaticBeaconNode node = ref _beacons[_beaconCount];
        node = new StarlightPrismaticBeaconNode
        {
            NodeId = id,
            Position = position,
            PrimaryAimDirection = safeAim,
            LensApertureMeters = safeAperture,
            CrystalCutAngleRad = safeCut,
            MoonstoneAlignment01 = 0.65f,
            DuskAttenuation01 = 0.10f,
            IncidentStarlightLumens = 40.0f * safeAperture,
            TransmittedWardFlux = 0.0f,
            OcclusionRatio01 = 0.0f,
            SporesDispersedKg = 0.0f,
            LocalShadowSporeDensityKg = 0.0f,
            BeamReachMeters = Math.Clamp(DefaultBeamRangeMeters * (0.65f + (0.45f * safeAperture)), MinBeamRangeMeters, MaxBeamRangeMeters),
            FacetCount = safeFacets,
            CoupledVoxelsSampled = 0,
            Status = StarlightBeaconStatus.Dormant,
            PhaseBand = MoonstonePhaseBand.WaxingCrescent,
            IsActive = 1,
            HasSkyShaftClearance = 1
        };

        _beaconCount++;
        return id;
    }

    public bool TryTuneBeacon(
        uint nodeId,
        float crystalCutAngleRad,
        float lensApertureMeters = -1.0f,
        int facetCount = -1)
    {
        if (!float.IsFinite(crystalCutAngleRad)) return false;
        int idx = FindBeaconIndex(nodeId);
        if (idx < 0) return false;

        _beacons[idx].CrystalCutAngleRad = Math.Clamp(
            crystalCutAngleRad,
            MinCrystalCutAngleRad,
            MaxCrystalCutAngleRad);

        if (float.IsFinite(lensApertureMeters) && lensApertureMeters > 0.0f)
        {
            float clampedAp = Math.Clamp(lensApertureMeters, MinLensApertureMeters, MaxLensApertureMeters);
            _beacons[idx].LensApertureMeters = clampedAp;
            _beacons[idx].BeamReachMeters = Math.Clamp(
                DefaultBeamRangeMeters * (0.65f + (0.45f * clampedAp)),
                MinBeamRangeMeters,
                MaxBeamRangeMeters);
        }

        if (facetCount >= 1)
        {
            _beacons[idx].FacetCount = Math.Clamp(facetCount, 1, MaxFacetsPerBeacon);
        }

        return true;
    }

    public bool TryRotateBeacon(uint nodeId, Vector3 aimDirection)
    {
        if (!IsFiniteVector(aimDirection) || aimDirection.LengthSquared() < 1e-6f) return false;
        int idx = FindBeaconIndex(nodeId);
        if (idx < 0) return false;

        _beacons[idx].PrimaryAimDirection = Vector3.Normalize(aimDirection);
        return true;
    }

    public bool TryPulseMoonstoneLens(uint nodeId, float alignmentBoost01 = 0.35f)
    {
        if (!float.IsFinite(alignmentBoost01)) return false;
        int idx = FindBeaconIndex(nodeId);
        if (idx < 0) return false;

        _beacons[idx].MoonstoneAlignment01 = Math.Clamp(
            _beacons[idx].MoonstoneAlignment01 + MathF.Abs(alignmentBoost01),
            0.0f,
            1.0f);
        _beacons[idx].DuskAttenuation01 = Math.Clamp(_beacons[idx].DuskAttenuation01 * 0.5f, 0.0f, 1.0f);
        return true;
    }

    public bool TryGetBeacon(uint nodeId, out StarlightPrismaticBeaconNode node)
    {
        int idx = FindBeaconIndex(nodeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _beacons[idx];
        return true;
    }

    private int FindBeaconIndex(uint nodeId)
    {
        for (int i = 0; i < _beaconCount; i++)
        {
            if (_beacons[i].NodeId == nodeId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Moonstone Phase Alignment, Dusk Attenuation & Crystal Splitting
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMoonstonePhase(
        ulong microTickIndex,
        float phaseOffsetRad,
        out MoonstonePhaseBand phaseBand,
        out float lunarRadiance01)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        double rawPhase = (elapsedSec * (Math.PI * 2.0 / MoonstoneCycleSeconds)) + phaseOffsetRad;
        double wrapped = rawPhase % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;

        float phaseRad = (float)wrapped;
        lunarRadiance01 = 0.5f + (0.5f * MathF.Sin(phaseRad - (MathF.PI * 0.5f)));
        lunarRadiance01 = Math.Clamp(lunarRadiance01, 0.08f, 1.0f);

        if (phaseRad < MathF.PI * 0.5f) phaseBand = MoonstonePhaseBand.WaxingCrescent;
        else if (phaseRad < MathF.PI) phaseBand = MoonstonePhaseBand.FullRadiance;
        else if (phaseRad < MathF.PI * 1.5f) phaseBand = MoonstonePhaseBand.WaningDusk;
        else phaseBand = MoonstonePhaseBand.NewShadow;

        return phaseRad;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMoonstoneAlignment(
        float crystalCutAngleRad,
        float lensApertureMeters,
        float lunarPhaseRad,
        float seismicJitter)
    {
        if (!float.IsFinite(crystalCutAngleRad) ||
            !float.IsFinite(lensApertureMeters) ||
            !float.IsFinite(lunarPhaseRad))
        {
            return 0.0f;
        }

        // Optimal crystal facet refraction angle gently breathes with the celestial phase
        float idealCut = 0.24f + (0.14f * MathF.Sin(lunarPhaseRad));
        float cutError = MathF.Abs(crystalCutAngleRad - idealCut);
        float cutMatch = MathF.Exp(-(cutError * cutError) / (0.24f * 0.24f));

        float apertureGain = Math.Clamp(0.55f + (0.45f * (lensApertureMeters / MaxLensApertureMeters)), 0.35f, 1.0f);
        float jitterPenalty = float.IsFinite(seismicJitter) ? Math.Clamp(seismicJitter * 0.025f, 0.0f, 0.45f) : 0.0f;

        return Math.Clamp((cutMatch * apertureGain) - jitterPenalty, 0.05f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDuskAttenuation(
        ulong microTickIndex,
        float globalDuskBias01,
        float elevationMeters,
        bool hasSkyShaftClearance,
        float hazeFlux)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        float duskWave01 = 0.5f - (0.5f * MathF.Cos((float)(elapsedSec * (Math.PI * 2.0 / DuskCycleSeconds))));
        float safeBias = float.IsFinite(globalDuskBias01) ? Math.Clamp(globalDuskBias01, 0.0f, 1.0f) : 0.0f;
        float baseDusk = Math.Clamp((0.35f * duskWave01) + (0.65f * safeBias), 0.0f, 0.90f);

        float depthPenalty = elevationMeters < 0.0f
            ? Math.Clamp(-elevationMeters / 48.0f, 0.0f, 0.45f)
            : 0.0f;
        float coverPenalty = hasSkyShaftClearance ? 0.0f : 0.22f;
        float safeHaze = float.IsFinite(hazeFlux) && hazeFlux > 0.0f
            ? Math.Clamp(hazeFlux * 0.015f, 0.0f, 0.25f)
            : 0.0f;

        return Math.Clamp(baseDusk + depthPenalty + coverPenalty + safeHaze, 0.02f, 0.95f);
    }

    public static Vector3 ComputeFacetDirection(
        Vector3 primaryAim,
        float crystalCutAngleRad,
        int facetIndex,
        int facetCount)
    {
        Vector3 forward = SanitizeAimDirection(primaryAim);
        if (facetCount <= 1) return forward;

        Vector3 refUp = MathF.Abs(forward.Y) < 0.92f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, refUp));
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));

        float safeCut = float.IsFinite(crystalCutAngleRad)
            ? Math.Clamp(crystalCutAngleRad, MinCrystalCutAngleRad, MaxCrystalCutAngleRad)
            : DefaultCrystalCutAngleRad;

        // Fan facets symmetrically around primary aim, alternating lateral and elevation dispersion
        float normalizedOffset = facetCount == 1
            ? 0.0f
            : ((facetIndex / (float)(facetCount - 1)) * 2.0f) - 1.0f;

        float yawAngle = normalizedOffset * safeCut;
        float pitchAngle = ((facetIndex & 1) == 0 ? 1.0f : -1.0f) * (safeCut * 0.28f * MathF.Abs(normalizedOffset));

        Vector3 dir = forward
            + (right * MathF.Tan(yawAngle))
            + (up * MathF.Tan(pitchAngle));
        return Vector3.Normalize(dir);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        float globalPhaseRad = ComputeMoonstonePhase(
            microTickIndex,
            _moonstonePhaseOffsetRad,
            out MoonstonePhaseBand globalBand,
            out float lunarRadiance01);

        int activeBeacons = 0;
        int activeRays = 0;
        int occludedRays = 0;
        int sporePurgeBeacons = 0;
        int splitBeacons = 0;
        float sumAlignment = 0.0f;
        float sumDusk = 0.0f;
        float sumOcclusion = 0.0f;
        float totalWardFlux = 0.0f;
        float totalSporesDispersed = 0.0f;
        int coupledVoxels = 0;

        _rayCount = 0;

        Span<StarlightPrismaticBeaconNode> beacons = _beacons.AsSpan(0, _beaconCount);
        for (int i = 0; i < beacons.Length; i++)
        {
            ref StarlightPrismaticBeaconNode beacon = ref beacons[i];
            if (beacon.IsActive == 0) continue;
            activeBeacons++;

            // 1. Probe overhead sky-shaft openness in VoxelWorld (line-of-sight to starlight)
            bool hasSkyShaft = true;
            if (voxelWorld != null)
            {
                Vector3 skyProbeOrigin = beacon.Position + new Vector3(0.0f, 0.85f, 0.0f);
                if (VoxelRaycast.Cast(
                        voxelWorld,
                        skyProbeOrigin,
                        Vector3.UnitY,
                        SkyShaftProbeHeightMeters,
                        out VoxelRaycastHit skyHit,
                        hitFluids: false))
                {
                    hasSkyShaft = skyHit.Voxel.IsTransparent;
                }
                coupledVoxels++;
            }
            beacon.HasSkyShaftClearance = hasSkyShaft ? (byte)1 : (byte)0;

            // 2. Sample CausalFluxBus for seismic jitter & thermal mist/haze
            float seismicJitter = 0.0f;
            float hazeFlux = 0.0f;
            float somaticFlux = 0.0f;
            if (fluxBus != null)
            {
                float seismic = fluxBus.Sample(beacon.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                if (float.IsFinite(seismic) && seismic > 0.0f) seismicJitter = seismic;

                float thermal = fluxBus.Sample(beacon.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermal) && thermal > 0.0f) hazeFlux = thermal;

                float bio = fluxBus.Sample(beacon.Position, CausalFluxKind.BioElectricSomatic, microTickIndex);
                if (float.IsFinite(bio) && bio > 0.0f) somaticFlux = bio;
            }

            // 3. Evaluate moonstone lens alignment & dusk-ward attenuation
            float targetAlignment = ComputeMoonstoneAlignment(
                beacon.CrystalCutAngleRad,
                beacon.LensApertureMeters,
                globalPhaseRad,
                seismicJitter);

            // Smooth convergence toward phase-tuned alignment so pulses decay naturally
            beacon.MoonstoneAlignment01 = Math.Clamp(
                beacon.MoonstoneAlignment01 + ((targetAlignment - beacon.MoonstoneAlignment01) * 0.15f),
                0.05f,
                1.0f);

            beacon.DuskAttenuation01 = ComputeDuskAttenuation(
                microTickIndex,
                _globalDuskBias01,
                beacon.Position.Y,
                hasSkyShaft,
                hazeFlux);

            beacon.PhaseBand = globalBand;
            float shaftFactor = hasSkyShaft ? 1.0f : 0.62f;
            float starlightLunarFactor = 0.38f + (0.62f * lunarRadiance01);
            float somaticResonanceBoost = 1.0f + Math.Clamp(somaticFlux * 0.02f, 0.0f, 0.25f);
            beacon.IncidentStarlightLumens = Math.Clamp(
                100.0f * starlightLunarFactor * beacon.LensApertureMeters * shaftFactor * (1.0f - beacon.DuskAttenuation01) * somaticResonanceBoost,
                1.0f,
                250.0f);

            // 4. Split beam across faceted moonstone faces & evaluate VoxelWorld LOS + shadow-spore dispersal
            int facetCount = Math.Clamp(beacon.FacetCount, 1, MaxFacetsPerBeacon);
            Vector3 emitterOrigin = beacon.Position + new Vector3(0.0f, 0.95f, 0.0f);
            float perFacetBaseIntensity = Math.Clamp(
                (beacon.IncidentStarlightLumens / (100.0f * facetCount)) * beacon.MoonstoneAlignment01 * 2.2f,
                0.05f,
                1.0f);

            int beaconOccludedRays = 0;
            float beaconSporesDispersedThisStep = 0.0f;
            float beaconSporeDensity = 0.0f;
            float beaconTransmittedFlux = 0.0f;
            int beaconVoxelsSampled = hasSkyShaft ? 1 : 2;

            for (int f = 0; f < facetCount; f++)
            {
                if (_rayCount >= MaxTotalRays) break;

                Vector3 dir = ComputeFacetDirection(beacon.PrimaryAimDirection, beacon.CrystalCutAngleRad, f, facetCount);
                float maxRange = beacon.BeamReachMeters;
                float hitDist = maxRange;
                byte isOccluded = 0;
                float transmissionMod = 1.0f;

                if (voxelWorld != null)
                {
                    if (VoxelRaycast.Cast(voxelWorld, emitterOrigin, dir, maxRange, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        hitDist = Math.Clamp(hit.Distance, 0.05f, maxRange);
                        isOccluded = 1;
                        beaconVoxelsSampled++;

                        // Crystalline or translucent stone transmits partial refracted ward glow
                        if (hit.Voxel.IsTransparent ||
                            hit.Voxel.Material == MaterialId.RockQuartzite ||
                            hit.Voxel.Material == MaterialId.RockRockSalt)
                        {
                            transmissionMod = 0.45f;
                        }
                        else
                        {
                            transmissionMod = 0.20f;
                        }
                    }
                    else
                    {
                        beaconVoxelsSampled += 2;
                    }
                }

                float rangeAttenuation = Math.Clamp(1.0f - (hitDist / (maxRange * 1.45f)), 0.15f, 1.0f);
                float rayIntensity = Math.Clamp(
                    perFacetBaseIntensity * (1.0f - (0.55f * beacon.DuskAttenuation01)) * rangeAttenuation * transmissionMod,
                    0.02f,
                    1.0f);

                Vector3 terminal = emitterOrigin + (dir * hitDist);

                // Couple shadow-spore sampling & dispersal along beam midpoint and terminal pocket in UnifiedPotentialField
                float rayDispersed = 0.0f;
                if (unifiedField != null && rayIntensity > 0.08f)
                {
                    Vector3 midpoint = emitterOrigin + (dir * (hitDist * 0.5f));
                    rayDispersed += SampleAndDisperseShadowSpores(unifiedField, midpoint, rayIntensity, ref beaconSporeDensity, ref beaconVoxelsSampled);

                    Vector3 clearEndpoint = isOccluded != 0
                        ? emitterOrigin + (dir * MathF.Max(0.1f, hitDist - 0.35f))
                        : terminal;
                    rayDispersed += SampleAndDisperseShadowSpores(unifiedField, clearEndpoint, rayIntensity * 0.85f, ref beaconSporeDensity, ref beaconVoxelsSampled);

                    // Gentle radiant ward warmth in UnifiedPotentialField at terminal focus
                    int tx = (int)MathF.Floor(clearEndpoint.X);
                    int ty = (int)MathF.Floor(clearEndpoint.Y);
                    int tz = (int)MathF.Floor(clearEndpoint.Z);
                    unifiedField.AccumulateThermalFlux(tx, ty, tz, rayIntensity * 1.8f * FixedDeltaTime);
                }

                if (isOccluded != 0)
                {
                    beaconOccludedRays++;
                    occludedRays++;
                }

                beaconSporesDispersedThisStep += rayDispersed;
                beaconTransmittedFlux += rayIntensity * hitDist * (isOccluded != 0 ? 0.55f : 1.0f);

                ref StarlightPrismaticRay ray = ref _rays[_rayCount++];
                ray = new StarlightPrismaticRay
                {
                    Origin = emitterOrigin,
                    Direction = dir,
                    TerminalPoint = terminal,
                    Intensity01 = rayIntensity,
                    EffectiveRangeMeters = maxRange,
                    HitDistanceMeters = hitDist,
                    AttenuationFactor01 = rangeAttenuation * (1.0f - beacon.DuskAttenuation01),
                    SporesDispersedKg = rayDispersed,
                    FacetBand = (PrismaticFacetBand)(f % 4),
                    IsOccluded = isOccluded,
                    IsActive = 1,
                    Reserved = 0
                };
                activeRays++;
            }

            beacon.OcclusionRatio01 = facetCount > 0 ? beaconOccludedRays / (float)facetCount : 0.0f;
            beacon.LocalShadowSporeDensityKg = beaconSporeDensity;
            beacon.SporesDispersedKg += beaconSporesDispersedThisStep;
            beacon.TransmittedWardFlux = beaconTransmittedFlux;
            beacon.CoupledVoxelsSampled = beaconVoxelsSampled;
            coupledVoxels += beaconVoxelsSampled;

            // 5. Emit starlight ward & spore-purge flux into CausalFluxBus
            if (fluxBus != null &&
                beacon.TransmittedWardFlux > 0.5f &&
                (microTickIndex % 15UL) == 0UL)
            {
                float wardMag = Math.Clamp(beacon.TransmittedWardFlux * 0.12f, 0.2f, 10.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    beacon.Position,
                    wardMag,
                    Math.Clamp(beacon.BeamReachMeters * 0.5f, 4.0f, 18.0f),
                    microTickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 4));
            }

            // 6. Status classification
            if (beaconSporesDispersedThisStep > 1e-5f || beaconSporeDensity > 0.05f)
            {
                beacon.Status = StarlightBeaconStatus.SporePurge;
                sporePurgeBeacons++;
            }
            else if (beacon.OcclusionRatio01 >= 0.99f)
            {
                beacon.Status = StarlightBeaconStatus.Occluded;
            }
            else if (beacon.DuskAttenuation01 >= DuskAttenuationAlert01)
            {
                beacon.Status = StarlightBeaconStatus.DuskAttenuated;
            }
            else if (beacon.FacetCount >= 2 && beacon.MoonstoneAlignment01 >= AlignmentThreshold01)
            {
                beacon.Status = StarlightBeaconStatus.PrismaticSplit;
                splitBeacons++;
            }
            else if (beacon.MoonstoneAlignment01 >= 0.40f)
            {
                beacon.Status = StarlightBeaconStatus.Aligned;
            }
            else
            {
                beacon.Status = StarlightBeaconStatus.Dormant;
            }

            sumAlignment += beacon.MoonstoneAlignment01;
            sumDusk += beacon.DuskAttenuation01;
            sumOcclusion += beacon.OcclusionRatio01;
            totalWardFlux += beacon.TransmittedWardFlux;
            totalSporesDispersed += beacon.SporesDispersedKg;
        }

        _latestFrame = new StarlightPrismaticBeaconSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveBeaconCount = activeBeacons,
            ActiveRayCount = activeRays,
            OccludedRayCount = occludedRays,
            SporePurgeBeaconCount = sporePurgeBeacons,
            PrismaticSplitBeaconCount = splitBeacons,
            MeanMoonstoneAlignment01 = activeBeacons > 0 ? sumAlignment / activeBeacons : 0.0f,
            MeanDuskAttenuation01 = activeBeacons > 0 ? sumDusk / activeBeacons : 0.0f,
            MeanOcclusionRatio01 = activeBeacons > 0 ? sumOcclusion / activeBeacons : 0.0f,
            TotalTransmittedWardFlux = totalWardFlux,
            TotalSporesDispersedKg = totalSporesDispersed,
            GlobalMoonstonePhaseRad = globalPhaseRad,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(StarlightPrismaticBeaconSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _beacons.AsSpan(0, _beaconCount),
            _rays.AsSpan(0, _rayCount));
    }

    private static float SampleAndDisperseShadowSpores(
        UnifiedPotentialField unifiedField,
        Vector3 samplePos,
        float rayIntensity01,
        ref float accumulatedSporeDensityKg,
        ref int voxelsSampled)
    {
        int wx = (int)MathF.Floor(samplePos.X);
        int wy = (int)MathF.Floor(samplePos.Y);
        int wz = (int)MathF.Floor(samplePos.Z);

        if (!unifiedField.TryGetCell(wx, wy, wz, out UnifiedCellState cell))
        {
            return 0.0f;
        }

        voxelsSampled++;
        float localCarbon = float.IsFinite(cell.NutrientCarbonMassKg) ? MathF.Max(0.0f, cell.NutrientCarbonMassKg) : 0.0f;
        float pendingFlux = float.IsFinite(cell.AccumulatedTrophicFluxKg) ? cell.AccumulatedTrophicFluxKg : 0.0f;
        float effectiveSporeMass = MathF.Max(0.0f, localCarbon + pendingFlux);

        // Mycelial charge also indicates active shadow-spore veil in dark caverns
        float mycelialPotential = float.IsFinite(cell.MycelialCharge01) ? Math.Clamp(cell.MycelialCharge01, 0.0f, 1.0f) : 0.0f;
        float observedDensity = effectiveSporeMass + (mycelialPotential * 0.25f);
        accumulatedSporeDensityKg += observedDensity;

        if (effectiveSporeMass <= 0.0005f) return 0.0f;

        float purgeCapacity = SporeDispersalRateKgPerSec * rayIntensity01 * FixedDeltaTime;
        float dispersedKg = MathF.Min(effectiveSporeMass, purgeCapacity);
        if (dispersedKg > 0.0f)
        {
            unifiedField.AccumulateTrophicFlux(wx, wy, wz, -dispersedKg);
        }

        return dispersedKg;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeAimDirection(Vector3 aim)
    {
        if (!IsFiniteVector(aim) || aim.LengthSquared() < 1e-6f)
        {
            return Vector3.Normalize(new Vector3(0.85f, -0.15f, 0.50f));
        }
        return Vector3.Normalize(aim);
    }
}

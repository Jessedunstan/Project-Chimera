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
/// Operational surveying state of a <see cref="StarIronAstrolabeNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum StarIronAstrolabeState : byte
{
    DormantUnaligned = 0,
    CalibratingGimbal = 1,
    VernierTracking = 2,
    VeinLocked = 3,
    LodestoneDamped = 4,
    LeyDriftWarning = 5,
    SurveyPulsing = 6
}

/// <summary>
/// Dwarven deep-delve ore &amp; ley resonance band tuned on the runic vernier ring.
/// </summary>
public enum AstrolabeSurveyBand : byte
{
    IronHematite = 0,
    MagnetiteLodestone = 1,
    PreciousGoldSilver = 2,
    SkyStoneAether = 3
}

/// <summary>
/// Unmanaged triangulation sightline or inter-astrolabe survey chord emitted at 60 Hz (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AstrolabeTriangulationChord
{
    public uint SourceAstrolabeId;
    public uint TargetAstrolabeId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float TriangulationConfidence01;
    public float VeinResonanceFlux;
    public float RangeMeters;
    public float PhaseOffsetRad;
    public byte IsActive;
    public byte IsVeinSightline;
    public byte IsDriftWarning;
    public byte Reserved;

    /// <summary>True when this chord links an astrolabe directly to a triangulated ore vein.</summary>
    public readonly bool TargetsOreVein => IsVeinSightline != 0;
}

/// <summary>
/// Unmanaged gimballed star-iron astrolabe, runic vernier ring, and deep-delve survey state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="StarIronAstrolabeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StarIronAstrolabeNode
{
    public uint AstrolabeId;
    public Vector3 Position;
    public Vector3 TriangulatedVeinPos;
    public float GimbalOuterYawRad;
    public float GimbalInnerPitchRad;
    public float NeedleBearingRad;
    public float NeedleAngularVelocityRadPerSec;
    public float VernierTargetBearingRad;
    public float VernierPrecessionRateRadPerSec;
    public float NeedleTorqueNm;
    public float LodestoneDampingCoeff;
    public float LodestoneAnomalyStrength01;
    public float LeyDriftDeviationRad;
    public float LeyDriftWarning01;
    public float TriangulatedBearingRad;
    public float TriangulatedVeinDistanceMeters;
    public float TriangulatedVeinRichness01;
    public float CalibrationIntegrity01;
    public float SurveyPulseEnergy01;
    public float SurveyRadiusMeters;
    public int SampledVoxelsCount;
    public int CoupledChordCount;
    public StarIronAstrolabeState OperationalState;
    public AstrolabeSurveyBand SurveyBand;
    public byte IsActive;
    public byte IsCalibrated;
    public byte HasLeyDriftWarning;
    public byte HasVeinLock;
    public byte HasStonePlinthGrounding;
    public byte Reserved;

    /// <summary>True when deep-delve triangulation has locked onto a subterranean mineral vein.</summary>
    public readonly bool IsVeinLocked => HasVeinLock != 0 && TriangulatedVeinRichness01 >= StarIronAstrolabeEngine.MinVeinLockRichness01;

    /// <summary>True when local ley-field drift or lodestone interference exceeds warning bounds.</summary>
    public readonly bool IsDriftWarningActive => HasLeyDriftWarning != 0;
}

/// <summary>
/// Unmanaged summary frame emitted once per 60 Hz tick by <see cref="StarIronAstrolabeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StarIronAstrolabeSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveAstrolabeCount;
    public int ActiveChordCount;
    public int CalibratedCount;
    public int VeinLockedCount;
    public int LeyDriftWarningCount;
    public int LodestoneDampedCount;
    public float MeanNeedleTorqueNm;
    public float MeanLeyDriftWarning01;
    public float MeanVeinRichness01;
    public float MeanCalibration01;
    public float GlobalLeyPrecessionRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged across <see cref="DoubleBufferedSnapshot{T}"/>
/// with strictly zero steady-state heap allocations.
/// </summary>
public sealed class StarIronAstrolabeSnapshot
{
    public bool Initialized;
    public StarIronAstrolabeSnapshotFrame Frame;
    public readonly StarIronAstrolabeNode[] Astrolabes =
        new StarIronAstrolabeNode[StarIronAstrolabeEngine.MaxAstrolabes];
    public readonly AstrolabeTriangulationChord[] Chords =
        new AstrolabeTriangulationChord[StarIronAstrolabeEngine.MaxSurveyChords];
    public int AstrolabeCount;
    public int ChordCount;

    public void CopyFrom(
        in StarIronAstrolabeSnapshotFrame frame,
        ReadOnlySpan<StarIronAstrolabeNode> sourceNodes,
        ReadOnlySpan<AstrolabeTriangulationChord> sourceChords)
    {
        Initialized = true;
        Frame = frame;

        int nodeCount = Math.Min(sourceNodes.Length, Astrolabes.Length);
        sourceNodes.Slice(0, nodeCount).CopyTo(Astrolabes);
        AstrolabeCount = nodeCount;

        int chordCount = Math.Min(sourceChords.Length, Chords.Length);
        sourceChords.Slice(0, chordCount).CopyTo(Chords);
        ChordCount = chordCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation gimballed star-iron astrolabe &amp; deep-delve ley-compass engine.
/// Models gimballed star-iron needle restoring torque, runic brass vernier ring precession,
/// lodestone-anomaly viscous damping, deep-delve ore-vein bearing triangulation, and ley-field
/// drift warnings coupled to <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class StarIronAstrolabeEngine
{
    public const int MaxAstrolabes = 16;
    public const int MaxSurveyChords = 32;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float LeyPrecessionCycleSeconds = 36.0f;
    public const float DefaultSurveyRadiusMeters = 18.0f;
    public const float MinSurveyRadiusMeters = 6.0f;
    public const float MaxSurveyRadiusMeters = 42.0f;

    public const float DefaultVernierPrecessionRadPerSec = 0.095f;
    public const float BaseNeedleTorqueSpring = 6.4f;
    public const float BaseNeedleInertiaKgM2 = 0.36f;
    public const float BaseLodestoneDamping = 1.35f;
    public const float MaxLodestoneDamping = 7.50f;

    public const float MinCalibrationThreshold01 = 0.45f;
    public const float MinVeinLockRichness01 = 0.16f;
    public const float LeyDriftWarningThresholdRad = 0.44f;
    public const float SurveyPulseDecayPerSec = 0.38f;

    private const int DeepVoxelSampleCount = 12;

    private readonly StarIronAstrolabeNode[] _astrolabes = new StarIronAstrolabeNode[MaxAstrolabes];
    private readonly AstrolabeTriangulationChord[] _chords = new AstrolabeTriangulationChord[MaxSurveyChords];
    private int _astrolabeCount;
    private int _chordCount;
    private uint _nextAstrolabeId = 1;
    private float _globalPrecessionPhaseOffsetRad;
    private StarIronAstrolabeSnapshotFrame _latestFrame;

    private readonly StarIronAstrolabeSnapshot _backBufferA = new();
    private readonly StarIronAstrolabeSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<StarIronAstrolabeSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public StarIronAstrolabeEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<StarIronAstrolabeSnapshot>(_backBufferA);
    }

    public int AstrolabeCount => _astrolabeCount;
    public int ChordCount => _chordCount;
    public float GlobalPrecessionPhaseOffsetRad => _globalPrecessionPhaseOffsetRad;
    public ref readonly StarIronAstrolabeSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<StarIronAstrolabeNode> Astrolabes => _astrolabes.AsSpan(0, _astrolabeCount);
    public ReadOnlySpan<AstrolabeTriangulationChord> Chords => _chords.AsSpan(0, _chordCount);
    public DoubleBufferedSnapshot<StarIronAstrolabeSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_astrolabes, 0, _astrolabes.Length);
        Array.Clear(_chords, 0, _chords.Length);
        _astrolabeCount = 0;
        _chordCount = 0;
        _nextAstrolabeId = 1;
        _globalPrecessionPhaseOffsetRad = 0.0f;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<StarIronAstrolabeNode>.Empty,
            ReadOnlySpan<AstrolabeTriangulationChord>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<StarIronAstrolabeNode>.Empty,
            ReadOnlySpan<AstrolabeTriangulationChord>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public void SetPrecessionPhaseOffset(float offsetRad)
    {
        if (!float.IsFinite(offsetRad)) return;
        _globalPrecessionPhaseOffsetRad = WrapAnglePositive(offsetRad);
    }

    public uint RegisterAstrolabe(
        Vector3 position,
        float vernierTargetBearingRad = 0.0f,
        float surveyRadiusMeters = DefaultSurveyRadiusMeters,
        AstrolabeSurveyBand surveyBand = AstrolabeSurveyBand.MagnetiteLodestone,
        float initialCalibration01 = 0.88f)
    {
        if (_astrolabeCount >= MaxAstrolabes) return 0;
        if (!IsFiniteVector(position)) return 0;

        float safeBearing = float.IsFinite(vernierTargetBearingRad)
            ? WrapAngleSigned(vernierTargetBearingRad)
            : 0.0f;
        float safeRadius = float.IsFinite(surveyRadiusMeters)
            ? Math.Clamp(surveyRadiusMeters, MinSurveyRadiusMeters, MaxSurveyRadiusMeters)
            : DefaultSurveyRadiusMeters;
        float safeCal = float.IsFinite(initialCalibration01)
            ? Math.Clamp(initialCalibration01, 0.0f, 1.0f)
            : 0.88f;

        uint id = _nextAstrolabeId++;
        bool calibrated = safeCal >= MinCalibrationThreshold01;

        ref StarIronAstrolabeNode node = ref _astrolabes[_astrolabeCount];
        node = new StarIronAstrolabeNode
        {
            AstrolabeId = id,
            Position = position,
            TriangulatedVeinPos = position,
            GimbalOuterYawRad = safeBearing,
            GimbalInnerPitchRad = 0.0f,
            NeedleBearingRad = safeBearing * 0.85f,
            NeedleAngularVelocityRadPerSec = 0.0f,
            VernierTargetBearingRad = safeBearing,
            VernierPrecessionRateRadPerSec = DefaultVernierPrecessionRadPerSec,
            NeedleTorqueNm = 0.0f,
            LodestoneDampingCoeff = BaseLodestoneDamping,
            LodestoneAnomalyStrength01 = 0.0f,
            LeyDriftDeviationRad = 0.0f,
            LeyDriftWarning01 = 0.0f,
            TriangulatedBearingRad = safeBearing,
            TriangulatedVeinDistanceMeters = 0.0f,
            TriangulatedVeinRichness01 = 0.0f,
            CalibrationIntegrity01 = safeCal,
            SurveyPulseEnergy01 = 0.25f,
            SurveyRadiusMeters = safeRadius,
            SampledVoxelsCount = 0,
            CoupledChordCount = 0,
            OperationalState = calibrated
                ? StarIronAstrolabeState.VernierTracking
                : StarIronAstrolabeState.CalibratingGimbal,
            SurveyBand = surveyBand,
            IsActive = 1,
            IsCalibrated = calibrated ? (byte)1 : (byte)0,
            HasLeyDriftWarning = 0,
            HasVeinLock = 0,
            HasStonePlinthGrounding = 1,
            Reserved = 0
        };

        _astrolabeCount++;
        return id;
    }

    public bool SetVernierTargetBearing(uint astrolabeId, float targetBearingRad)
    {
        if (!float.IsFinite(targetBearingRad)) return false;
        int idx = FindAstrolabeIndex(astrolabeId);
        if (idx < 0) return false;

        _astrolabes[idx].VernierTargetBearingRad = WrapAngleSigned(targetBearingRad);
        return true;
    }

    public bool CalibrateGimbal(uint astrolabeId, float calibrationBoost01 = 0.45f)
    {
        if (!float.IsFinite(calibrationBoost01)) return false;
        int idx = FindAstrolabeIndex(astrolabeId);
        if (idx < 0) return false;

        ref StarIronAstrolabeNode node = ref _astrolabes[idx];
        node.CalibrationIntegrity01 = Math.Clamp(
            node.CalibrationIntegrity01 + MathF.Abs(calibrationBoost01),
            0.0f,
            1.0f);
        node.IsCalibrated = node.CalibrationIntegrity01 >= MinCalibrationThreshold01 ? (byte)1 : (byte)0;
        node.NeedleAngularVelocityRadPerSec *= 0.25f;
        node.LeyDriftWarning01 *= 0.35f;
        if (node.LeyDriftWarning01 < 0.45f) node.HasLeyDriftWarning = 0;
        return true;
    }

    public bool PulseSurveyPing(uint astrolabeId, float pulseStrength01 = 0.85f)
    {
        if (!float.IsFinite(pulseStrength01)) return false;
        int idx = FindAstrolabeIndex(astrolabeId);
        if (idx < 0) return false;

        ref StarIronAstrolabeNode node = ref _astrolabes[idx];
        node.SurveyPulseEnergy01 = Math.Clamp(
            MathF.Max(node.SurveyPulseEnergy01, MathF.Abs(pulseStrength01)),
            0.0f,
            1.0f);
        return true;
    }

    public bool SetSurveyBand(uint astrolabeId, AstrolabeSurveyBand band)
    {
        int idx = FindAstrolabeIndex(astrolabeId);
        if (idx < 0) return false;

        _astrolabes[idx].SurveyBand = band;
        return true;
    }

    public bool TryGetAstrolabe(uint astrolabeId, out StarIronAstrolabeNode node)
    {
        int idx = FindAstrolabeIndex(astrolabeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }

        node = _astrolabes[idx];
        return true;
    }

    private int FindAstrolabeIndex(uint astrolabeId)
    {
        for (int i = 0; i < _astrolabeCount; i++)
        {
            if (_astrolabes[i].AstrolabeId == astrolabeId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Ore Resonance, Precession & Angle Helpers
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeGlobalLeyPrecession(ulong tickIndex, float phaseOffsetRad)
    {
        double elapsedSec = tickIndex * (double)FixedDeltaTime;
        double raw = (elapsedSec * (Math.PI * 2.0 / LeyPrecessionCycleSeconds)) + phaseOffsetRad;
        double wrapped = raw % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;
        return (float)wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMaterialVeinResonance(MaterialId materialId, AstrolabeSurveyBand band)
    {
        MaterialCategory cat = MaterialRegistry.GetCategory(materialId);
        float baseAffinity = materialId switch
        {
            MaterialId.OreMagnetite => 1.00f,
            MaterialId.OreSkyStone => 0.96f,
            MaterialId.OreHematite => 0.78f,
            MaterialId.OreLimonite => 0.62f,
            MaterialId.OreNativeGold => 0.84f,
            MaterialId.OreNativeSilver => 0.80f,
            MaterialId.OreNativePlatinum => 0.88f,
            MaterialId.OreMalachite => 0.58f,
            MaterialId.OreTetrahedrite => 0.64f,
            MaterialId.OreCassiterite => 0.56f,
            MaterialId.OreGalena => 0.52f,
            MaterialId.OreKimberlite => 0.72f,
            MaterialId.MetalIron or MaterialId.MetalSteel or MaterialId.MetalAdamantine => 0.74f,
            _ => cat switch
            {
                MaterialCategory.Ore => 0.54f,
                MaterialCategory.Metal => 0.44f,
                MaterialCategory.Gem => 0.48f,
                _ => 0.0f
            }
        };

        if (baseAffinity <= 0.0f) return 0.0f;

        float bandMultiplier = 1.0f;
        switch (band)
        {
            case AstrolabeSurveyBand.IronHematite:
                bandMultiplier = 0.85f;
                if (materialId == MaterialId.OreHematite || materialId == MaterialId.OreLimonite) bandMultiplier = 1.30f;
                break;
            case AstrolabeSurveyBand.MagnetiteLodestone:
                bandMultiplier = 0.88f;
                if (materialId == MaterialId.OreMagnetite || materialId == MaterialId.MetalIron) bandMultiplier = 1.32f;
                break;
            case AstrolabeSurveyBand.PreciousGoldSilver:
                bandMultiplier = 0.78f;
                if (materialId == MaterialId.OreNativeGold || materialId == MaterialId.OreNativeSilver || materialId == MaterialId.OreNativePlatinum || cat == MaterialCategory.Gem) bandMultiplier = 1.36f;
                break;
            case AstrolabeSurveyBand.SkyStoneAether:
                bandMultiplier = 0.82f;
                if (materialId == MaterialId.OreSkyStone || materialId == MaterialId.MetalAdamantine) bandMultiplier = 1.42f;
                break;
        }

        return Math.Clamp(baseAffinity * bandMultiplier, 0.0f, 1.35f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePlinthGroundingFactor(MaterialCategory category)
    {
        return category switch
        {
            MaterialCategory.MetamorphicRock => 1.12f,
            MaterialCategory.IgneousIntrusiveRock => 1.10f,
            MaterialCategory.IgneousExtrusiveRock => 1.06f,
            MaterialCategory.SedimentaryRock => 0.98f,
            MaterialCategory.Metal => 0.86f,
            MaterialCategory.Ore => 0.82f,
            MaterialCategory.Soil => 0.74f,
            _ => 0.65f
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float WrapAngleSigned(float angleRad)
    {
        if (!float.IsFinite(angleRad)) return 0.0f;
        float wrapped = (angleRad + MathF.PI) % MathF.Tau;
        if (wrapped < 0.0f) wrapped += MathF.Tau;
        return wrapped - MathF.PI;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float WrapAnglePositive(float angleRad)
    {
        if (!float.IsFinite(angleRad)) return 0.0f;
        float wrapped = angleRad % MathF.Tau;
        if (wrapped < 0.0f) wrapped += MathF.Tau;
        return wrapped;
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Update
    // ------------------------------------------------------------------------

    /// <summary>
    /// Advances the gimballed star-iron astrolabe simulation for a fixed 60 Hz tick.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void UpdateSimulation(
        ulong tickIndex,
        float deltaTime = FixedDeltaTime,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        float dt = (float.IsFinite(deltaTime) && deltaTime > 0.0f)
            ? Math.Clamp(deltaTime, 0.001f, 0.05f)
            : FixedDeltaTime;

        float globalPrecessionRad = ComputeGlobalLeyPrecession(tickIndex, _globalPrecessionPhaseOffsetRad);
        Span<StarIronAstrolabeNode> nodes = _astrolabes.AsSpan(0, _astrolabeCount);

        // Pass 1: Plinth grounding, deep-delve ore sampling, lodestone-anomaly damping,
        //         runic vernier precession, and gimballed star-iron needle dynamics
        for (int i = 0; i < nodes.Length; i++)
        {
            ref StarIronAstrolabeNode node = ref nodes[i];
            if (node.IsActive == 0) continue;

            node.CoupledChordCount = 0;
            node.SampledVoxelsCount = 0;

            float plinthFactor = 1.0f;
            bool grounded = true;
            if (voxelWorld != null)
            {
                int gx = (int)MathF.Floor(node.Position.X);
                int gy = (int)MathF.Floor(node.Position.Y - 0.65f);
                int gz = (int)MathF.Floor(node.Position.Z);
                Voxel baseVoxel = voxelWorld.GetVoxel(gx, gy, gz);
                node.SampledVoxelsCount++;

                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetCategory(baseVoxel.Material);
                    plinthFactor = ComputePlinthGroundingFactor(cat);
                    grounded = true;
                }
                else
                {
                    plinthFactor = 0.62f;
                    grounded = false;
                }
            }
            node.HasStonePlinthGrounding = grounded ? (byte)1 : (byte)0;

            // 1a. Sample local lodestone/seismic/thermal interference from UnifiedPotentialField & CausalFluxBus
            float fieldStressAnomaly = 0.0f;
            float leyGradientX = 0.0f;
            float leyGradientZ = 0.0f;
            if (unifiedField != null)
            {
                int cx = (int)MathF.Floor(node.Position.X);
                int cy = (int)MathF.Floor(node.Position.Y);
                int cz = (int)MathF.Floor(node.Position.Z);
                if (unifiedField.TryGetCell(cx, cy, cz, out UnifiedCellState centerCell))
                {
                    node.SampledVoxelsCount++;
                    float stress = float.IsFinite(centerCell.ElasticStressPa) ? MathF.Abs(centerCell.ElasticStressPa) : 0.0f;
                    float waveVel = float.IsFinite(centerCell.SeismicWaveVelocity) ? MathF.Abs(centerCell.SeismicWaveVelocity) : 0.0f;
                    float mycelial = float.IsFinite(centerCell.MycelialCharge01) ? Math.Clamp(centerCell.MycelialCharge01, 0.0f, 1.0f) : 0.0f;
                    fieldStressAnomaly += Math.Clamp((stress * 0.012f) + (waveVel * 2.2f) + (mycelial * 0.35f), 0.0f, 1.2f);
                }

                // Sample 4 cardinal subterranean probes for subtle ley-field gradient
                if (unifiedField.TryGetCell(cx + 3, cy - 2, cz, out UnifiedCellState eastCell))
                {
                    node.SampledVoxelsCount++;
                    leyGradientX += eastCell.MycelialCharge01 + (eastCell.ElasticStressPa * 0.002f);
                }
                if (unifiedField.TryGetCell(cx - 3, cy - 2, cz, out UnifiedCellState westCell))
                {
                    node.SampledVoxelsCount++;
                    leyGradientX -= westCell.MycelialCharge01 + (westCell.ElasticStressPa * 0.002f);
                }
                if (unifiedField.TryGetCell(cx, cy - 2, cz + 3, out UnifiedCellState southCell))
                {
                    node.SampledVoxelsCount++;
                    leyGradientZ += southCell.MycelialCharge01 + (southCell.ElasticStressPa * 0.002f);
                }
                if (unifiedField.TryGetCell(cx, cy - 2, cz - 3, out UnifiedCellState northCell))
                {
                    node.SampledVoxelsCount++;
                    leyGradientZ -= northCell.MycelialCharge01 + (northCell.ElasticStressPa * 0.002f);
                }
            }

            float fluxPerturbation = 0.0f;
            Vector3 dominantFluxDir = Vector3.Zero;
            if (fluxBus != null)
            {
                float totalFlux = fluxBus.SampleWithDominant(
                    node.Position,
                    CausalFluxKind.None,
                    tickIndex,
                    out CausalFluxKind domKind,
                    out Vector3 domPos);
                if (float.IsFinite(totalFlux) && totalFlux > 0.0f)
                {
                    fluxPerturbation = Math.Clamp(totalFlux * 0.14f, 0.0f, 1.0f);
                    if (domKind != CausalFluxKind.None && IsFiniteVector(domPos))
                    {
                        Vector3 delta = domPos - node.Position;
                        if (delta.LengthSquared() > 0.01f)
                        {
                            dominantFluxDir = Vector3.Normalize(delta);
                        }
                    }
                }
            }

            // 1b. Deep-delve deterministic voxel ore-vein bearing scan (0B GC)
            Vector3 weightedVeinOffset = Vector3.Zero;
            float totalVeinWeight = 0.0f;
            float strongestLodestoneCluster = 0.0f;
            float bestVeinDistSq = float.MaxValue;
            Vector3 bestVeinPos = node.Position;

            if (voxelWorld != null)
            {
                int baseX = (int)MathF.Floor(node.Position.X);
                int baseY = (int)MathF.Floor(node.Position.Y);
                int baseZ = (int)MathF.Floor(node.Position.Z);
                int maxProbeRadius = Math.Clamp((int)MathF.Round(node.SurveyRadiusMeters * 0.72f), 4, 24);
                uint phaseMix = (uint)(tickIndex + (ulong)(node.AstrolabeId * 17U));
                float pulseReachBoost = 1.0f + (0.35f * node.SurveyPulseEnergy01);

                for (int s = 0; s < DeepVoxelSampleCount; s++)
                {
                    GetDeterministicDeepDelveOffset(
                        s,
                        phaseMix,
                        maxProbeRadius,
                        out int ox,
                        out int oy,
                        out int oz);

                    int wx = baseX + ox;
                    int wy = baseY + oy;
                    int wz = baseZ + oz;

                    Voxel probeVoxel = voxelWorld.GetVoxel(wx, wy, wz);
                    node.SampledVoxelsCount++;
                    if (!probeVoxel.IsSolid) continue;

                    float res = ComputeMaterialVeinResonance(probeVoxel.Material, node.SurveyBand);
                    if (res <= 0.0f) continue;

                    Vector3 rel = new Vector3(ox + 0.5f, oy + 0.5f, oz + 0.5f);
                    float distSq = MathF.Max(1.0f, rel.LengthSquared());
                    float weight = (res * pulseReachBoost) / (1.0f + (0.04f * distSq));

                    weightedVeinOffset += rel * weight;
                    totalVeinWeight += weight;

                    if (probeVoxel.Material == MaterialId.OreMagnetite || probeVoxel.Material == MaterialId.OreSkyStone)
                    {
                        strongestLodestoneCluster += res * 0.35f;
                    }

                    if (distSq < bestVeinDistSq)
                    {
                        bestVeinDistSq = distSq;
                        bestVeinPos = new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    }
                }
            }

            // Smoothly update triangulated ore-vein target if detected, else decay richness
            if (totalVeinWeight > 0.02f)
            {
                Vector3 centroidDir = weightedVeinOffset / totalVeinWeight;
                Vector3 estimatedPos = node.Position + centroidDir;
                if (bestVeinDistSq < float.MaxValue)
                {
                    estimatedPos = Vector3.Lerp(estimatedPos, bestVeinPos, 0.45f);
                }

                node.TriangulatedVeinPos = Vector3.Lerp(node.TriangulatedVeinPos, estimatedPos, 0.25f);
                Vector3 toVein = node.TriangulatedVeinPos - node.Position;
                float horizDist = MathF.Sqrt((toVein.X * toVein.X) + (toVein.Z * toVein.Z));
                node.TriangulatedVeinDistanceMeters = toVein.Length();
                node.TriangulatedBearingRad = horizDist > 0.05f
                    ? MathF.Atan2(toVein.X, toVein.Z)
                    : node.VernierTargetBearingRad;

                float targetRichness = Math.Clamp(totalVeinWeight * 0.42f, 0.0f, 1.0f);
                node.TriangulatedVeinRichness01 += (targetRichness - node.TriangulatedVeinRichness01) * 0.24f;
                node.HasVeinLock = node.TriangulatedVeinRichness01 >= MinVeinLockRichness01 ? (byte)1 : (byte)0;
            }
            else
            {
                node.TriangulatedVeinRichness01 = MathF.Max(0.0f, node.TriangulatedVeinRichness01 - (0.12f * dt));
                if (node.TriangulatedVeinRichness01 < MinVeinLockRichness01 * 0.75f)
                {
                    node.HasVeinLock = 0;
                    node.TriangulatedVeinDistanceMeters = 0.0f;
                    node.TriangulatedBearingRad = node.VernierTargetBearingRad;
                    node.TriangulatedVeinPos = node.Position;
                }
            }

            // 1c. Lodestone-anomaly viscous eddy damping
            float rawAnomaly = Math.Clamp(
                (fieldStressAnomaly * 0.50f) + (fluxPerturbation * 0.42f) + (strongestLodestoneCluster * 0.35f),
                0.0f,
                1.0f);
            node.LodestoneAnomalyStrength01 += (rawAnomaly - node.LodestoneAnomalyStrength01) * 0.20f;
            node.LodestoneDampingCoeff = Math.Clamp(
                BaseLodestoneDamping + (node.LodestoneAnomalyStrength01 * (MaxLodestoneDamping - BaseLodestoneDamping)),
                BaseLodestoneDamping,
                MaxLodestoneDamping);

            // 1d. Runic brass vernier ring precession & inner gimbal pitch
            float vernierDelta = WrapAngleSigned(node.VernierTargetBearingRad - node.GimbalOuterYawRad);
            float vernierPrecessionRipple = 0.035f * MathF.Sin(globalPrecessionRad + (node.AstrolabeId * 0.8f));
            float maxYawStep = (0.85f + node.VernierPrecessionRateRadPerSec) * dt;
            float yawStep = Math.Clamp(vernierDelta, -maxYawStep, maxYawStep);
            node.GimbalOuterYawRad = WrapAngleSigned(node.GimbalOuterYawRad + yawStep + (vernierPrecessionRipple * dt));

            float targetPitch = node.HasVeinLock != 0
                ? Math.Clamp(
                    MathF.Atan2(
                        node.TriangulatedVeinPos.Y - node.Position.Y,
                        MathF.Max(0.5f, MathF.Sqrt(
                            MathF.Pow(node.TriangulatedVeinPos.X - node.Position.X, 2.0f) +
                            MathF.Pow(node.TriangulatedVeinPos.Z - node.Position.Z, 2.0f)))),
                    -0.78f,
                    0.78f)
                : 0.14f * MathF.Sin(globalPrecessionRad * 1.5f + node.AstrolabeId);
            node.GimbalInnerPitchRad += (targetPitch - node.GimbalInnerPitchRad) * Math.Clamp(4.0f * dt, 0.0f, 1.0f);

            // 1e. Gimballed star-iron needle torque & symplectic Euler angular integration
            float targetNeedleBearing = node.HasVeinLock != 0
                ? node.TriangulatedBearingRad
                : node.VernierTargetBearingRad;

            if (MathF.Abs(leyGradientX) > 1e-4f || MathF.Abs(leyGradientZ) > 1e-4f)
            {
                float gradAngle = MathF.Atan2(leyGradientX, leyGradientZ);
                float gradBlend = 0.18f * (1.0f - (node.TriangulatedVeinRichness01 * 0.6f));
                targetNeedleBearing = WrapAngleSigned(targetNeedleBearing + (WrapAngleSigned(gradAngle - targetNeedleBearing) * gradBlend));
            }

            if (dominantFluxDir.LengthSquared() > 0.01f && fluxPerturbation > 0.12f)
            {
                float fluxYaw = MathF.Atan2(dominantFluxDir.X, dominantFluxDir.Z);
                float pull = Math.Clamp(fluxPerturbation * 0.45f, 0.0f, 0.48f);
                targetNeedleBearing = WrapAngleSigned(targetNeedleBearing + (WrapAngleSigned(fluxYaw - targetNeedleBearing) * pull));
            }

            float angleErr = WrapAngleSigned(targetNeedleBearing - node.NeedleBearingRad);
            float springTorque = BaseNeedleTorqueSpring * plinthFactor * (0.45f + (0.55f * node.CalibrationIntegrity01)) * MathF.Sin(angleErr);
            float dampingTorque = node.LodestoneDampingCoeff * node.NeedleAngularVelocityRadPerSec;
            float netTorque = springTorque - dampingTorque;
            if (!float.IsFinite(netTorque)) netTorque = 0.0f;

            node.NeedleTorqueNm = netTorque;
            float angularAccel = netTorque / BaseNeedleInertiaKgM2;
            node.NeedleAngularVelocityRadPerSec = Math.Clamp(
                node.NeedleAngularVelocityRadPerSec + (angularAccel * dt),
                -12.0f,
                12.0f);
            node.NeedleBearingRad = WrapAngleSigned(node.NeedleBearingRad + (node.NeedleAngularVelocityRadPerSec * dt));

            // Calibration slowly degrades under severe lodestone/seismic shock; pulses & calibration restore it
            if (node.LodestoneAnomalyStrength01 > 0.65f)
            {
                node.CalibrationIntegrity01 = MathF.Max(0.20f, node.CalibrationIntegrity01 - (0.012f * dt));
            }
            node.IsCalibrated = node.CalibrationIntegrity01 >= MinCalibrationThreshold01 ? (byte)1 : (byte)0;

            // Decay survey pulse energy
            if (node.SurveyPulseEnergy01 > 0.0f)
            {
                node.SurveyPulseEnergy01 = MathF.Max(0.0f, node.SurveyPulseEnergy01 - (SurveyPulseDecayPerSec * dt));
            }
        }

        // Pass 2: Cross-astrolabe triangulation baseline refinement & chord emission
        _chordCount = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            ref StarIronAstrolabeNode a = ref nodes[i];
            if (a.IsActive == 0) continue;

            // Direct ore-vein triangulation sightline chord
            if (a.HasVeinLock != 0 && _chordCount < MaxSurveyChords)
            {
                Vector3 origin = a.Position + new Vector3(0.0f, 1.32f, 0.0f);
                float dist = Vector3.Distance(origin, a.TriangulatedVeinPos);
                if (dist >= 0.25f)
                {
                    a.CoupledChordCount++;
                    ref AstrolabeTriangulationChord veinChord = ref _chords[_chordCount++];
                    veinChord = new AstrolabeTriangulationChord
                    {
                        SourceAstrolabeId = a.AstrolabeId,
                        TargetAstrolabeId = 0u,
                        Origin = origin,
                        TerminalPoint = a.TriangulatedVeinPos,
                        TriangulationConfidence01 = Math.Clamp(a.TriangulatedVeinRichness01 * a.CalibrationIntegrity01, 0.10f, 1.0f),
                        VeinResonanceFlux = a.TriangulatedVeinRichness01 * 5.0f,
                        RangeMeters = dist,
                        PhaseOffsetRad = (a.AstrolabeId * 0.618f) % MathF.Tau,
                        IsActive = 1,
                        IsVeinSightline = 1,
                        IsDriftWarning = a.HasLeyDriftWarning,
                        Reserved = 0
                    };
                }
            }

            // Inter-astrolabe survey triangulation baseline
            for (int j = i + 1; j < nodes.Length; j++)
            {
                ref StarIronAstrolabeNode b = ref nodes[j];
                if (b.IsActive == 0) continue;

                float maxPairRange = MathF.Max(a.SurveyRadiusMeters, b.SurveyRadiusMeters) * 1.65f;
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxPairRange * maxPairRange || distSq < 0.25f) continue;

                float dist = MathF.Sqrt(distSq);
                float confidence = Math.Clamp(
                    (1.0f - (dist / (maxPairRange * 1.15f))) * 0.5f * (a.CalibrationIntegrity01 + b.CalibrationIntegrity01),
                    0.15f,
                    1.0f);

                // Shared triangulation boost when both astrolabes lock veins
                if (a.HasVeinLock != 0 && b.HasVeinLock != 0)
                {
                    a.TriangulatedVeinRichness01 = Math.Clamp(a.TriangulatedVeinRichness01 + (0.04f * dt), 0.0f, 1.0f);
                    b.TriangulatedVeinRichness01 = Math.Clamp(b.TriangulatedVeinRichness01 + (0.04f * dt), 0.0f, 1.0f);
                }

                a.CoupledChordCount++;
                b.CoupledChordCount++;

                if (_chordCount < MaxSurveyChords)
                {
                    ref AstrolabeTriangulationChord pairChord = ref _chords[_chordCount++];
                    pairChord = new AstrolabeTriangulationChord
                    {
                        SourceAstrolabeId = a.AstrolabeId,
                        TargetAstrolabeId = b.AstrolabeId,
                        Origin = a.Position + new Vector3(0.0f, 1.32f, 0.0f),
                        TerminalPoint = b.Position + new Vector3(0.0f, 1.32f, 0.0f),
                        TriangulationConfidence01 = confidence,
                        VeinResonanceFlux = confidence * 4.2f,
                        RangeMeters = dist,
                        PhaseOffsetRad = ((a.AstrolabeId + b.AstrolabeId) * 0.785398f) % MathF.Tau,
                        IsActive = 1,
                        IsVeinSightline = 0,
                        IsDriftWarning = (byte)((a.HasLeyDriftWarning != 0 || b.HasLeyDriftWarning != 0) ? 1 : 0),
                        Reserved = 0
                    };
                }
            }
        }

        // Pass 3: Ley-field drift warnings, CausalFluxBus / UnifiedPotentialField emission, and snapshot telemetry
        int activeCount = 0;
        int calibratedCount = 0;
        int veinLockedCount = 0;
        int driftWarningCount = 0;
        int dampedCount = 0;
        float sumTorque = 0.0f;
        float sumDrift = 0.0f;
        float sumRichness = 0.0f;
        float sumCalibration = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref StarIronAstrolabeNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            float referenceBearing = node.HasVeinLock != 0
                ? node.TriangulatedBearingRad
                : node.VernierTargetBearingRad;
            float driftRad = MathF.Abs(WrapAngleSigned(node.NeedleBearingRad - referenceBearing));
            node.LeyDriftDeviationRad = driftRad;

            float driftSeverity = Math.Clamp(
                (driftRad / (LeyDriftWarningThresholdRad * 1.4f)) * 0.65f + (node.LodestoneAnomalyStrength01 * 0.55f),
                0.0f,
                1.0f);
            node.LeyDriftWarning01 += (driftSeverity - node.LeyDriftWarning01) * 0.25f;

            bool driftAlert = driftRad >= LeyDriftWarningThresholdRad ||
                              node.LeyDriftWarning01 >= 0.62f ||
                              node.LodestoneAnomalyStrength01 >= 0.72f;
            node.HasLeyDriftWarning = driftAlert ? (byte)1 : (byte)0;

            // Couple survey ping resonance back to UnifiedPotentialField and CausalFluxBus
            if (unifiedField != null && node.SurveyPulseEnergy01 > 0.35f)
            {
                int wx = (int)MathF.Floor(node.Position.X);
                int wy = (int)MathF.Floor(node.Position.Y);
                int wz = (int)MathF.Floor(node.Position.Z);
                unifiedField.AccumulateTrophicFlux(wx, wy, wz, 0.015f * node.SurveyPulseEnergy01);
            }

            if (fluxBus != null &&
                ((node.SurveyPulseEnergy01 > 0.30f && (tickIndex % 10UL) == 0UL) ||
                 (driftAlert && (tickIndex % 30UL) == 0UL)))
            {
                float mag = driftAlert
                    ? Math.Clamp(1.4f + (node.LeyDriftWarning01 * 3.5f), 0.5f, 6.0f)
                    : Math.Clamp(0.8f + (node.SurveyPulseEnergy01 * 2.8f), 0.5f, 4.5f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position + new Vector3(0.0f, 1.32f, 0.0f),
                    mag,
                    node.SurveyRadiusMeters,
                    tickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 14));
            }

            // Classify operational state
            if (node.IsCalibrated == 0)
            {
                node.OperationalState = StarIronAstrolabeState.CalibratingGimbal;
            }
            else if (node.HasLeyDriftWarning != 0)
            {
                node.OperationalState = StarIronAstrolabeState.LeyDriftWarning;
                driftWarningCount++;
            }
            else if (node.SurveyPulseEnergy01 >= 0.45f)
            {
                node.OperationalState = StarIronAstrolabeState.SurveyPulsing;
            }
            else if (node.LodestoneAnomalyStrength01 >= 0.42f)
            {
                node.OperationalState = StarIronAstrolabeState.LodestoneDamped;
                dampedCount++;
            }
            else if (node.IsVeinLocked)
            {
                node.OperationalState = StarIronAstrolabeState.VeinLocked;
                veinLockedCount++;
            }
            else if (node.CalibrationIntegrity01 >= MinCalibrationThreshold01)
            {
                node.OperationalState = StarIronAstrolabeState.VernierTracking;
            }
            else
            {
                node.OperationalState = StarIronAstrolabeState.DormantUnaligned;
            }

            if (node.IsCalibrated != 0) calibratedCount++;

            sumTorque += MathF.Abs(node.NeedleTorqueNm);
            sumDrift += node.LeyDriftWarning01;
            sumRichness += node.TriangulatedVeinRichness01;
            sumCalibration += node.CalibrationIntegrity01;
            totalVoxels += node.SampledVoxelsCount;
        }

        _latestFrame = new StarIronAstrolabeSnapshotFrame
        {
            MicroTickIndex = tickIndex,
            ActiveAstrolabeCount = activeCount,
            ActiveChordCount = _chordCount,
            CalibratedCount = calibratedCount,
            VeinLockedCount = veinLockedCount,
            LeyDriftWarningCount = driftWarningCount,
            LodestoneDampedCount = dampedCount,
            MeanNeedleTorqueNm = activeCount > 0 ? sumTorque / activeCount : 0.0f,
            MeanLeyDriftWarning01 = activeCount > 0 ? sumDrift / activeCount : 0.0f,
            MeanVeinRichness01 = activeCount > 0 ? sumRichness / activeCount : 0.0f,
            MeanCalibration01 = activeCount > 0 ? sumCalibration / activeCount : 0.0f,
            GlobalLeyPrecessionRad = globalPrecessionRad,
            CoupledVoxelsStepped = totalVoxels
        };

        StarIronAstrolabeSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _astrolabes.AsSpan(0, _astrolabeCount),
            _chords.AsSpan(0, _chordCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null)
    {
        UpdateSimulation(microTickIndex, FixedDeltaTime, voxelWorld, unifiedField, fluxBus);
    }

    public void CaptureSnapshot(StarIronAstrolabeSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _astrolabes.AsSpan(0, _astrolabeCount),
            _chords.AsSpan(0, _chordCount));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDeterministicDeepDelveOffset(
        int sampleIndex,
        uint phaseMix,
        int maxRadius,
        out int ox,
        out int oy,
        out int oz)
    {
        uint h = phaseMix + (uint)(sampleIndex * 2654435761U);
        int ring = 2 + (int)((h >> 3) % (uint)Math.Max(2, maxRadius - 1));
        int sector = (int)((sampleIndex + (h & 7U)) & 7U);

        switch (sector)
        {
            case 0: ox = ring; oz = 0; break;
            case 1: ox = ring; oz = ring; break;
            case 2: ox = 0; oz = ring; break;
            case 3: ox = -ring; oz = ring; break;
            case 4: ox = -ring; oz = 0; break;
            case 5: ox = -ring; oz = -ring; break;
            case 6: ox = 0; oz = -ring; break;
            default: ox = ring; oz = -ring; break;
        }

        // Deep-delve probes sample beneath the plinth down to -16m, plus periodic level cavern-seam checks
        oy = (sampleIndex % 6) == 5
            ? 0
            : -1 - (int)((sampleIndex * 3U + (h >> 7)) % 16U);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

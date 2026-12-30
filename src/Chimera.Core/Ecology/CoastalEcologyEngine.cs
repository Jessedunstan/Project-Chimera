using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Active coastal realm governing local gravity, shoreline reference, and surface collision.
/// </summary>
public enum CoastalRealmKind : byte
{
    Overworld = 0,
    HollowEarth = 1
}

/// <summary>
/// Discrete coastal critter taxonomy simulated at fixed 60 Hz by <see cref="CoastalEcologyEngine"/>.
/// </summary>
public enum CoastalCritterKind : byte
{
    None = 0,
    HermitCrabLarge = 1,
    HermitCrabSmall = 2,
    Starfish = 3
}

/// <summary>
/// Behavioral state of a beach-dwelling hermit crab.
/// </summary>
public enum HermitCrabBehaviorState : byte
{
    Scuttling = 0,
    IdleForaging = 1,
    TuckedInShell = 2
}

/// <summary>
/// Deterministic coastal beach &amp; dune prop taxonomy placed across white-sand shorelines
/// in both Overworld and Hollow Earth.
/// </summary>
public enum CoastalPropKind : byte
{
    None = 0,
    SeashellConch = 1,
    SeashellScallop = 2,
    Coconut = 3,
    PampasGrass = 4,
    PalmCoconutLeaning = 5,
    PalmTallFan = 6,
    PalmTwinIsland = 7
}

/// <summary>
/// Unmanaged state for a single simulated coastal critter (Large/Small Hermit Crab or Starfish).
/// Pack = 4, 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CoastalCritterState
{
    public uint EntityId;
    public CoastalCritterKind Kind;
    public CoastalRealmKind Realm;
    public HermitCrabBehaviorState BehaviorState;
    public byte IsTuckedInShell;
    public byte IsGrounded;
    public byte ArmCount;
    public ushort Reserved;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 UpDirection;
    public Vector3 ForwardDirection;
    public Vector3 AnchorCenter;
    public float HeadingRad;
    public float Scale;
    public float GaitOrWavePhaseRad;
    public float ShellTuck01;
    public float ArmWaveAmplitude01;
    public float PatrolRadiusMeters;
    public float PreferredSpeedMs;
    public uint SeedHash;
}

/// <summary>
/// Unmanaged state for a deterministic coastal beach prop (shells, coconuts, pampas grass, palms).
/// Pack = 4, 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CoastalPropState
{
    public uint PropId;
    public CoastalPropKind Kind;
    public CoastalRealmKind Realm;
    public byte IsPalmTree;
    public byte HasCoconuts;
    public Vector3 Position;
    public Vector3 UpDirection;
    public Vector3 ForwardDirection;
    public float YawRad;
    public float LeanAngleRad;
    public float Scale;
    public float ColorTintHue01;
    public uint SeedHash;
}

/// <summary>
/// Unmanaged telemetry summary frame published once per 60 Hz micro-tick by <see cref="CoastalEcologyEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CoastalEcologySnapshotSummary
{
    public ulong MicroTickIndex;
    public CoastalRealmKind Realm;
    public int CritterCount;
    public int HermitCrabCount;
    public int TuckedCrabCount;
    public int StarfishCount;
    public int PropCount;
    public int PalmPropCount;
}

/// <summary>
/// Lock-free double-buffered snapshot payload published by <see cref="CoastalEcologyEngine"/>
/// for <c>MainWorld.CoastalBeachLife.cs</c> across Overworld and Hollow Earth with 0-byte steady-state GC.
/// </summary>
public sealed class CoastalEcologySnapshot
{
    public CoastalEcologySnapshotSummary Summary;
    public readonly CoastalCritterState[] Critters = new CoastalCritterState[CoastalEcologyEngine.MaxCritters];
    public readonly CoastalPropState[] Props = new CoastalPropState[CoastalEcologyEngine.MaxProps];
    public int CritterCount;
    public int PropCount;
    public bool Initialized;

    public ReadOnlySpan<CoastalCritterState> ActiveCritters => Critters.AsSpan(0, Math.Clamp(CritterCount, 0, Critters.Length));
    public ReadOnlySpan<CoastalPropState> ActiveProps => Props.AsSpan(0, Math.Clamp(PropCount, 0, Props.Length));
}

/// <summary>
/// Pure C# 60 Hz Deterministic Coastal Ecology Engine for Overworld and Hollow Earth white-sand beaches.
/// <para>
/// - Hermit Crabs (<see cref="CoastalCritterKind.HermitCrabLarge"/>, <see cref="CoastalCritterKind.HermitCrabSmall"/>)
///   scuttle along shorelines, collide physically with <see cref="IVoxelVolume"/> (<see cref="AabbVoxelCollider"/>)
///   and <see cref="HollowSphereConfig"/> (<see cref="RadialGravityCollider.StepSmooth"/>), and retreat into their
///   spiral shells when a player approaches within <see cref="HermitCrabShellTuckRadiusMeters"/> (<c>2.5 m</c>).
/// </para>
/// <para>
/// - Starfish (<see cref="CoastalCritterKind.Starfish"/>) exhibit slow tidal creep and gentle sinusoidal arm-wave
///   oscillation with 0-byte steady-state heap allocation.
/// </para>
/// <para>
/// - Deterministic coastal props (<see cref="CoastalPropKind"/>) populate seashells, coconuts, pampas grass,
///   and tropical palms across both realms and publish via <see cref="DoubleBufferedSnapshot{T}"/>.
/// </para>
/// </summary>
public sealed class CoastalEcologyEngine
{
    public const int MaxCritters = 128;
    public const int MaxProps = 256;
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    public const float HermitCrabShellTuckRadiusMeters = 2.5f;
    public const float GravityAccelMs2 = 9.81f;

    private sealed class EmptyAirVolume : IVoxelVolume
    {
        public static readonly EmptyAirVolume Instance = new();
        public Voxel GetVoxel(int x, int y, int z) => Voxel.Air;
    }

    // Empty streaming VoxelWorld (zero chunks) lets RadialGravityCollider.StepSmooth evaluate pure HollowSphere SDF
    // when no carved VoxelWorld is supplied, without treating uncarved cells as mined-out air.
    private static readonly VoxelWorld HollowSdfFallbackWorld = new() { StreamsChunks = true };

    private readonly CoastalCritterState[] _critters = new CoastalCritterState[MaxCritters];
    private readonly KinematicBodyState[] _overworldBodies = new KinematicBodyState[MaxCritters];
    private readonly RadialBodyState[] _hollowBodies = new RadialBodyState[MaxCritters];
    private readonly CoastalPropState[] _props = new CoastalPropState[MaxProps];

    private readonly CoastalEcologySnapshot[] _snapshotBuffers =
    {
        new CoastalEcologySnapshot(),
        new CoastalEcologySnapshot()
    };
    private readonly DoubleBufferedSnapshot<CoastalEcologySnapshot> _snapshotBuffer;

    private int _snapshotBufferIdx;
    private int _critterCount;
    private int _propCount;
    private uint _nextEntityId = 1u;
    private uint _nextPropId = 1u;
    private CoastalRealmKind _realm = CoastalRealmKind.Overworld;
    private ulong _worldSeed = HollowEarthSeedMirror.CanonicalTestSeed;
    private float _seaLevelY = GeologicalStratigraphyGenerator.DefaultSeaLevelY;
    private HollowSphereConfig _hollowConfig = HollowSphereConfig.Default;

    public CoastalEcologyEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<CoastalEcologySnapshot>(_snapshotBuffers[0]);
    }

    public int CritterCount => _critterCount;
    public int PropCount => _propCount;
    public CoastalRealmKind ActiveRealm => _realm;
    public DoubleBufferedSnapshot<CoastalEcologySnapshot> SnapshotBuffer => _snapshotBuffer;
    public CoastalEcologySnapshot CurrentSnapshot => _snapshotBuffer.Current;
    public ReadOnlySpan<CoastalCritterState> Critters => _critters.AsSpan(0, _critterCount);
    public ReadOnlySpan<CoastalPropState> Props => _props.AsSpan(0, _propCount);

    public void ConfigureOverworld(ulong worldSeed, float seaLevelY = GeologicalStratigraphyGenerator.DefaultSeaLevelY)
    {
        _realm = CoastalRealmKind.Overworld;
        _worldSeed = worldSeed;
        _seaLevelY = float.IsFinite(seaLevelY) ? seaLevelY : GeologicalStratigraphyGenerator.DefaultSeaLevelY;
    }

    public void ConfigureHollowEarth(in HollowSphereConfig config)
    {
        _realm = CoastalRealmKind.HollowEarth;
        _hollowConfig = config;
        _worldSeed = config.Seed;
    }

    public void Clear()
    {
        _critterCount = 0;
        _propCount = 0;
        _nextEntityId = 1u;
        _nextPropId = 1u;
        PublishSnapshot(0UL);
    }

    public bool TryGetCritter(uint entityId, out CoastalCritterState critter)
    {
        for (int i = 0; i < _critterCount; i++)
        {
            if (_critters[i].EntityId == entityId)
            {
                critter = _critters[i];
                return true;
            }
        }
        critter = default;
        return false;
    }

    /// <summary>
    /// Spawns a coastal critter (Large/Small Hermit Crab or Starfish) at <paramref name="position"/>.
    /// Returns the assigned non-zero <c>EntityId</c>, or <c>0</c> if capacity is full or inputs are non-finite.
    /// </summary>
    public uint SpawnCritter(
        CoastalCritterKind kind,
        Vector3 position,
        float headingRad = 0.0f,
        float patrolRadiusMeters = 8.0f,
        uint seedHash = 0u)
    {
        if (kind == CoastalCritterKind.None || _critterCount >= MaxCritters || !IsFiniteVector(position))
        {
            return 0u;
        }

        float safeHeading = float.IsFinite(headingRad) ? headingRad : 0.0f;
        float safePatrol = float.IsFinite(patrolRadiusMeters) ? Math.Clamp(patrolRadiusMeters, 1.5f, 48.0f) : 8.0f;
        uint id = _nextEntityId++;
        if (id == 0u) id = _nextEntityId++;

        uint hash = seedHash != 0u ? seedHash : MixHash(id ^ ((uint)kind * 0x9E3779B9u) ^ (uint)_worldSeed);
        float jitter01 = HashTo01(hash);

        float scale;
        float speed;
        byte armCount;
        float halfWidth;
        float halfHeight;
        switch (kind)
        {
            case CoastalCritterKind.HermitCrabLarge:
                scale = 0.94f + (jitter01 * 0.24f);
                speed = 1.15f + (jitter01 * 0.25f);
                armCount = 0;
                halfWidth = 0.26f;
                halfHeight = 0.28f;
                break;
            case CoastalCritterKind.HermitCrabSmall:
                scale = 0.50f + (jitter01 * 0.18f);
                speed = 0.85f + (jitter01 * 0.20f);
                armCount = 0;
                halfWidth = 0.18f;
                halfHeight = 0.20f;
                break;
            case CoastalCritterKind.Starfish:
            default:
                scale = 0.42f + (jitter01 * 0.22f);
                speed = 0.08f + (jitter01 * 0.05f);
                armCount = 5;
                halfWidth = 0.22f;
                halfHeight = 0.16f;
                break;
        }

        Vector3 upDir;
        Vector3 fwdDir;
        if (_realm == CoastalRealmKind.HollowEarth)
        {
            RadialGravityCollider.ComputeGravityAndUp(position, _hollowConfig.SphereCenter, Vector3.UnitY, out _, out upDir);
            ComputeOrthonormalTangent(upDir, safeHeading, out fwdDir, out _);
            _hollowBodies[_critterCount] = new RadialBodyState(
                feetPosition: position,
                sphereCenter: _hollowConfig.SphereCenter,
                radius: halfWidth,
                height: MathF.Max((halfWidth * 2.0f) + 0.08f, halfHeight * 2.0f),
                stepHeight: 0.75f);
        }
        else
        {
            upDir = Vector3.UnitY;
            fwdDir = new Vector3(MathF.Cos(safeHeading), 0.0f, MathF.Sin(safeHeading));
            _overworldBodies[_critterCount] = new KinematicBodyState(
                feetPosition: position,
                halfExtents: new Vector3(halfWidth, halfHeight, halfWidth));
        }

        _critters[_critterCount] = new CoastalCritterState
        {
            EntityId = id,
            Kind = kind,
            Realm = _realm,
            BehaviorState = kind == CoastalCritterKind.Starfish
                ? HermitCrabBehaviorState.IdleForaging
                : HermitCrabBehaviorState.Scuttling,
            IsTuckedInShell = 0,
            IsGrounded = 1,
            ArmCount = armCount,
            Reserved = 0,
            Position = position,
            Velocity = Vector3.Zero,
            UpDirection = upDir,
            ForwardDirection = fwdDir,
            AnchorCenter = position,
            HeadingRad = safeHeading,
            Scale = scale,
            GaitOrWavePhaseRad = jitter01 * MathF.PI * 2.0f,
            ShellTuck01 = 0.0f,
            ArmWaveAmplitude01 = kind == CoastalCritterKind.Starfish ? 0.35f : 0.0f,
            PatrolRadiusMeters = safePatrol,
            PreferredSpeedMs = speed,
            SeedHash = hash
        };

        _critterCount++;
        return id;
    }

    /// <summary>
    /// Registers a deterministic coastal beach prop (seashell, coconut, pampas grass, or palm variant).
    /// Returns the assigned non-zero <c>PropId</c>, or <c>0</c> if capacity is full.
    /// </summary>
    public uint SpawnProp(
        CoastalPropKind kind,
        Vector3 position,
        Vector3 upDirection,
        float yawRad,
        float leanAngleRad = 0.0f,
        float scale = 1.0f,
        uint seedHash = 0u)
    {
        if (kind == CoastalPropKind.None || _propCount >= MaxProps || !IsFiniteVector(position))
        {
            return 0u;
        }

        Vector3 up = NormalizeOrFallback(upDirection, Vector3.UnitY);
        float safeYaw = float.IsFinite(yawRad) ? yawRad : 0.0f;
        float safeLean = float.IsFinite(leanAngleRad) ? Math.Clamp(leanAngleRad, -0.65f, 0.65f) : 0.0f;
        float safeScale = float.IsFinite(scale) ? Math.Clamp(scale, 0.25f, 3.0f) : 1.0f;

        uint id = _nextPropId++;
        if (id == 0u) id = _nextPropId++;
        uint hash = seedHash != 0u ? seedHash : MixHash(id ^ ((uint)kind * 0x85EBCA6Bu) ^ (uint)_worldSeed);

        ComputeOrthonormalTangent(up, safeYaw, out Vector3 fwd, out _);

        bool isPalm = kind is CoastalPropKind.PalmCoconutLeaning or CoastalPropKind.PalmTallFan or CoastalPropKind.PalmTwinIsland;
        bool hasCoconuts = kind is CoastalPropKind.Coconut or CoastalPropKind.PalmCoconutLeaning or CoastalPropKind.PalmTwinIsland;

        _props[_propCount++] = new CoastalPropState
        {
            PropId = id,
            Kind = kind,
            Realm = _realm,
            IsPalmTree = (byte)(isPalm ? 1 : 0),
            HasCoconuts = (byte)(hasCoconuts ? 1 : 0),
            Position = position,
            UpDirection = up,
            ForwardDirection = fwd,
            YawRad = safeYaw,
            LeanAngleRad = safeLean,
            Scale = safeScale,
            ColorTintHue01 = HashTo01(hash ^ 0xA24BAED4u),
            SeedHash = hash
        };

        return id;
    }

    /// <summary>
    /// Deterministically populates white-sand coastal props (shells, coconuts, pampas grass, palms),
    /// hermit crabs, and tidal starfish around <paramref name="center"/> in the Overworld.
    /// Calling with the same seed, stratigraphy, center, and radius yields bit-identical placement.
    /// </summary>
    public void PopulateOverworldBeachRegion(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        Vector3 center,
        float radiusMeters = 48.0f,
        bool clearExisting = true)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        ConfigureOverworld(worldSeed, stratigraphy.SeaLevelY);
        if (clearExisting)
        {
            _critterCount = 0;
            _propCount = 0;
            _nextEntityId = 1u;
            _nextPropId = 1u;
        }

        if (!IsFiniteVector(center) || !float.IsFinite(radiusMeters) || radiusMeters <= 1.0f)
        {
            PublishSnapshot(0UL);
            return;
        }

        const float cellSize = 4.0f;
        int minCellX = (int)MathF.Floor((center.X - radiusMeters) / cellSize);
        int maxCellX = (int)MathF.Ceiling((center.X + radiusMeters) / cellSize);
        int minCellZ = (int)MathF.Floor((center.Z - radiusMeters) / cellSize);
        int maxCellZ = (int)MathF.Ceiling((center.Z + radiusMeters) / cellSize);
        float radiusSq = radiusMeters * radiusMeters;
        float seaY = stratigraphy.SeaLevelY;

        for (int cz = minCellZ; cz <= maxCellZ; cz++)
        {
            for (int cx = minCellX; cx <= maxCellX; cx++)
            {
                if (_propCount >= MaxProps && _critterCount >= MaxCritters)
                {
                    break;
                }

                uint cellHash = HashCell(worldSeed, cx, 0, cz);
                float jx = (HashTo01(cellHash) - 0.5f) * (cellSize * 0.78f);
                float jz = (HashTo01(cellHash ^ 0x517CC1B7u) - 0.5f) * (cellSize * 0.78f);
                float wx = ((cx + 0.5f) * cellSize) + jx;
                float wz = ((cz + 0.5f) * cellSize) + jz;

                float dx = wx - center.X;
                float dz = wz - center.Z;
                if ((dx * dx) + (dz * dz) > radiusSq) continue;

                float surfY = stratigraphy.GetContinuousSurfaceElevation(wx, wz);
                if (surfY < seaY - 0.75f || surfY > seaY + 3.75f) continue;

                int iwx = (int)MathF.Floor(wx);
                int iwz = (int)MathF.Floor(wz);
                float slope = stratigraphy.GetSurfaceSlope(iwx, iwz);
                if (slope > 0.44f) continue;

                BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(worldSeed, iwx, iwz);
                if (biome == BiomeId.FrozenOcean || biome == BiomeId.SnowyTundra || biome == BiomeId.DfGlacialWasteland)
                {
                    continue;
                }

                float roll = HashTo01(cellHash ^ 0x9E3779B9u);
                float yaw = HashTo01(cellHash ^ 0x85EBCA6Bu) * MathF.PI * 2.0f;
                Vector3 pos = new(wx, surfY, wz);
                float relAboveSea = surfY - seaY;

                // Tidepool / wet foreshore starfish (-0.65m .. +0.65m relative to sea level)
                if (relAboveSea >= -0.65f && relAboveSea <= 0.65f && roll < 0.22f && _critterCount < MaxCritters)
                {
                    SpawnCritter(CoastalCritterKind.Starfish, pos, yaw, patrolRadiusMeters: 2.5f, seedHash: cellHash);
                    continue;
                }

                // Beach hermit crabs along foreshore and mid-beach (+0.05m .. +2.6m)
                if (relAboveSea >= 0.05f && relAboveSea <= 2.60f && roll >= 0.22f && roll < 0.42f && _critterCount < MaxCritters)
                {
                    CoastalCritterKind crabKind = HashTo01(cellHash ^ 0xC2B2AE35u) > 0.45f
                        ? CoastalCritterKind.HermitCrabSmall
                        : CoastalCritterKind.HermitCrabLarge;
                    SpawnCritter(crabKind, pos, yaw, patrolRadiusMeters: 7.5f, seedHash: cellHash);
                    continue;
                }

                if (_propCount >= MaxProps) continue;

                // Dry berm & backshore palms / pampas / coconuts / seashells
                if (relAboveSea >= 0.75f && roll >= 0.78f)
                {
                    float palmRoll = HashTo01(cellHash ^ 0x27D4EB2Fu);
                    CoastalPropKind palmKind = palmRoll < 0.40f
                        ? CoastalPropKind.PalmCoconutLeaning
                        : (palmRoll < 0.75f ? CoastalPropKind.PalmTallFan : CoastalPropKind.PalmTwinIsland);
                    float lean = palmKind == CoastalPropKind.PalmCoconutLeaning
                        ? 0.22f + (0.20f * HashTo01(cellHash ^ 0x165667B1u))
                        : (palmKind == CoastalPropKind.PalmTwinIsland ? 0.14f : 0.05f);
                    float scale = 0.85f + (0.45f * HashTo01(cellHash ^ 0x94D049BBu));
                    SpawnProp(palmKind, pos, Vector3.UnitY, yaw, lean, scale, cellHash);
                }
                else if (relAboveSea >= 0.60f && roll >= 0.64f)
                {
                    float scale = 0.80f + (0.50f * HashTo01(cellHash ^ 0x3C6EF372u));
                    SpawnProp(CoastalPropKind.PampasGrass, pos, Vector3.UnitY, yaw, 0.0f, scale, cellHash);
                }
                else if (relAboveSea >= 0.35f && roll >= 0.56f)
                {
                    float scale = 0.85f + (0.30f * HashTo01(cellHash ^ 0xBB67AE85u));
                    SpawnProp(CoastalPropKind.Coconut, pos, Vector3.UnitY, yaw, 0.0f, scale, cellHash);
                }
                else if (relAboveSea >= -0.25f && roll >= 0.42f)
                {
                    CoastalPropKind shellKind = HashTo01(cellHash ^ 0xA54FF53Au) > 0.5f
                        ? CoastalPropKind.SeashellConch
                        : CoastalPropKind.SeashellScallop;
                    float scale = 0.75f + (0.45f * HashTo01(cellHash ^ 0x510E527Fu));
                    SpawnProp(shellKind, pos, Vector3.UnitY, yaw, 0.0f, scale, cellHash);
                }
            }
        }

        PublishSnapshot(0UL);
    }

    /// <summary>
    /// Deterministically populates white-sand coastal props, hermit crabs, and starfish around a surface direction
    /// on the 360-degree Hollow Earth interior shell (<see cref="HollowSphereConfig"/>).
    /// </summary>
    public void PopulateHollowEarthBeachRegion(
        in HollowSphereConfig config,
        Vector3 centerSurfacePointOrDir,
        float arcRadiusMeters = 48.0f,
        bool clearExisting = true)
    {
        ConfigureHollowEarth(in config);
        if (clearExisting)
        {
            _critterCount = 0;
            _propCount = 0;
            _nextEntityId = 1u;
            _nextPropId = 1u;
        }

        Vector3 centerDir = NormalizeOrFallback(centerSurfacePointOrDir - config.SphereCenter, Vector3.UnitX);
        if (centerSurfacePointOrDir.LengthSquared() <= 1.5f)
        {
            centerDir = NormalizeOrFallback(centerSurfacePointOrDir, Vector3.UnitX);
        }

        Vector3 centerUp = -centerDir;
        ComputeOrthonormalTangent(centerUp, 0.0f, out Vector3 basisFwd, out Vector3 basisRight);

        float safeRadius = float.IsFinite(arcRadiusMeters) ? Math.Clamp(arcRadiusMeters, 4.0f, 120.0f) : 48.0f;
        const float cellSize = 4.0f;
        int steps = (int)MathF.Ceiling(safeRadius / cellSize);
        float radiusSq = safeRadius * safeRadius;
        float waterTableRadius = config.InnerRadius + 0.35f;

        for (int iz = -steps; iz <= steps; iz++)
        {
            for (int ix = -steps; ix <= steps; ix++)
            {
                if (_propCount >= MaxProps && _critterCount >= MaxCritters)
                {
                    break;
                }

                uint cellHash = HashCell(config.Seed, ix, (int)MathF.Round(centerDir.Y * 100.0f), iz);
                float jx = (HashTo01(cellHash) - 0.5f) * (cellSize * 0.78f);
                float jz = (HashTo01(cellHash ^ 0x517CC1B7u) - 0.5f) * (cellSize * 0.78f);
                float tx = (ix * cellSize) + jx;
                float tz = (iz * cellSize) + jz;
                if ((tx * tx) + (tz * tz) > radiusSq) continue;

                // Map local tangent offset onto sphere surface direction
                Vector3 approxPos = config.SphereCenter + (centerDir * config.InnerRadius) + (basisRight * tx) + (basisFwd * tz);
                Vector3 radialDir = NormalizeOrFallback(approxPos - config.SphereCenter, centerDir);
                float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, radialDir);

                // Remember: in Hollow Earth, smaller radius = higher elevation toward Dragon Sun; larger radius = deeper below waterTableRadius.
                float elevationAboveWater = waterTableRadius - localInnerR;
                if (elevationAboveWater < -0.75f || elevationAboveWater > 4.0f) continue;

                HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, radialDir);
                if (micro.Slope01 > 0.44f || micro.Biome == HollowBiomeKind.VolcanicBasalt) continue;

                Vector3 surfacePos = config.SphereCenter + (radialDir * localInnerR);
                Vector3 upDir = -radialDir;
                float yaw = HashTo01(cellHash ^ 0x85EBCA6Bu) * MathF.PI * 2.0f;
                float roll = HashTo01(cellHash ^ 0x9E3779B9u);

                if (elevationAboveWater >= -0.65f && elevationAboveWater <= 0.65f && roll < 0.22f && _critterCount < MaxCritters)
                {
                    SpawnCritter(CoastalCritterKind.Starfish, surfacePos, yaw, patrolRadiusMeters: 2.5f, seedHash: cellHash);
                    continue;
                }

                if (elevationAboveWater >= 0.05f && elevationAboveWater <= 2.60f && roll >= 0.22f && roll < 0.42f && _critterCount < MaxCritters)
                {
                    CoastalCritterKind crabKind = HashTo01(cellHash ^ 0xC2B2AE35u) > 0.45f
                        ? CoastalCritterKind.HermitCrabSmall
                        : CoastalCritterKind.HermitCrabLarge;
                    SpawnCritter(crabKind, surfacePos, yaw, patrolRadiusMeters: 7.5f, seedHash: cellHash);
                    continue;
                }

                if (_propCount >= MaxProps) continue;

                if (elevationAboveWater >= 0.75f && roll >= 0.78f)
                {
                    float palmRoll = HashTo01(cellHash ^ 0x27D4EB2Fu);
                    CoastalPropKind palmKind = palmRoll < 0.40f
                        ? CoastalPropKind.PalmCoconutLeaning
                        : (palmRoll < 0.75f ? CoastalPropKind.PalmTallFan : CoastalPropKind.PalmTwinIsland);
                    float lean = palmKind == CoastalPropKind.PalmCoconutLeaning
                        ? 0.22f + (0.20f * HashTo01(cellHash ^ 0x165667B1u))
                        : (palmKind == CoastalPropKind.PalmTwinIsland ? 0.14f : 0.05f);
                    float scale = 0.85f + (0.45f * HashTo01(cellHash ^ 0x94D049BBu));
                    SpawnProp(palmKind, surfacePos, upDir, yaw, lean, scale, cellHash);
                }
                else if (elevationAboveWater >= 0.60f && roll >= 0.64f)
                {
                    float scale = 0.80f + (0.50f * HashTo01(cellHash ^ 0x3C6EF372u));
                    SpawnProp(CoastalPropKind.PampasGrass, surfacePos, upDir, yaw, 0.0f, scale, cellHash);
                }
                else if (elevationAboveWater >= 0.35f && roll >= 0.56f)
                {
                    float scale = 0.85f + (0.30f * HashTo01(cellHash ^ 0xBB67AE85u));
                    SpawnProp(CoastalPropKind.Coconut, surfacePos, upDir, yaw, 0.0f, scale, cellHash);
                }
                else if (elevationAboveWater >= -0.25f && roll >= 0.42f)
                {
                    CoastalPropKind shellKind = HashTo01(cellHash ^ 0xA54FF53Au) > 0.5f
                        ? CoastalPropKind.SeashellConch
                        : CoastalPropKind.SeashellScallop;
                    float scale = 0.75f + (0.45f * HashTo01(cellHash ^ 0x510E527Fu));
                    SpawnProp(shellKind, surfacePos, upDir, yaw, 0.0f, scale, cellHash);
                }
            }
        }

        PublishSnapshot(0UL);
    }

    /// <summary>
    /// Advances all coastal critters (hermit crabs + starfish) by one fixed 60 Hz micro-tick (<see cref="FixedDt"/>),
    /// resolving physical collisions against <paramref name="voxelVolume"/> / <see cref="HollowSphereConfig"/>
    /// and publishing a lock-free <see cref="DoubleBufferedSnapshot{T}"/>. Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public void Step(
        ulong microTickIndex,
        Vector3 playerPosition,
        IVoxelVolume? voxelVolume = null,
        GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        bool hasValidPlayer = IsFiniteVector(playerPosition);
        IVoxelVolume collisionWorld = voxelVolume ?? (_realm == CoastalRealmKind.HollowEarth ? HollowSdfFallbackWorld : EmptyAirVolume.Instance);
        float tuckRadiusSq = HermitCrabShellTuckRadiusMeters * HermitCrabShellTuckRadiusMeters;
        float timeSec = microTickIndex * FixedDt;

        for (int i = 0; i < _critterCount; i++)
        {
            ref CoastalCritterState c = ref _critters[i];
            if (c.Kind == CoastalCritterKind.None) continue;

            bool isHermitCrab = c.Kind is CoastalCritterKind.HermitCrabLarge or CoastalCritterKind.HermitCrabSmall;

            // 1. Proximity shell-retreat check for Hermit Crabs (within 2.5m of player)
            bool playerNear = isHermitCrab &&
                              hasValidPlayer &&
                              Vector3.DistanceSquared(c.Position, playerPosition) <= tuckRadiusSq;

            if (isHermitCrab)
            {
                if (playerNear)
                {
                    c.IsTuckedInShell = 1;
                    c.BehaviorState = HermitCrabBehaviorState.TuckedInShell;
                    c.ShellTuck01 = MathF.Min(1.0f, c.ShellTuck01 + (6.0f * FixedDt));
                }
                else
                {
                    c.IsTuckedInShell = 0;
                    c.ShellTuck01 = MathF.Max(0.0f, c.ShellTuck01 - (3.5f * FixedDt));
                    c.BehaviorState = c.ShellTuck01 < 0.25f
                        ? HermitCrabBehaviorState.Scuttling
                        : HermitCrabBehaviorState.IdleForaging;
                }
            }
            else
            {
                // Starfish: gentle sinusoidal arm-wave oscillation + slow tidal creep
                c.IsTuckedInShell = 0;
                c.ShellTuck01 = 0.0f;
                c.GaitOrWavePhaseRad = WrapAngle(c.GaitOrWavePhaseRad + (1.35f * FixedDt));
                c.ArmWaveAmplitude01 = 0.35f + (0.25f * MathF.Sin((c.GaitOrWavePhaseRad * 0.5f) + (HashTo01(c.SeedHash) * MathF.PI)));
            }

            // 2. Compute desired movement speed & heading steer
            float desiredSpeed = 0.0f;
            if (isHermitCrab)
            {
                if (c.IsTuckedInShell == 0 && c.ShellTuck01 < 0.25f)
                {
                    // Gentle deterministic coastal wander + periodic brief forage pauses
                    float forageCycle = MathF.Sin((timeSec * 0.75f) + (HashTo01(c.SeedHash) * 19.0f));
                    if (forageCycle > -0.68f)
                    {
                        float wanderOmega = MathF.Sin((timeSec * 1.45f) + (HashTo01(c.SeedHash ^ 0x9E3779B9u) * 25.0f)) * 1.15f;
                        c.HeadingRad = WrapAngle(c.HeadingRad + (wanderOmega * FixedDt));
                        desiredSpeed = c.PreferredSpeedMs;
                        c.BehaviorState = HermitCrabBehaviorState.Scuttling;
                    }
                    else
                    {
                        c.BehaviorState = HermitCrabBehaviorState.IdleForaging;
                    }
                }
            }
            else
            {
                // Starfish slow tidal creep
                float creepOmega = MathF.Sin((timeSec * 0.45f) + (HashTo01(c.SeedHash) * 13.0f)) * 0.35f;
                c.HeadingRad = WrapAngle(c.HeadingRad + (creepOmega * FixedDt));
                desiredSpeed = c.PreferredSpeedMs;
            }

            // Steer softly back toward anchor if exceeding patrol radius
            Vector3 fromAnchor = c.Position - c.AnchorCenter;
            if (_realm == CoastalRealmKind.Overworld)
            {
                fromAnchor.Y = 0.0f;
            }
            else
            {
                fromAnchor -= c.UpDirection * Vector3.Dot(fromAnchor, c.UpDirection);
            }

            float distFromAnchorSq = fromAnchor.LengthSquared();
            if (distFromAnchorSq > c.PatrolRadiusMeters * c.PatrolRadiusMeters && distFromAnchorSq > 1e-6f)
            {
                Vector3 backDir = -fromAnchor / MathF.Sqrt(distFromAnchorSq);
                if (_realm == CoastalRealmKind.Overworld)
                {
                    c.HeadingRad = MathF.Atan2(backDir.Z, backDir.X);
                }
                else
                {
                    ref readonly RadialBodyState rBody = ref _hollowBodies[i];
                    float bx = Vector3.Dot(backDir, rBody.Right);
                    float by = Vector3.Dot(backDir, rBody.Forward);
                    if ((bx * bx) + (by * by) > 1e-6f)
                    {
                        c.HeadingRad = MathF.Atan2(by, bx);
                    }
                }
            }

            // 3. Physical surface collision & gravity integration
            if (_realm == CoastalRealmKind.HollowEarth)
            {
                ref RadialBodyState body = ref _hollowBodies[i];
                Vector2 moveDir = desiredSpeed > 0.0f
                    ? new Vector2(MathF.Cos(c.HeadingRad), MathF.Sin(c.HeadingRad))
                    : Vector2.Zero;

                var input = new RadialInput(
                    moveDirection: moveDir,
                    jump: false,
                    moveSpeed: desiredSpeed,
                    jumpSpeed: 0.0f,
                    terminalVelocity: 32.0f);

                RadialGravityCollider.StepSmooth(collisionWorld, in _hollowConfig, ref body, in input, GravityAccelMs2);

                // Deflect on wall collision or deep water shoreline boundary
                float waterTableRadius = _hollowConfig.InnerRadius + 0.35f;
                float radialDist = Vector3.Distance(body.Position, _hollowConfig.SphereCenter);
                bool hitWall = (body.Flags & RadialCollisionFlags.Wall) != 0;
                bool anchoredNearShore = Vector3.Distance(c.AnchorCenter, _hollowConfig.SphereCenter) <= waterTableRadius + 6.0f;
                bool inDeepWater = anchoredNearShore && radialDist > waterTableRadius + 0.45f && c.Kind != CoastalCritterKind.Starfish;
                if (hitWall || inDeepWater)
                {
                    c.HeadingRad = WrapAngle(c.HeadingRad + (MathF.PI * 0.72f));
                }

                c.Position = body.Position;
                c.Velocity = body.Velocity;
                c.UpDirection = body.Up;
                c.IsGrounded = (byte)(body.IsGrounded ? 1 : 0);

                Vector3 worldMove = (body.Right * MathF.Cos(c.HeadingRad)) + (body.Forward * MathF.Sin(c.HeadingRad));
                c.ForwardDirection = NormalizeOrFallback(worldMove, body.Forward);

                if (isHermitCrab && desiredSpeed > 0.0f)
                {
                    Vector3 tangentVel = body.Velocity - (body.Up * Vector3.Dot(body.Velocity, body.Up));
                    c.GaitOrWavePhaseRad = WrapAngle(c.GaitOrWavePhaseRad + (tangentVel.Length() * 8.0f * FixedDt));
                }
            }
            else
            {
                ref KinematicBodyState body = ref _overworldBodies[i];
                Vector2 moveDir = desiredSpeed > 0.0f
                    ? new Vector2(MathF.Cos(c.HeadingRad), MathF.Sin(c.HeadingRad))
                    : Vector2.Zero;

                var input = new KinematicInput(
                    moveDirection: moveDir,
                    jump: false,
                    dive: false,
                    moveSpeed: desiredSpeed,
                    jumpVelocity: 0.0f,
                    gravity: GravityAccelMs2,
                    terminalVelocity: 40.0f);

                AabbVoxelCollider.Step(collisionWorld, ref body, in input, stratigraphy);

                bool hitWall = (body.Flags & (KinematicCollisionFlags.WallX | KinematicCollisionFlags.WallZ)) != 0;
                bool inFluidVoxel = (body.Flags & KinematicCollisionFlags.InFluid) != 0;
                bool anchoredNearSea = c.AnchorCenter.Y >= _seaLevelY - 1.5f;
                bool inDeepWater = c.Kind != CoastalCritterKind.Starfish &&
                                   (inFluidVoxel || (anchoredNearSea && body.Position.Y < _seaLevelY - 0.55f));
                if (hitWall || inDeepWater)
                {
                    c.HeadingRad = WrapAngle(c.HeadingRad + (MathF.PI * 0.72f));
                }

                c.Position = body.Position;
                c.Velocity = body.Velocity;
                c.UpDirection = Vector3.UnitY;
                c.IsGrounded = (byte)(body.IsGrounded ? 1 : 0);
                c.ForwardDirection = new Vector3(MathF.Cos(c.HeadingRad), 0.0f, MathF.Sin(c.HeadingRad));

                if (isHermitCrab && desiredSpeed > 0.0f)
                {
                    float horizSpeed = MathF.Sqrt((body.Velocity.X * body.Velocity.X) + (body.Velocity.Z * body.Velocity.Z));
                    c.GaitOrWavePhaseRad = WrapAngle(c.GaitOrWavePhaseRad + (horizSpeed * 8.0f * FixedDt));
                }
            }
        }

        PublishSnapshot(microTickIndex);
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        _snapshotBufferIdx ^= 1;
        CoastalEcologySnapshot next = _snapshotBuffers[_snapshotBufferIdx];

        int hermitCount = 0;
        int tuckedCount = 0;
        int starfishCount = 0;
        for (int i = 0; i < _critterCount; i++)
        {
            next.Critters[i] = _critters[i];
            if (_critters[i].Kind == CoastalCritterKind.Starfish)
            {
                starfishCount++;
            }
            else if (_critters[i].Kind is CoastalCritterKind.HermitCrabLarge or CoastalCritterKind.HermitCrabSmall)
            {
                hermitCount++;
                if (_critters[i].IsTuckedInShell != 0)
                {
                    tuckedCount++;
                }
            }
        }

        int palmCount = 0;
        for (int i = 0; i < _propCount; i++)
        {
            next.Props[i] = _props[i];
            if (_props[i].IsPalmTree != 0)
            {
                palmCount++;
            }
        }

        next.CritterCount = _critterCount;
        next.PropCount = _propCount;
        next.Initialized = true;
        next.Summary = new CoastalEcologySnapshotSummary
        {
            MicroTickIndex = microTickIndex,
            Realm = _realm,
            CritterCount = _critterCount,
            HermitCrabCount = hermitCount,
            TuckedCrabCount = tuckedCount,
            StarfishCount = starfishCount,
            PropCount = _propCount,
            PalmPropCount = palmCount
        };

        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeOrFallback(Vector3 v, Vector3 fallback)
    {
        float lenSq = v.LengthSquared();
        return (float.IsFinite(lenSq) && lenSq > 1e-8f) ? v / MathF.Sqrt(lenSq) : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapAngle(float rad)
    {
        const float TwoPi = MathF.PI * 2.0f;
        rad %= TwoPi;
        if (rad > MathF.PI) rad -= TwoPi;
        else if (rad < -MathF.PI) rad += TwoPi;
        return rad;
    }

    private static void ComputeOrthonormalTangent(Vector3 up, float yawRad, out Vector3 forward, out Vector3 right)
    {
        Vector3 refAxis = MathF.Abs(up.Y) < 0.92f ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 baseRight = NormalizeOrFallback(Vector3.Cross(refAxis, up), Vector3.UnitX);
        Vector3 baseFwd = NormalizeOrFallback(Vector3.Cross(up, baseRight), Vector3.UnitZ);

        float cos = MathF.Cos(yawRad);
        float sin = MathF.Sin(yawRad);
        forward = NormalizeOrFallback((baseFwd * cos) + (baseRight * sin), baseFwd);
        right = NormalizeOrFallback(Vector3.Cross(up, forward), baseRight);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint MixHash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return x == 0u ? 1u : x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint HashCell(ulong seed, int x, int y, int z)
    {
        uint h = (uint)(seed ^ (seed >> 32));
        h = MixHash(h ^ (uint)(x * 73856093));
        h = MixHash(h ^ (uint)(y * 19349663));
        h = MixHash(h ^ (uint)(z * 83492791));
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float HashTo01(uint h) => (h & 0x00FFFFFFu) / 16777216.0f;
}

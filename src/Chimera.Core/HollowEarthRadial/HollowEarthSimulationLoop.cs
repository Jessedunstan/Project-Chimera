using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Ecological role for autonomous radial NPCs in the Hollow Earth simulation loop.
/// </summary>
public enum HollowEarthEntityRole : byte
{
    None = 0,
    ManaGrazer = 1,
    Predator = 2,
    ManaTitanGrazer = 3,
    AbyssalManaWyrm = 4,
    LuminousStalker = 5
}

/// <summary>
/// Unmanaged fixed-layout NPC entity state for 0-byte steady-state 60Hz ticks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HollowEarthEntityState
{
    public int Id;
    public HollowEarthEntityRole Role;
    public byte Alive;
    public byte LastSunClassification;
    public byte IsGrazing;
    public byte HasSunlitTarget;
    public sbyte PatrolSign;
    public RadialBodyState Body;
    public float Health;
    public float MaxHealth;
    public float MassKg;
    public float ManaEnergy;
    public float LastSunDot;
    public float LastSolarIrradiance;
    public ulong LastHitTick;
    public ulong CooldownUntilTick;
    public Vector3 SunlitTargetPos;
    public CreatureEcologyVitality Vitality;
}

/// <summary>
/// Unmanaged state for a soaring Sky-Manta herd member (Sprint 4).
/// Flocks around the central Dragon Sun and floating planetoids; adult mantas are rideable.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialSkyMantaState
{
    public int Id;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 Forward;
    public Vector3 Up;
    public float WingPhase;
    public float Stamina;
    public float Scale;
    public float OrbitRadius;
    public float OrbitPhase;
    public float Bioluminescence01;
    public int AnchorPlanetoidIndex;
    public byte Alive;
    public byte IsRideable;
    public byte IsRidden;
    public byte FlockRole;

    public readonly Vector3 Right
    {
        get
        {
            Vector3 r = Vector3.Cross(Up, Forward);
            float lenSq = r.LengthSquared();
            return (float.IsFinite(lenSq) && lenSq > 1e-8f) ? r / MathF.Sqrt(lenSq) : Vector3.UnitX;
        }
    }
}

/// <summary>
/// Progression phase for the Cavern Crystal Boss Arena (Sprint 5).
/// </summary>
public enum CrystalBossPhase : byte
{
    Dormant = 0,
    Resonating = 1,
    CrystalShielded = 2,
    Overcharged = 3,
    Shattered = 4
}

/// <summary>
/// Unmanaged perimeter crystal spire weakpoint node in the Cavern Crystal Boss Arena (Sprint 5).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialCrystalBossNode
{
    public int NodeId;
    public Vector3 Position;
    public Vector3 UpDirection;
    public float Health;
    public float MaxHealth;
    public float ResonanceCharge01;
    public float CrystalHeightMeters;
    public byte Destroyed;
    public byte Vulnerable;
    private ushort _pad;
}

/// <summary>
/// Unmanaged radial shockwave pulse emitted by the Cavern Crystal Boss (Sprint 5).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialCrystalBossShockwave
{
    public Vector3 Origin;
    public Vector3 NormalUp;
    public float CurrentRadiusMeters;
    public float MaxRadiusMeters;
    public float ExpansionSpeedMs;
    public float Damage;
    public byte Active;
    private byte _pad0;
    private ushort _pad1;
}

/// <summary>
/// Unmanaged state for the Cavern Crystal Boss Arena (Sprint 5).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialCrystalBossState
{
    public Vector3 ArenaCenter;
    public Vector3 ArenaUp;
    public Vector3 CorePosition;
    public float ArenaRadiusMeters;
    public float CoreHealth;
    public float CoreMaxHealth;
    public float ShieldIntegrity01;
    public float PulsePhase;
    public CrystalBossPhase Phase;
    public byte ArenaActive;
    public byte BossDefeated;
    private byte _pad;
    public int ActiveWeakpoints;
    public int TotalWeakpoints;
    public ulong NextShockwaveTick;
    public ulong ShockwaveCount;
}

/// <summary>
/// Unmanaged per-tick player input for <see cref="HollowEarthSimulationLoop.Tick"/>.
/// Zero heap references; safe under arbitrary extreme fuzzing inputs.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthPlayerInput
{
    public readonly Vector2 MoveDirection;
    public readonly Vector3 AimDirection;
    public readonly int TargetX;
    public readonly int TargetY;
    public readonly int TargetZ;
    public readonly int PlaceX;
    public readonly int PlaceY;
    public readonly int PlaceZ;
    public readonly int StrikeTargetIndex;
    public readonly MaterialId PlaceMaterial;
    public readonly float MoveSpeed;
    public readonly float JumpSpeed;
    public readonly byte WaterDepth;
    public readonly byte Flags;

    private const byte FlagJump = 1 << 0;
    private const byte FlagMine = 1 << 1;
    private const byte FlagPlace = 1 << 2;
    private const byte FlagStrike = 1 << 3;
    private const byte FlagInjectWater = 1 << 4;
    private const byte FlagForceScan = 1 << 5;
    private const byte FlagUseExplicitTarget = 1 << 6;
    private const byte FlagCrouch = 1 << 7;

    public bool Jump => (Flags & FlagJump) != 0;
    public bool MineRequested => (Flags & FlagMine) != 0;
    public bool PlaceRequested => (Flags & FlagPlace) != 0;
    public bool StrikeRequested => (Flags & FlagStrike) != 0;
    public bool InjectWaterRequested => (Flags & FlagInjectWater) != 0;
    public bool ForceStructuralScan => (Flags & FlagForceScan) != 0;
    public bool UseExplicitTarget => (Flags & FlagUseExplicitTarget) != 0;
    public bool Crouch => (Flags & FlagCrouch) != 0;

    public static HollowEarthPlayerInput Idle => new(Vector2.Zero);

    public HollowEarthPlayerInput(
        Vector2 moveDirection,
        bool jump = false,
        bool mineRequested = false,
        bool placeRequested = false,
        bool strikeRequested = false,
        bool injectWaterRequested = false,
        bool forceStructuralScan = false,
        bool useExplicitTarget = false,
        int targetX = 0,
        int targetY = 0,
        int targetZ = 0,
        int placeX = 0,
        int placeY = 0,
        int placeZ = 0,
        MaterialId placeMaterial = MaterialId.RockLimestone,
        int strikeTargetIndex = -1,
        Vector3 aimDirection = default,
        byte waterDepth = 7,
        float moveSpeed = RadialInput.DefaultMoveSpeed,
        float jumpSpeed = RadialInput.DefaultJumpSpeed,
        bool crouch = false)
    {
        MoveDirection = moveDirection;
        AimDirection = aimDirection;
        TargetX = targetX;
        TargetY = targetY;
        TargetZ = targetZ;
        PlaceX = placeX;
        PlaceY = placeY;
        PlaceZ = placeZ;
        StrikeTargetIndex = strikeTargetIndex;
        PlaceMaterial = placeMaterial;
        MoveSpeed = moveSpeed;
        JumpSpeed = jumpSpeed;
        WaterDepth = waterDepth;

        byte f = 0;
        if (jump) f |= FlagJump;
        if (mineRequested) f |= FlagMine;
        if (placeRequested) f |= FlagPlace;
        if (strikeRequested) f |= FlagStrike;
        if (injectWaterRequested) f |= FlagInjectWater;
        if (forceStructuralScan) f |= FlagForceScan;
        if (useExplicitTarget) f |= FlagUseExplicitTarget;
        if (crouch) f |= FlagCrouch;
        Flags = f;
    }
}

/// <summary>
/// Unmanaged deterministic receipt returned by <see cref="HollowEarthSimulationLoop.Tick"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthTickSummary : IEquatable<HollowEarthTickSummary>
{
    public readonly ulong MicroTickIndex;
    public readonly ulong StateHash;
    public readonly byte MinedSuccess;
    public readonly byte PlacedSuccess;
    public readonly byte StrikeSuccess;
    public readonly byte CaveInTriggered;
    public readonly int CaveInCount;
    public readonly int AliveGrazers;
    public readonly int AlivePredators;
    public readonly int TotalWaterVolume;
    public readonly float MaxFluidPressureKPa;
    public readonly float PlayerSunDot;
    public readonly RadialSurfaceClassification PlayerSunClassification;

    public HollowEarthTickSummary(
        ulong microTickIndex,
        ulong stateHash,
        byte minedSuccess,
        byte placedSuccess,
        byte strikeSuccess,
        byte caveInTriggered,
        int caveInCount,
        int aliveGrazers,
        int alivePredators,
        int totalWaterVolume,
        float maxFluidPressureKPa,
        float playerSunDot,
        RadialSurfaceClassification playerSunClassification)
    {
        MicroTickIndex = microTickIndex;
        StateHash = stateHash;
        MinedSuccess = minedSuccess;
        PlacedSuccess = placedSuccess;
        StrikeSuccess = strikeSuccess;
        CaveInTriggered = caveInTriggered;
        CaveInCount = caveInCount;
        AliveGrazers = aliveGrazers;
        AlivePredators = alivePredators;
        TotalWaterVolume = totalWaterVolume;
        MaxFluidPressureKPa = maxFluidPressureKPa;
        PlayerSunDot = playerSunDot;
        PlayerSunClassification = playerSunClassification;
    }

    public bool Equals(HollowEarthTickSummary other) =>
        MicroTickIndex == other.MicroTickIndex &&
        StateHash == other.StateHash &&
        MinedSuccess == other.MinedSuccess &&
        PlacedSuccess == other.PlacedSuccess &&
        StrikeSuccess == other.StrikeSuccess &&
        CaveInTriggered == other.CaveInTriggered &&
        CaveInCount == other.CaveInCount &&
        AliveGrazers == other.AliveGrazers &&
        AlivePredators == other.AlivePredators &&
        TotalWaterVolume == other.TotalWaterVolume &&
        MaxFluidPressureKPa.Equals(other.MaxFluidPressureKPa) &&
        PlayerSunDot.Equals(other.PlayerSunDot) &&
        PlayerSunClassification == other.PlayerSunClassification;

    public override bool Equals(object? obj) => obj is HollowEarthTickSummary other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(MicroTickIndex, StateHash, TotalWaterVolume, CaveInCount);
}

/// <summary>
/// Unified 60Hz pure-C# Hollow Earth simulation loop integrating:
/// <list type="bullet">
/// <item>Player 360-degree radial locomotion (<see cref="RadialGravityCollider"/>),</item>
/// <item>Kinetic voxel mining (<see cref="VoxelWorld.MineVoxelWithStriker"/>) &amp; block placement,</item>
/// <item>Central Dragon Sun lighting &amp; grass evaluation (<see cref="DragonSunLighting"/>),</item>
/// <item>Radial NPC ecology (Mana-Grazers seeking sunlit grass &amp; Predators hunting nearest grazer),</item>
/// <item>Kinetic combat (<see cref="TryStrikeEntity"/> applying radial/tangential impulse &amp; HP damage),</item>
/// <item>Radial 0-7 pressurized fluids (<see cref="RadialFluidSimulator"/>) &amp; cave-in structural scans (<see cref="RadialStructuralScanner"/>).</item>
/// </list>
/// Uses preallocated unmanaged entity arrays and scratch buffers so steady-state <see cref="Tick"/> allocates 0 bytes.
/// </summary>
public sealed class HollowEarthSimulationLoop
{
    public const int DefaultMaxEntities = 64;
    public const int MaxSkyMantas = 24;
    public const int MaxCrystalBossWeakpoints = 6;
    public const int FixedTickRateHz = HollowEarthSeedMirror.FixedTickRateHz;
    public const float Dt = RadialGravityCollider.Dt;

    private const float MaxReachMeters = 5.5f;
    private const float PredatorAttackRange = 1.65f;
    private const ulong PredatorAttackCooldownTicks = 45;
    private const float GrazerMoveSpeed = 2.6f;
    private const float PredatorMoveSpeed = 3.8f;
    private const int DefaultStructuralScanRadius = 6;
    private const int PendingScanRingCapacity = 16;
    private const int MaxSlumpScanRadius = RadialStructuralScanner.MaxLocalBoxRadius;
    private const int MaxSlumpScratchCapacity = ((MaxSlumpScanRadius * 2) + 1) * ((MaxSlumpScanRadius * 2) + 1) * ((MaxSlumpScanRadius * 2) + 1);
    private const int MaxSlumpFallSteps = 32;
    private const int MaxSlumpColumnCascadeSteps = 16;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PendingScanEntry
    {
        public int X;
        public int Y;
        public int Z;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SoilSlumpCandidate
    {
        public int X;
        public int Y;
        public int Z;
        public float GravityProjection;
    }

    public HollowSphereWorld? HollowWorld { get; }
    public PlanetoidWorld? Planetoid { get; }
    public HollowSphereConfig Config => HollowWorld?.Config ?? default;
    public PlanetoidConfig PlanetoidConfig => Planetoid?.Config ?? default;
    public bool IsPlanetoid { get; }
    public bool HasFloatingPlanetoids { get; private set; }
    public ref readonly FloatingPlanetoidField PlanetoidField => ref _planetoidField;
    public int PlayerDominantPlanetoidIndex { get; private set; } = -1;
    public float GravitySign { get; }
    public Vector3 SphereCenter { get; }
    public ulong WorldSeed { get; }
    public bool UseSmoothSdf { get; set; }
    public VoxelWorld World { get; }
    public DragonSunLighting DragonSun { get; }
    public RadialFluidSimulator FluidSimulator { get; }
    public RadialStructuralScanner StructuralScanner { get; }

    public StrikerGeometry PlayerStriker { get; private set; }
    public int EntityCount => _entityCount;
    public int MaxEntities => _entities.Length;

    public int TotalVoxelsMined { get; private set; }
    public int TotalVoxelsPlaced { get; private set; }
    public int TotalKineticStrikes { get; private set; }
    public int TotalCaveInsTriggered { get; private set; }
    public int LastStructuralScanCount { get; private set; }
    public int PendingStructuralScanCount => _pendingScanCount;

    /// <summary>
    /// Monotonically incremented whenever <see cref="TryMineVoxel"/>, <see cref="TryPlaceVoxel"/>,
    /// <see cref="RadialStructuralScanner"/>, radial granular soil slump, or fluid breach mutates any voxel.
    /// Lock-free readable for Presentation ground-revalidation.
    /// </summary>
    public ulong VoxelMutationEpoch => Volatile.Read(ref _voxelMutationEpoch);

    private readonly HollowSphereConfig _hollowConfig;
    private readonly PlanetoidConfig _planetoidConfig;
    private FloatingPlanetoidField _planetoidField;
    private RadialBodyState _playerBody;
    private RadialFlyingMountState _flyingMount;
    private readonly HollowEarthEntityState[] _entities;
    private int _entityCount;

    private readonly RadialCaveInEvent[] _caveInScratch = new RadialCaveInEvent[256];
    private readonly DfHydrologyBreachEvent[] _breachScratch = new DfHydrologyBreachEvent[64];
    private readonly OuterManaSeaBreachSurgeEvent[] _manaSeaSurgeScratch = new OuterManaSeaBreachSurgeEvent[16];
    private readonly RadialSkyMantaState[] _skyMantas = new RadialSkyMantaState[MaxSkyMantas];
    private int _skyMantaCount;
    private RadialFloraField? _floraField;

    private RadialCrystalBossState _crystalBoss;
    private readonly RadialCrystalBossNode[] _crystalBossNodes = new RadialCrystalBossNode[MaxCrystalBossWeakpoints];
    private RadialCrystalBossShockwave _crystalBossShockwave;

    private readonly PendingScanEntry[] _pendingScanRing = new PendingScanEntry[PendingScanRingCapacity];
    private int _pendingScanHead;
    private int _pendingScanCount;
    private readonly SoilSlumpCandidate[] _slumpScratch = new SoilSlumpCandidate[MaxSlumpScratchCapacity];
    private ulong _voxelMutationEpoch;

    public ref RadialBodyState PlayerBody => ref _playerBody;
    public ref readonly RadialFlyingMountState FlyingMount => ref _flyingMount;
    public bool IsRidingFlyingMount => _flyingMount.IsSummoned && _flyingMount.IsRidden;
    public ReadOnlySpan<RadialSkyMantaState> SkyMantas => _skyMantas.AsSpan(0, _skyMantaCount);
    public int SkyMantaCount => _skyMantaCount;
    public int RiddenSkyMantaIndex { get; private set; } = -1;
    public bool IsRidingSkyManta => (uint)RiddenSkyMantaIndex < (uint)_skyMantaCount && _skyMantas[RiddenSkyMantaIndex].IsRidden != 0;
    public ReadOnlySpan<RadialPlanetoidWaterfallEmitter> PlanetoidWaterfalls => FluidSimulator.WaterfallEmitters;
    public ReadOnlySpan<OuterManaSeaBreachState> ManaSeaBreaches => FluidSimulator.ManaSeaBreaches;
    public ReadOnlySpan<AbyssalHydroPuzzleNode> HydroPuzzles => FluidSimulator.HydroPuzzles;
    public ref readonly RadialCrystalBossState CrystalBoss => ref _crystalBoss;
    public ReadOnlySpan<RadialCrystalBossNode> CrystalBossNodes => _crystalBossNodes.AsSpan(0, _crystalBoss.TotalWeakpoints);
    public ref readonly RadialCrystalBossShockwave CrystalBossShockwave => ref _crystalBossShockwave;
    public int TotalManaSeaSurgeEvents { get; private set; }

    public HollowEarthSimulationLoop(
        in HollowSphereConfig config,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities)
        : this(HollowSphereGenerator.CreateCarvedWorld(in config), initialPlayerHemisphere, maxEntities)
    {
    }

    public HollowEarthSimulationLoop(
        HollowSphereWorld hollowWorld,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities,
        float gravitySign = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(hollowWorld);
        if (maxEntities <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntities), maxEntities, "MaxEntities must be positive.");
        }

        HollowWorld = hollowWorld;
        Planetoid = null;
        _hollowConfig = hollowWorld.Config;
        _planetoidConfig = default;
        IsPlanetoid = false;
        GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        SphereCenter = _hollowConfig.SphereCenter;
        WorldSeed = _hollowConfig.Seed;
        World = hollowWorld.World;
        DragonSun = hollowWorld.DragonSun;

        Vector3 spawnDir = NormalizeOrFallback(initialPlayerHemisphere ?? -Vector3.UnitY, -Vector3.UnitY);
        float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, spawnDir);
        Vector3 playerSpawn = SphereCenter + (spawnDir * MathF.Max(2.0f, innerR - 1.5f));
        _playerBody = new RadialBodyState(playerSpawn, SphereCenter, gravitySign: GravitySign);

        if (_hollowConfig.EffectiveOuterRadius <= 75.0f)
        {
            FluidSimulator = new RadialFluidSimulator(in _hollowConfig);
            FluidSimulator.SyncFromVoxelWorld(hollowWorld.World);
            StructuralScanner = new RadialStructuralScanner(in _hollowConfig);
        }
        else
        {
            const int localHalfExtent = 32;
            int ox = (int)MathF.Floor(playerSpawn.X) - localHalfExtent;
            int oy = (int)MathF.Floor(playerSpawn.Y) - localHalfExtent;
            int oz = (int)MathF.Floor(playerSpawn.Z) - localHalfExtent;
            int span = (localHalfExtent * 2) + 1;
            float anchorR = MathF.Max(_hollowConfig.InnerRadius + 1.0f, _hollowConfig.OuterRadius - _hollowConfig.BedrockLayerThickness);

            FluidSimulator = new RadialFluidSimulator(SphereCenter, ox, oy, oz, span, span, span, GravitySign);
            FluidSimulator.SyncFromVoxelWorld(World);
            StructuralScanner = new RadialStructuralScanner(
                SphereCenter, anchorR, ox, oy, oz, span, span, span,
                gravitySign: GravitySign, anchorAtInnerCore: false);
        }

        _entities = new HollowEarthEntityState[maxEntities];
        PlayerStriker = StrikerGeometry.CreatePickaxe();
    }

    public HollowEarthSimulationLoop(
        in HollowSphereConfig config,
        in FloatingPlanetoidField floatingPlanetoids,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities)
        : this(
            config.EffectiveOuterRadius <= 160.0f
                ? HollowSphereGenerator.CreateCarvedWorld(in config)
                : HollowSphereGenerator.CreateStreamingWorld(in config),
            in floatingPlanetoids,
            initialPlayerHemisphere,
            maxEntities)
    {
    }

    public HollowEarthSimulationLoop(
        HollowSphereWorld hollowWorld,
        in FloatingPlanetoidField floatingPlanetoids,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities,
        float gravitySign = 1.0f)
        : this(hollowWorld, initialPlayerHemisphere, maxEntities, gravitySign)
    {
        _planetoidField = floatingPlanetoids;
        HasFloatingPlanetoids = floatingPlanetoids.Count > 0;
        UseSmoothSdf = true;
        UpdatePlayerGravityDomain();
    }

    private HollowEarthSimulationLoop(
        HollowSphereWorld hollowWorld,
        in FloatingPlanetoidField floatingPlanetoids,
        in RadialBodyState initialBody,
        Vector3 localGravityCenter,
        float localGravitySign,
        float structuralAnchorRadius,
        bool anchorAtInnerCore,
        int maxEntities)
    {
        ArgumentNullException.ThrowIfNull(hollowWorld);
        if (maxEntities <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntities), maxEntities, "MaxEntities must be positive.");
        }

        HollowWorld = hollowWorld;
        Planetoid = null;
        _hollowConfig = hollowWorld.Config;
        _planetoidConfig = default;
        IsPlanetoid = false;
        GravitySign = 1.0f;
        SphereCenter = _hollowConfig.SphereCenter;
        WorldSeed = _hollowConfig.Seed;
        World = hollowWorld.World;
        DragonSun = hollowWorld.DragonSun;

        _planetoidField = floatingPlanetoids;
        HasFloatingPlanetoids = floatingPlanetoids.Count > 0;
        UseSmoothSdf = true;
        _playerBody = initialBody;

        const int localHalfExtent = 32;
        Vector3 spawnPos = initialBody.Position;
        int ox = (int)MathF.Floor(spawnPos.X) - localHalfExtent;
        int oy = (int)MathF.Floor(spawnPos.Y) - localHalfExtent;
        int oz = (int)MathF.Floor(spawnPos.Z) - localHalfExtent;
        int span = (localHalfExtent * 2) + 1;

        FluidSimulator = new RadialFluidSimulator(localGravityCenter, ox, oy, oz, span, span, span, localGravitySign);
        FluidSimulator.SyncFromVoxelWorld(World);
        StructuralScanner = new RadialStructuralScanner(
            localGravityCenter,
            structuralAnchorRadius,
            ox, oy, oz, span, span, span,
            gravitySign: localGravitySign,
            anchorAtInnerCore: anchorAtInnerCore);

        _entities = new HollowEarthEntityState[maxEntities];
        PlayerStriker = StrikerGeometry.CreatePickaxe();
        UpdatePlayerGravityDomain();
    }

    /// <summary>
    /// Creates a full-scale Hollow Earth simulation with the deterministic floating planetoid cluster
    /// and spawns the player either on floating planetoid <paramref name="spawnPlanetoidIndex"/>
    /// (<c>&gt;= 0</c>, grounded with <c>GravitySign = -1f</c> inward and verified 2-block outward headroom)
    /// or on the 420m Hollow Earth inner shell (<c>-1</c>).
    /// </summary>
    public static HollowEarthSimulationLoop CreateWithPlanetoidsAndSpawn(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        int spawnPlanetoidIndex = -1,
        Vector3? preferredSpawnDirection = null,
        int maxEntities = DefaultMaxEntities,
        HollowSphereConfig? customHollowConfig = null)
    {
        HollowSphereConfig hollowConfig = customHollowConfig ?? HollowSphereConfig.CreateFullScale(seed);
        FloatingPlanetoidField field = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(seed, hollowConfig.SphereCenter);
        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in hollowConfig);

        if (spawnPlanetoidIndex >= 0)
        {
            if (spawnPlanetoidIndex >= field.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(spawnPlanetoidIndex),
                    spawnPlanetoidIndex,
                    $"Planetoid index must be < {field.Count}.");
            }

            field.CarvePlanetoidChunks(hollow.World, in hollowConfig, spawnPlanetoidIndex);
            FloatingPlanetoidEntry planet = field.GetEntry(spawnPlanetoidIndex);
            Vector3 defaultDir = NormalizeOrFallback(hollowConfig.SphereCenter - planet.Center, Vector3.UnitX);
            Vector3 preferredDir = preferredSpawnDirection.HasValue
                ? NormalizeOrFallback(preferredSpawnDirection.Value, defaultDir)
                : defaultDir;

            field.ComputePlanetoidSpawnPoint(
                hollow.World,
                spawnPlanetoidIndex,
                preferredDir,
                out _,
                out _,
                out RadialBodyState body);

            // Settle 1 smooth tick so SurfaceNormal and capsule contact match StepSmooth exactly.
            RadialGravityCollider.StepSmooth(hollow.World, in hollowConfig, in field, ref body, RadialInput.Idle);
            body.Flags |= RadialCollisionFlags.Grounded;

            float anchorR = planet.Config.HasSolidCore ? MathF.Max(2.0f, planet.Config.CoreRadius) : 3.5f;
            var loop = new HollowEarthSimulationLoop(
                hollow,
                in field,
                in body,
                localGravityCenter: planet.Center,
                localGravitySign: -1.0f,
                structuralAnchorRadius: anchorR,
                anchorAtInnerCore: true,
                maxEntities: maxEntities);
            loop.InitializeSprint4And5WorldState();
            return loop;
        }
        else
        {
            Vector3 spawnDir = NormalizeOrFallback(preferredSpawnDirection ?? -Vector3.UnitY, -Vector3.UnitY);
            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, spawnDir);
            Vector3 shellSpawn = hollowConfig.SphereCenter + (spawnDir * MathF.Max(2.0f, innerR));

            ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
                (int)MathF.Floor(shellSpawn.X),
                (int)MathF.Floor(shellSpawn.Y),
                (int)MathF.Floor(shellSpawn.Z),
                out _, out _, out _);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        field.CarveChunkWithPlanetoids(
                            hollow.World,
                            in hollowConfig,
                            new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy, centerChunk.Z + dz));
                    }
                }
            }

            var body = new RadialBodyState(shellSpawn, hollowConfig.SphereCenter, gravitySign: 1.0f);
            body.Flags |= RadialCollisionFlags.Grounded;
            RadialGravityCollider.StepSmooth(hollow.World, in hollowConfig, in field, ref body, RadialInput.Idle);
            body.Flags |= RadialCollisionFlags.Grounded;

            float anchorR = MathF.Max(hollowConfig.InnerRadius + 1.0f, hollowConfig.OuterRadius - hollowConfig.BedrockLayerThickness);
            var loop = new HollowEarthSimulationLoop(
                hollow,
                in field,
                in body,
                localGravityCenter: hollowConfig.SphereCenter,
                localGravitySign: 1.0f,
                structuralAnchorRadius: anchorR,
                anchorAtInnerCore: false,
                maxEntities: maxEntities);
            loop.InitializeSprint4And5WorldState();
            return loop;
        }
    }

    public HollowEarthSimulationLoop(
        in PlanetoidConfig config,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities)
        : this(
            config.EffectiveOuterRadius <= 85.0f
                ? PlanetoidGenerator.CreateCarvedWorld(in config)
                : PlanetoidGenerator.CreateStreamingWorld(in config),
            initialPlayerHemisphere,
            maxEntities)
    {
    }

    public HollowEarthSimulationLoop(
        PlanetoidWorld planetoidWorld,
        Vector3? initialPlayerHemisphere = null,
        int maxEntities = DefaultMaxEntities)
    {
        ArgumentNullException.ThrowIfNull(planetoidWorld);
        if (maxEntities <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntities), maxEntities, "MaxEntities must be positive.");
        }

        HollowWorld = null;
        Planetoid = planetoidWorld;
        _hollowConfig = default;
        _planetoidConfig = planetoidWorld.Config;
        IsPlanetoid = true;
        GravitySign = _planetoidConfig.GravitySign;
        SphereCenter = _planetoidConfig.SphereCenter;
        WorldSeed = _planetoidConfig.Seed;
        World = planetoidWorld.World;
        DragonSun = new DragonSunLighting(
            new DragonSunConfig(
                seed: _planetoidConfig.Seed,
                sphereCenter: _planetoidConfig.SphereCenter,
                referenceRadius: _planetoidConfig.Radius));

        _entities = new HollowEarthEntityState[maxEntities];
        PlayerStriker = StrikerGeometry.CreatePickaxe();

        Vector3 spawnDir = NormalizeOrFallback(initialPlayerHemisphere ?? Vector3.UnitY, Vector3.UnitY);
        float surfaceR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in _planetoidConfig, spawnDir);
        Vector3 playerSpawn = SphereCenter + (spawnDir * (surfaceR + 0.5f));
        _playerBody = new RadialBodyState(playerSpawn, SphereCenter, gravitySign: GravitySign);

        if (_planetoidConfig.EffectiveOuterRadius <= 75.0f)
        {
            FluidSimulator = new RadialFluidSimulator(in _planetoidConfig);
            FluidSimulator.SyncFromVoxelWorld(World);
            StructuralScanner = new RadialStructuralScanner(in _planetoidConfig);
        }
        else
        {
            const int localHalfExtent = 32;
            int ox = (int)MathF.Floor(playerSpawn.X) - localHalfExtent;
            int oy = (int)MathF.Floor(playerSpawn.Y) - localHalfExtent;
            int oz = (int)MathF.Floor(playerSpawn.Z) - localHalfExtent;
            int span = (localHalfExtent * 2) + 1;
            float anchorR = _planetoidConfig.HasSolidCore ? MathF.Max(2.0f, _planetoidConfig.CoreRadius) : 3.0f;

            FluidSimulator = new RadialFluidSimulator(SphereCenter, ox, oy, oz, span, span, span, GravitySign);
            FluidSimulator.SyncFromVoxelWorld(World);
            StructuralScanner = new RadialStructuralScanner(
                SphereCenter, anchorR, ox, oy, oz, span, span, span,
                gravitySign: GravitySign, anchorAtInnerCore: true);
        }
    }

    public ReadOnlySpan<HollowEarthEntityState> Entities => _entities.AsSpan(0, _entityCount);

    public ref readonly HollowEarthEntityState GetEntity(int index)
    {
        if ((uint)index >= (uint)_entityCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return ref _entities[index];
    }

    public void SetPlayerBody(in RadialBodyState body)
    {
        _playerBody = body;
        UpdatePlayerGravityDomain();
    }

    public void SetFloatingPlanetoids(in FloatingPlanetoidField floatingPlanetoids)
    {
        _planetoidField = floatingPlanetoids;
        HasFloatingPlanetoids = floatingPlanetoids.Count > 0;
        UpdatePlayerGravityDomain();
    }

    private void UpdatePlayerGravityDomain()
    {
        if (!HasFloatingPlanetoids)
        {
            PlayerDominantPlanetoidIndex = -1;
            return;
        }

        _planetoidField.EvaluateGravity(_playerBody.Position, out _, out _, out int domIdx);
        PlayerDominantPlanetoidIndex = domIdx;
    }

    public void SetPlayerStriker(in StrikerGeometry striker)
    {
        PlayerStriker = striker;
    }

    /// <summary>
    /// Spawns an NPC on the inner shell surface along <paramref name="radialDirection"/> with 2-voxel inward headroom.
    /// Returns the entity index, or -1 if the preallocated entity pool is full.
    /// </summary>
    public int SpawnEntity(
        HollowEarthEntityRole role,
        Vector3 radialDirection,
        float health = 100.0f,
        float massKg = 65.0f)
    {
        Vector3 fallbackDir = IsPlanetoid ? Vector3.UnitY : -Vector3.UnitY;
        Vector3 dir = NormalizeOrFallback(radialDirection, fallbackDir);
        float targetR = IsPlanetoid
            ? PlanetoidGenerator.EvaluateLocalSurfaceRadius(in _planetoidConfig, dir) + 0.5f
            : MathF.Max(2.0f, HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, dir) - 1.25f);
        Vector3 feetPos = SphereCenter + (dir * targetR);
        return SpawnEntityAtPosition(role, feetPos, health, massKg);
    }

    /// <summary>
    /// Spawns an NPC directly at <paramref name="feetPosition"/> inside the simulation bounds.
    /// Returns the entity index, or -1 if the preallocated entity pool is full.
    /// </summary>
    public int SpawnEntityAtPosition(
        HollowEarthEntityRole role,
        Vector3 feetPosition,
        float health = 100.0f,
        float massKg = 65.0f)
    {
        if (role == HollowEarthEntityRole.None || _entityCount >= _entities.Length)
        {
            return -1;
        }

        int index = _entityCount++;
        float validHealth = MathF.Max(1.0f, float.IsFinite(health) ? health : 100.0f);
        float validMass = MathF.Max(5.0f, float.IsFinite(massKg) ? massKg : 65.0f);

        bool isGiantGrazer = role == HollowEarthEntityRole.ManaTitanGrazer;
        bool isGiantWyrm = role == HollowEarthEntityRole.AbyssalManaWyrm;
        bool isStalker = role == HollowEarthEntityRole.LuminousStalker;
        bool isPredator = role == HollowEarthEntityRole.Predator || isGiantWyrm || isStalker;

        var vitality = CreatureEcologyVitality.Create(
            genomeSeed: (uint)(WorldSeed ^ (ulong)(index + 1) * 0x9E3779B9u),
            trophic: isGiantWyrm ? TrophicLevel.ApexPredator : (isPredator ? TrophicLevel.SecondaryConsumer : TrophicLevel.PrimaryConsumer),
            isNocturnal: isStalker,
            initialHunger01: 0.25f);

        float baseRadius = isGiantGrazer ? 0.92f : (isGiantWyrm ? 0.78f : (isPredator ? 0.42f : 0.35f));
        float baseHeight = isGiantGrazer ? 3.20f : (isGiantWyrm ? 2.60f : (isPredator ? 1.55f : 1.30f));
        float radius = baseRadius * vitality.BodyScale;
        float height = baseHeight * vitality.BodyScale;

        Vector3 bodyCenter = SphereCenter;
        float bodySign = GravitySign;
        if (HasFloatingPlanetoids)
        {
            _planetoidField.EvaluateGravity(feetPosition, out _, out _, out int domIdx);
            if (domIdx >= 0)
            {
                bodyCenter = _planetoidField.GetEntry(domIdx).Center;
                bodySign = -1.0f;
            }
        }

        _entities[index] = new HollowEarthEntityState
        {
            Id = index + 1,
            Role = role,
            Alive = 1,
            LastSunClassification = (byte)RadialSurfaceClassification.Shadowed,
            IsGrazing = 0,
            HasSunlitTarget = 0,
            PatrolSign = (index & 1) == 0 ? (sbyte)1 : (sbyte)-1,
            Body = new RadialBodyState(feetPosition, bodyCenter, radius, height, gravitySign: bodySign),
            Health = validHealth * vitality.BodyScale,
            MaxHealth = validHealth * vitality.BodyScale,
            MassKg = validMass * vitality.BodyScale,
            ManaEnergy = isGiantGrazer || isGiantWyrm ? 120.0f : 25.0f,
            LastSunDot = 0.0f,
            LastSolarIrradiance = 0.0f,
            LastHitTick = 0,
            CooldownUntilTick = 0,
            SunlitTargetPos = Vector3.Zero,
            Vitality = vitality
        };

        return index;
    }

    /// <summary>
    /// Deterministically populates Mana-Grazers and Predators across floor (-Y), walls (±X/±Z), and ceiling (+Y)
    /// derived from <see cref="WorldSeed"/> (zero flat-room bias).
    /// </summary>
    public void SpawnDefaultEcology(int grazersPerHemisphere = 1, int predatorsPerHemisphere = 1)
    {
        ulong ecoSeed = HollowEarthSeedMirror.DeriveSubSeed(WorldSeed, "hollow_ecology"u8);

        ReadOnlySpan<Vector3> hemisphereAxes =
        [
            -Vector3.UnitY,
            Vector3.UnitX,
            Vector3.UnitY,
            -Vector3.UnitX,
            Vector3.UnitZ,
            -Vector3.UnitZ
        ];

        for (int h = 0; h < hemisphereAxes.Length; h++)
        {
            Vector3 baseAxis = hemisphereAxes[h];
            for (int g = 0; g < grazersPerHemisphere; g++)
            {
                ecoSeed = HollowEarthSeedMirror.SplitMix64(ecoSeed);
                Vector3 dir = PerturbDirection(baseAxis, ecoSeed, 0.22f);
                var grazerRole = (h & 1) == 0 ? HollowEarthEntityRole.ManaTitanGrazer : HollowEarthEntityRole.ManaGrazer;
                float gHealth = grazerRole == HollowEarthEntityRole.ManaTitanGrazer ? 450.0f : 80.0f;
                float gMass = grazerRole == HollowEarthEntityRole.ManaTitanGrazer ? 650.0f : 55.0f;
                SpawnEntity(grazerRole, dir, health: gHealth, massKg: gMass);
            }

            for (int p = 0; p < predatorsPerHemisphere; p++)
            {
                ecoSeed = HollowEarthSeedMirror.SplitMix64(ecoSeed);
                Vector3 dir = PerturbDirection(baseAxis, ecoSeed, 0.28f);
                var predRole = (h % 3 == 0)
                    ? HollowEarthEntityRole.AbyssalManaWyrm
                    : ((h % 3 == 1) ? HollowEarthEntityRole.LuminousStalker : HollowEarthEntityRole.Predator);
                float pHealth = predRole == HollowEarthEntityRole.AbyssalManaWyrm ? 380.0f : 140.0f;
                float pMass = predRole == HollowEarthEntityRole.AbyssalManaWyrm ? 420.0f : 95.0f;
                SpawnEntity(predRole, dir, health: pHealth, massKg: pMass);
            }
        }
    }

    /// <summary>
    /// Attempts kinetic voxel excavation at (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// using <see cref="VoxelWorld.MineVoxelWithStriker"/> (shear stress vs material hardness/fracture).
    /// Never magically deletes <see cref="MaterialId.RockSlade"/> or out-of-bounds blocks.
    /// Wakes both <see cref="FluidSimulator"/> and <see cref="StructuralScanner"/> on excavation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsWorldEditInBounds(int worldX, int worldY, int worldZ)
    {
        if (!World.StreamsChunks)
        {
            return FluidSimulator.InBounds(worldX, worldY, worldZ);
        }

        float maxR = (IsPlanetoid ? _planetoidConfig.EffectiveOuterRadius : _hollowConfig.EffectiveOuterRadius) + 8.0f;
        Vector3 pos = new(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f);
        return (pos - SphereCenter).LengthSquared() <= maxR * maxR;
    }

    public bool TryMineVoxel(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        out VoxelExcavationOutcome outcome,
        out MaterialId minedMaterial)
    {
        if (!IsWorldEditInBounds(worldX, worldY, worldZ))
        {
            outcome = default;
            minedMaterial = MaterialId.None;
            return false;
        }

        Voxel current = World.GetVoxel(worldX, worldY, worldZ);
        if (!current.IsSolid)
        {
            outcome = default;
            minedMaterial = MaterialId.None;
            return false;
        }

        if (current.Material == MaterialId.RockSlade)
        {
            minedMaterial = MaterialId.RockSlade;
            outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(in striker, MaterialId.RockSlade);
            return false;
        }

        bool excavated = World.MineVoxelWithStriker(
            worldX,
            worldY,
            worldZ,
            in striker,
            out minedMaterial,
            out outcome);

        if (excavated)
        {
            if (FluidSimulator.InBounds(worldX, worldY, worldZ))
            {
                FluidSimulator.SetAir(worldX, worldY, worldZ);
            }
            IncrementVoxelMutationEpoch();
            ScheduleStructuralScan(worldX, worldY, worldZ);
            int slumped = RunRadialGranularSoilSlump(worldX, worldY, worldZ, scanRadius: 2);
            if (slumped > 0)
            {
                TotalCaveInsTriggered += slumped;
                LastStructuralScanCount = slumped;
            }
            TotalVoxelsMined++;
        }

        return excavated;
    }

    /// <summary>
    /// Places a solid voxel at (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// if in bounds, currently non-solid, and clear of entity capsules, updating fluids and waking structural scan.
    /// </summary>
    public bool TryPlaceVoxel(int worldX, int worldY, int worldZ, MaterialId material)
    {
        if (material == MaterialId.None ||
            material == MaterialId.LiquidWater ||
            material == MaterialId.LiquidMagma ||
            !IsWorldEditInBounds(worldX, worldY, worldZ))
        {
            return false;
        }

        Voxel existing = World.GetVoxel(worldX, worldY, worldZ);
        if (existing.IsSolid)
        {
            return false;
        }

        if (CapsuleOverlapsVoxel(in _playerBody, worldX, worldY, worldZ))
        {
            return false;
        }

        for (int i = 0; i < _entityCount; i++)
        {
            if (_entities[i].Alive != 0 && CapsuleOverlapsVoxel(in _entities[i].Body, worldX, worldY, worldZ))
            {
                return false;
            }
        }

        Voxel placed = Voxel.CreateSolid(material);
        if (!World.SetVoxel(worldX, worldY, worldZ, in placed))
        {
            return false;
        }

        if (FluidSimulator.InBounds(worldX, worldY, worldZ))
        {
            FluidSimulator.SetSolid(worldX, worldY, worldZ, material);
        }
        IncrementVoxelMutationEpoch();
        ScheduleStructuralScan(worldX, worldY, worldZ);
        TotalVoxelsPlaced++;
        return true;
    }

    /// <summary>
    /// Injects pressurized fluid water (<c>1..7</c>) into an air cell inside the simulation grid.
    /// Allocates 0 bytes.
    /// </summary>
    public bool TryInjectWater(int worldX, int worldY, int worldZ, byte depth)
    {
        if (depth == 0)
        {
            return false;
        }

        if (!FluidSimulator.InBounds(worldX, worldY, worldZ))
        {
            if (World.StreamsChunks)
            {
                Vector3 gCenter = PlayerDominantPlanetoidIndex >= 0
                    ? _planetoidField.GetEntry(PlayerDominantPlanetoidIndex).Center
                    : SphereCenter;
                float gSign = PlayerDominantPlanetoidIndex >= 0 ? -1.0f : GravitySign;
                FluidSimulator.RecenterIfNeeded(new Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f), World, gCenter, gSign, recenterThresholdVoxels: 1);
            }
            if (!FluidSimulator.InBounds(worldX, worldY, worldZ))
            {
                return false;
            }
        }

        Voxel existing = World.GetVoxel(worldX, worldY, worldZ);
        if (existing.IsSolid)
        {
            return false;
        }

        byte clampedDepth = Math.Clamp(depth, (byte)1, (byte)7);
        FluidSimulator.AddWater(worldX, worldY, worldZ, clampedDepth);
        if (World.SetVoxel(worldX, worldY, worldZ, Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 294, bioluminescence: 48, fluidVolume: (byte)(clampedDepth * 36))))
        {
            IncrementVoxelMutationEpoch();
        }
        return true;
    }

    /// <summary>
    /// Runs a deterministic, bounded pre-spawn hydrological &amp; surface erosion warmup so rivers,
    /// waterfalls, lakes, and eroded soil channels are settled before handing control to the player.
    /// </summary>
    public RadialHydrologyWarmupReceipt RunPreSpawnHydrologyWarmup(
        int maxTicks = 48,
        double maxBudgetMs = 40.0,
        bool enableChannelErosion = true) =>
        FluidSimulator.RunPreSpawnHydrologyAndErosionWarmup(
            World,
            maxTicks: maxTicks,
            maxBudgetMs: maxBudgetMs,
            playerPosition: _playerBody.Position,
            enableChannelErosion: enableChannelErosion);

    /// <summary>
    /// Applies a kinetic combat strike to the entity at <paramref name="entityIndex"/>,
    /// computing HP damage from striker kinetic energy and applying both tangential and radial-inward impulse
    /// relative to the entity's local radial basis. Allocates 0 bytes.
    /// </summary>
    public bool TryStrikeEntity(
        int entityIndex,
        Vector3 attackOrigin,
        Vector3 strikeDirection,
        in StrikerGeometry striker,
        ulong microTickIndex,
        out float damageDealt,
        out Vector3 impulseApplied)
    {
        damageDealt = 0.0f;
        impulseApplied = Vector3.Zero;

        if ((uint)entityIndex >= (uint)_entityCount)
        {
            return false;
        }

        ref HollowEarthEntityState target = ref _entities[entityIndex];
        if (target.Alive == 0)
        {
            return false;
        }

        Vector3 dir = strikeDirection;
        if (!IsFinite(dir) || dir.LengthSquared() < 1e-8f)
        {
            Vector3 fromOrigin = target.Body.Position - attackOrigin;
            dir = IsFinite(fromOrigin) && fromOrigin.LengthSquared() >= 1e-8f
                ? Vector3.Normalize(fromOrigin)
                : target.Body.Forward;
        }
        else
        {
            dir = Vector3.Normalize(dir);
        }

        Vector3 up = target.Body.Up;
        if (!IsFinite(up) || up.LengthSquared() < 1e-8f)
        {
            RadialGravityCollider.ComputeGravityAndUp(target.Body.Position, SphereCenter, -Vector3.UnitX, out _, out up, GravitySign);
        }

        Vector3 tangential = dir - (up * Vector3.Dot(dir, up));
        float tanLenSq = tangential.LengthSquared();
        tangential = tanLenSq > 1e-8f ? tangential / MathF.Sqrt(tanLenSq) : target.Body.Forward;

        float mass = MathF.Max(10.0f, target.MassKg);
        float momentum = MathF.Max(1.0f, striker.Momentum);
        float kineticEnergy = MathF.Max(1.0f, striker.KineticEnergyJoules);

        float tangentialSpeedImpulse = Math.Clamp((momentum / mass) * 18.0f, 1.5f, 22.0f);
        float radialLiftImpulse = Math.Clamp((momentum / mass) * 7.5f, 2.0f, 10.0f);

        Vector3 deltaV = (tangential * tangentialSpeedImpulse) + (up * radialLiftImpulse);
        Vector3 newVel = target.Body.Velocity + deltaV;
        if (!IsFinite(newVel))
        {
            newVel = deltaV;
        }

        float speedSq = newVel.LengthSquared();
        float maxSpeed = RadialInput.DefaultTerminalVelocity;
        if (speedSq > maxSpeed * maxSpeed)
        {
            newVel = (newVel / MathF.Sqrt(speedSq)) * maxSpeed;
        }

        target.Body.Velocity = newVel;
        // Detach from ground so RadialGravityCollider preserves airborne knockback momentum until landing.
        target.Body.Flags &= ~RadialCollisionFlags.Grounded;

        damageDealt = Math.Clamp((kineticEnergy * (0.25f + (0.15f * striker.SharpnessRatio))) / 8.0f, 2.0f, 200.0f);
        target.Health = MathF.Max(0.0f, target.Health - damageDealt);
        target.LastHitTick = microTickIndex;
        if (target.Health <= 0.0f)
        {
            target.Alive = 0;
        }

        impulseApplied = deltaV * mass;
        TotalKineticStrikes++;
        return true;
    }

    /// <summary>
    /// Runs an explicit bounded dirty-box radial structural scan (radius clamped &lt;= 6) around
    /// (<paramref name="originX"/>, <paramref name="originY"/>, <paramref name="originZ"/>)
    /// and synchronizes any collapsed blocks into <see cref="FluidSimulator"/>. Allocates 0 bytes.
    /// </summary>
    public int TriggerStructuralScan(int originX, int originY, int originZ, int scanRadius = DefaultStructuralScanRadius)
    {
        int clampedRadius = Math.Clamp(scanRadius, 1, RadialStructuralScanner.MaxLocalBoxRadius);
        int count;

        if (HasFloatingPlanetoids)
        {
            _planetoidField.EvaluateGravity(
                new Vector3(originX + 0.5f, originY + 0.5f, originZ + 0.5f),
                out _,
                out _,
                out int domIdx);

            if (domIdx >= 0)
            {
                FloatingPlanetoidEntry planet = _planetoidField.GetEntry(domIdx);
                float anchorR = planet.Config.HasSolidCore ? MathF.Max(2.0f, planet.Config.CoreRadius) : 3.5f;
                count = StructuralScanner.ScanLocalBox(
                    World,
                    originX,
                    originY,
                    originZ,
                    clampedRadius,
                    planet.Center,
                    anchorR,
                    localGravitySign: -1.0f,
                    localAnchorAtInnerCore: true,
                    _caveInScratch);
            }
            else
            {
                count = StructuralScanner.ScanLocalBox(World, originX, originY, originZ, clampedRadius, _caveInScratch);
            }
        }
        else
        {
            count = StructuralScanner.ScanLocalBox(
                World,
                originX,
                originY,
                originZ,
                clampedRadius,
                _caveInScratch);
        }

        for (int i = 0; i < count; i++)
        {
            ref readonly RadialCaveInEvent ev = ref _caveInScratch[i];
            if (FluidSimulator.InBounds(ev.X, ev.Y, ev.Z))
            {
                FluidSimulator.SetAir(ev.X, ev.Y, ev.Z);
            }
            if (FluidSimulator.InBounds(ev.ImpactX, ev.ImpactY, ev.ImpactZ))
            {
                FluidSimulator.SetSolid(ev.ImpactX, ev.ImpactY, ev.ImpactZ, (MaterialId)ev.MaterialCode);
            }
        }

        LastStructuralScanCount = count;
        if (count > 0 || StructuralScanner.LastScanCollapsedCount > 0)
        {
            IncrementVoxelMutationEpoch();
        }

        int slumpedCount = RunRadialGranularSoilSlump(originX, originY, originZ, clampedRadius);
        int totalEvents = count + slumpedCount;
        LastStructuralScanCount = totalEvents;
        if (totalEvents > 0)
        {
            TotalCaveInsTriggered += totalEvents;
        }

        return totalEvents;
    }

    /// <summary>
    /// Casts the Rideable Flying Mount Summon Spell, summoning a Cavern Wyvern / Sky Drake
    /// 3m ahead of the player with 2-block clearance, oriented to the player's local <c>(Up, Forward)</c> frame.
    /// Allocates 0 bytes.
    /// </summary>
    public bool TryCastSummonFlyingMountSpell(Vector3? preferredForward = null)
    {
        Vector3 prefFwd = preferredForward ?? _playerBody.Forward;
        bool summoned;
        RadialFlyingMountState mount;

        if (HasFloatingPlanetoids)
        {
            var eval = new RadialGravityCollider.CompositeHollowEarthSdfEvaluator(in _hollowConfig, in _planetoidField);
            summoned = RadialFlyingMount.TrySummon(World, in eval, in _playerBody, prefFwd, out mount);
        }
        else if (IsPlanetoid)
        {
            var eval = new RadialGravityCollider.PlanetoidSdfEvaluator(in _planetoidConfig);
            summoned = RadialFlyingMount.TrySummon(World, in eval, in _playerBody, prefFwd, out mount);
        }
        else
        {
            var eval = new RadialGravityCollider.HollowSphereSdfEvaluator(in _hollowConfig);
            summoned = RadialFlyingMount.TrySummon(World, in eval, in _playerBody, prefFwd, out mount);
        }

        if (!summoned)
        {
            return false;
        }

        _flyingMount = mount;
        return true;
    }

    /// <summary>
    /// Toggles riding on the currently summoned flying mount. When dismounting near a floating planetoid,
    /// the player seamlessly inherits <see cref="RadialGravityCollider.StepSmooth"/> under proximity gravity.
    /// Allocates 0 bytes.
    /// </summary>
    public bool TryMountOrDismount(float maxMountDistance = RadialFlyingMount.DefaultMaxMountDistance)
    {
        if (!_flyingMount.IsSummoned)
        {
            return false;
        }

        if (!_flyingMount.IsRidden)
        {
            float maxDist = (float.IsFinite(maxMountDistance) && maxMountDistance > 0.0f)
                ? maxMountDistance
                : RadialFlyingMount.DefaultMaxMountDistance;
            if (Vector3.Distance(_playerBody.Position, _flyingMount.Position) > maxDist)
            {
                return false;
            }

            _flyingMount.IsRidden = true;
            SyncPlayerToFlyingMount();
            UpdatePlayerGravityDomain();
            return true;
        }

        _flyingMount.IsRidden = false;

        Vector3 localUp;
        if (HasFloatingPlanetoids)
        {
            _planetoidField.EvaluateGravity(_flyingMount.Position, out Vector3 gDir, out _, out _);
            localUp = IsFinite(gDir) && gDir.LengthSquared() > 1e-8f ? -Vector3.Normalize(gDir) : _flyingMount.Up;
        }
        else
        {
            RadialGravityCollider.ComputeGravityAndUp(
                _flyingMount.Position,
                SphereCenter,
                _flyingMount.Up,
                out _,
                out localUp,
                GravitySign);
        }

        Vector3 dismountPos = _flyingMount.Position + (localUp * RadialFlyingMount.RiderSeatOffsetUp);
        _playerBody.Position = dismountPos;
        _playerBody.Up = localUp;
        _playerBody.SurfaceNormal = localUp;
        RadialGravityCollider.UpdateTangentFrame(localUp, _flyingMount.Up, _flyingMount.Forward, out _playerBody.Forward, out _playerBody.Right);

        Vector3 inheritedVel = _flyingMount.Velocity * 0.35f;
        if (!IsFinite(inheritedVel))
        {
            inheritedVel = Vector3.Zero;
        }
        float speedSq = inheritedVel.LengthSquared();
        float maxSpeed = RadialInput.DefaultTerminalVelocity;
        if (speedSq > maxSpeed * maxSpeed)
        {
            inheritedVel = (inheritedVel / MathF.Sqrt(speedSq)) * maxSpeed;
        }

        _playerBody.Velocity = inheritedVel;
        _playerBody.Flags &= ~RadialCollisionFlags.Grounded;
        UpdatePlayerGravityDomain();
        return true;
    }

    private void SyncPlayerToFlyingMount()
    {
        Vector3 seatPos = _flyingMount.Position + (_flyingMount.Up * RadialFlyingMount.RiderSeatOffsetUp);
        _playerBody.Position = seatPos;
        _playerBody.Velocity = _flyingMount.Velocity;
        _playerBody.Up = _flyingMount.Up;
        _playerBody.Forward = _flyingMount.Forward;
        _playerBody.Right = _flyingMount.Right;
        _playerBody.SurfaceNormal = _flyingMount.Up;
        _playerBody.Flags = RadialCollisionFlags.None;
    }

    private void StepFlyingMount(
        Vector2 safeMove,
        Vector3 aimDirection,
        bool jumpAscend,
        bool crouchDescend,
        float safeMoveSpeed)
    {
        if (HasFloatingPlanetoids)
        {
            var eval = new RadialGravityCollider.CompositeHollowEarthSdfEvaluator(in _hollowConfig, in _planetoidField);
            RadialFlyingMount.Step(World, in eval, ref _flyingMount, safeMove, aimDirection, jumpAscend, crouchDescend, safeMoveSpeed);
        }
        else if (IsPlanetoid)
        {
            var eval = new RadialGravityCollider.PlanetoidSdfEvaluator(in _planetoidConfig);
            RadialFlyingMount.Step(World, in eval, ref _flyingMount, safeMove, aimDirection, jumpAscend, crouchDescend, safeMoveSpeed);
        }
        else
        {
            var eval = new RadialGravityCollider.HollowSphereSdfEvaluator(in _hollowConfig);
            RadialFlyingMount.Step(World, in eval, ref _flyingMount, safeMove, aimDirection, jumpAscend, crouchDescend, safeMoveSpeed);
        }
    }

    /// <summary>
    /// Executes one fixed 60Hz Hollow Earth simulation tick. Allocates 0 bytes in steady state.
    /// </summary>
    public HollowEarthTickSummary Tick(ulong microTickIndex, in HollowEarthPlayerInput input)
    {
        // 1. Sanitize inputs so extreme or malformed fuzz values never inject NaN/Infinity.
        Vector2 safeMove = SanitizeMove(input.MoveDirection);
        float safeMoveSpeed = SanitizePositive(input.MoveSpeed, RadialInput.DefaultMoveSpeed, 25.0f);
        float safeJumpSpeed = SanitizePositive(input.JumpSpeed, RadialInput.DefaultJumpSpeed, 25.0f);
        Vector3 safeAim = SanitizeUnitVector(input.AimDirection, _playerBody.Forward);

        // 2. Step summoned flying mount, Sky-Manta herds & player locomotion.
        if (_flyingMount.IsSummoned)
        {
            StepFlyingMount(safeMove, input.AimDirection, input.Jump, input.Crouch, safeMoveSpeed);
        }

        StepSkyMantaHerds(microTickIndex, safeMove, safeAim, input.Jump, input.Crouch, safeMoveSpeed);

        if (IsRidingSkyManta)
        {
            SyncPlayerToSkyManta(ref _skyMantas[RiddenSkyMantaIndex]);
            UpdatePlayerGravityDomain();
        }
        else if (_flyingMount.IsSummoned && _flyingMount.IsRidden)
        {
            SyncPlayerToFlyingMount();
            UpdatePlayerGravityDomain();
        }
        else
        {
            var playerRadialInput = new RadialInput(safeMove, input.Jump, safeMoveSpeed, safeJumpSpeed);
            if (HasFloatingPlanetoids)
            {
                if (UseSmoothSdf)
                {
                    RadialGravityCollider.StepSmooth(World, in _hollowConfig, in _planetoidField, _floraField, ref _playerBody, in playerRadialInput);
                }
                else
                {
                    _planetoidField.EvaluateGravity(_playerBody.Position, out _, out float pAccel, out int pDom);
                    Vector3 gCenter = pDom >= 0 ? _planetoidField.GetEntry(pDom).Center : SphereCenter;
                    float gSign = pDom >= 0 ? -1.0f : GravitySign;
                    RadialGravityCollider.Step(World, gCenter, _floraField, ref _playerBody, in playerRadialInput, pAccel, gSign);
                }
                UpdatePlayerGravityDomain();
            }
            else if (UseSmoothSdf)
            {
                if (IsPlanetoid)
                {
                    RadialGravityCollider.StepSmooth(World, in _planetoidConfig, _floraField, ref _playerBody, in playerRadialInput);
                }
                else
                {
                    RadialGravityCollider.StepSmooth(World, in _hollowConfig, _floraField, ref _playerBody, in playerRadialInput);
                }
            }
            else
            {
                RadialGravityCollider.Step(World, SphereCenter, _floraField, ref _playerBody, in playerRadialInput, gravitySign: GravitySign);
            }
        }

        // 3. Evaluate Dragon Sun illumination at player's surface position.
        DragonSunSample playerSun = DragonSun.EvaluateSurface(_playerBody.Position, _playerBody.Up, microTickIndex);

        // 4. Resolve voxel mining / placement / water injection from explicit coordinates or 3D DDA raycast.
        byte minedSuccess = 0;
        byte placedSuccess = 0;
        byte strikeSuccess = 0;

        bool needRaycast = !input.UseExplicitTarget && (input.MineRequested || input.PlaceRequested || input.InjectWaterRequested);
        bool rayHit = false;
        int hitX = 0, hitY = 0, hitZ = 0, prevX = 0, prevY = 0, prevZ = 0;
        if (needRaycast)
        {
            Vector3 eye = _playerBody.Position + (_playerBody.Up * (_playerBody.Height * 0.8f));
            rayHit = RaycastSolidVoxel(eye, safeAim, MaxReachMeters, out hitX, out hitY, out hitZ, out prevX, out prevY, out prevZ);
        }

        if (input.MineRequested)
        {
            int mx = input.UseExplicitTarget ? input.TargetX : hitX;
            int my = input.UseExplicitTarget ? input.TargetY : hitY;
            int mz = input.UseExplicitTarget ? input.TargetZ : hitZ;

            if (input.UseExplicitTarget || rayHit)
            {
                StrikerGeometry striker = PlayerStriker;
                if (TryMineVoxel(mx, my, mz, in striker, out _, out _))
                {
                    minedSuccess = 1;
                }
            }
        }

        if (input.PlaceRequested)
        {
            int px = input.UseExplicitTarget ? input.PlaceX : prevX;
            int py = input.UseExplicitTarget ? input.PlaceY : prevY;
            int pz = input.UseExplicitTarget ? input.PlaceZ : prevZ;
            MaterialId mat = input.PlaceMaterial == MaterialId.None ? MaterialId.RockLimestone : input.PlaceMaterial;

            if (input.UseExplicitTarget || rayHit)
            {
                if (TryPlaceVoxel(px, py, pz, mat))
                {
                    placedSuccess = 1;
                }
            }
        }

        if (input.InjectWaterRequested)
        {
            int wx = input.UseExplicitTarget ? input.PlaceX : prevX;
            int wy = input.UseExplicitTarget ? input.PlaceY : prevY;
            int wz = input.UseExplicitTarget ? input.PlaceZ : prevZ;

            if (!input.UseExplicitTarget && !rayHit)
            {
                Vector3 ahead = _playerBody.Position + (_playerBody.Up * 0.75f) + (safeAim * 1.5f);
                wx = (int)MathF.Floor(ahead.X);
                wy = (int)MathF.Floor(ahead.Y);
                wz = (int)MathF.Floor(ahead.Z);
            }

            byte depth = input.WaterDepth == 0 ? (byte)7 : input.WaterDepth;
            TryInjectWater(wx, wy, wz, depth);
        }

        // 5. Kinetic combat strike (explicit target or nearest alive entity within melee reach).
        if (input.StrikeRequested)
        {
            int targetIdx = input.StrikeTargetIndex;
            if (targetIdx < 0)
            {
                targetIdx = FindNearestAliveEntity(_playerBody.Position, MaxReachMeters);
            }

            if (targetIdx >= 0 && targetIdx < _entityCount)
            {
                Vector3 origin = _playerBody.Position + (_playerBody.Up * (_playerBody.Height * 0.6f));
                Vector3 strikeDir = _entities[targetIdx].Body.Position - _playerBody.Position;
                if (strikeDir.LengthSquared() < 1e-6f)
                {
                    strikeDir = safeAim;
                }

                StrikerGeometry striker = PlayerStriker;
                if (TryStrikeEntity(targetIdx, origin, strikeDir, in striker, microTickIndex, out _, out _))
                {
                    strikeSuccess = 1;
                }
            }
            else if (TryStrikeCrystalBoss(microTickIndex, out _, out _))
            {
                strikeSuccess = 1;
            }
        }

        // 6. Step radial NPC ecology (Mana-Grazers & Predators) using DragonSunLighting & RadialGravityCollider.
        StepNpcEcology(microTickIndex, out int aliveGrazers, out int alivePredators);

        // 7. Step radial 0-7 pressurized fluid simulator, Planetoid Waterfalls, Mana Sea Breaches & Hydro-Puzzles.
        if (World.StreamsChunks)
        {
            Vector3 gCenter = PlayerDominantPlanetoidIndex >= 0
                ? _planetoidField.GetEntry(PlayerDominantPlanetoidIndex).Center
                : SphereCenter;
            float gSign = PlayerDominantPlanetoidIndex >= 0 ? -1.0f : GravitySign;
            FluidSimulator.RecenterIfNeeded(_playerBody.Position, World, gCenter, gSign, recenterThresholdVoxels: 16);
        }
        FluidSimulator.StepEmittersBreachesAndPuzzles(microTickIndex, _playerBody.Position, _playerBody.IsGrounded);
        FluidSimulator.Step(microTickIndex);

        int surgeCount = FluidSimulator.DrainManaSeaBreachSurgeEvents(_manaSeaSurgeScratch);
        if (surgeCount > 0)
        {
            TotalManaSeaSurgeEvents += surgeCount;
        }

        int breachCount = FluidSimulator.DrainBreachEvents(_breachScratch);
        for (int i = 0; i < breachCount; i++)
        {
            ref readonly var breach = ref _breachScratch[i];
            Voxel existing = World.GetVoxel(breach.X, breach.Y, breach.Z);
            if (existing.IsSolid && existing.Material != MaterialId.RockSlade)
            {
                if (World.SetVoxel(breach.X, breach.Y, breach.Z, Voxel.Air))
                {
                    IncrementVoxelMutationEpoch();
                }
                ScheduleStructuralScan(breach.X, breach.Y, breach.Z);
            }
        }

        // 8. Step Cavern Crystal Boss Arena (phase transitions, crystal weakpoint resonance & radial shockwaves).
        StepCrystalBossArena(microTickIndex);

        // 8. Run radial structural scanner when triggered by terrain mutations or explicit request.
        int caveInCount = 0;
        if (input.ForceStructuralScan)
        {
            int scanX = input.UseExplicitTarget ? input.TargetX : (int)MathF.Floor(_playerBody.Position.X);
            int scanY = input.UseExplicitTarget ? input.TargetY : (int)MathF.Floor(_playerBody.Position.Y);
            int scanZ = input.UseExplicitTarget ? input.TargetZ : (int)MathF.Floor(_playerBody.Position.Z);
            caveInCount += TriggerStructuralScan(scanX, scanY, scanZ, DefaultStructuralScanRadius);
        }
        while (_pendingScanCount > 0)
        {
            PendingScanEntry entry = _pendingScanRing[_pendingScanHead];
            _pendingScanHead = (_pendingScanHead + 1) % PendingScanRingCapacity;
            _pendingScanCount--;
            caveInCount += TriggerStructuralScan(entry.X, entry.Y, entry.Z, DefaultStructuralScanRadius);
        }

        ulong stateHash = ComputeDeterministicStateHash(microTickIndex);

        return new HollowEarthTickSummary(
            microTickIndex,
            stateHash,
            minedSuccess,
            placedSuccess,
            strikeSuccess,
            caveInTriggered: caveInCount > 0 ? (byte)1 : (byte)0,
            caveInCount,
            aliveGrazers,
            alivePredators,
            FluidSimulator.TotalWaterVolume,
            FluidSimulator.MaxPressureHeadObserved,
            playerSun.SunDot,
            playerSun.Classification);
    }

    private void StepNpcEcology(ulong microTickIndex, out int aliveGrazers, out int alivePredators)
    {
        aliveGrazers = 0;
        alivePredators = 0;

        for (int i = 0; i < _entityCount; i++)
        {
            ref HollowEarthEntityState npc = ref _entities[i];
            if (npc.Alive == 0)
            {
                continue;
            }

            if (npc.Role == HollowEarthEntityRole.ManaGrazer || npc.Role == HollowEarthEntityRole.ManaTitanGrazer)
            {
                aliveGrazers++;
                StepManaGrazer(i, ref npc, microTickIndex);
                npc.Vitality.Step(1.0f / 60.0f, Math.Clamp(npc.LastSolarIrradiance, 0.0f, 1.0f), npc.IsGrazing == 0);
                if (npc.IsGrazing != 0)
                {
                    npc.Vitality.ConsumeMeal(0.12f, microTickIndex);
                    npc.ManaEnergy = MathF.Min(250.0f, npc.ManaEnergy + 0.05f);
                }
            }
            else if (npc.Role == HollowEarthEntityRole.Predator || npc.Role == HollowEarthEntityRole.AbyssalManaWyrm || npc.Role == HollowEarthEntityRole.LuminousStalker)
            {
                alivePredators++;
                StepPredator(i, ref npc, microTickIndex);
                npc.Vitality.Step(1.0f / 60.0f, Math.Clamp(npc.LastSolarIrradiance, 0.0f, 1.0f), isExerting: true);
            }
        }
    }

    private void StepManaGrazer(int index, ref HollowEarthEntityState grazer, ulong microTickIndex)
    {
        Vector3 pos = grazer.Body.Position;
        Vector3 surfaceNormal = EstimateLocalSurfaceNormal(pos, grazer.Body.Up);
        DragonSunSample hereSample = DragonSun.EvaluateSurface(pos, surfaceNormal, microTickIndex);

        grazer.LastSunDot = hereSample.SunDot;
        grazer.LastSolarIrradiance = hereSample.Irradiance;
        grazer.LastSunClassification = (byte)hereSample.Classification;

        // Check underfoot material for soil/flora grazing eligibility.
        bool soilUnderfoot = IsFertileSoilUnderfoot(pos, grazer.Body.Up);

        // Check for nearby predator threat in the same radial neighborhood.
        int nearestPredIdx = FindNearestEntityOfRole(pos, HollowEarthEntityRole.Predator, maxDist: 6.5f);
        Vector2 moveDir = Vector2.Zero;
        float speed = GrazerMoveSpeed;

        if (nearestPredIdx >= 0)
        {
            Vector3 fleeWorld = pos - _entities[nearestPredIdx].Body.Position;
            moveDir = ProjectToTangentInput(fleeWorld, grazer.Body.Right, grazer.Body.Forward);
            grazer.IsGrazing = 0;
            speed = GrazerMoveSpeed * 1.25f;
        }
        else
        {
            // Sample 4 tangential directions (Right, -Right, Forward, -Forward) to seek sunlit grass via DragonSunLighting.
            float bestScore = ScoreSunlitGrassCandidate(pos, grazer.Body.Up, hereSample, soilUnderfoot);
            Vector2 bestTangent = Vector2.Zero;
            Vector3 bestTargetPos = pos;

            for (int c = 0; c < 4; c++)
            {
                Vector3 tangentStep = c switch
                {
                    0 => grazer.Body.Right,
                    1 => -grazer.Body.Right,
                    2 => grazer.Body.Forward,
                    _ => -grazer.Body.Forward
                };

                Vector3 probePos = pos + (tangentStep * 2.5f);
                // Re-project probe onto local shell/planetoid surface along radial axis.
                Vector3 surfaceProbe;
                Vector3 surfaceNormalArg;
                if (HasFloatingPlanetoids)
                {
                    _planetoidField.EvaluateGravity(pos, out _, out _, out int npcDomIdx);
                    if (npcDomIdx >= 0)
                    {
                        FloatingPlanetoidEntry planet = _planetoidField.GetEntry(npcDomIdx);
                        Vector3 pDir = NormalizeOrFallback(probePos - planet.Center, grazer.Body.Up);
                        float pR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, pDir) + 0.5f;
                        surfaceProbe = planet.Center + (pDir * pR);
                        surfaceNormalArg = pDir;
                    }
                    else
                    {
                        Vector3 probeDir = NormalizeOrFallback(probePos - SphereCenter, -grazer.Body.Up);
                        float probeR = MathF.Max(1.0f, HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, probeDir) - 0.5f);
                        surfaceProbe = SphereCenter + (probeDir * probeR);
                        surfaceNormalArg = -probeDir;
                    }
                }
                else
                {
                    Vector3 probeDir = NormalizeOrFallback(probePos - SphereCenter, -grazer.Body.Up);
                    float probeR = IsPlanetoid
                        ? PlanetoidGenerator.EvaluateLocalSurfaceRadius(in _planetoidConfig, probeDir) + 0.5f
                        : MathF.Max(1.0f, HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, probeDir) - 0.5f);
                    surfaceProbe = SphereCenter + (probeDir * probeR);
                    surfaceNormalArg = IsPlanetoid ? probeDir : -probeDir;
                }
                Vector3 probeNormal = EstimateLocalSurfaceNormal(surfaceProbe, surfaceNormalArg);
                DragonSunSample probeSample = DragonSun.EvaluateSurface(surfaceProbe, probeNormal, microTickIndex);
                bool probeSoil = IsFertileSoilUnderfoot(surfaceProbe, surfaceNormalArg);

                float score = ScoreSunlitGrassCandidate(surfaceProbe, surfaceNormalArg, probeSample, probeSoil);
                if (score > bestScore + 0.04f)
                {
                    bestScore = score;
                    bestTargetPos = surfaceProbe;
                    bestTangent = c switch
                    {
                        0 => new Vector2(1.0f, 0.0f),
                        1 => new Vector2(-1.0f, 0.0f),
                        2 => new Vector2(0.0f, 1.0f),
                        _ => new Vector2(0.0f, -1.0f)
                    };
                }
            }

            if (hereSample.IsGrassEligible && soilUnderfoot && grazer.Body.IsGrounded && bestTangent == Vector2.Zero)
            {
                // Already standing on sunlit grass: graze and recharge mana.
                grazer.IsGrazing = 1;
                grazer.ManaEnergy = MathF.Min(100.0f, grazer.ManaEnergy + (hereSample.Irradiance * 0.25f));
                grazer.HasSunlitTarget = 1;
                grazer.SunlitTargetPos = pos;

                // Gentle deterministic grazing drift every few seconds so grazers keep exercising radial motion.
                if (((microTickIndex + (ulong)index * 17UL) % 120UL) < 30UL)
                {
                    moveDir = new Vector2(0.35f * grazer.PatrolSign, 0.45f);
                }
            }
            else
            {
                grazer.IsGrazing = 0;
                if (bestTangent != Vector2.Zero)
                {
                    moveDir = bestTangent;
                    grazer.HasSunlitTarget = 1;
                    grazer.SunlitTargetPos = bestTargetPos;
                }
                else
                {
                    // Deterministic tangent patrol when exploring shadowed slopes.
                    float angle = ((microTickIndex + (ulong)(index * 31)) * 0.02f) * grazer.PatrolSign;
                    moveDir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    grazer.HasSunlitTarget = 0;
                }
            }
        }

        var input = new RadialInput(moveDir, jump: false, moveSpeed: speed);
        StepNpcBody(ref grazer.Body, in input);

        // Flip patrol sign if blocked by a wall.
        if (grazer.Body.HitWall)
        {
            grazer.PatrolSign = (sbyte)-grazer.PatrolSign;
        }
    }

    private void StepNpcBody(ref RadialBodyState body, in RadialInput input)
    {
        if (HasFloatingPlanetoids)
        {
            if (UseSmoothSdf)
            {
                RadialGravityCollider.StepSmooth(World, in _hollowConfig, in _planetoidField, _floraField, ref body, in input);
            }
            else
            {
                _planetoidField.EvaluateGravity(body.Position, out _, out float npcAccel, out int npcDom);
                Vector3 gCenter = npcDom >= 0 ? _planetoidField.GetEntry(npcDom).Center : SphereCenter;
                float gSign = npcDom >= 0 ? -1.0f : GravitySign;
                RadialGravityCollider.Step(World, gCenter, _floraField, ref body, in input, npcAccel, gSign);
            }
            return;
        }

        RadialGravityCollider.Step(World, SphereCenter, _floraField, ref body, in input, gravitySign: GravitySign);
    }

    private void StepPredator(int index, ref HollowEarthEntityState predator, ulong microTickIndex)
    {
        Vector3 pos = predator.Body.Position;
        DragonSunSample sun = DragonSun.EvaluateSurface(pos, predator.Body.Up, microTickIndex);
        predator.LastSunDot = sun.SunDot;
        predator.LastSolarIrradiance = sun.Irradiance;
        predator.LastSunClassification = (byte)sun.Classification;
        predator.IsGrazing = 0;

        int targetGrazerIdx = FindNearestEntityOfRole(pos, HollowEarthEntityRole.ManaGrazer, maxDist: 80.0f);
        Vector2 moveDir;
        float speed = PredatorMoveSpeed;

        if (targetGrazerIdx >= 0)
        {
            Vector3 toPrey = _entities[targetGrazerIdx].Body.Position - pos;
            float distSq = toPrey.LengthSquared();
            moveDir = ProjectToTangentInput(toPrey, predator.Body.Right, predator.Body.Forward);

            if (distSq <= PredatorAttackRange * PredatorAttackRange && microTickIndex >= predator.CooldownUntilTick)
            {
                var clawStriker = new StrikerGeometry(
                    massKg: 6.0f,
                    velocityMs: 9.0f,
                    contactAreaMm2: 12.0f,
                    sharpnessRatio: 0.65f,
                    strikerMaterial: MaterialId.MetalIron);

                if (TryStrikeEntity(targetGrazerIdx, pos, toPrey, in clawStriker, microTickIndex, out _, out _))
                {
                    predator.CooldownUntilTick = microTickIndex + PredatorAttackCooldownTicks;
                    float mealRatio = _entities[targetGrazerIdx].Alive == 0 ? 0.55f : 0.15f;
                    predator.Vitality.ConsumeMeal(mealRatio, microTickIndex);
                }
            }
        }
        else
        {
            float angle = ((microTickIndex + (ulong)(index * 53)) * 0.025f) * predator.PatrolSign;
            moveDir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            speed = PredatorMoveSpeed * 0.65f;
        }

        var input = new RadialInput(moveDir, jump: false, moveSpeed: speed);
        StepNpcBody(ref predator.Body, in input);

        if (predator.Body.HitWall)
        {
            predator.PatrolSign = (sbyte)-predator.PatrolSign;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float ScoreSunlitGrassCandidate(
        Vector3 surfacePos,
        Vector3 inwardUp,
        in DragonSunSample sun,
        bool isFertileSoil)
    {
        float score = sun.GrassGrowthWeight * 2.0f + sun.Irradiance * 0.35f;
        if (sun.IsGrassEligible)
        {
            score += 1.0f;
        }
        if (isFertileSoil)
        {
            score += 0.6f;
        }
        if (!IsFinite(surfacePos) || !IsFinite(inwardUp))
        {
            return 0.0f;
        }
        return score;
    }

    private bool IsFertileSoilUnderfoot(Vector3 feetPos, Vector3 up)
    {
        Vector3 probe = feetPos - (up * 0.6f);
        int vx = (int)MathF.Floor(probe.X);
        int vy = (int)MathF.Floor(probe.Y);
        int vz = (int)MathF.Floor(probe.Z);
        Voxel v = World.GetVoxel(vx, vy, vz);
        return v.IsSolid && (v.Material == MaterialId.SoilHumus ||
                             v.Material == MaterialId.SoilLoam ||
                             v.Material == MaterialId.SoilPeat ||
                             v.Material == MaterialId.SoilClay ||
                             v.Material == MaterialId.SoilSand);
    }

    private Vector3 EstimateLocalSurfaceNormal(Vector3 pos, Vector3 fallbackUp)
    {
        Vector3 probe = pos - (fallbackUp * 0.6f);
        int vx = (int)MathF.Floor(probe.X);
        int vy = (int)MathF.Floor(probe.Y);
        int vz = (int)MathF.Floor(probe.Z);

        float nx = 0.0f;
        float ny = 0.0f;
        float nz = 0.0f;

        if (!World.GetVoxel(vx + 1, vy, vz).IsSolid) nx += 1.0f; else nx -= 1.0f;
        if (!World.GetVoxel(vx - 1, vy, vz).IsSolid) nx -= 1.0f; else nx += 1.0f;
        if (!World.GetVoxel(vx, vy + 1, vz).IsSolid) ny += 1.0f; else ny -= 1.0f;
        if (!World.GetVoxel(vx, vy - 1, vz).IsSolid) ny -= 1.0f; else ny += 1.0f;
        if (!World.GetVoxel(vx, vy, vz + 1).IsSolid) nz += 1.0f; else nz -= 1.0f;
        if (!World.GetVoxel(vx, vy, vz - 1).IsSolid) nz -= 1.0f; else nz += 1.0f;

        // Blend discrete voxel face gradient with smooth radial normal so curved shells remain smooth.
        Vector3 discrete = new(nx, ny, nz);
        float dSq = discrete.LengthSquared();
        if (dSq > 1e-4f)
        {
            Vector3 blended = Vector3.Normalize(discrete) + (fallbackUp * 1.25f);
            float bSq = blended.LengthSquared();
            if (bSq > 1e-6f)
            {
                return blended / MathF.Sqrt(bSq);
            }
        }

        return fallbackUp;
    }

    private int FindNearestAliveEntity(Vector3 origin, float maxDist)
    {
        float bestDistSq = maxDist * maxDist;
        int bestIdx = -1;

        for (int i = 0; i < _entityCount; i++)
        {
            if (_entities[i].Alive == 0)
            {
                continue;
            }

            float dSq = (_entities[i].Body.Position - origin).LengthSquared();
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    private static bool IsGrazerCategory(HollowEarthEntityRole role) =>
        role == HollowEarthEntityRole.ManaGrazer || role == HollowEarthEntityRole.ManaTitanGrazer;

    private static bool IsPredatorCategory(HollowEarthEntityRole role) =>
        role == HollowEarthEntityRole.Predator || role == HollowEarthEntityRole.AbyssalManaWyrm || role == HollowEarthEntityRole.LuminousStalker;

    private int FindNearestEntityOfRole(Vector3 origin, HollowEarthEntityRole role, float maxDist)
    {
        float bestDistSq = maxDist * maxDist;
        int bestIdx = -1;
        bool wantGrazer = IsGrazerCategory(role);
        bool wantPredator = IsPredatorCategory(role);

        for (int i = 0; i < _entityCount; i++)
        {
            ref readonly var e = ref _entities[i];
            if (e.Alive == 0)
            {
                continue;
            }
            bool match = wantGrazer ? IsGrazerCategory(e.Role)
                       : (wantPredator ? IsPredatorCategory(e.Role) : e.Role == role);
            if (!match)
            {
                continue;
            }

            float dSq = (e.Body.Position - origin).LengthSquared();
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    public bool RaycastSolidVoxel(
        Vector3 origin,
        Vector3 direction,
        float maxDist,
        out int hitX,
        out int hitY,
        out int hitZ,
        out int prevX,
        out int prevY,
        out int prevZ)
    {
        hitX = (int)MathF.Floor(origin.X);
        hitY = (int)MathF.Floor(origin.Y);
        hitZ = (int)MathF.Floor(origin.Z);
        prevX = hitX;
        prevY = hitY;
        prevZ = hitZ;

        if (!IsFinite(origin) || !IsFinite(direction) || direction.LengthSquared() < 1e-8f)
        {
            return false;
        }

        Vector3 dir = Vector3.Normalize(direction);
        int vx = hitX;
        int vy = hitY;
        int vz = hitZ;

        int stepX = dir.X > 0.0f ? 1 : (dir.X < 0.0f ? -1 : 0);
        int stepY = dir.Y > 0.0f ? 1 : (dir.Y < 0.0f ? -1 : 0);
        int stepZ = dir.Z > 0.0f ? 1 : (dir.Z < 0.0f ? -1 : 0);

        float tDeltaX = stepX != 0 ? MathF.Abs(1.0f / dir.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1.0f / dir.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1.0f / dir.Z) : float.PositiveInfinity;

        float tMaxX = stepX > 0 ? ((vx + 1.0f - origin.X) * tDeltaX) : (stepX < 0 ? ((origin.X - vx) * tDeltaX) : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? ((vy + 1.0f - origin.Y) * tDeltaY) : (stepY < 0 ? ((origin.Y - vy) * tDeltaY) : float.PositiveInfinity);
        float tMaxZ = stepZ > 0 ? ((vz + 1.0f - origin.Z) * tDeltaZ) : (stepZ < 0 ? ((origin.Z - vz) * tDeltaZ) : float.PositiveInfinity);

        float t = 0.0f;
        const int maxSteps = 32;

        for (int s = 0; s < maxSteps && t <= maxDist; s++)
        {
            if (World.GetVoxel(vx, vy, vz).IsSolid)
            {
                hitX = vx;
                hitY = vy;
                hitZ = vz;
                return true;
            }

            prevX = vx;
            prevY = vy;
            prevZ = vz;

            if (tMaxX <= tMaxY && tMaxX <= tMaxZ)
            {
                vx += stepX;
                t = tMaxX;
                tMaxX += tDeltaX;
            }
            else if (tMaxY <= tMaxZ)
            {
                vy += stepY;
                t = tMaxY;
                tMaxY += tDeltaY;
            }
            else
            {
                vz += stepZ;
                t = tMaxZ;
                tMaxZ += tDeltaZ;
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void IncrementVoxelMutationEpoch()
    {
        Volatile.Write(ref _voxelMutationEpoch, Volatile.Read(ref _voxelMutationEpoch) + 1UL);
    }

    private void ScheduleStructuralScan(int x, int y, int z)
    {
        for (int i = 0; i < _pendingScanCount; i++)
        {
            int idx = (_pendingScanHead + i) % PendingScanRingCapacity;
            if (_pendingScanRing[idx].X == x &&
                _pendingScanRing[idx].Y == y &&
                _pendingScanRing[idx].Z == z)
            {
                return;
            }
        }

        if (_pendingScanCount < PendingScanRingCapacity)
        {
            int tail = (_pendingScanHead + _pendingScanCount) % PendingScanRingCapacity;
            _pendingScanRing[tail] = new PendingScanEntry { X = x, Y = y, Z = z };
            _pendingScanCount++;
        }
        else
        {
            _pendingScanRing[_pendingScanHead] = new PendingScanEntry { X = x, Y = y, Z = z };
            _pendingScanHead = (_pendingScanHead + 1) % PendingScanRingCapacity;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ResolveLocalGravityCenterAndSign(Vector3 worldPos, out Vector3 gCenter, out float gSign)
    {
        if (HasFloatingPlanetoids)
        {
            _planetoidField.EvaluateGravity(worldPos, out _, out _, out int domIdx);
            if (domIdx >= 0)
            {
                gCenter = _planetoidField.GetEntry(domIdx).Center;
                gSign = -1.0f;
                return;
            }
        }

        gCenter = SphereCenter;
        gSign = GravitySign;
    }

    /// <summary>
    /// Zero-allocation radial granular soil slump/cascade pass parameterized by local radial gravity
    /// <c>gDir</c> (e.g. <c>-Normalize(pos)</c> for inward planetoids or <c>+Normalize(pos - SphereCenter)</c>
    /// for outward hollow shells). Slumps unsupported <see cref="MaterialCategory.Soil"/> columns radially
    /// into dug-out pits so dirt never hovers.
    /// </summary>
    public int RunRadialGranularSoilSlump(int originX, int originY, int originZ, int scanRadius = DefaultStructuralScanRadius)
    {
        int r = Math.Clamp(scanRadius, 1, MaxSlumpScanRadius);
        Vector3 originCenter = new(originX + 0.5f, originY + 0.5f, originZ + 0.5f);
        ResolveLocalGravityCenterAndSign(originCenter, out Vector3 originGCenter, out float originGSign);
        Vector3 originGDir = RadialStructuralScanner.ComputeRadialGravityDirection(originCenter, originGCenter, originGSign);

        int candidateCount = 0;
        ChunkCoord cachedCoord = new(int.MinValue, 0, 0);
        VoxelChunk? cachedChunk = null;

        for (int wz = originZ - r; wz <= originZ + r; wz++)
        {
            for (int wy = originY - r; wy <= originY + r; wy++)
            {
                for (int wx = originX - r; wx <= originX + r; wx++)
                {
                    Voxel v = ReadVoxelFast(wx, wy, wz, ref cachedCoord, ref cachedChunk, out bool chunkLoaded);
                    if (!chunkLoaded || !v.IsSolid || MaterialRegistry.GetCategory(v.Material) != MaterialCategory.Soil)
                    {
                        continue;
                    }

                    if (candidateCount < _slumpScratch.Length)
                    {
                        Vector3 p = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                        _slumpScratch[candidateCount++] = new SoilSlumpCandidate
                        {
                            X = wx,
                            Y = wy,
                            Z = wz,
                            GravityProjection = Vector3.Dot(p - originCenter, originGDir)
                        };
                    }
                }
            }
        }

        int totalSlumped = 0;
        if (candidateCount > 1)
        {
            SortSlumpCandidatesByProjectionDescending(_slumpScratch.AsSpan(0, candidateCount));
        }

        for (int i = 0; i < candidateCount; i++)
        {
            SoilSlumpCandidate c = _slumpScratch[i];
            if (TrySlumpSingleSoilVoxel(c.X, c.Y, c.Z))
            {
                totalSlumped++;
                totalSlumped += CascadeSoilColumnUpward(c.X, c.Y, c.Z, -originGDir, MaxSlumpColumnCascadeSteps);
            }
        }

        // Also check directly above the origin along -originGDir in case a tall soil column extends beyond scanRadius.
        totalSlumped += CascadeSoilColumnUpward(originX, originY, originZ, -originGDir, r + MaxSlumpColumnCascadeSteps);

        if (totalSlumped > 0)
        {
            IncrementVoxelMutationEpoch();
        }

        return totalSlumped;
    }

    private int CascadeSoilColumnUpward(int startX, int startY, int startZ, Vector3 upDir, int maxSteps)
    {
        InitSlumpDda(upDir, out int stepX, out int stepY, out int stepZ,
            out float tMaxX, out float tMaxY, out float tMaxZ,
            out float tDeltaX, out float tDeltaY, out float tDeltaZ);

        int vx = startX;
        int vy = startY;
        int vz = startZ;
        int moved = 0;

        for (int s = 0; s < maxSteps; s++)
        {
            StepSlumpDda(ref vx, ref vy, ref vz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            if (!IsWorldEditInBounds(vx, vy, vz))
            {
                break;
            }

            if (TrySlumpSingleSoilVoxel(vx, vy, vz))
            {
                moved++;
            }
        }

        return moved;
    }

    private bool TrySlumpSingleSoilVoxel(int vx, int vy, int vz)
    {
        Voxel current = World.GetVoxel(vx, vy, vz);
        if (!current.IsSolid || MaterialRegistry.GetCategory(current.Material) != MaterialCategory.Soil)
        {
            return false;
        }

        Vector3 startCenter = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
        ResolveLocalGravityCenterAndSign(startCenter, out Vector3 gCenter, out float gSign);
        Vector3 gDir = RadialStructuralScanner.ComputeRadialGravityDirection(startCenter, gCenter, gSign);

        InitSlumpDda(gDir, out int stepX, out int stepY, out int stepZ,
            out float tMaxX, out float tMaxY, out float tMaxZ,
            out float tDeltaX, out float tDeltaY, out float tDeltaZ);

        int cx = vx;
        int cy = vy;
        int cz = vz;
        int landX = vx;
        int landY = vy;
        int landZ = vz;
        bool foundOpenBelow = false;

        ChunkCoord cachedCoord = new(int.MinValue, 0, 0);
        VoxelChunk? cachedChunk = null;

        for (int s = 0; s < MaxSlumpFallSteps; s++)
        {
            StepSlumpDda(ref cx, ref cy, ref cz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            if (!IsWorldEditInBounds(cx, cy, cz))
            {
                break;
            }

            if (gSign < 0.0f)
            {
                Vector3 cCenter = new(cx + 0.5f, cy + 0.5f, cz + 0.5f);
                if (Vector3.Dot(cCenter - gCenter, gDir) > 0.0f)
                {
                    break;
                }
            }

            Voxel nv = ReadVoxelFast(cx, cy, cz, ref cachedCoord, ref cachedChunk, out bool chunkLoaded);
            if (!chunkLoaded)
            {
                break;
            }

            if (nv.IsSolid)
            {
                break;
            }

            foundOpenBelow = true;
            landX = cx;
            landY = cy;
            landZ = cz;
        }

        if (!foundOpenBelow || (landX == vx && landY == vy && landZ == vz))
        {
            return false;
        }

        Voxel displacedTarget = World.GetVoxel(landX, landY, landZ);
        bool displacedWasFluid = displacedTarget.IsFluid;
        Voxel backfill = displacedWasFluid ? displacedTarget : Voxel.Air;

        World.SetVoxel(vx, vy, vz, in backfill);
        World.SetVoxel(landX, landY, landZ, in current);

        if (FluidSimulator.InBounds(vx, vy, vz))
        {
            if (displacedWasFluid)
            {
                byte fluidDepth = (byte)Math.Clamp((displacedTarget.FluidVolume + 35) / 36, 1, 7);
                FluidSimulator.AddWater(vx, vy, vz, fluidDepth);
            }
            else
            {
                FluidSimulator.SetAir(vx, vy, vz);
            }
        }

        if (FluidSimulator.InBounds(landX, landY, landZ))
        {
            FluidSimulator.SetSolid(landX, landY, landZ, current.Material);
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Voxel ReadVoxelFast(int wx, int wy, int wz, ref ChunkCoord cachedCoord, ref VoxelChunk? cachedChunk, out bool chunkLoaded)
    {
        ChunkCoord cc = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
        if (!cc.Equals(cachedCoord))
        {
            cachedCoord = cc;
            World.TryGetChunk(cc, out cachedChunk);
        }

        if (cachedChunk == null)
        {
            chunkLoaded = !World.StreamsChunks;
            return Voxel.Air;
        }

        chunkLoaded = true;
        return cachedChunk.GetVoxel(lx, ly, lz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InitSlumpDda(
        Vector3 dir,
        out int stepX, out int stepY, out int stepZ,
        out float tMaxX, out float tMaxY, out float tMaxZ,
        out float tDeltaX, out float tDeltaY, out float tDeltaZ)
    {
        if (MathF.Abs(dir.X) > 1e-6f)
        {
            stepX = dir.X > 0.0f ? 1 : -1;
            tDeltaX = MathF.Abs(1.0f / dir.X);
            tMaxX = 0.5f * tDeltaX;
        }
        else
        {
            stepX = 0;
            tDeltaX = float.PositiveInfinity;
            tMaxX = float.PositiveInfinity;
        }

        if (MathF.Abs(dir.Y) > 1e-6f)
        {
            stepY = dir.Y > 0.0f ? 1 : -1;
            tDeltaY = MathF.Abs(1.0f / dir.Y);
            tMaxY = 0.5f * tDeltaY;
        }
        else
        {
            stepY = 0;
            tDeltaY = float.PositiveInfinity;
            tMaxY = float.PositiveInfinity;
        }

        if (MathF.Abs(dir.Z) > 1e-6f)
        {
            stepZ = dir.Z > 0.0f ? 1 : -1;
            tDeltaZ = MathF.Abs(1.0f / dir.Z);
            tMaxZ = 0.5f * tDeltaZ;
        }
        else
        {
            stepZ = 0;
            tDeltaZ = float.PositiveInfinity;
            tMaxZ = float.PositiveInfinity;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StepSlumpDda(
        ref int vx, ref int vy, ref int vz,
        int stepX, int stepY, int stepZ,
        ref float tMaxX, ref float tMaxY, ref float tMaxZ,
        float tDeltaX, float tDeltaY, float tDeltaZ)
    {
        if (tMaxX <= tMaxY && tMaxX <= tMaxZ)
        {
            vx += stepX;
            tMaxX += tDeltaX;
        }
        else if (tMaxY <= tMaxZ)
        {
            vy += stepY;
            tMaxY += tDeltaY;
        }
        else
        {
            vz += stepZ;
            tMaxZ += tDeltaZ;
        }
    }

    private static void SortSlumpCandidatesByProjectionDescending(Span<SoilSlumpCandidate> items)
    {
        QuickSortSlumpDescending(items, 0, items.Length - 1);
    }

    private static void QuickSortSlumpDescending(Span<SoilSlumpCandidate> items, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    SoilSlumpCandidate key = items[i];
                    int j = i - 1;
                    while (j >= left && items[j].GravityProjection < key.GravityProjection)
                    {
                        items[j + 1] = items[j];
                        j--;
                    }
                    items[j + 1] = key;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = items[mid].GravityProjection;
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (items[iPtr].GravityProjection > pivot) iPtr++;
                while (items[jPtr].GravityProjection < pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (items[iPtr], items[jPtr]) = (items[jPtr], items[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortSlumpDescending(items, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortSlumpDescending(items, iPtr, right);
                right = jPtr;
            }
        }
    }

    private static bool CapsuleOverlapsVoxel(in RadialBodyState body, int vx, int vy, int vz)
    {
        Vector3 voxelCenter = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
        Vector3 a = body.Position + (body.Up * body.Radius);
        Vector3 b = body.Position + (body.Up * MathF.Max(body.Radius, body.Height - body.Radius));
        Vector3 ab = b - a;
        float abLenSq = ab.LengthSquared();
        float t = abLenSq > 1e-8f ? Math.Clamp(Vector3.Dot(voxelCenter - a, ab) / abLenSq, 0.0f, 1.0f) : 0.0f;
        Vector3 closest = a + (ab * t);
        float distSq = (voxelCenter - closest).LengthSquared();
        float minSep = body.Radius + 0.42f;
        return distSq < minSep * minSep;
    }

    public ulong ComputeDeterministicStateHash(ulong microTickIndex)
    {
        ulong h = HollowEarthSeedMirror.Fnv1aOffsetBasis;
        h = HashUInt64(h, microTickIndex);
        h = HashVector3(h, _playerBody.Position);
        h = HashVector3(h, _playerBody.Velocity);
        h = HashUInt64(h, (ulong)_playerBody.Flags);
        h = HashUInt64(h, (ulong)TotalVoxelsMined);
        h = HashUInt64(h, (ulong)TotalVoxelsPlaced);
        h = HashUInt64(h, (ulong)TotalKineticStrikes);
        h = HashUInt64(h, (ulong)TotalCaveInsTriggered);
        h = HashUInt64(h, (ulong)FluidSimulator.TotalWaterVolume);
        h = HashFloat(h, FluidSimulator.MaxPressureHeadObserved);

        if (_flyingMount.IsSummoned)
        {
            h = HashUInt64(h, _flyingMount.IsRidden ? 2UL : 1UL);
            h = HashVector3(h, _flyingMount.Position);
            h = HashVector3(h, _flyingMount.Velocity);
            h = HashFloat(h, _flyingMount.Stamina);
            h = HashFloat(h, _flyingMount.WingPhase);
        }

        for (int i = 0; i < _entityCount; i++)
        {
            ref readonly var e = ref _entities[i];
            h = HashUInt64(h, (ulong)e.Id);
            h = HashUInt64(h, e.Alive);
            h = HashVector3(h, e.Body.Position);
            h = HashVector3(h, e.Body.Velocity);
            h = HashFloat(h, e.Health);
            h = HashFloat(h, e.ManaEnergy);
        }

        for (int i = 0; i < _skyMantaCount; i++)
        {
            ref readonly var m = ref _skyMantas[i];
            h = HashUInt64(h, (ulong)m.Id);
            h = HashUInt64(h, m.IsRidden);
            h = HashVector3(h, m.Position);
            h = HashVector3(h, m.Velocity);
            h = HashFloat(h, m.WingPhase);
        }

        h = HashUInt64(h, (ulong)FluidSimulator.WaterfallEmitterCount);
        h = HashUInt64(h, (ulong)TotalManaSeaSurgeEvents);
        for (int i = 0; i < FluidSimulator.HydroPuzzleCount; i++)
        {
            ref readonly var p = ref FluidSimulator.HydroPuzzles[i];
            h = HashUInt64(h, p.IsUnlocked);
            h = HashFloat(h, p.CurrentPressureKPa);
            h = HashFloat(h, p.GateOpenProgress01);
        }

        h = HashUInt64(h, (ulong)_crystalBoss.Phase);
        h = HashUInt64(h, (ulong)_crystalBoss.ActiveWeakpoints);
        h = HashFloat(h, _crystalBoss.CoreHealth);
        h = HashUInt64(h, _crystalBoss.ShockwaveCount);

        return h;
    }

    // ------------------------------------------------------------------
    // Sprint 4 & Sprint 5: Sky-Manta Herds, Planetoid Waterfalls,
    // Outer Mana Sea Breaches, Hydro-Puzzles & Cavern Crystal Boss Arena
    // ------------------------------------------------------------------

    public void SetFloraField(RadialFloraField? floraField) => _floraField = floraField;

    public void InitializeSprint4And5WorldState()
    {
        SpawnDefaultSkyMantaHerd();
        InitializeDefaultPlanetoidWaterfalls();
        InitializeDefaultManaSeaBreachesAndHydroPuzzles();
        InitializeCrystalBossArena();
    }

    public int SpawnDefaultSkyMantaHerd(int herdCount = 18)
    {
        int targetCount = Math.Clamp(herdCount, 0, MaxSkyMantas);
        _skyMantaCount = 0;
        RiddenSkyMantaIndex = -1;

        ulong seed = HollowEarthSeedMirror.DeriveSubSeed(WorldSeed, "hollow_sky_mantas"u8);
        int dragonRingCount = Math.Min(6, targetCount);

        for (int i = 0; i < dragonRingCount && _skyMantaCount < targetCount; i++)
        {
            seed = HollowEarthSeedMirror.SplitMix64(seed);
            float azimuth = (i / (float)Math.Max(1, dragonRingCount)) * MathF.Tau;
            float elev = -0.35f + (((seed & 0xFFFFUL) / 65535.0f) * 0.70f);
            float orbitR = IsPlanetoid ? (_planetoidConfig.EffectiveOuterRadius + 14.0f) : 78.0f + ((i % 3) * 18.0f);
            Vector3 radialDir = Vector3.Normalize(new Vector3(MathF.Cos(azimuth), elev, MathF.Sin(azimuth)));
            Vector3 pos = SphereCenter + (radialDir * orbitR);
            Vector3 tangentFwd = NormalizeOrFallback(Vector3.Cross(Vector3.UnitY, radialDir), Vector3.UnitX);
            Vector3 up = -radialDir;

            _skyMantas[_skyMantaCount++] = new RadialSkyMantaState
            {
                Id = _skyMantaCount,
                Position = pos,
                Velocity = tangentFwd * 11.0f,
                Forward = tangentFwd,
                Up = up,
                WingPhase = (i * 0.85f) % MathF.Tau,
                Stamina = 100.0f,
                Scale = i == 0 ? 1.55f : (1.10f + (((seed >> 16) & 0xFFUL) / 255.0f) * 0.35f),
                OrbitRadius = orbitR,
                OrbitPhase = azimuth,
                Bioluminescence01 = 0.75f + (i == 0 ? 0.25f : 0.0f),
                AnchorPlanetoidIndex = -1,
                Alive = 1,
                IsRideable = 1,
                IsRidden = 0,
                FlockRole = i == 0 ? (byte)0 : (byte)1
            };
        }

        if (HasFloatingPlanetoids)
        {
            int pCount = _planetoidField.Count;
            int idx = 0;
            while (_skyMantaCount < targetCount && pCount > 0)
            {
                int pIdx = idx % pCount;
                int subIdx = idx / pCount;
                idx++;

                seed = HollowEarthSeedMirror.SplitMix64(seed);
                FloatingPlanetoidEntry planet = _planetoidField.GetEntry(pIdx);
                float azimuth = (subIdx * 2.094395f) + (pIdx * 0.7f);
                float elev = 0.35f - (subIdx * 0.25f);
                float orbitR = planet.EffectiveOuterRadius + 14.0f + ((subIdx % 2) * 7.0f);
                Vector3 localDir = Vector3.Normalize(new Vector3(MathF.Cos(azimuth), elev, MathF.Sin(azimuth)));
                Vector3 pos = planet.Center + (localDir * orbitR);
                Vector3 tangentFwd = NormalizeOrFallback(Vector3.Cross(Vector3.UnitY, localDir), Vector3.UnitZ);

                _skyMantas[_skyMantaCount++] = new RadialSkyMantaState
                {
                    Id = _skyMantaCount,
                    Position = pos,
                    Velocity = tangentFwd * 9.5f,
                    Forward = tangentFwd,
                    Up = localDir,
                    WingPhase = (_skyMantaCount * 0.63f) % MathF.Tau,
                    Stamina = 100.0f,
                    Scale = subIdx == 0 ? 1.40f : 0.95f + (((seed >> 8) & 0xFFUL) / 255.0f) * 0.30f,
                    OrbitRadius = orbitR,
                    OrbitPhase = azimuth,
                    Bioluminescence01 = 0.85f,
                    AnchorPlanetoidIndex = pIdx,
                    Alive = 1,
                    IsRideable = 1,
                    IsRidden = 0,
                    FlockRole = subIdx == 0 ? (byte)0 : (subIdx == 2 ? (byte)2 : (byte)1)
                };
            }
        }

        return _skyMantaCount;
    }

    public int InitializeDefaultPlanetoidWaterfalls()
    {
        FluidSimulator.ClearWaterfallEmitters();
        if (!HasFloatingPlanetoids || HollowWorld == null)
        {
            return 0;
        }

        ulong wfSeed = HollowEarthSeedMirror.DeriveSubSeed(WorldSeed, "planetoid_waterfalls"u8);
        int count = 0;

        for (int pIdx = 0; pIdx < _planetoidField.Count; pIdx++)
        {
            FloatingPlanetoidEntry planet = _planetoidField.GetEntry(pIdx);
            for (int w = 0; w < 2; w++)
            {
                wfSeed = HollowEarthSeedMirror.SplitMix64(wfSeed);
                Vector3 sourcePos;
                Vector3 outwardDir;

                if (w == 0 && _floraField != null && _floraField.TryFindPlanetoidWaterfallOasis(pIdx, planet.Center, SphereCenter, out sourcePos, out outwardDir))
                {
                    outwardDir = NormalizeOrFallback(sourcePos - SphereCenter, outwardDir);
                }
                else
                {
                    Vector3 baseOutward = NormalizeOrFallback(planet.Center - SphereCenter, Vector3.UnitY);
                    Vector3 perturbed = PerturbDirection(baseOutward, wfSeed, 0.42f);
                    float surfR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, perturbed);
                    sourcePos = planet.Center + (perturbed * (surfR + 0.35f));
                    outwardDir = NormalizeOrFallback(sourcePos - SphereCenter, baseOutward);
                }

                float shellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, outwardDir);
                Vector3 targetPos = SphereCenter + (outwardDir * MathF.Max(2.0f, shellR - 0.5f));
                float dropDist = Vector3.Distance(sourcePos, targetPos);
                if (dropDist < 6.0f) continue;

                var emitter = new RadialPlanetoidWaterfallEmitter
                {
                    Id = count + 1,
                    PlanetoidIndex = pIdx,
                    SourcePosition = sourcePos,
                    RadialOutwardDir = outwardDir,
                    FlowTargetPosition = targetPos,
                    WidthMeters = 5.5f + ((wfSeed & 0xFFUL) / 255.0f) * 3.5f,
                    DropDistanceMeters = dropDist,
                    FlowRateLitersPerSec = 180.0f + (((wfSeed >> 8) & 0xFFUL) / 255.0f) * 140.0f,
                    PlumePhase = (count * 1.1f) % MathF.Tau,
                    Active = 1,
                    InjectsIntoFluidGrid = 1
                };
                if (FluidSimulator.RegisterWaterfallEmitter(in emitter) >= 0)
                {
                    count++;
                }
            }
        }

        return count;
    }

    public void InitializeDefaultManaSeaBreachesAndHydroPuzzles()
    {
        FluidSimulator.ClearManaSeaBreaches();
        FluidSimulator.ClearHydroPuzzles();
        if (HollowWorld == null) return;

        ulong bSeed = HollowEarthSeedMirror.DeriveSubSeed(WorldSeed, "mana_sea_breaches"u8);
        ReadOnlySpan<Vector3> breachDirs =
        [
            NormalizeOrFallback(new Vector3(0.18f, -0.96f, 0.21f), -Vector3.UnitY),
            NormalizeOrFallback(new Vector3(0.95f, -0.12f, 0.28f), Vector3.UnitX),
            NormalizeOrFallback(new Vector3(-0.22f, 0.94f, -0.25f), Vector3.UnitY),
            NormalizeOrFallback(new Vector3(-0.92f, 0.15f, -0.35f), -Vector3.UnitX)
        ];

        for (int i = 0; i < breachDirs.Length; i++)
        {
            bSeed = HollowEarthSeedMirror.SplitMix64(bSeed);
            Vector3 dir = breachDirs[i];
            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, dir);
            Vector3 breachPos = SphereCenter + (dir * (innerR + 1.5f));
            Vector3 inwardDir = -dir;
            float jetLen = Math.Clamp(_hollowConfig.InnerRadius * 0.16f, 12.0f, 52.0f);

            var breach = new OuterManaSeaBreachState
            {
                Id = i + 1,
                BreachPosition = breachPos,
                InwardJetDirection = inwardDir,
                OuterRadiusMeters = _hollowConfig.OuterRadius,
                PressureHeadKPa = i == 0 ? 340.0f : 0.0f,
                JetLengthMeters = jetLen,
                JetRadiusMeters = 3.2f,
                SurgeIntensity01 = i == 0 ? 0.88f : 0.0f,
                TriggeredTick = 0UL,
                DurationTicks = i == 0 ? 0UL : 600UL,
                LinkedSluiceIndex = i,
                IsActive = i == 0 ? (byte)1 : (byte)0,
                SealedBySluice = 0
            };
            int breachIdx = FluidSimulator.RegisterManaSeaBreach(in breach);

            // Place paired Abyssal Pressure Hydro-Puzzle sluice & plate ~14m tangentially from the breach basin
            Vector3 refAxis = MathF.Abs(inwardDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tan = NormalizeOrFallback(Vector3.Cross(refAxis, inwardDir), Vector3.UnitX);
            Vector3 side = NormalizeOrFallback(Vector3.Cross(inwardDir, tan), Vector3.UnitZ);

            Vector3 gateDir = NormalizeOrFallback(dir + (tan * (12.0f / MathF.Max(20.0f, _hollowConfig.InnerRadius))), dir);
            float gateShellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, gateDir);
            Vector3 gatePos = SphereCenter + (gateDir * (gateShellR - 0.35f));

            Vector3 plateDir = NormalizeOrFallback(gateDir + (side * (4.5f / MathF.Max(20.0f, _hollowConfig.InnerRadius))), gateDir);
            float plateShellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, plateDir);
            Vector3 platePos = SphereCenter + (plateDir * (plateShellR - 0.25f));

            var puzzle = new AbyssalHydroPuzzleNode
            {
                Id = i + 1,
                PlatePosition = platePos,
                SluiceGatePosition = gatePos,
                NormalUp = -gateDir,
                FlowDirection = NormalizeOrFallback(Vector3.Cross(-gateDir, side), tan),
                RequiredPressureKPa = 14.0f,
                CurrentPressureKPa = 0.0f,
                InjectedPressureBoostKPa = 0.0f,
                GateOpenProgress01 = 0.0f,
                PlateDepress01 = 0.0f,
                LinkedBreachIndex = breachIdx,
                IsPressurized = 0,
                IsUnlocked = 0,
                LatchUnlocked = 1
            };
            FluidSimulator.RegisterHydroPuzzleNode(in puzzle);
        }
    }

    public void InitializeCrystalBossArena()
    {
        Vector3 arenaDir = NormalizeOrFallback(new Vector3(-0.18f, -0.96f, 0.22f), -Vector3.UnitY);
        float arenaR = IsPlanetoid
            ? PlanetoidGenerator.EvaluateLocalSurfaceRadius(in _planetoidConfig, arenaDir)
            : HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, arenaDir);

        Vector3 arenaUp = IsPlanetoid ? arenaDir : -arenaDir;
        Vector3 arenaCenter = SphereCenter + (arenaDir * (IsPlanetoid ? arenaR + 0.3f : MathF.Max(2.0f, arenaR - 0.3f)));
        float arenaRadius = IsPlanetoid ? Math.Clamp(_planetoidConfig.Radius * 0.45f, 8.0f, 16.0f) : Math.Clamp(_hollowConfig.InnerRadius * 0.055f, 10.0f, 22.0f);

        _crystalBoss = new RadialCrystalBossState
        {
            ArenaCenter = arenaCenter,
            ArenaUp = arenaUp,
            CorePosition = arenaCenter + (arenaUp * 5.2f),
            ArenaRadiusMeters = arenaRadius,
            CoreHealth = 600.0f,
            CoreMaxHealth = 600.0f,
            ShieldIntegrity01 = 1.0f,
            PulsePhase = 0.0f,
            Phase = CrystalBossPhase.CrystalShielded,
            ArenaActive = 1,
            BossDefeated = 0,
            ActiveWeakpoints = MaxCrystalBossWeakpoints,
            TotalWeakpoints = MaxCrystalBossWeakpoints,
            NextShockwaveTick = 120UL,
            ShockwaveCount = 0UL
        };

        Vector3 refAxis = MathF.Abs(arenaUp.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tanU = NormalizeOrFallback(Vector3.Cross(refAxis, arenaUp), Vector3.UnitX);
        Vector3 tanV = NormalizeOrFallback(Vector3.Cross(arenaUp, tanU), Vector3.UnitZ);

        float ringRadius = arenaRadius * 0.72f;
        for (int i = 0; i < MaxCrystalBossWeakpoints; i++)
        {
            float angle = (i / (float)MaxCrystalBossWeakpoints) * MathF.Tau;
            Vector3 radialOffset = (tanU * MathF.Cos(angle) + tanV * MathF.Sin(angle)) * ringRadius;
            Vector3 approxPos = arenaCenter + radialOffset;
            Vector3 nodeDir = NormalizeOrFallback(approxPos - SphereCenter, arenaDir);
            float nodeR = IsPlanetoid
                ? PlanetoidGenerator.EvaluateLocalSurfaceRadius(in _planetoidConfig, nodeDir)
                : HollowSphereGenerator.EvaluateLocalInnerRadius(in _hollowConfig, nodeDir);
            Vector3 nodePos = SphereCenter + (nodeDir * (IsPlanetoid ? nodeR : MathF.Max(2.0f, nodeR - 0.1f)));
            Vector3 nodeUp = IsPlanetoid ? nodeDir : -nodeDir;

            _crystalBossNodes[i] = new RadialCrystalBossNode
            {
                NodeId = i + 1,
                Position = nodePos,
                UpDirection = nodeUp,
                Health = 120.0f,
                MaxHealth = 120.0f,
                ResonanceCharge01 = 0.5f,
                CrystalHeightMeters = 4.8f + ((i & 1) * 1.4f),
                Destroyed = 0,
                Vulnerable = 1
            };
        }

        _crystalBossShockwave = new RadialCrystalBossShockwave
        {
            Origin = arenaCenter,
            NormalUp = arenaUp,
            CurrentRadiusMeters = 0.0f,
            MaxRadiusMeters = arenaRadius * 1.25f,
            ExpansionSpeedMs = 14.0f,
            Damage = 18.0f,
            Active = 0
        };
    }

    public bool TryMountOrDismountSkyManta(float maxDistance = 8.5f)
    {
        if (IsRidingSkyManta)
        {
            return TryDismountSkyManta();
        }
        return TryMountNearestSkyManta(maxDistance);
    }

    public bool TryMountNearestSkyManta(float maxDistance = 8.5f)
    {
        if (_skyMantaCount == 0) return false;
        float maxDistSq = (float.IsFinite(maxDistance) && maxDistance > 0.0f) ? maxDistance * maxDistance : 64.0f;
        int bestIdx = -1;
        float bestDistSq = maxDistSq;

        for (int i = 0; i < _skyMantaCount; i++)
        {
            ref readonly var m = ref _skyMantas[i];
            if (m.Alive == 0 || m.IsRideable == 0) continue;
            float dSq = Vector3.DistanceSquared(m.Position, _playerBody.Position);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0) return false;

        if (_flyingMount.IsSummoned && _flyingMount.IsRidden)
        {
            _flyingMount.IsRidden = false;
        }
        if (RiddenSkyMantaIndex >= 0 && RiddenSkyMantaIndex < _skyMantaCount)
        {
            _skyMantas[RiddenSkyMantaIndex].IsRidden = 0;
        }

        _skyMantas[bestIdx].IsRidden = 1;
        RiddenSkyMantaIndex = bestIdx;
        SyncPlayerToSkyManta(ref _skyMantas[bestIdx]);
        UpdatePlayerGravityDomain();
        return true;
    }

    public bool TryDismountSkyManta()
    {
        if (!IsRidingSkyManta) return false;
        ref var m = ref _skyMantas[RiddenSkyMantaIndex];
        m.IsRidden = 0;
        RiddenSkyMantaIndex = -1;

        Vector3 localUp = m.Up;
        if (HasFloatingPlanetoids)
        {
            _planetoidField.EvaluateGravity(m.Position, out Vector3 gDir, out _, out _);
            if (IsFinite(gDir) && gDir.LengthSquared() > 1e-8f) localUp = -Vector3.Normalize(gDir);
        }
        else
        {
            RadialGravityCollider.ComputeGravityAndUp(m.Position, SphereCenter, m.Up, out _, out localUp, GravitySign);
        }

        _playerBody.Position = m.Position + (localUp * (0.55f * m.Scale));
        _playerBody.Up = localUp;
        _playerBody.SurfaceNormal = localUp;
        RadialGravityCollider.UpdateTangentFrame(localUp, m.Up, m.Forward, out _playerBody.Forward, out _playerBody.Right);
        _playerBody.Velocity = m.Velocity * 0.35f;
        _playerBody.Flags &= ~RadialCollisionFlags.Grounded;
        UpdatePlayerGravityDomain();
        return true;
    }

    public bool TryTriggerManaSeaBreach(int breachIndex, ulong microTickIndex, float surgeIntensity = 1.0f) =>
        FluidSimulator.TriggerManaSeaBreach(breachIndex, microTickIndex, surgeIntensity);

    public bool TryPressurizeHydroPuzzle(int puzzleIndex, float pressureKPa = 20.0f) =>
        FluidSimulator.TryPressurizeHydroPuzzle(puzzleIndex, pressureKPa);

    public bool TryStrikeCrystalBoss(ulong microTickIndex, out float damageDealt, out int hitWeakpointIndex)
    {
        damageDealt = 0.0f;
        hitWeakpointIndex = -1;
        if (_crystalBoss.BossDefeated != 0 || _crystalBoss.Phase == CrystalBossPhase.Shattered)
        {
            return false;
        }

        StrikerGeometry striker = PlayerStriker;
        float baseDamage = Math.Clamp((striker.KineticEnergyJoules * (0.28f + 0.18f * striker.SharpnessRatio)) / 6.0f, 15.0f, 180.0f);

        for (int i = 0; i < _crystalBoss.TotalWeakpoints; i++)
        {
            ref var node = ref _crystalBossNodes[i];
            if (node.Destroyed != 0) continue;
            if (Vector3.DistanceSquared(_playerBody.Position, node.Position) <= (MaxReachMeters + 2.0f) * (MaxReachMeters + 2.0f))
            {
                node.Health = MathF.Max(0.0f, node.Health - baseDamage);
                damageDealt = baseDamage;
                hitWeakpointIndex = i;
                if (node.Health <= 0.0f)
                {
                    node.Destroyed = 1;
                    node.Vulnerable = 0;
                    _crystalBoss.ActiveWeakpoints = Math.Max(0, _crystalBoss.ActiveWeakpoints - 1);
                    _crystalBoss.ShieldIntegrity01 = _crystalBoss.TotalWeakpoints > 0
                        ? _crystalBoss.ActiveWeakpoints / (float)_crystalBoss.TotalWeakpoints
                        : 0.0f;
                    if (_crystalBoss.ActiveWeakpoints == 0)
                    {
                        _crystalBoss.Phase = CrystalBossPhase.Overcharged;
                    }
                }
                TotalKineticStrikes++;
                return true;
            }
        }

        if (_crystalBoss.ActiveWeakpoints == 0 &&
            Vector3.DistanceSquared(_playerBody.Position, _crystalBoss.CorePosition) <= (MaxReachMeters + 4.0f) * (MaxReachMeters + 4.0f))
        {
            _crystalBoss.CoreHealth = MathF.Max(0.0f, _crystalBoss.CoreHealth - baseDamage);
            damageDealt = baseDamage;
            TotalKineticStrikes++;
            if (_crystalBoss.CoreHealth <= 0.0f)
            {
                _crystalBoss.Phase = CrystalBossPhase.Shattered;
                _crystalBoss.BossDefeated = 1;
                _crystalBossShockwave.Active = 0;
            }
            return true;
        }

        return false;
    }

    private void SyncPlayerToSkyManta(ref readonly RadialSkyMantaState m)
    {
        _playerBody.Position = m.Position + (m.Up * (0.55f * m.Scale));
        _playerBody.Velocity = m.Velocity;
        _playerBody.Up = m.Up;
        _playerBody.Forward = m.Forward;
        _playerBody.Right = m.Right;
        _playerBody.SurfaceNormal = m.Up;
        _playerBody.Flags = RadialCollisionFlags.None;
    }

    private void StepSkyMantaHerds(
        ulong microTickIndex,
        Vector2 safeMove,
        Vector3 safeAim,
        bool jumpAscend,
        bool crouchDescend,
        float safeMoveSpeed)
    {
        float outerClampR = IsPlanetoid
            ? _planetoidConfig.EffectiveOuterRadius + 30.0f
            : MathF.Max(20.0f, _hollowConfig.InnerRadius - 6.0f);

        for (int i = 0; i < _skyMantaCount; i++)
        {
            ref var m = ref _skyMantas[i];
            if (m.Alive == 0) continue;

            if (m.IsRidden != 0)
            {
                Vector3 localGravUp = m.Up;
                if (HasFloatingPlanetoids)
                {
                    _planetoidField.EvaluateGravity(m.Position, out Vector3 gDir, out _, out _);
                    if (IsFinite(gDir) && gDir.LengthSquared() > 1e-8f) localGravUp = -Vector3.Normalize(gDir);
                }
                else
                {
                    RadialGravityCollider.ComputeGravityAndUp(m.Position, SphereCenter, m.Up, out _, out localGravUp, GravitySign);
                }

                Vector3 fwd = NormalizeOrFallback(safeAim, m.Forward);
                Vector3 up = NormalizeOrFallback(localGravUp - fwd * Vector3.Dot(localGravUp, fwd), m.Up);
                Vector3 right = NormalizeOrFallback(Vector3.Cross(up, fwd), Vector3.UnitX);
                float climb = (jumpAscend ? 1.0f : 0.0f) - (crouchDescend ? 1.0f : 0.0f);
                float speedScale = Math.Clamp(safeMoveSpeed / RadialInput.DefaultMoveSpeed, 0.4f, 2.5f);
                Vector3 wish = (fwd * (safeMove.Y * 22.0f * speedScale)) + (right * (safeMove.X * 18.0f * speedScale)) + (localGravUp * (climb * 12.0f * speedScale));
                m.Velocity = Vector3.Lerp(m.Velocity, wish, 1.0f - MathF.Exp(-8.0f * Dt));
                m.Position += m.Velocity * Dt;

                // Resolve smooth SDF collision so ridden Sky-Mantas never clip into terrain or planetoids
                float sdf = HasFloatingPlanetoids
                    ? new RadialGravityCollider.CompositeHollowEarthSdfEvaluator(in _hollowConfig, in _planetoidField).EvaluateSdf(m.Position)
                    : (IsPlanetoid
                        ? new RadialGravityCollider.PlanetoidSdfEvaluator(in _planetoidConfig).EvaluateSdf(m.Position)
                        : new RadialGravityCollider.HollowSphereSdfEvaluator(in _hollowConfig).EvaluateSdf(m.Position));
                float minClear = 0.75f * m.Scale;
                if (float.IsFinite(sdf) && sdf < minClear)
                {
                    Vector3 sdfNormal = HasFloatingPlanetoids
                        ? new RadialGravityCollider.CompositeHollowEarthSdfEvaluator(in _hollowConfig, in _planetoidField).EvaluateSdfNormal(m.Position)
                        : (IsPlanetoid
                            ? new RadialGravityCollider.PlanetoidSdfEvaluator(in _planetoidConfig).EvaluateSdfNormal(m.Position)
                            : new RadialGravityCollider.HollowSphereSdfEvaluator(in _hollowConfig).EvaluateSdfNormal(m.Position));
                    sdfNormal = NormalizeOrFallback(sdfNormal, localGravUp);
                    m.Position += sdfNormal * (minClear - sdf);
                    float vn = Vector3.Dot(m.Velocity, sdfNormal);
                    if (vn < 0.0f) m.Velocity -= sdfNormal * vn;
                }

                m.Forward = fwd;
                m.Up = up;
                m.WingPhase = (m.WingPhase + (Dt * (8.5f + MathF.Abs(climb) * 3.0f))) % MathF.Tau;
                m.Stamina = jumpAscend ? MathF.Max(0.0f, m.Stamina - (2.0f * Dt)) : MathF.Min(100.0f, m.Stamina + (12.0f * Dt));
                continue;
            }

            Vector3 anchorCenter = SphereCenter;
            if (HasFloatingPlanetoids && m.AnchorPlanetoidIndex >= 0 && m.AnchorPlanetoidIndex < _planetoidField.Count)
            {
                anchorCenter = _planetoidField.GetEntry(m.AnchorPlanetoidIndex).Center;
            }

            Vector3 rel = m.Position - anchorCenter;
            float dist = rel.Length();
            Vector3 radialDir = dist > 1e-4f ? rel / dist : Vector3.UnitX;

            m.OrbitPhase = (m.OrbitPhase + (Dt * (m.AnchorPlanetoidIndex < 0 ? 0.14f : 0.36f))) % MathF.Tau;
            Vector3 tangentFwd = NormalizeOrFallback(Vector3.Cross(Vector3.UnitY, radialDir), Vector3.UnitZ);
            float radialSpring = (m.OrbitRadius - dist) * 0.85f;
            float verticalWave = MathF.Sin(m.OrbitPhase * 2.0f + i) * 3.2f;

            // Boids separation & leader cohesion within same herd
            Vector3 sep = Vector3.Zero;
            Vector3 coh = Vector3.Zero;
            int herdPeers = 0;
            for (int j = 0; j < _skyMantaCount; j++)
            {
                if (i == j || _skyMantas[j].Alive == 0) continue;
                Vector3 diff = m.Position - _skyMantas[j].Position;
                float dSq = diff.LengthSquared();
                if (dSq > 1e-4f && dSq < 64.0f)
                {
                    sep += (diff / dSq) * 14.0f;
                }
                if (_skyMantas[j].AnchorPlanetoidIndex == m.AnchorPlanetoidIndex)
                {
                    coh += _skyMantas[j].Position;
                    herdPeers++;
                }
            }
            Vector3 cohesionForce = herdPeers > 0 ? ((coh / herdPeers) - m.Position) * 0.12f : Vector3.Zero;

            float thermalBoost = 0.0f;
            if (_floraField != null)
            {
                thermalBoost = _floraField.EvaluateCanopyThermalUpdraft(m.Position, 38.0f, out _, out _);
                m.Stamina = MathF.Min(100.0f, m.Stamina + (thermalBoost * 18.0f * Dt));
            }

            float cruiseSpeed = m.AnchorPlanetoidIndex < 0 ? 13.5f : 10.5f;
            Vector3 desiredVel = (tangentFwd * cruiseSpeed) + (radialDir * radialSpring) + (Vector3.UnitY * (verticalWave + thermalBoost * 2.5f)) + sep + cohesionForce;
            m.Velocity = Vector3.Lerp(m.Velocity, desiredVel, 1.0f - MathF.Exp(-3.5f * Dt));
            m.Position += m.Velocity * Dt;

            // Soft shell boundary guard so mantas remain inside cavity airspace
            Vector3 fromHollow = m.Position - SphereCenter;
            float hollowDist = fromHollow.Length();
            if (!IsPlanetoid && hollowDist > outerClampR && hollowDist > 1e-4f)
            {
                m.Position = SphereCenter + ((fromHollow / hollowDist) * outerClampR);
            }

            if (m.Velocity.LengthSquared() > 1e-4f)
            {
                m.Forward = Vector3.Normalize(m.Velocity);
            }
            Vector3 targetUp = m.AnchorPlanetoidIndex < 0
                ? NormalizeOrFallback(SphereCenter - m.Position, Vector3.UnitY)
                : NormalizeOrFallback(m.Position - anchorCenter, Vector3.UnitY);
            m.Up = NormalizeOrFallback(targetUp - m.Forward * Vector3.Dot(targetUp, m.Forward), Vector3.UnitY);
            m.WingPhase = (m.WingPhase + (Dt * (5.2f + thermalBoost * 2.0f))) % MathF.Tau;
        }
    }

    private void StepCrystalBossArena(ulong microTickIndex)
    {
        if (_crystalBoss.TotalWeakpoints == 0 || _crystalBoss.BossDefeated != 0)
        {
            return;
        }

        _crystalBoss.PulsePhase = (_crystalBoss.PulsePhase + (Dt * 2.4f)) % MathF.Tau;
        float distSq = Vector3.DistanceSquared(_playerBody.Position, _crystalBoss.ArenaCenter);
        float activeRange = _crystalBoss.ArenaRadiusMeters * 1.45f;
        _crystalBoss.ArenaActive = distSq <= activeRange * activeRange ? (byte)1 : (byte)0;

        for (int i = 0; i < _crystalBoss.TotalWeakpoints; i++)
        {
            ref var node = ref _crystalBossNodes[i];
            if (node.Destroyed != 0) continue;
            node.ResonanceCharge01 = 0.5f + 0.5f * MathF.Sin(_crystalBoss.PulsePhase + (i * 1.047f));
        }

        if (_crystalBossShockwave.Active != 0)
        {
            _crystalBossShockwave.CurrentRadiusMeters += _crystalBossShockwave.ExpansionSpeedMs * Dt;
            if (_crystalBoss.ArenaActive != 0 && _playerBody.IsGrounded)
            {
                Vector3 toPlayer = _playerBody.Position - _crystalBossShockwave.Origin;
                Vector3 tangentOffset = toPlayer - (_crystalBossShockwave.NormalUp * Vector3.Dot(toPlayer, _crystalBossShockwave.NormalUp));
                float r = tangentOffset.Length();
                if (MathF.Abs(r - _crystalBossShockwave.CurrentRadiusMeters) <= 1.25f)
                {
                    Vector3 pushDir = r > 1e-4f ? tangentOffset / r : _playerBody.Forward;
                    _playerBody.Velocity += (pushDir * 8.5f) + (_crystalBossShockwave.NormalUp * 4.5f);
                    _playerBody.Flags &= ~RadialCollisionFlags.Grounded;
                }
            }

            if (_crystalBossShockwave.CurrentRadiusMeters >= _crystalBossShockwave.MaxRadiusMeters)
            {
                _crystalBossShockwave.Active = 0;
            }
        }
        else if (_crystalBoss.ArenaActive != 0 && microTickIndex >= _crystalBoss.NextShockwaveTick)
        {
            _crystalBossShockwave.Active = 1;
            _crystalBossShockwave.Origin = _crystalBoss.ArenaCenter;
            _crystalBossShockwave.NormalUp = _crystalBoss.ArenaUp;
            _crystalBossShockwave.CurrentRadiusMeters = 1.0f;
            _crystalBoss.ShockwaveCount++;
            _crystalBoss.NextShockwaveTick = microTickIndex + 210UL;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashUInt64(ulong h, ulong value)
    {
        h ^= value;
        return h * HollowEarthSeedMirror.Fnv1aPrime;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashFloat(ulong h, float value)
    {
        int bits = value == 0.0f ? 0 : BitConverter.SingleToInt32Bits(value);
        return HashUInt64(h, (uint)bits);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashVector3(ulong h, Vector3 v)
    {
        h = HashFloat(h, v.X);
        h = HashFloat(h, v.Y);
        h = HashFloat(h, v.Z);
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 ProjectToTangentInput(Vector3 worldDelta, Vector3 right, Vector3 forward)
    {
        if (!IsFinite(worldDelta) || worldDelta.LengthSquared() < 1e-8f)
        {
            return Vector2.Zero;
        }

        Vector2 v = new(Vector3.Dot(worldDelta, right), Vector3.Dot(worldDelta, forward));
        float lenSq = v.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-8f)
        {
            return Vector2.Zero;
        }

        return v / MathF.Sqrt(lenSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 SanitizeMove(Vector2 move)
    {
        if (!float.IsFinite(move.X) || !float.IsFinite(move.Y))
        {
            return Vector2.Zero;
        }

        float lenSq = move.LengthSquared();
        if (lenSq > 1.0f)
        {
            return move / MathF.Sqrt(lenSq);
        }

        return move;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizePositive(float value, float fallback, float max)
    {
        if (!float.IsFinite(value) || value <= 0.0f)
        {
            return fallback;
        }

        return MathF.Min(value, max);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeUnitVector(Vector3 v, Vector3 fallback)
    {
        if (!IsFinite(v))
        {
            return fallback;
        }

        float lenSq = v.LengthSquared();
        if (lenSq < 1e-8f)
        {
            return fallback;
        }

        return v / MathF.Sqrt(lenSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeOrFallback(Vector3 v, Vector3 fallback)
    {
        if (IsFinite(v))
        {
            float lenSq = v.LengthSquared();
            if (lenSq > 1e-8f)
            {
                return v / MathF.Sqrt(lenSq);
            }
        }

        return fallback;
    }

    private static Vector3 PerturbDirection(Vector3 baseAxis, ulong seed, float amount)
    {
        float rx = (((seed & 0xFFFFUL) / 65535.0f) * 2.0f) - 1.0f;
        float ry = ((((seed >> 16) & 0xFFFFUL) / 65535.0f) * 2.0f) - 1.0f;
        float rz = ((((seed >> 32) & 0xFFFFUL) / 65535.0f) * 2.0f) - 1.0f;
        Vector3 v = baseAxis + (new Vector3(rx, ry, rz) * amount);
        return Vector3.Normalize(v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

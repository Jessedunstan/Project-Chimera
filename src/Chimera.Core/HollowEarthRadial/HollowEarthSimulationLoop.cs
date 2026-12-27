using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    public const int FixedTickRateHz = HollowEarthSeedMirror.FixedTickRateHz;
    public const float Dt = RadialGravityCollider.Dt;

    private const float MaxReachMeters = 5.5f;
    private const float PredatorAttackRange = 1.65f;
    private const ulong PredatorAttackCooldownTicks = 45;
    private const float GrazerMoveSpeed = 2.6f;
    private const float PredatorMoveSpeed = 3.8f;
    private const int DefaultStructuralScanRadius = 6;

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

    private readonly HollowSphereConfig _hollowConfig;
    private readonly PlanetoidConfig _planetoidConfig;
    private FloatingPlanetoidField _planetoidField;
    private RadialBodyState _playerBody;
    private RadialFlyingMountState _flyingMount;
    private readonly HollowEarthEntityState[] _entities;
    private int _entityCount;

    private readonly RadialCaveInEvent[] _caveInScratch = new RadialCaveInEvent[256];
    private readonly DfHydrologyBreachEvent[] _breachScratch = new DfHydrologyBreachEvent[64];

    private bool _pendingStructuralScan;
    private int _pendingScanX;
    private int _pendingScanY;
    private int _pendingScanZ;

    public ref RadialBodyState PlayerBody => ref _playerBody;
    public ref readonly RadialFlyingMountState FlyingMount => ref _flyingMount;
    public bool IsRidingFlyingMount => _flyingMount.IsSummoned && _flyingMount.IsRidden;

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
        int maxEntities = DefaultMaxEntities)
    {
        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale(seed);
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
            return new HollowEarthSimulationLoop(
                hollow,
                in field,
                in body,
                localGravityCenter: planet.Center,
                localGravitySign: -1.0f,
                structuralAnchorRadius: anchorR,
                anchorAtInnerCore: true,
                maxEntities: maxEntities);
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
            return new HollowEarthSimulationLoop(
                hollow,
                in field,
                in body,
                localGravityCenter: hollowConfig.SphereCenter,
                localGravitySign: 1.0f,
                structuralAnchorRadius: anchorR,
                anchorAtInnerCore: false,
                maxEntities: maxEntities);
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
            ScheduleStructuralScan(worldX, worldY, worldZ);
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
        if (depth == 0 || !FluidSimulator.InBounds(worldX, worldY, worldZ))
        {
            return false;
        }

        Voxel existing = World.GetVoxel(worldX, worldY, worldZ);
        if (existing.IsSolid)
        {
            return false;
        }

        FluidSimulator.AddWater(worldX, worldY, worldZ, Math.Clamp(depth, (byte)1, (byte)7));
        return true;
    }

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
        if (count > 0)
        {
            TotalCaveInsTriggered += count;
        }

        return count;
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

        // 2. Step summoned flying mount & player locomotion (either riding mount in 3D or on-foot radial collider).
        if (_flyingMount.IsSummoned)
        {
            StepFlyingMount(safeMove, input.AimDirection, input.Jump, input.Crouch, safeMoveSpeed);
        }

        if (_flyingMount.IsSummoned && _flyingMount.IsRidden)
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
                    RadialGravityCollider.StepSmooth(World, in _hollowConfig, in _planetoidField, ref _playerBody, in playerRadialInput);
                }
                else
                {
                    _planetoidField.EvaluateGravity(_playerBody.Position, out _, out float pAccel, out int pDom);
                    Vector3 gCenter = pDom >= 0 ? _planetoidField.GetEntry(pDom).Center : SphereCenter;
                    float gSign = pDom >= 0 ? -1.0f : GravitySign;
                    RadialGravityCollider.Step(World, gCenter, ref _playerBody, in playerRadialInput, pAccel, gSign);
                }
                UpdatePlayerGravityDomain();
            }
            else if (UseSmoothSdf)
            {
                if (IsPlanetoid)
                {
                    RadialGravityCollider.StepSmooth(World, in _planetoidConfig, ref _playerBody, in playerRadialInput);
                }
                else
                {
                    RadialGravityCollider.StepSmooth(World, in _hollowConfig, ref _playerBody, in playerRadialInput);
                }
            }
            else
            {
                RadialGravityCollider.Step(World, SphereCenter, ref _playerBody, in playerRadialInput, gravitySign: GravitySign);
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
        }

        // 6. Step radial NPC ecology (Mana-Grazers & Predators) using DragonSunLighting & RadialGravityCollider.
        StepNpcEcology(microTickIndex, out int aliveGrazers, out int alivePredators);

        // 7. Step radial 0-7 pressurized fluid simulator and synchronize breaches.
        FluidSimulator.Step(microTickIndex);
        int breachCount = FluidSimulator.DrainBreachEvents(_breachScratch);
        for (int i = 0; i < breachCount; i++)
        {
            ref readonly var breach = ref _breachScratch[i];
            Voxel existing = World.GetVoxel(breach.X, breach.Y, breach.Z);
            if (existing.IsSolid && existing.Material != MaterialId.RockSlade)
            {
                World.SetVoxel(breach.X, breach.Y, breach.Z, Voxel.Air);
                ScheduleStructuralScan(breach.X, breach.Y, breach.Z);
            }
        }

        // 8. Run radial structural scanner when triggered by terrain mutations or explicit request.
        int caveInCount = 0;
        if (input.ForceStructuralScan)
        {
            int scanX = input.UseExplicitTarget ? input.TargetX : (int)MathF.Floor(_playerBody.Position.X);
            int scanY = input.UseExplicitTarget ? input.TargetY : (int)MathF.Floor(_playerBody.Position.Y);
            int scanZ = input.UseExplicitTarget ? input.TargetZ : (int)MathF.Floor(_playerBody.Position.Z);
            caveInCount = TriggerStructuralScan(scanX, scanY, scanZ, DefaultStructuralScanRadius);
            _pendingStructuralScan = false;
        }
        else if (_pendingStructuralScan)
        {
            caveInCount = TriggerStructuralScan(_pendingScanX, _pendingScanY, _pendingScanZ, DefaultStructuralScanRadius);
            _pendingStructuralScan = false;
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
                RadialGravityCollider.StepSmooth(World, in _hollowConfig, in _planetoidField, ref body, in input);
            }
            else
            {
                _planetoidField.EvaluateGravity(body.Position, out _, out float npcAccel, out int npcDom);
                Vector3 gCenter = npcDom >= 0 ? _planetoidField.GetEntry(npcDom).Center : SphereCenter;
                float gSign = npcDom >= 0 ? -1.0f : GravitySign;
                RadialGravityCollider.Step(World, gCenter, ref body, in input, npcAccel, gSign);
            }
            return;
        }

        RadialGravityCollider.Step(World, SphereCenter, ref body, in input, gravitySign: GravitySign);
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

    private void ScheduleStructuralScan(int x, int y, int z)
    {
        _pendingStructuralScan = true;
        _pendingScanX = x;
        _pendingScanY = y;
        _pendingScanZ = z;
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

        return h;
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

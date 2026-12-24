using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Unmanaged configuration for the Hollow Earth Option A flat-grid voxel dimension
/// and inverted antipodal sky projection (<c>REQ-PRT-09</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthDimensionConfig : IEquatable<HollowEarthDimensionConfig>
{
    public readonly ulong Seed;
    public readonly int HalfExtentVoxels;
    public readonly int BaseFloorElevationY;
    public readonly float AntipodalCeilingHeightMeters;
    public readonly float AntipodalProjectionSpanMeters;
    public readonly float AntipodalCurvatureDrop;
    public readonly float FalseSunHeightMeters;
    public readonly float GravityMetersPerSec2;
    public readonly int StructuralScanRadius;

    public static HollowEarthDimensionConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        halfExtentVoxels: 32,
        baseFloorElevationY: 14,
        antipodalCeilingHeightMeters: 118.0f,
        antipodalProjectionSpanMeters: 160.0f,
        antipodalCurvatureDrop: 24.0f,
        falseSunHeightMeters: 72.0f,
        gravityMetersPerSec2: KinematicInput.DefaultGravity,
        structuralScanRadius: 6);

    public HollowEarthDimensionConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        int halfExtentVoxels = 32,
        int baseFloorElevationY = 14,
        float antipodalCeilingHeightMeters = 118.0f,
        float antipodalProjectionSpanMeters = 160.0f,
        float antipodalCurvatureDrop = 24.0f,
        float falseSunHeightMeters = 72.0f,
        float gravityMetersPerSec2 = KinematicInput.DefaultGravity,
        int structuralScanRadius = 6)
    {
        Seed = seed;
        HalfExtentVoxels = Math.Clamp(halfExtentVoxels, 16, 64);
        BaseFloorElevationY = Math.Clamp(baseFloorElevationY, 6, 32);
        AntipodalCeilingHeightMeters = MathF.Max(40.0f, antipodalCeilingHeightMeters);
        AntipodalProjectionSpanMeters = MathF.Max(48.0f, antipodalProjectionSpanMeters);
        AntipodalCurvatureDrop = Math.Clamp(antipodalCurvatureDrop, 0.0f, 48.0f);
        FalseSunHeightMeters = MathF.Max(24.0f, falseSunHeightMeters);
        GravityMetersPerSec2 = MathF.Max(1.0f, gravityMetersPerSec2);
        StructuralScanRadius = Math.Clamp(structuralScanRadius, 3, 12);
    }

    public bool Equals(HollowEarthDimensionConfig other) =>
        Seed == other.Seed &&
        HalfExtentVoxels == other.HalfExtentVoxels &&
        BaseFloorElevationY == other.BaseFloorElevationY &&
        AntipodalCeilingHeightMeters.Equals(other.AntipodalCeilingHeightMeters) &&
        AntipodalProjectionSpanMeters.Equals(other.AntipodalProjectionSpanMeters) &&
        AntipodalCurvatureDrop.Equals(other.AntipodalCurvatureDrop) &&
        FalseSunHeightMeters.Equals(other.FalseSunHeightMeters) &&
        GravityMetersPerSec2.Equals(other.GravityMetersPerSec2) &&
        StructuralScanRadius == other.StructuralScanRadius;

    public override bool Equals(object? obj) => obj is HollowEarthDimensionConfig other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Seed, HalfExtentVoxels, BaseFloorElevationY, AntipodalCeilingHeightMeters);
}

/// <summary>
/// Unmanaged sample of the overhead inverted <c>AntipodalSky</c> projection, representing
/// the opposite interior terrain of the Hollow Earth rendered inverted overhead (<c>REQ-PRT-09</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AntipodalSkyCell
{
    public Vector3 SkyWorldPos;
    public Vector2 AntipodalSourceXZ;
    public float AntipodalElevationMeters;
    public float SunIrradiance01;
    public MaterialId Material;
    public byte IsWaterBasin;
    public float ColorR;
    public float ColorG;
    public float ColorB;
}

/// <summary>
/// Unmanaged summary of the overhead <c>AntipodalSky</c> projection and central Primordial Dragon False Sun direction.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AntipodalSkyProjectionSummary
{
    public ulong MicroTickIndex;
    public Vector3 ObserverPosition;
    public Vector2 AntipodalCenterXZ;
    public Vector3 OverheadDragonPos;
    public Vector3 OverheadDragonDir;
    public float DragonAngularRadiusRad;
    public float MeanAntipodalElevation;
    public float MeanAntipodalIrradiance;
    public int SampledCellCount;
    public int WaterBasinCellCount;
}

/// <summary>
/// Unmanaged telemetry snapshot for <see cref="HollowEarthDimensionEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HollowEarthDimensionSnapshot
{
    public ulong MicroTickIndex;
    public ulong StateHash;
    public byte IsPlayerInsideDimension;
    public KinematicBodyState PlayerBody;
    public Vector3 OverworldReturnPosition;
    public int DimensionChunkCount;
    public int TotalWaterVolume;
    public float MaxFluidPressureKPa;
    public int TotalWallBlowouts;
    public int TotalCaveInsTriggered;
    public int TotalVoxelsMined;
    public int TotalVoxelsPlaced;
    public AntipodalSkyProjectionSummary AntipodalSky;
}

/// <summary>
/// Pure-C# Option A Hollow Earth dimension engine (<c>REQ-PRT-09</c>):
/// <list type="bullet">
/// <item>Separate flat-grid <c>+Y</c> up <see cref="VoxelWorld"/> (<see cref="DimensionWorld"/>) completely isolated from the overworld,</item>
/// <item>Native <see cref="AabbVoxelCollider"/> 60Hz kinematics (<c>+Y</c> up, 2-block spawn clearance),</item>
/// <item>Native 0-7 pressurized <see cref="DfPressurizedHydrologyEngine"/> (<see cref="FluidSimulator"/>) synced with <see cref="DimensionWorld"/>,</item>
/// <item>Native <see cref="DfStructuralIntegrityScanner"/> cave-in enforcement on excavation,</item>
/// <item>Inverted <c>AntipodalSky</c> projection mapping opposite interior terrain &amp; central Primordial Dragon overhead.</item>
/// </list>
/// Zero Godot references, zero <c>System.Random</c>, and 0-byte steady-state GC allocation.
/// </summary>
public sealed class HollowEarthDimensionEngine : IHollowEarthFloorSampler
{
    public const int FluidGridSizeX = 32;
    public const int FluidGridSizeY = 20;
    public const int FluidGridSizeZ = 32;
    public const int FluidOriginX = -16;
    public const int FluidOriginY = 8;
    public const int FluidOriginZ = -16;

    public const int AntipodalGridResolution = 17;
    public const int AntipodalCellCount = AntipodalGridResolution * AntipodalGridResolution;

    private HollowEarthDimensionConfig _config;
    private readonly VoxelWorld _dimensionWorld;
    private readonly GreedyVoxelMesher _mesher;
    private readonly DfPressurizedHydrologyEngine _fluidSimulator;
    private readonly DragonSunLighting _sunLighting;

    private readonly DfCaveInEvent[] _caveInScratch = new DfCaveInEvent[256];
    private readonly DfHydrologyBreachEvent[] _breachScratch = new DfHydrologyBreachEvent[64];
    private readonly AntipodalSkyCell[] _antipodalSkyCells = new AntipodalSkyCell[AntipodalCellCount];

    private KinematicBodyState _playerBody;
    private Vector3 _overworldReturnPos;
    private bool _isPlayerInsideDimension;
    private bool _pendingStructuralScan;
    private int _pendingScanX;
    private int _pendingScanY;
    private int _pendingScanZ;

    private int _totalCaveInsTriggered;
    private int _totalVoxelsMined;
    private int _totalVoxelsPlaced;
    private ulong _stateHash;
    private AntipodalSkyProjectionSummary _antipodalSummary;

    public HollowEarthDimensionConfig Config => _config;
    public VoxelWorld DimensionWorld => _dimensionWorld;
    public GreedyVoxelMesher Mesher => _mesher;
    public DfPressurizedHydrologyEngine FluidSimulator => _fluidSimulator;
    public bool IsPlayerInsideDimension => _isPlayerInsideDimension;
    public ref readonly KinematicBodyState PlayerBody => ref _playerBody;
    public Vector3 OverworldReturnPosition => _overworldReturnPos;
    public ReadOnlySpan<AntipodalSkyCell> AntipodalSkyGrid => _antipodalSkyCells;
    public ref readonly AntipodalSkyProjectionSummary AntipodalSummary => ref _antipodalSummary;
    public int TotalCaveInsTriggered => _totalCaveInsTriggered;
    public int TotalVoxelsMined => _totalVoxelsMined;
    public int TotalVoxelsPlaced => _totalVoxelsPlaced;
    public ulong StateHash => _stateHash;

    public HollowEarthDimensionEngine()
        : this(HollowEarthDimensionConfig.Default)
    {
    }

    public HollowEarthDimensionEngine(in HollowEarthDimensionConfig config)
    {
        _config = config;
        _dimensionWorld = new VoxelWorld { Stratigraphy = null };
        _mesher = new GreedyVoxelMesher(stratigraphy: null);
        _fluidSimulator = new DfPressurizedHydrologyEngine(FluidGridSizeX, FluidGridSizeY, FluidGridSizeZ)
        {
            GravityMs2 = 9.81f
        };
        _sunLighting = new DragonSunLighting(
            seed: config.Seed,
            sphereCenter: new Vector3(0.0f, config.FalseSunHeightMeters, 0.0f),
            referenceRadius: config.FalseSunHeightMeters);

        Reset(in config);
    }

    /// <summary>
    /// Resets and populates the separate flat-grid <c>+Y</c> up Hollow Earth voxel dimension.
    /// </summary>
    public void Reset(in HollowEarthDimensionConfig config)
    {
        _config = config;
        _isPlayerInsideDimension = false;
        _overworldReturnPos = Vector3.Zero;
        _pendingStructuralScan = false;
        _totalCaveInsTriggered = 0;
        _totalVoxelsMined = 0;
        _totalVoxelsPlaced = 0;

        PopulateFlatGridDimension(in config);
        SyncFluidGridFromWorld();

        // Spawn player on solid interior floor with guaranteed 2-block headroom
        float floorY = EvaluateInteriorFloorHeight(config.Seed, config.BaseFloorElevationY, 0.5f, 0.5f);
        EnsureTwoBlockHeadroom(0, (int)MathF.Floor(floorY), 0);
        _playerBody = new KinematicBodyState(
            new Vector3(0.5f, MathF.Floor(floorY) + 1.0f, 0.5f),
            new Vector3(0.32f, 0.88f, 0.32f));

        PrimordialDragonEggState defaultEgg = new()
        {
            CenterPosition = new Vector3(0.0f, config.FalseSunHeightMeters, 0.0f),
            ShellRadiusMeters = 7.5f,
            MetamorphosisProgress01 = 0.28f,
            SolarPulse01 = 0.5f,
            PlanetaryManaOutput = 120.0f
        };
        UpdateAntipodalSkyProjection(0UL, _playerBody.Position, in defaultEgg);
        _stateHash = ComputeStateHash(0UL);
    }

    /// <summary>
    /// Deterministic analytical interior floor height (+Y up) shared by both the flat-grid chunk generator
    /// and the inverted antipodal sky projection. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateInteriorFloorHeight(ulong seed, int baseFloorY, float worldX, float worldZ)
    {
        ulong s = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_opt_a"u8);
        float p1 = ((s & 0xFFFFUL) / 65535.0f) * MathF.Tau;
        float p2 = (((s >> 16) & 0xFFFFUL) / 65535.0f) * MathF.Tau;

        float dist = MathF.Sqrt((worldX * worldX) + (worldZ * worldZ));
        float ridge = 2.6f * MathF.Sin((worldX * 0.11f) + p1) * MathF.Cos((worldZ * 0.11f) + p2);
        float detail = 1.25f * MathF.Sin((worldX * 0.27f) - (worldZ * 0.21f) + p1);
        float centralBasinDip = dist < 11.0f ? -2.2f * (1.0f - (dist / 11.0f)) : 0.0f;
        float rimRise = dist > 20.0f ? MathF.Min(7.5f, (dist - 20.0f) * 0.42f) : 0.0f;

        return Math.Clamp(baseFloorY + ridge + detail + centralBasinDip + rimRise, 5.0f, 30.0f);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleFloorElevation(float worldX, float worldZ)
    {
        return EvaluateInteriorFloorHeight(_config.Seed, _config.BaseFloorElevationY, worldX, worldZ) + 1.0f;
    }

    /// <summary>
    /// Enters the Hollow Earth Option A dimension, storing the overworld return coordinates
    /// and ensuring clean +Y-up 2-block headroom around the player spawn.
    /// </summary>
    public void EnterDimension(Vector3 overworldReturnPosition)
    {
        _overworldReturnPos = overworldReturnPosition;
        _isPlayerInsideDimension = true;

        float floorY = EvaluateInteriorFloorHeight(_config.Seed, _config.BaseFloorElevationY, 0.5f, 0.5f);
        int fy = (int)MathF.Floor(floorY);
        EnsureTwoBlockHeadroom(0, fy, 0);
        _playerBody = new KinematicBodyState(
            new Vector3(0.5f, fy + 1.05f, 0.5f),
            _playerBody.HalfExtents);
    }

    /// <summary>
    /// Exits the Hollow Earth Option A dimension and returns the saved overworld coordinates.
    /// </summary>
    public void ExitDimension(out Vector3 overworldReturnPosition)
    {
        _isPlayerInsideDimension = false;
        overworldReturnPosition = _overworldReturnPos;
    }

    /// <summary>
    /// Excavates a solid voxel inside <see cref="DimensionWorld"/> using kinetic striker physics,
    /// wakes <see cref="FluidSimulator"/>, and schedules <see cref="DfStructuralIntegrityScanner"/> cave-in checks.
    /// </summary>
    public bool TryMineVoxel(int worldX, int worldY, int worldZ, in StrikerGeometry striker, out MaterialId minedMaterial)
    {
        Voxel current = _dimensionWorld.GetVoxel(worldX, worldY, worldZ);
        if (!current.IsSolid || current.Material == MaterialId.RockSlade)
        {
            minedMaterial = current.Material;
            return false;
        }

        if (!_dimensionWorld.MineVoxelWithStriker(worldX, worldY, worldZ, in striker, out minedMaterial, out _))
        {
            return false;
        }

        _totalVoxelsMined++;
        int fx = worldX - FluidOriginX;
        int fy = worldY - FluidOriginY;
        int fz = worldZ - FluidOriginZ;
        if (_fluidSimulator.InBounds(fx, fy, fz))
        {
            _fluidSimulator.SetAir(fx, fy, fz);
        }

        _pendingStructuralScan = true;
        _pendingScanX = worldX;
        _pendingScanY = worldY;
        _pendingScanZ = worldZ;
        return true;
    }

    /// <summary>
    /// Places a solid voxel inside <see cref="DimensionWorld"/> and seals the corresponding <see cref="FluidSimulator"/> cell.
    /// </summary>
    public bool TryPlaceVoxel(int worldX, int worldY, int worldZ, MaterialId material)
    {
        if (material == MaterialId.None) return false;
        if (!_dimensionWorld.PlaceOrSealVoxel(worldX, worldY, worldZ, material, out _, isArchitectural: true, playerBuilt: true))
        {
            return false;
        }

        _totalVoxelsPlaced++;
        int fx = worldX - FluidOriginX;
        int fy = worldY - FluidOriginY;
        int fz = worldZ - FluidOriginZ;
        if (_fluidSimulator.InBounds(fx, fy, fz))
        {
            _fluidSimulator.SetSolid(fx, fy, fz, material);
        }
        return true;
    }

    /// <summary>
    /// Injects discrete 0-7 pressurized water into the Hollow Earth dimension basin.
    /// </summary>
    public bool InjectWater(int worldX, int worldY, int worldZ, byte depth = 7)
    {
        int fx = worldX - FluidOriginX;
        int fy = worldY - FluidOriginY;
        int fz = worldZ - FluidOriginZ;
        if (!_fluidSimulator.InBounds(fx, fy, fz)) return false;

        byte clampedDepth = Math.Clamp(depth, (byte)1, (byte)7);
        _fluidSimulator.SetAir(fx, fy, fz);
        _fluidSimulator.AddWater(fx, fy, fz, clampedDepth);
        _dimensionWorld.SetVoxel(worldX, worldY, worldZ, Voxel.CreateFluid(MaterialId.LiquidWater, clampedDepth));
        return true;
    }

    /// <summary>
    /// Requests an immediate <see cref="DfStructuralIntegrityScanner"/> cave-in sweep around (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>).
    /// </summary>
    public void RequestStructuralScan(int worldX, int worldY, int worldZ)
    {
        _pendingStructuralScan = true;
        _pendingScanX = worldX;
        _pendingScanY = worldY;
        _pendingScanZ = worldZ;
    }

    /// <summary>
    /// Evaluates a single sample on the inverted <c>AntipodalSky</c> interior hemisphere overhead.
    /// Maps sky coordinates (<paramref name="skyU"/>, <paramref name="skyV"/>) in <c>[-1, 1]^2</c> to the
    /// antipodal opposite terrain of the Hollow Earth and illuminates it from the central Primordial Dragon False Sun.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public AntipodalSkyCell EvaluateAntipodalSkyCell(
        Vector3 observerPos,
        float skyU,
        float skyV,
        ulong microTickIndex,
        in PrimordialDragonEggState dragonEgg)
    {
        float halfSpan = _config.AntipodalProjectionSpanMeters * 0.5f;
        float rSq = (skyU * skyU) + (skyV * skyV);
        float domeDrop = _config.AntipodalCurvatureDrop * MathF.Min(1.45f, rSq);

        // Inverted opposite-side coordinate mapping: antipodal reflection across the interior shell
        float antipodalX = -observerPos.X + (skyU * halfSpan);
        float antipodalZ = -observerPos.Z + (skyV * halfSpan);
        float antipodalElev = EvaluateInteriorFloorHeight(_config.Seed ^ 0xA47190DA1UL, _config.BaseFloorElevationY, antipodalX, antipodalZ);

        // Inverted relief hangs downward from the upper antipodal shell canopy
        float skyY = _config.AntipodalCeilingHeightMeters - domeDrop - (antipodalElev - _config.BaseFloorElevationY) * 0.85f;
        Vector3 skyWorldPos = new(observerPos.X + (skyU * halfSpan), skyY, observerPos.Z + (skyV * halfSpan));

        // Normal points downward into the interior cavity toward the central False Sun
        Vector3 inwardNormal = Vector3.Normalize(new Vector3(-skyU * 0.35f, -1.0f, -skyV * 0.35f));
        DragonSunSample sunSample = _sunLighting.EvaluateSurface(
            new Vector3(antipodalX, antipodalElev, antipodalZ),
            Vector3.UnitY,
            microTickIndex);

        float sunWeight = Math.Clamp(sunSample.Irradiance * (0.75f + 0.45f * dragonEgg.MetamorphosisProgress01), 0.12f, 1.8f);
        bool isWater = antipodalElev <= (_config.BaseFloorElevationY - 1.35f);

        MaterialId mat;
        float r, g, b;
        if (isWater)
        {
            mat = MaterialId.LiquidWater;
            r = 0.14f;
            g = 0.44f + 0.18f * dragonEgg.SolarPulse01;
            b = 0.78f;
        }
        else if (antipodalElev >= _config.BaseFloorElevationY + 3.8f)
        {
            mat = MaterialId.RockGranite;
            r = 0.42f + 0.16f * dragonEgg.ShellFracture01;
            g = 0.39f;
            b = 0.48f;
        }
        else
        {
            mat = MaterialId.SoilLoam;
            r = 0.18f + 0.16f * sunWeight;
            g = 0.48f + 0.24f * sunWeight;
            b = 0.34f + 0.18f * dragonEgg.SolarPulse01;
        }

        // Blend subtle amber/emerald False Sun corona tint into antipodal sky cells
        float flare = dragonEgg.ShellFracture01 * 0.22f * dragonEgg.SolarPulse01;
        r = Math.Clamp(r * (0.65f + 0.45f * sunWeight) + flare, 0.0f, 1.0f);
        g = Math.Clamp(g * (0.65f + 0.45f * sunWeight) + flare * 0.55f, 0.0f, 1.0f);
        b = Math.Clamp(b * (0.65f + 0.45f * sunWeight), 0.0f, 1.0f);

        // Keep inwardNormal referenced via sun dot bias for 360-degree interior shading cue
        float canopyShade = Math.Clamp(0.75f + 0.25f * Vector3.Dot(inwardNormal, -Vector3.UnitY), 0.4f, 1.0f);

        return new AntipodalSkyCell
        {
            SkyWorldPos = skyWorldPos,
            AntipodalSourceXZ = new Vector2(antipodalX, antipodalZ),
            AntipodalElevationMeters = antipodalElev,
            SunIrradiance01 = Math.Clamp(sunSample.Irradiance * canopyShade, 0.0f, 1.0f),
            Material = mat,
            IsWaterBasin = isWater ? (byte)1 : (byte)0,
            ColorR = r * canopyShade,
            ColorG = g * canopyShade,
            ColorB = b * canopyShade
        };
    }

    /// <summary>
    /// Advances the Option A flat-grid Hollow Earth dimension by one fixed 60Hz micro-tick:
    /// native <see cref="AabbVoxelCollider.Step"/>, 0-7 <see cref="DfPressurizedHydrologyEngine"/>,
    /// <see cref="DfStructuralIntegrityScanner"/> cave-ins, and <c>AntipodalSky</c> projection.
    /// Allocates 0 bytes.
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        in KinematicInput playerInput,
        in PrimordialDragonEggState dragonEgg)
    {
        if (_isPlayerInsideDimension)
        {
            AabbVoxelCollider.Step(_dimensionWorld, ref _playerBody, in playerInput);

            // Soft horizontal boundary inside carved dimension basin
            float limit = _config.HalfExtentVoxels - 1.5f;
            if (MathF.Abs(_playerBody.Position.X) > limit)
            {
                _playerBody.Position.X = Math.Clamp(_playerBody.Position.X, -limit, limit);
                _playerBody.Velocity.X = 0.0f;
            }
            if (MathF.Abs(_playerBody.Position.Z) > limit)
            {
                _playerBody.Position.Z = Math.Clamp(_playerBody.Position.Z, -limit, limit);
                _playerBody.Velocity.Z = 0.0f;
            }
        }

        // Step 0-7 pressurized fluids & sync back to DimensionWorld
        _fluidSimulator.Step(microTickIndex);
        int breachCount = _fluidSimulator.DrainBreachEvents(_breachScratch);
        for (int i = 0; i < breachCount; i++)
        {
            ref readonly DfHydrologyBreachEvent breach = ref _breachScratch[i];
            _dimensionWorld.SetVoxel(
                FluidOriginX + breach.X,
                FluidOriginY + breach.Y,
                FluidOriginZ + breach.Z,
                Voxel.Air);
        }
        SyncFluidChangesToDimensionWorld(microTickIndex);

        // Execute native +Y up DF structural integrity cave-in scan when terrain changes
        if (_pendingStructuralScan)
        {
            _pendingStructuralScan = false;
            int collapses = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(
                _dimensionWorld,
                _pendingScanX,
                _pendingScanY,
                _pendingScanZ,
                _caveInScratch,
                scanRadius: _config.StructuralScanRadius,
                scanHeight: 14);
            _totalCaveInsTriggered += collapses;
        }

        UpdateAntipodalSkyProjection(microTickIndex, _playerBody.Position, in dragonEgg);
        _stateHash = ComputeStateHash(microTickIndex);
    }

    /// <summary>
    /// Copies the latest unmanaged snapshot into <paramref name="destination"/> with zero heap allocations.
    /// </summary>
    public void CopySnapshotTo(ref HollowEarthDimensionSnapshot destination, ulong microTickIndex)
    {
        destination.MicroTickIndex = microTickIndex;
        destination.StateHash = _stateHash;
        destination.IsPlayerInsideDimension = _isPlayerInsideDimension ? (byte)1 : (byte)0;
        destination.PlayerBody = _playerBody;
        destination.OverworldReturnPosition = _overworldReturnPos;
        destination.DimensionChunkCount = _dimensionWorld.ChunkCount;
        destination.TotalWaterVolume = _fluidSimulator.TotalWaterVolume;
        destination.MaxFluidPressureKPa = _fluidSimulator.MaxPressureHeadObserved;
        destination.TotalWallBlowouts = _fluidSimulator.TotalWallBlowouts;
        destination.TotalCaveInsTriggered = _totalCaveInsTriggered;
        destination.TotalVoxelsMined = _totalVoxelsMined;
        destination.TotalVoxelsPlaced = _totalVoxelsPlaced;
        destination.AntipodalSky = _antipodalSummary;
    }

    private void PopulateFlatGridDimension(in HollowEarthDimensionConfig config)
    {
        int half = config.HalfExtentVoxels;
        int minChunkX = (int)MathF.Floor(-half / (float)VoxelChunk.SizeX);
        int maxChunkX = (int)MathF.Floor((half - 1) / (float)VoxelChunk.SizeX);
        int minChunkZ = (int)MathF.Floor(-half / (float)VoxelChunk.SizeZ);
        int maxChunkZ = (int)MathF.Floor((half - 1) / (float)VoxelChunk.SizeZ);

        // Pre-create chunks across [0..2] Y layers (Y = 0..47)
        for (int cy = 0; cy <= 2; cy++)
        {
            for (int cz = minChunkZ; cz <= maxChunkZ; cz++)
            {
                for (int cx = minChunkX; cx <= maxChunkX; cx++)
                {
                    _dimensionWorld.GetOrCreateChunk(new ChunkCoord(cx, cy, cz));
                }
            }
        }

        using (_dimensionWorld.BeginStructureStamp())
        {
            for (int wz = -half; wz < half; wz++)
            {
                for (int wx = -half; wx < half; wx++)
                {
                    float floorFloat = EvaluateInteriorFloorHeight(config.Seed, config.BaseFloorElevationY, wx + 0.5f, wz + 0.5f);
                    int floorY = (int)MathF.Floor(floorFloat);
                    bool waterBasin = floorFloat <= (config.BaseFloorElevationY - 1.35f);
                    int waterSurfaceY = config.BaseFloorElevationY - 1;

                    for (int wy = 0; wy < 32; wy++)
                    {
                        if (wy <= 1)
                        {
                            _dimensionWorld.SetVoxel(wx, wy, wz, Voxel.CreateSolid(MaterialId.RockSlade));
                        }
                        else if (wy < floorY - 2)
                        {
                            MaterialId rock = ((wx * 7 + wz * 11 + wy * 5) & 7) == 0
                                ? MaterialId.GemCrystal
                                : ((wy & 1) == 0 ? MaterialId.RockGranite : MaterialId.RockLimestone);
                            _dimensionWorld.SetVoxel(wx, wy, wz, Voxel.CreateSolid(rock));
                        }
                        else if (wy <= floorY)
                        {
                            MaterialId topMat = waterBasin
                                ? MaterialId.SoilSilt
                                : (wy == floorY ? MaterialId.SoilLoam : MaterialId.SoilClay);
                            Voxel v = Voxel.CreateSolid(topMat);
                            if (topMat == MaterialId.SoilLoam)
                            {
                                v = v.WithFloraTurfGrowth(0.85f).WithMoisture(0.65f);
                            }
                            _dimensionWorld.SetVoxel(wx, wy, wz, v);
                        }
                        else if (waterBasin && wy <= waterSurfaceY)
                        {
                            _dimensionWorld.SetVoxel(wx, wy, wz, Voxel.CreateFluid(MaterialId.LiquidWater, 7));
                        }
                        else
                        {
                            _dimensionWorld.SetVoxel(wx, wy, wz, Voxel.Air);
                        }
                    }

                    // Add deterministic glowing crystal arch / pillar formations on the rim for structural cave-in & verticality tests
                    float dist = MathF.Sqrt((wx * wx) + (wz * wz));
                    if (Math.Abs(wx) == 10 && Math.Abs(wz) == 10)
                    {
                        for (int py = floorY + 1; py <= floorY + 6; py++)
                        {
                            _dimensionWorld.SetVoxel(wx, py, wz, Voxel.CreateSolid(MaterialId.GemCrystal));
                        }
                    }
                    else if (dist >= 18.0f && dist <= 20.5f && ((wx + wz) & 7) == 0)
                    {
                        _dimensionWorld.SetVoxel(wx, floorY + 1, wz, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus));
                    }
                }
            }
        }
    }

    private void EnsureTwoBlockHeadroom(int wx, int floorY, int wz)
    {
        _dimensionWorld.SetVoxel(wx, floorY + 1, wz, Voxel.Air);
        _dimensionWorld.SetVoxel(wx, floorY + 2, wz, Voxel.Air);
        _dimensionWorld.SetVoxel(wx, floorY + 3, wz, Voxel.Air);
    }

    private void SyncFluidGridFromWorld()
    {
        _fluidSimulator.ResetGrid();
        for (int fy = 0; fy < FluidGridSizeY; fy++)
        {
            int wy = FluidOriginY + fy;
            for (int fz = 0; fz < FluidGridSizeZ; fz++)
            {
                int wz = FluidOriginZ + fz;
                for (int fx = 0; fx < FluidGridSizeX; fx++)
                {
                    int wx = FluidOriginX + fx;
                    Voxel v = _dimensionWorld.GetVoxel(wx, wy, wz);
                    if (v.IsSolid)
                    {
                        _fluidSimulator.SetSolid(fx, fy, fz, v.Material);
                    }
                    else if (v.IsFluid && v.FluidVolume > 0)
                    {
                        _fluidSimulator.AddWater(fx, fy, fz, Math.Clamp(v.FluidVolume, (byte)1, (byte)7));
                    }
                }
            }
        }
    }

    private void SyncFluidChangesToDimensionWorld(ulong microTickIndex)
    {
        // Sync 4 Y-slices per micro-tick across the 32x20x32 basin so full grid stays coherent at zero allocation
        int sliceOffset = (int)(microTickIndex % 5UL) * 4;
        int sliceEnd = Math.Min(FluidGridSizeY, sliceOffset + 4);

        for (int fy = sliceOffset; fy < sliceEnd; fy++)
        {
            int wy = FluidOriginY + fy;
            for (int fz = 0; fz < FluidGridSizeZ; fz++)
            {
                int wz = FluidOriginZ + fz;
                for (int fx = 0; fx < FluidGridSizeX; fx++)
                {
                    if (!_fluidSimulator.TryGetCellSample(fx, fy, fz, out DfPressurizedFluidCell cell) || cell.IsSolid)
                    {
                        continue;
                    }

                    int wx = FluidOriginX + fx;
                    Voxel existing = _dimensionWorld.GetVoxel(wx, wy, wz);
                    if (existing.IsSolid) continue;

                    byte targetDepth = Math.Clamp(cell.WaterDepth, (byte)0, (byte)7);
                    byte curDepth = existing.IsFluid ? existing.FluidVolume : (byte)0;
                    if (targetDepth != curDepth)
                    {
                        Voxel nextVoxel = targetDepth > 0
                            ? Voxel.CreateFluid(MaterialId.LiquidWater, targetDepth)
                            : Voxel.Air;
                        _dimensionWorld.SetVoxel(wx, wy, wz, nextVoxel);
                    }
                }
            }
        }
    }

    private void UpdateAntipodalSkyProjection(
        ulong microTickIndex,
        Vector3 observerPos,
        in PrimordialDragonEggState dragonEgg)
    {
        float elevSum = 0.0f;
        float irrSum = 0.0f;
        int waterCells = 0;
        int idx = 0;

        for (int gz = 0; gz < AntipodalGridResolution; gz++)
        {
            float v = -1.0f + (2.0f * gz / (AntipodalGridResolution - 1));
            for (int gx = 0; gx < AntipodalGridResolution; gx++)
            {
                float u = -1.0f + (2.0f * gx / (AntipodalGridResolution - 1));
                AntipodalSkyCell cell = EvaluateAntipodalSkyCell(observerPos, u, v, microTickIndex, in dragonEgg);
                _antipodalSkyCells[idx++] = cell;
                elevSum += cell.AntipodalElevationMeters;
                irrSum += cell.SunIrradiance01;
                if (cell.IsWaterBasin != 0) waterCells++;
            }
        }

        Vector3 dragonPos = dragonEgg.CenterPosition;
        Vector3 toDragon = dragonPos - observerPos;
        float dist = toDragon.Length();
        Vector3 dragonDir = dist > 1e-4f ? toDragon / dist : Vector3.UnitY;
        float angularRadius = dist > 1e-3f ? MathF.Atan2(dragonEgg.ShellRadiusMeters, dist) : 0.25f;

        _antipodalSummary = new AntipodalSkyProjectionSummary
        {
            MicroTickIndex = microTickIndex,
            ObserverPosition = observerPos,
            AntipodalCenterXZ = new Vector2(-observerPos.X, -observerPos.Z),
            OverheadDragonPos = dragonPos,
            OverheadDragonDir = dragonDir,
            DragonAngularRadiusRad = angularRadius,
            MeanAntipodalElevation = elevSum / AntipodalCellCount,
            MeanAntipodalIrradiance = irrSum / AntipodalCellCount,
            SampledCellCount = AntipodalCellCount,
            WaterBasinCellCount = waterCells
        };
    }

    private ulong ComputeStateHash(ulong microTickIndex)
    {
        ulong h = HollowEarthSeedMirror.Fnv1aOffsetBasis ^ microTickIndex ^ _config.Seed;
        h ^= (ulong)BitConverter.SingleToUInt32Bits(_playerBody.Position.X);
        h *= HollowEarthSeedMirror.Fnv1aPrime;
        h ^= (ulong)BitConverter.SingleToUInt32Bits(_playerBody.Position.Y);
        h *= HollowEarthSeedMirror.Fnv1aPrime;
        h ^= (ulong)BitConverter.SingleToUInt32Bits(_playerBody.Position.Z);
        h *= HollowEarthSeedMirror.Fnv1aPrime;
        h ^= (ulong)_fluidSimulator.TotalWaterVolume ^ ((ulong)_totalCaveInsTriggered << 16);
        h *= HollowEarthSeedMirror.Fnv1aPrime;
        return h;
    }
}

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Alien tropical flora archetype for multi-tier Hollow Earth jungle ecosystems.
/// </summary>
public enum RadialFloraArchetype : byte
{
    MegafaunaHomeTree = 0,
    SpiralJunglePalm = 1,
    BioluminescentMushroom = 2,
    TropicalFernCluster = 3,
    AlpineConiferPine = 4,
    GiantRedwoodSpire = 5,
    MesaSaguaroCactus = 6,
    VolcanicBasaltVent = 7,
    AmethystCrystalSpire = 8,
    SwampCypress = 9,
    Mangrove = 10,
    HangingVineTree = 11,
    ErdtreeAvatar = 12,
    WorldTreeMega = 13
}

/// <summary>
/// Unmanaged radial flora tree instance rooted on the smooth 3D SDF surface of either the Hollow Earth
/// interior shell (<see cref="PlanetoidIndex"/> == -1) or a floating planetoid (<see cref="PlanetoidIndex"/> in 0..7).
/// Pure C# (<see cref="System.Numerics"/> only, zero Godot references, 0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialTreeInstance : IEquatable<RadialTreeInstance>
{
    public readonly Vector3 RootPosition;
    public readonly Vector3 UpDirection;
    public readonly Vector3 ForwardDirection;
    public readonly float HeightMeters;
    public readonly float CanopyRadiusMeters;
    public readonly float TrunkRadiusMeters;
    public readonly int PlanetoidIndex;
    public readonly bool IsSmoothOrganic;
    public readonly RadialFloraArchetype Archetype;
    public readonly float ColorHue01;
    public readonly float Bioluminescence01;
    public readonly float VineDensity01;
    public readonly float VineLengthMeters;

    public bool IsOnHollowEarth => PlanetoidIndex < 0;
    public bool IsOnPlanetoid => PlanetoidIndex >= 0;
    public bool HasHangingVines => VineDensity01 > 0.01f && VineLengthMeters > 0.05f;
    public bool IsSwampyTree => Archetype is RadialFloraArchetype.SwampCypress or RadialFloraArchetype.Mangrove or RadialFloraArchetype.HangingVineTree;
    public bool IsMegaWorldTree => Archetype is RadialFloraArchetype.ErdtreeAvatar or RadialFloraArchetype.WorldTreeMega;
    public Vector3 CanopyCenter => RootPosition + (UpDirection * (HeightMeters * 0.72f));
    public Vector3 TopPosition => RootPosition + (UpDirection * HeightMeters);

    public RadialTreeInstance()
    {
        RootPosition = Vector3.Zero;
        UpDirection = Vector3.UnitY;
        ForwardDirection = Vector3.UnitZ;
        HeightMeters = 6.0f;
        CanopyRadiusMeters = 2.6f;
        TrunkRadiusMeters = 0.32f;
        PlanetoidIndex = -1;
        IsSmoothOrganic = true;
        Archetype = RadialFloraArchetype.SpiralJunglePalm;
        ColorHue01 = 0.35f;
        Bioluminescence01 = 0.25f;
        VineDensity01 = 0.0f;
        VineLengthMeters = 0.0f;
    }

    public RadialTreeInstance(
        Vector3 rootPosition,
        Vector3 upDirection,
        Vector3 forwardDirection,
        float heightMeters,
        float canopyRadiusMeters,
        float trunkRadiusMeters,
        int planetoidIndex = -1,
        bool isSmoothOrganic = true,
        RadialFloraArchetype archetype = RadialFloraArchetype.SpiralJunglePalm,
        float colorHue01 = 0.35f,
        float bioluminescence01 = 0.25f,
        float vineDensity01 = 0.0f,
        float vineLengthMeters = 0.0f)
    {
        RootPosition = rootPosition;
        UpDirection = upDirection;
        ForwardDirection = forwardDirection;
        HeightMeters = heightMeters;
        CanopyRadiusMeters = canopyRadiusMeters;
        TrunkRadiusMeters = trunkRadiusMeters;
        PlanetoidIndex = planetoidIndex;
        IsSmoothOrganic = isSmoothOrganic;
        Archetype = archetype;
        ColorHue01 = colorHue01;
        Bioluminescence01 = bioluminescence01;
        VineDensity01 = vineDensity01;
        VineLengthMeters = vineLengthMeters;
    }

    public bool Equals(RadialTreeInstance other) =>
        RootPosition.Equals(other.RootPosition) &&
        UpDirection.Equals(other.UpDirection) &&
        ForwardDirection.Equals(other.ForwardDirection) &&
        HeightMeters.Equals(other.HeightMeters) &&
        CanopyRadiusMeters.Equals(other.CanopyRadiusMeters) &&
        TrunkRadiusMeters.Equals(other.TrunkRadiusMeters) &&
        PlanetoidIndex == other.PlanetoidIndex &&
        IsSmoothOrganic == other.IsSmoothOrganic &&
        Archetype == other.Archetype &&
        ColorHue01.Equals(other.ColorHue01) &&
        Bioluminescence01.Equals(other.Bioluminescence01) &&
        VineDensity01.Equals(other.VineDensity01) &&
        VineLengthMeters.Equals(other.VineLengthMeters);

    public override bool Equals(object? obj) => obj is RadialTreeInstance other && Equals(other);

    public override int GetHashCode()
    {
        int baseHash = HashCode.Combine(
            RootPosition,
            UpDirection,
            ForwardDirection,
            HeightMeters,
            CanopyRadiusMeters,
            TrunkRadiusMeters,
            PlanetoidIndex,
            IsSmoothOrganic);
        return HashCode.Combine(baseHash, Archetype, ColorHue01, Bioluminescence01, VineDensity01, VineLengthMeters);
    }
}

/// <summary>
/// Unmanaged procedural surface rock/boulder entry rooted on the smooth 3D SDF surface of the Hollow Earth
/// interior shell, driven by <see cref="HollowTerrainMicroclimate.Talus01"/>, <see cref="HollowTerrainMicroclimate.Slope01"/>,
/// and local <see cref="HollowGeologicalProvince"/> rock assemblages. Pure C# (<see cref="System.Numerics"/> only, 0-byte GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialSurfaceBoulder : IEquatable<RadialSurfaceBoulder>
{
    public readonly Vector3 Position;
    public readonly Vector3 UpDirection;
    public readonly Vector3 ForwardDirection;
    public readonly Vector3 ScaleMeters;
    public readonly MaterialId Material;
    public readonly HollowGeologicalProvince Province;
    public readonly float EmbedDepthMeters;
    public readonly bool IsClusterRock;

    public RadialSurfaceBoulder(
        Vector3 position,
        Vector3 upDirection,
        Vector3 forwardDirection,
        Vector3 scaleMeters,
        MaterialId material,
        HollowGeologicalProvince province,
        float embedDepthMeters,
        bool isClusterRock)
    {
        Position = position;
        UpDirection = upDirection;
        ForwardDirection = forwardDirection;
        ScaleMeters = scaleMeters;
        Material = material;
        Province = province;
        EmbedDepthMeters = embedDepthMeters;
        IsClusterRock = isClusterRock;
    }

    public bool Equals(RadialSurfaceBoulder other) =>
        Position.Equals(other.Position) &&
        UpDirection.Equals(other.UpDirection) &&
        ForwardDirection.Equals(other.ForwardDirection) &&
        ScaleMeters.Equals(other.ScaleMeters) &&
        Material == other.Material &&
        Province == other.Province &&
        EmbedDepthMeters.Equals(other.EmbedDepthMeters) &&
        IsClusterRock == other.IsClusterRock;

    public override bool Equals(object? obj) => obj is RadialSurfaceBoulder other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Position, UpDirection, ScaleMeters, Material, Province, EmbedDepthMeters, IsClusterRock);
}

/// <summary>
/// Deterministic radial flora generator and zero-GC spatial query field spanning both the
/// 360-degree Hollow Earth inner shell and the sunlit hemispheres of suspended floating planetoids.
/// Trees only spawn on <see cref="RadialSurfaceClassification.SunlitSlope"/> soil/grass slopes,
/// rooted on the exact smooth SDF surface (<c>EvaluateSdf == 0</c>) with <c>UpDirection = -gDir</c>.
/// </summary>
public sealed class RadialFloraField
{
    private const float GoldenAngle = 2.39996323f;
    private const float TwoPi = MathF.PI * 2.0f;
    private const int DefaultCompactHollowCandidates = 1024;
    private const int DefaultFullScaleHollowCandidates = 7680;
    private const int DefaultLargeWorldCandidateCapacity = 16384;
    private const int DefaultPlanetoidCandidates = 320;
    private const float LargeWorldInnerRingRadiusMeters = 320.0f;
    private const float LargeWorldOuterRingRadiusMeters = 2000.0f;
    private const float LargeWorldInnerCellMeters = 5.4f;
    private const float LargeWorldOuterCellMeters = 40.0f;
    private const float LargeWorldBoulderRingRadiusMeters = 340.0f;
    private const float LargeWorldBoulderCellMeters = 7.5f;

    private readonly RadialTreeInstance[] _trees;
    private readonly RadialSurfaceBoulder[] _boulders;
    private int _count;
    private int _hollowTreeCount;
    private int _boulderCount;
    private readonly int _hollowCandidateCapacity;
    private readonly int _boulderCandidateCapacity;
    private readonly int[] _planetoidTreeCounts;
    private Vector3 _lastFocusDir = -Vector3.UnitY;

    public ulong Seed { get; }
    public ulong GenerationTickIndex { get; }
    public int Count => _count;
    public int HollowTreeCount => _hollowTreeCount;
    public int BoulderCount => _boulderCount;

    /// <summary>
    /// Zero-allocation read-only view of all generated radial tree instances.
    /// </summary>
    public ReadOnlySpan<RadialTreeInstance> AllTrees => _trees.AsSpan(0, _count);

    /// <summary>
    /// Zero-allocation read-only view of all generated procedural surface boulders.
    /// </summary>
    public ReadOnlySpan<RadialSurfaceBoulder> AllBoulders => _boulders.AsSpan(0, _boulderCount);

    public RadialFloraField(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        ulong microTickIndex = 0)
        : this(
            in hollowConfig,
            in planetoids,
            dragonSun,
            hollowCandidateCount: hollowConfig.InnerRadius >= 1500.0f
                ? DefaultLargeWorldCandidateCapacity
                : (hollowConfig.InnerRadius >= 100.0f
                    ? DefaultFullScaleHollowCandidates
                    : DefaultCompactHollowCandidates),
            planetoidCandidateCount: DefaultPlanetoidCandidates,
            microTickIndex: microTickIndex)
    {
    }

    public RadialFloraField(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        int hollowCandidateCount,
        int planetoidCandidateCount,
        ulong microTickIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(dragonSun);

        Seed = hollowConfig.Seed;
        GenerationTickIndex = microTickIndex;

        int safeHollowCandidates = Math.Max(0, hollowCandidateCount);
        int safePlanetoidCandidates = Math.Max(0, planetoidCandidateCount);
        int planetoidCount = Math.Clamp(planetoids.Count, 0, FloatingPlanetoidField.MaxPlanetoids);

        _hollowCandidateCapacity = safeHollowCandidates;
        _boulderCandidateCapacity = safeHollowCandidates > 0 ? Math.Clamp(safeHollowCandidates / 4, 256, 4096) : 0;
        int maxCapacity = safeHollowCandidates + (planetoidCount * safePlanetoidCandidates);
        _trees = maxCapacity > 0 ? new RadialTreeInstance[maxCapacity] : Array.Empty<RadialTreeInstance>();
        _boulders = _boulderCandidateCapacity > 0 ? new RadialSurfaceBoulder[_boulderCandidateCapacity] : Array.Empty<RadialSurfaceBoulder>();
        _planetoidTreeCounts = new int[FloatingPlanetoidField.MaxPlanetoids];

        int writeIndex = 0;
        if (safeHollowCandidates > 0)
        {
            writeIndex = PopulateHollowEarthTrees(
                in hollowConfig,
                in planetoids,
                dragonSun,
                safeHollowCandidates,
                _lastFocusDir,
                microTickIndex,
                _trees,
                writeIndex);
        }
        _hollowTreeCount = writeIndex;

        if (_boulderCandidateCapacity > 0)
        {
            _boulderCount = PopulateHollowSurfaceBoulders(
                in hollowConfig,
                in planetoids,
                _boulderCandidateCapacity,
                _lastFocusDir,
                _boulders);
        }

        for (int pIdx = 0; pIdx < planetoidCount; pIdx++)
        {
            int before = writeIndex;
            if (safePlanetoidCandidates > 0)
            {
                writeIndex = PopulatePlanetoidTrees(
                    in hollowConfig,
                    in planetoids,
                    pIdx,
                    dragonSun,
                    safePlanetoidCandidates,
                    microTickIndex,
                    _trees,
                    writeIndex);
            }
            _planetoidTreeCounts[pIdx] = writeIndex - before;
        }

        _count = writeIndex;
    }

    public static RadialFloraField Generate(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        ulong microTickIndex = 0) =>
        new(in hollowConfig, in planetoids, dragonSun, microTickIndex);

    /// <summary>
    /// Returns a zero-copy reference to the tree at <paramref name="index"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly RadialTreeInstance GetTree(int index)
    {
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return ref _trees[index];
    }

    /// <summary>
    /// Returns a zero-copy reference to the procedural surface boulder at <paramref name="index"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly RadialSurfaceBoulder GetBoulder(int index)
    {
        if ((uint)index >= (uint)_boulderCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return ref _boulders[index];
    }

    /// <summary>
    /// Queries all surface boulders within <paramref name="radiusMeters"/> of <paramref name="center"/> into
    /// <paramref name="destination"/>. Allocates 0 bytes.
    /// </summary>
    public int GetBouldersInRadius(Vector3 center, float radiusMeters, Span<RadialSurfaceBoulder> destination) =>
        GetBouldersInRadius(center, radiusMeters, destination, out _);

    /// <summary>
    /// Queries all surface boulders within <paramref name="radiusMeters"/> of <paramref name="center"/> into
    /// <paramref name="destination"/> and reports <paramref name="totalMatchingCount"/>. Allocates 0 bytes.
    /// </summary>
    public int GetBouldersInRadius(
        Vector3 center,
        float radiusMeters,
        Span<RadialSurfaceBoulder> destination,
        out int totalMatchingCount)
    {
        totalMatchingCount = 0;

        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radiusMeters) || radiusMeters < 0.0f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int written = 0;
        int capacity = destination.Length;

        for (int i = 0; i < _boulderCount; i++)
        {
            ref readonly RadialSurfaceBoulder boulder = ref _boulders[i];
            if (Vector3.DistanceSquared(boulder.Position, center) <= radiusSq)
            {
                totalMatchingCount++;
                if (written < capacity)
                {
                    destination[written++] = boulder;
                }
            }
        }

        return written;
    }

    /// <summary>
    /// Counts procedural surface boulders within <paramref name="radiusMeters"/> of <paramref name="center"/>. Allocates 0 bytes.
    /// </summary>
    public int CountBouldersInRadius(Vector3 center, float radiusMeters)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radiusMeters) || radiusMeters < 0.0f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int matches = 0;
        for (int i = 0; i < _boulderCount; i++)
        {
            if (Vector3.DistanceSquared(_boulders[i].Position, center) <= radiusSq)
            {
                matches++;
            }
        }

        return matches;
    }

    /// <summary>
    /// Returns the number of trees spawned on the floating planetoid at <paramref name="planetoidIndex"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetPlanetoidTreeCount(int planetoidIndex)
    {
        if ((uint)planetoidIndex >= (uint)_planetoidTreeCounts.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(planetoidIndex));
        }

        return _planetoidTreeCounts[planetoidIndex];
    }

    /// <summary>
    /// Queries all trees whose <see cref="RadialTreeInstance.RootPosition"/> lies within
    /// <paramref name="radiusMeters"/> of <paramref name="center"/> into <paramref name="destination"/>.
    /// Returns the number of instances written (up to <c>destination.Length</c>). Allocates 0 bytes.
    /// </summary>
    public int GetTreesInRadius(Vector3 center, float radiusMeters, Span<RadialTreeInstance> destination) =>
        GetTreesInRadius(center, radiusMeters, destination, out _);

    /// <summary>
    /// Queries all trees within <paramref name="radiusMeters"/> of <paramref name="center"/> into
    /// <paramref name="destination"/> and reports <paramref name="totalMatchingCount"/>. Allocates 0 bytes.
    /// </summary>
    public int GetTreesInRadius(
        Vector3 center,
        float radiusMeters,
        Span<RadialTreeInstance> destination,
        out int totalMatchingCount)
    {
        totalMatchingCount = 0;

        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radiusMeters) || radiusMeters < 0.0f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int written = 0;
        int capacity = destination.Length;

        for (int i = 0; i < _count; i++)
        {
            ref readonly RadialTreeInstance tree = ref _trees[i];
            if (Vector3.DistanceSquared(tree.RootPosition, center) <= radiusSq)
            {
                totalMatchingCount++;
                if (written < capacity)
                {
                    destination[written++] = tree;
                }
            }
        }

        return written;
    }

    /// <summary>
    /// Counts trees within <paramref name="radiusMeters"/> of <paramref name="center"/> without copying. Allocates 0 bytes.
    /// </summary>
    public int CountTreesInRadius(Vector3 center, float radiusMeters)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radiusMeters) || radiusMeters < 0.0f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int matches = 0;
        for (int i = 0; i < _count; i++)
        {
            if (Vector3.DistanceSquared(_trees[i].RootPosition, center) <= radiusSq)
            {
                matches++;
            }
        }

        return matches;
    }

    /// <summary>
    /// Copies trees matching <paramref name="planetoidIndex"/> (<c>-1</c> for Hollow Earth, <c>0..7</c> for planetoids)
    /// into <paramref name="destination"/>. Returns the count written. Allocates 0 bytes.
    /// </summary>
    public int GetTreesForPlanetoid(int planetoidIndex, Span<RadialTreeInstance> destination)
    {
        int written = 0;
        int capacity = destination.Length;
        for (int i = 0; i < _count; i++)
        {
            ref readonly RadialTreeInstance tree = ref _trees[i];
            if (tree.PlanetoidIndex == planetoidIndex)
            {
                if (written < capacity)
                {
                    destination[written++] = tree;
                }
                else
                {
                    break;
                }
            }
        }

        return written;
    }

    /// <summary>
    /// Finds the nearest tree within <paramref name="maxRadiusMeters"/> of <paramref name="position"/>. Allocates 0 bytes.
    /// </summary>
    public bool TryGetNearestTree(
        Vector3 position,
        float maxRadiusMeters,
        out RadialTreeInstance nearest,
        out float distanceMeters)
    {
        nearest = default;
        distanceMeters = 0.0f;

        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) ||
            !float.IsFinite(maxRadiusMeters) || maxRadiusMeters < 0.0f)
        {
            return false;
        }

        float bestDistSq = maxRadiusMeters * maxRadiusMeters;
        int bestIdx = -1;

        for (int i = 0; i < _count; i++)
        {
            float dSq = Vector3.DistanceSquared(_trees[i].RootPosition, position);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            return false;
        }

        nearest = _trees[bestIdx];
        distanceMeters = MathF.Sqrt(bestDistSq);
        return true;
    }

    /// <summary>
    /// Evaluates bioluminescent canopy thermal updraft strength (<c>0..1</c>) near <paramref name="position"/>
    /// for Sky-Manta soaring stamina recovery and aerial ecology foraging. Allocates 0 bytes.
    /// </summary>
    public float EvaluateCanopyThermalUpdraft(
        Vector3 position,
        float searchRadiusMeters,
        out Vector3 nearestCanopyCenter,
        out float maxBioluminescence01)
    {
        nearestCanopyCenter = position;
        maxBioluminescence01 = 0.0f;

        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) ||
            !float.IsFinite(searchRadiusMeters) || searchRadiusMeters <= 0.0f)
        {
            return 0.0f;
        }

        float radiusSq = searchRadiusMeters * searchRadiusMeters;
        float bestDistSq = radiusSq;
        float accumLift = 0.0f;
        int matchCount = 0;

        for (int i = 0; i < _count; i++)
        {
            ref readonly RadialTreeInstance tree = ref _trees[i];
            Vector3 canopy = tree.CanopyCenter;
            float dSq = Vector3.DistanceSquared(canopy, position);
            if (dSq > radiusSq)
            {
                continue;
            }

            matchCount++;
            float falloff = 1.0f - (MathF.Sqrt(dSq) / searchRadiusMeters);
            float archWeight = tree.Archetype switch
            {
                RadialFloraArchetype.MegafaunaHomeTree => 1.5f,
                RadialFloraArchetype.GiantRedwoodSpire => 1.35f,
                RadialFloraArchetype.VolcanicBasaltVent => 1.45f,
                RadialFloraArchetype.SwampCypress => 1.20f,
                RadialFloraArchetype.Mangrove => 1.15f,
                RadialFloraArchetype.HangingVineTree => 1.25f,
                RadialFloraArchetype.ErdtreeAvatar => 1.85f,
                RadialFloraArchetype.WorldTreeMega => 1.85f,
                _ => 1.0f
            };
            accumLift += falloff * (0.35f + 0.65f * tree.Bioluminescence01) * archWeight;
            if (tree.Bioluminescence01 > maxBioluminescence01)
            {
                maxBioluminescence01 = tree.Bioluminescence01;
            }
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                nearestCanopyCenter = canopy;
            }
        }

        if (matchCount == 0)
        {
            return 0.0f;
        }

        return Math.Clamp(accumLift * 0.45f, 0.0f, 1.0f);
    }

    /// <summary>
    /// Finds a sunlit flora-basin waterfall lip on <paramref name="planetoidIndex"/> oriented radially
    /// toward the outer Hollow Earth shell so water spills cleanly off the planetoid rim. Allocates 0 bytes.
    /// </summary>
    public bool TryFindPlanetoidWaterfallOasis(
        int planetoidIndex,
        Vector3 planetoidCenter,
        Vector3 hollowCenter,
        out Vector3 sourcePos,
        out Vector3 outwardDir)
    {
        sourcePos = Vector3.Zero;
        outwardDir = Vector3.UnitY;

        if (planetoidIndex < 0)
        {
            return false;
        }

        Vector3 shellOutwardBias = planetoidCenter - hollowCenter;
        float biasLenSq = shellOutwardBias.LengthSquared();
        Vector3 biasDir = biasLenSq > 1e-6f ? shellOutwardBias / MathF.Sqrt(biasLenSq) : -Vector3.UnitY;

        float bestScore = float.NegativeInfinity;
        int bestIdx = -1;

        for (int i = 0; i < _count; i++)
        {
            ref readonly RadialTreeInstance tree = ref _trees[i];
            if (tree.PlanetoidIndex != planetoidIndex)
            {
                continue;
            }

            Vector3 rel = tree.RootPosition - planetoidCenter;
            float rLenSq = rel.LengthSquared();
            if (rLenSq < 1e-6f)
            {
                continue;
            }

            Vector3 radialDir = rel / MathF.Sqrt(rLenSq);
            float score = Vector3.Dot(radialDir, biasDir) + (tree.Bioluminescence01 * 0.35f);
            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            return false;
        }

        ref readonly RadialTreeInstance chosen = ref _trees[bestIdx];
        Vector3 chosenRel = chosen.RootPosition - planetoidCenter;
        outwardDir = chosenRel.LengthSquared() > 1e-6f
            ? Vector3.Normalize(chosenRel)
            : biasDir;
        sourcePos = chosen.RootPosition + (outwardDir * 0.85f);
        return true;
    }

    /// <summary>
    /// Re-centers the Hollow Earth local-horizon flora patch around <paramref name="focusDirection"/> for
    /// large-scale spheres (<c>InnerRadius >= 1500m</c>, e.g. 10km/20km) while preserving all planetoid trees.
    /// Allocates 0 bytes.
    /// </summary>
    public bool RecenterHollowTreesAround(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        Vector3 focusDirection,
        float minArcMoveMeters = 140.0f,
        ulong microTickIndex = 0)
    {
        if (hollowConfig.InnerRadius < 1500.0f || _hollowCandidateCapacity <= 0)
        {
            return false;
        }

        float lenSq = focusDirection.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? focusDirection / MathF.Sqrt(lenSq) : -Vector3.UnitY;
        float arcDist = Vector3.Distance(dir, _lastFocusDir) * hollowConfig.InnerRadius;
        if (arcDist < minArcMoveMeters)
        {
            return false;
        }

        _lastFocusDir = dir;
        int planetoidTotal = _count - _hollowTreeCount;
        int tailStart = _trees.Length - planetoidTotal;
        if (planetoidTotal > 0)
        {
            Array.Copy(_trees, _hollowTreeCount, _trees, tailStart, planetoidTotal);
        }

        int newHollowCount = PopulateHollowEarthTrees(
            in hollowConfig,
            in planetoids,
            dragonSun,
            _hollowCandidateCapacity,
            dir,
            microTickIndex,
            _trees,
            0);

        if (planetoidTotal > 0)
        {
            Array.Copy(_trees, tailStart, _trees, newHollowCount, planetoidTotal);
        }

        _hollowTreeCount = newHollowCount;
        _count = newHollowCount + planetoidTotal;

        if (_boulderCandidateCapacity > 0)
        {
            _boulderCount = PopulateHollowSurfaceBoulders(
                in hollowConfig,
                in planetoids,
                _boulderCandidateCapacity,
                dir,
                _boulders);
        }

        return true;
    }

    private static int PopulateHollowEarthTrees(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        int candidateCount,
        Vector3 focusDirection,
        ulong microTickIndex,
        RadialTreeInstance[] destination,
        int writeIndex)
    {
        ulong floraSeed = HollowEarthSeedMirror.DeriveSubSeed(hollowConfig.Seed, "hollow_radial_flora"u8);
        bool isLargeWorld = hollowConfig.InnerRadius >= 1500.0f;
        int globalCount = isLargeWorld ? Math.Min(512, candidateCount / 4) : candidateCount;
        int localBudget = isLargeWorld ? Math.Max(0, candidateCount - globalCount) : 0;
        float angularCell = MathF.Sqrt((4.0f * MathF.PI) / MathF.Max(1, globalCount));
        float maxJitterAngle = angularCell * 0.28f;
        bool isOverworld = hollowConfig.InnerRadius >= 100.0f;
        float waterTableRadius = hollowConfig.InnerRadius + 0.25f;
        float heightScale = isOverworld ? 1.0f : Math.Clamp(hollowConfig.InnerRadius / 48.0f, 0.55f, 0.90f);

        if (isLargeWorld && localBudget > 0)
        {
            Vector3 unitFocus = IsFiniteUnitCandidate(focusDirection)
                ? Vector3.Normalize(focusDirection)
                : -Vector3.UnitY;

            int tier1Cap = Math.Min(localBudget, Math.Max(1, (localBudget * 11) / 16));

            // Tier 1: Inner Lush Jungle & Undergrowth Ring (0..320m) sampled radially outward via Fibonacci spiral.
            writeIndex = PopulateLargeWorldRing(
                in hollowConfig,
                in planetoids,
                dragonSun,
                floraSeed,
                unitFocus,
                waterTableRadius,
                isOverworld,
                heightScale,
                microTickIndex,
                cellMeters: LargeWorldInnerCellMeters,
                minArcMeters: 0.0f,
                maxArcMeters: LargeWorldInnerRingRadiusMeters,
                skipGroundFlora: false,
                tierSalt: 0UL,
                maxWriteIndex: tier1Cap,
                destination,
                writeIndex);

            // Tier 2: Outer 2 km Canopy & Spire Ring (320m..2000m) sampled radially outward via Fibonacci spiral.
            writeIndex = PopulateLargeWorldRing(
                in hollowConfig,
                in planetoids,
                dragonSun,
                floraSeed,
                unitFocus,
                waterTableRadius,
                isOverworld,
                heightScale,
                microTickIndex,
                cellMeters: LargeWorldOuterCellMeters,
                minArcMeters: LargeWorldInnerRingRadiusMeters,
                maxArcMeters: LargeWorldOuterRingRadiusMeters,
                skipGroundFlora: true,
                tierSalt: 0x94D049BB133111EBUL,
                maxWriteIndex: localBudget,
                destination,
                writeIndex);
        }

        for (int i = 0; i < globalCount && writeIndex < candidateCount && writeIndex < destination.Length; i++)
        {
            ulong h0 = HollowEarthSeedMirror.SplitMix64(floraSeed ^ ((ulong)i * 0x9E3779B97F4A7C15UL));
            ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);

            Vector3 dir = SampleJitteredFibonacciDirection(i, globalCount, maxJitterAngle, h0);
            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir);
            if (isOverworld && localInnerR > waterTableRadius)
            {
                continue;
            }

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, dir);
            bool isGlobalWorldTreeSlot =
                isOverworld &&
                (i % 17 == 0) &&
                micro.Fertility01 >= 0.50f &&
                micro.Slope01 <= 0.45f &&
                (micro.Biome == HollowBiomeKind.EmeraldJungle ||
                 micro.Biome == HollowBiomeKind.RedwoodHighlands ||
                 micro.Biome == HollowBiomeKind.AmethystCrystalGrove);

            float density01 = EvaluateOrganicTendrilDensity01(
                in micro,
                in hollowConfig,
                dir,
                floraSeed,
                isOverworld,
                out float growthScale,
                out float canopyScale);

            if (!isGlobalWorldTreeSlot && UnitFloat(h0) > density01)
            {
                continue;
            }

            ulong h2 = HollowEarthSeedMirror.SplitMix64(h1 ^ 0xA24BAED4963EE407UL);
            RadialFloraArchetype archetype;
            float heightMeters;
            float canopyRadius;
            float trunkRadius;
            float bio01;
            float vineDensity01;
            float vineLengthMeters;

            if (isGlobalWorldTreeSlot)
            {
                SelectMegaWorldTreeProfile(
                    micro.Biome,
                    heightScale,
                    micro.Moisture01,
                    h1,
                    h2,
                    out archetype,
                    out heightMeters,
                    out canopyRadius,
                    out trunkRadius,
                    out bio01,
                    out vineDensity01,
                    out vineLengthMeters);
            }
            else
            {
                SelectBiomeFloraProfile(
                    micro.Biome,
                    isOverworld,
                    heightScale * growthScale,
                    micro.Fertility01,
                    micro.Moisture01,
                    micro.Shelter01,
                    micro.Slope01,
                    h1,
                    h2,
                    out archetype,
                    out heightMeters,
                    out canopyRadius,
                    out trunkRadius,
                    out bio01,
                    out vineDensity01,
                    out vineLengthMeters);
            }
            canopyRadius *= canopyScale;

            if (TryBuildHollowTreeInstance(
                in hollowConfig,
                in planetoids,
                dragonSun,
                dir,
                localInnerR,
                micro.Biome,
                archetype,
                heightMeters,
                canopyRadius,
                trunkRadius,
                bio01,
                vineDensity01,
                vineLengthMeters,
                allowGrazingCliff: false,
                skipCardinalClearance: false,
                microTickIndex,
                h0,
                h2,
                out RadialTreeInstance tree))
            {
                destination[writeIndex++] = tree;
            }
        }

        return writeIndex;
    }

    private static int PopulateLargeWorldRing(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        ulong floraSeed,
        Vector3 focusDirection,
        float waterTableRadius,
        bool isOverworld,
        float heightScale,
        ulong microTickIndex,
        float cellMeters,
        float minArcMeters,
        float maxArcMeters,
        bool skipGroundFlora,
        ulong tierSalt,
        int maxWriteIndex,
        RadialTreeInstance[] destination,
        int writeIndex)
    {
        int writeCap = Math.Min(maxWriteIndex, destination.Length);
        if (writeIndex >= writeCap || maxArcMeters <= minArcMeters)
        {
            return writeIndex;
        }

        float r = hollowConfig.InnerRadius;
        float minArcSq = minArcMeters * minArcMeters;
        float maxArcSq = maxArcMeters * maxArcMeters;
        float annulusArea = MathF.PI * (maxArcSq - minArcSq);
        int candidateCount = Math.Max(1, (int)MathF.Ceiling(annulusArea / (cellMeters * cellMeters)));
        float radialBandSpan = maxArcMeters - minArcMeters;

        BuildPoleSafeTangentBasis(focusDirection, out Vector3 tangentU, out Vector3 tangentV);

        for (int i = 0; i < candidateCount && writeIndex < writeCap; i++)
        {
            ulong h0 = HollowEarthSeedMirror.SplitMix64(floraSeed ^ tierSalt ^ ((ulong)i * 0xBF58476D1CE4E5B9UL));
            ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);

            // Radial-outward Fibonacci-spiral blue-noise sampling centered on focusDirection:
            // equal-area radial progression + golden-angle azimuth + bounded blue-noise jitter.
            float frac = (i + 0.5f) / candidateCount;
            float baseArc = MathF.Sqrt(minArcSq + (frac * (maxArcSq - minArcSq)));
            float radialJitter = (UnitFloat(h0 >> 16) - 0.5f) * cellMeters * 0.72f;
            float arcMeters = Math.Clamp(baseArc + radialJitter, minArcMeters, maxArcMeters);
            float azim = (i * GoldenAngle) + ((UnitFloat(h0 >> 32) - 0.5f) * 0.24f);

            float angularDist = Math.Clamp(arcMeters / r, 0.0f, MathF.PI - 0.01f);
            Vector3 tangentDir = (tangentU * MathF.Cos(azim)) + (tangentV * MathF.Sin(azim));
            Vector3 dir = Vector3.Normalize((focusDirection * MathF.Cos(angularDist)) + (tangentDir * MathF.Sin(angularDist)));

            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir);
            if (isOverworld && localInnerR > waterTableRadius)
            {
                continue;
            }

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, dir);
            float density01 = EvaluateOrganicTendrilDensity01(
                in micro,
                in hollowConfig,
                dir,
                floraSeed,
                isOverworld,
                out float growthScale,
                out float canopyScale);

            // Soft organic feathering near the outer rim of the 2 km horizon ring so edges never look sharp.
            if (radialBandSpan > 1.0f && skipGroundFlora)
            {
                float rim01 = Math.Clamp((arcMeters - minArcMeters) / radialBandSpan, 0.0f, 1.0f);
                if (rim01 > 0.78f)
                {
                    density01 *= Math.Clamp(1.0f - ((rim01 - 0.78f) / 0.22f) * 0.65f, 0.25f, 1.0f);
                }
            }

            if (UnitFloat(h0) > density01)
            {
                continue;
            }

            HollowBiomeKind treeBiome = micro.Biome;
            ulong h2 = HollowEarthSeedMirror.SplitMix64(h1 ^ 0xA24BAED4963EE407UL);
            SelectBiomeFloraProfile(
                treeBiome,
                isOverworld,
                heightScale * growthScale,
                micro.Fertility01,
                micro.Moisture01,
                micro.Shelter01,
                micro.Slope01,
                h1,
                h2,
                out RadialFloraArchetype archetype,
                out float heightMeters,
                out float canopyRadius,
                out float trunkRadius,
                out float bio01,
                out float vineDensity01,
                out float vineLengthMeters);
            canopyRadius *= canopyScale;

            if (skipGroundFlora &&
                (archetype == RadialFloraArchetype.TropicalFernCluster ||
                 archetype == RadialFloraArchetype.BioluminescentMushroom))
            {
                continue;
            }

            bool allowGrazingCliff =
                treeBiome == HollowBiomeKind.VolcanicBasalt ||
                treeBiome == HollowBiomeKind.AmethystCrystalGrove ||
                (archetype == RadialFloraArchetype.TropicalFernCluster && micro.Shelter01 > 0.45f);

            if (TryBuildHollowTreeInstance(
                in hollowConfig,
                in planetoids,
                dragonSun,
                dir,
                localInnerR,
                treeBiome,
                archetype,
                heightMeters,
                canopyRadius,
                trunkRadius,
                bio01,
                vineDensity01,
                vineLengthMeters,
                allowGrazingCliff,
                skipCardinalClearance: true,
                microTickIndex,
                h0,
                h2,
                out RadialTreeInstance tree))
            {
                destination[writeIndex++] = tree;
            }

            // Boost multi-tiered undergrowth (big tree-ferns + small ground ferns/shrubs) in humid groves,
            // canyon floors, and sheltered slopes whenever inner-ring budget allows.
            if (!skipGroundFlora && writeIndex < writeCap &&
                (micro.Shelter01 >= 0.40f || micro.Moisture01 >= 0.50f || micro.Fertility01 >= 0.56f))
            {
                ulong hUnder = HollowEarthSeedMirror.SplitMix64(h2 ^ 0xD6E8FEB86659FD93UL);
                float underChance = Math.Clamp(
                    0.28f + (micro.Shelter01 * 0.36f) + (micro.Moisture01 * 0.24f) - (micro.Slope01 * 0.22f),
                    0.12f,
                    0.82f);
                if (UnitFloat(hUnder) <= underChance)
                {
                    float subAzim = UnitFloat(hUnder >> 16) * TwoPi;
                    float subOffsetAng = (1.6f + (UnitFloat(hUnder >> 32) * 2.6f)) / r;
                    Vector3 subTang = (tangentU * MathF.Cos(subAzim)) + (tangentV * MathF.Sin(subAzim));
                    Vector3 subDir = Vector3.Normalize(dir + (subTang * subOffsetAng));
                    float subInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, subDir);
                    if (!isOverworld || subInnerR <= waterTableRadius)
                    {
                        HollowTerrainMicroclimate subMicro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, subDir);
                        SelectFernProfile(
                            heightScale * (0.85f + (subMicro.Fertility01 * 0.35f)),
                            subMicro.Moisture01,
                            subMicro.Shelter01,
                            hUnder,
                            h1,
                            out float fernHeight,
                            out float fernCanopy,
                            out float fernTrunk,
                            out float fernBio);
                        if (TryBuildHollowTreeInstance(
                            in hollowConfig,
                            in planetoids,
                            dragonSun,
                            subDir,
                            subInnerR,
                            subMicro.Biome,
                            RadialFloraArchetype.TropicalFernCluster,
                            fernHeight,
                            fernCanopy,
                            fernTrunk,
                            fernBio,
                            vineDensity01: 0.0f,
                            vineLengthMeters: 0.0f,
                            allowGrazingCliff: subMicro.Shelter01 > 0.40f,
                            skipCardinalClearance: true,
                            microTickIndex,
                            hUnder,
                            h2,
                            out RadialTreeInstance fernTree))
                        {
                            destination[writeIndex++] = fernTree;
                        }
                    }
                }
            }
        }

        return writeIndex;
    }

    private static bool TryBuildHollowTreeInstance(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        DragonSunLighting dragonSun,
        Vector3 dir,
        float localInnerR,
        HollowBiomeKind treeBiome,
        RadialFloraArchetype archetype,
        float heightMeters,
        float canopyRadius,
        float trunkRadius,
        float bio01,
        float vineDensity01,
        float vineLengthMeters,
        bool allowGrazingCliff,
        bool skipCardinalClearance,
        ulong microTickIndex,
        ulong h0,
        ulong h2,
        out RadialTreeInstance tree)
    {
        tree = default;

        float lo = MathF.Max(1.0f, localInnerR - 0.55f);
        float hi = localInnerR + 0.55f;
        if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * lo), in hollowConfig) <= 0.01f ||
            HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * hi), in hollowConfig) >= -0.01f)
        {
            return false;
        }

        for (int iter = 0; iter < 8; iter++)
        {
            float mid = 0.5f * (lo + hi);
            if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * mid), in hollowConfig) >= 0.0f)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        Vector3 rootPos = hollowConfig.SphereCenter + (dir * (0.5f * (lo + hi)));
        Vector3 surfaceNormal = HollowSphereGenerator.EvaluateSdfNormal(rootPos, in hollowConfig);
        if (Vector3.Dot(surfaceNormal, -dir) <= 0.1f)
        {
            return false;
        }

        RadialSurfaceClassification sunClass = dragonSun.EvaluateSurface(rootPos, surfaceNormal, microTickIndex).Classification;
        if (sunClass != RadialSurfaceClassification.SunlitSlope &&
            !(allowGrazingCliff && sunClass == RadialSurfaceClassification.GrazingCliff))
        {
            return false;
        }

        planetoids.EvaluateGravity(rootPos, out Vector3 gDir, out _, out int domPlanetoid);
        if (domPlanetoid != -1 || !IsFiniteUnitCandidate(gDir))
        {
            return false;
        }

        Vector3 upDir = Vector3.Normalize(-gDir);
        float slopeDot = Math.Clamp(Vector3.Dot(surfaceNormal, upDir), 0.10f, 1.0f);
        float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / slopeDot;
        float slopeSink = Math.Clamp((trunkRadius * slopeTan) + 0.12f, 0.12f, 1.80f);

        Vector3 soilProbe = rootPos + (gDir * 0.55f);
        Voxel soilVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
            in hollowConfig,
            (int)MathF.Floor(soilProbe.X),
            (int)MathF.Floor(soilProbe.Y),
            (int)MathF.Floor(soilProbe.Z),
            out _,
            out _);
        if (!IsPlantableForBiome(soilVoxel.Material, treeBiome))
        {
            return false;
        }

        if (HollowSphereGenerator.EvaluateSdf(rootPos - (upDir * (0.35f + slopeSink)), in hollowConfig) >= -0.04f)
        {
            return false;
        }

        float footprintR = Math.Clamp(trunkRadius * 1.15f, 0.35f, 1.85f);
        if (!allowGrazingCliff && footprintR > 0.35f)
        {
            BuildPoleSafeTangentBasis(upDir, out Vector3 tanU, out Vector3 tanV);
            for (int p = 0; p < 4; p++)
            {
                Vector3 radialStep = (p switch
                {
                    0 => tanU,
                    1 => -tanU,
                    2 => tanV,
                    _ => -tanV
                }) * footprintR;
                float slopeDrop = -Vector3.Dot(radialStep, surfaceNormal) / slopeDot;
                Vector3 footProbe = rootPos + radialStep + (upDir * (slopeDrop - 0.45f));
                if (HollowSphereGenerator.EvaluateSdf(footProbe, in hollowConfig) >= -0.02f)
                {
                    return false;
                }
            }
        }

        if (HollowSphereGenerator.EvaluateSdf(rootPos + (upDir * MathF.Min(heightMeters, 4.0f)), in hollowConfig) <= 0.15f)
        {
            return false;
        }

        if (heightMeters >= 40.0f)
        {
            float midProbe = heightMeters * 0.48f;
            float crownProbe = heightMeters * 0.88f;
            if (HollowSphereGenerator.EvaluateSdf(rootPos + (upDir * midProbe), in hollowConfig) <= 1.5f ||
                HollowSphereGenerator.EvaluateSdf(rootPos + (upDir * crownProbe), in hollowConfig) <= 1.5f)
            {
                return false;
            }
        }

        Vector3 aboveProbe = rootPos + (upDir * 0.5f);
        Voxel aboveVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
            in hollowConfig,
            (int)MathF.Floor(aboveProbe.X),
            (int)MathF.Floor(aboveProbe.Y),
            (int)MathF.Floor(aboveProbe.Z),
            out _,
            out _);
        if (aboveVoxel.Material == MaterialId.LiquidWater)
        {
            return false;
        }

        if (skipCardinalClearance && (MathF.Abs(dir.Y) > 0.996f || dir.X > 0.996f))
        {
            float arcToCardinal = MathF.Min(
                MathF.Min(Vector3.Distance(dir, -Vector3.UnitY), Vector3.Distance(dir, Vector3.UnitY)),
                Vector3.Distance(dir, Vector3.UnitX)) * hollowConfig.InnerRadius;
            float minClearance = heightMeters >= 40.0f ? 24.0f : 16.0f;
            if (arcToCardinal < minClearance)
            {
                return false;
            }
        }

        float hueRand = UnitFloat(h2 >> 32);
        float colorHue = archetype switch
        {
            RadialFloraArchetype.ErdtreeAvatar => 0.10f + (hueRand * 0.06f), // luminous golden-amber
            RadialFloraArchetype.WorldTreeMega => 0.46f + (hueRand * 0.08f), // bioluminescent-teal
            RadialFloraArchetype.SwampCypress or
            RadialFloraArchetype.Mangrove or
            RadialFloraArchetype.HangingVineTree => treeBiome == HollowBiomeKind.AmethystCrystalGrove
                ? 0.52f + (hueRand * 0.16f)
                : 0.24f + (hueRand * 0.15f),
            _ => treeBiome switch
            {
                HollowBiomeKind.EmeraldJungle => 0.15f + (hueRand * 0.18f),
                HollowBiomeKind.RedwoodHighlands => 0.25f + (hueRand * 0.15f),
                HollowBiomeKind.AlpinePeaks => 0.35f + (hueRand * 0.12f),
                HollowBiomeKind.SunlitMesa => 0.08f + (hueRand * 0.10f),
                HollowBiomeKind.VolcanicBasalt => 0.02f + (hueRand * 0.06f),
                HollowBiomeKind.AmethystCrystalGrove => 0.78f + (hueRand * 0.16f),
                _ => 0.20f + (hueRand * 0.20f)
            }
        };
        float clampedBio = archetype is RadialFloraArchetype.ErdtreeAvatar or RadialFloraArchetype.WorldTreeMega
            ? Math.Clamp(bio01, 0.78f, 0.98f)
            : (archetype is RadialFloraArchetype.SwampCypress or RadialFloraArchetype.Mangrove or RadialFloraArchetype.HangingVineTree
                ? Math.Clamp(bio01 * 0.80f, 0.20f, 0.88f)
                : Math.Clamp(bio01 * 0.75f, 0.15f, 0.85f));
        Vector3 forwardDir = ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi);

        tree = new RadialTreeInstance(
            rootPosition: rootPos,
            upDirection: upDir,
            forwardDirection: forwardDir,
            heightMeters: heightMeters,
            canopyRadiusMeters: canopyRadius,
            trunkRadiusMeters: trunkRadius,
            planetoidIndex: -1,
            isSmoothOrganic: true,
            archetype: archetype,
            colorHue01: colorHue,
            bioluminescence01: clampedBio,
            vineDensity01: Math.Clamp(vineDensity01, 0.0f, 1.0f),
            vineLengthMeters: MathF.Max(0.0f, vineLengthMeters));
        return true;
    }

    private static int PopulateHollowSurfaceBoulders(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        int candidateCapacity,
        Vector3 focusDirection,
        RadialSurfaceBoulder[] destination)
    {
        int writeCap = Math.Min(candidateCapacity, destination.Length);
        if (writeCap <= 0)
        {
            return 0;
        }

        ulong boulderSeed = HollowEarthSeedMirror.DeriveSubSeed(hollowConfig.Seed, "hollow_surface_boulders"u8);
        bool isLargeWorld = hollowConfig.InnerRadius >= 1500.0f;
        bool isOverworld = hollowConfig.InnerRadius >= 100.0f;
        float waterTableRadius = hollowConfig.InnerRadius + 0.5f;
        float r = hollowConfig.InnerRadius;

        Vector3 unitFocus = IsFiniteUnitCandidate(focusDirection)
            ? Vector3.Normalize(focusDirection)
            : -Vector3.UnitY;
        BuildPoleSafeTangentBasis(unitFocus, out Vector3 tangentU, out Vector3 tangentV);

        int spiralSlots = isLargeWorld
            ? Math.Max(1, (int)MathF.Ceiling((MathF.PI * LargeWorldBoulderRingRadiusMeters * LargeWorldBoulderRingRadiusMeters) / (LargeWorldBoulderCellMeters * LargeWorldBoulderCellMeters)))
            : writeCap;

        int writeIndex = 0;
        float angularCell = MathF.Sqrt((4.0f * MathF.PI) / Math.Max(1, spiralSlots));
        float maxJitterAngle = angularCell * 0.28f;

        for (int i = 0; i < spiralSlots && writeIndex < writeCap; i++)
        {
            ulong h0 = HollowEarthSeedMirror.SplitMix64(boulderSeed ^ ((ulong)i * 0x9E3779B97F4A7C15UL));
            ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);

            Vector3 dir;
            if (isLargeWorld)
            {
                float frac = (i + 0.5f) / spiralSlots;
                float arcMeters = Math.Clamp(
                    (MathF.Sqrt(frac) * LargeWorldBoulderRingRadiusMeters) + ((UnitFloat(h0 >> 16) - 0.5f) * LargeWorldBoulderCellMeters * 0.72f),
                    0.0f,
                    LargeWorldBoulderRingRadiusMeters);
                float azim = (i * GoldenAngle) + ((UnitFloat(h0 >> 32) - 0.5f) * 0.28f);
                float ang = Math.Clamp(arcMeters / r, 0.0f, MathF.PI - 0.01f);
                Vector3 tang = (tangentU * MathF.Cos(azim)) + (tangentV * MathF.Sin(azim));
                dir = Vector3.Normalize((unitFocus * MathF.Cos(ang)) + (tang * MathF.Sin(ang)));
            }
            else
            {
                dir = SampleJitteredFibonacciDirection(i, spiralSlots, maxJitterAngle, h0);
            }

            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir);
            if (isOverworld && localInnerR > waterTableRadius)
            {
                continue;
            }

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, dir);
            float cragSignal = isOverworld
                ? MathF.Max(0.0f, DeterministicNoise3D.Noise3D(boulderSeed ^ 0x517CC1B727220A95UL, dir.X * (r * 0.014f), dir.Y * (r * 0.014f), dir.Z * (r * 0.014f)))
                : 0.2f;

            // Talus aprons, steep slopes, and rocky karst/alpine crags generate rich boulder scatter;
            // flat lush meadows receive occasional subtle fieldstones.
            float rockDrive =
                (micro.Talus01 * 0.55f) +
                (micro.Slope01 * 0.38f) +
                (cragSignal * 0.26f) +
                (micro.Shelter01 * micro.Slope01 * 0.22f);
            float spawnChance = isOverworld
                ? Math.Clamp(0.06f + (rockDrive * 0.78f), 0.06f, 0.88f)
                : 0.32f;

            if (UnitFloat(h0) > spawnChance)
            {
                continue;
            }

            float lo = MathF.Max(1.0f, localInnerR - 0.55f);
            float hi = localInnerR + 0.55f;
            if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * lo), in hollowConfig) <= 0.01f ||
                HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * hi), in hollowConfig) >= -0.01f)
            {
                continue;
            }

            for (int iter = 0; iter < 8; iter++)
            {
                float mid = 0.5f * (lo + hi);
                if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * mid), in hollowConfig) >= 0.0f)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            Vector3 surfacePos = hollowConfig.SphereCenter + (dir * (0.5f * (lo + hi)));
            Vector3 surfaceNormal = HollowSphereGenerator.EvaluateSdfNormal(surfacePos, in hollowConfig);
            if (Vector3.Dot(surfaceNormal, -dir) <= 0.05f)
            {
                continue;
            }

            planetoids.EvaluateGravity(surfacePos, out Vector3 gDir, out _, out int domPlanetoid);
            if (domPlanetoid != -1 || !IsFiniteUnitCandidate(gDir))
            {
                continue;
            }

            Vector3 upDir = Vector3.Normalize(-gDir);
            Vector3 rockProbe = surfacePos + (gDir * 0.55f);
            Voxel groundVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
                in hollowConfig,
                (int)MathF.Floor(rockProbe.X),
                (int)MathF.Floor(rockProbe.Y),
                (int)MathF.Floor(rockProbe.Z),
                out _,
                out _);
            if (groundVoxel.Material == MaterialId.None || groundVoxel.Material == MaterialId.LiquidWater)
            {
                continue;
            }

            bool isCluster = micro.Talus01 >= 0.35f || micro.Slope01 >= 0.38f;
            float sizeTier = UnitFloat(h1);
            float baseScale = isCluster && sizeTier > 0.62f
                ? 2.2f + (UnitFloat(h1 >> 16) * 2.8f) // massive cliff-base talus megaboulder
                : (sizeTier > 0.32f
                    ? 1.0f + (UnitFloat(h1 >> 16) * 1.45f) // medium hillside boulder
                    : 0.42f + (UnitFloat(h1 >> 16) * 0.62f)); // scree cobble
            if (!isOverworld)
            {
                baseScale *= Math.Clamp(hollowConfig.InnerRadius / 48.0f, 0.55f, 0.90f);
            }

            Vector3 scaleMeters = new(
                baseScale * (0.85f + (UnitFloat(h1 >> 24) * 0.45f)),
                baseScale * (0.62f + (UnitFloat(h1 >> 32) * 0.48f)),
                baseScale * (0.82f + (UnitFloat(h1 >> 40) * 0.45f)));

            MaterialId boulderMat = SelectBoulderMaterial(micro.Province, micro.Biome, h1);
            Vector3 fwd = ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi);
            float embed = scaleMeters.Y * 0.28f;

            destination[writeIndex++] = new RadialSurfaceBoulder(
                position: surfacePos,
                upDirection: upDir,
                forwardDirection: fwd,
                scaleMeters: scaleMeters,
                material: boulderMat,
                province: micro.Province,
                embedDepthMeters: embed,
                isClusterRock: isCluster);
        }

        return writeIndex;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectBoulderMaterial(HollowGeologicalProvince province, HollowBiomeKind biome, ulong hash)
    {
        float roll = UnitFloat(hash >> 48);
        if (biome == HollowBiomeKind.VolcanicBasalt)
        {
            if (roll > 0.78f) return MaterialId.RockObsidian;
            if (roll > 0.40f) return MaterialId.RockBasalt;
            return roll > 0.20f ? MaterialId.RockAndesite : MaterialId.RockDacite;
        }

        return province switch
        {
            HollowGeologicalProvince.SedimentaryEvaporiteBasin =>
                roll > 0.68f ? MaterialId.RockSandstone :
                (roll > 0.36f ? MaterialId.RockLimestone :
                (roll > 0.16f ? MaterialId.RockShale : MaterialId.RockDolomite)),

            HollowGeologicalProvince.KarstEscarpment =>
                roll > 0.58f ? MaterialId.RockLimestone :
                (roll > 0.30f ? MaterialId.RockDolomite :
                (roll > 0.14f ? MaterialId.RockChert : MaterialId.RockMarble)),

            HollowGeologicalProvince.VolcanicIgneousBelt =>
                roll > 0.62f ? MaterialId.RockBasalt :
                (roll > 0.34f ? MaterialId.RockAndesite :
                (roll > 0.14f ? MaterialId.RockRhyolite : MaterialId.RockObsidian)),

            _ => // PlutonicAlpineMassif
                roll > 0.55f ? MaterialId.RockGranite :
                (roll > 0.28f ? MaterialId.RockDiorite :
                (roll > 0.12f ? MaterialId.RockGneiss : MaterialId.RockQuartzite))
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateOrganicTendrilDensity01(
        in HollowTerrainMicroclimate micro,
        in HollowSphereConfig hollowConfig,
        Vector3 dir,
        ulong floraSeed,
        bool isOverworld,
        out float growthScale,
        out float canopyScale)
    {
        float baseDensity = EvaluateForestStandDensity01(in micro, isOverworld, out growthScale, out canopyScale);
        if (!isOverworld)
        {
            return baseDensity;
        }

        // Domain-warped organic forest-stand tendrils: crawl into meadows & canyon mouths smoothly.
        float coordScale = hollowConfig.InnerRadius * 0.011f;
        float px = dir.X * coordScale;
        float py = dir.Y * coordScale;
        float pz = dir.Z * coordScale;
        float wx = DeterministicNoise3D.Noise3D(floraSeed ^ 0x3C6EF372FE94F82AUL, px, py, pz) * 1.45f;
        float wz = DeterministicNoise3D.Noise3D(floraSeed ^ 0xBB67AE8584CAA73BUL, px + 7.3f, py - 4.1f, pz + 2.9f) * 1.45f;
        float ridge = DeterministicNoise3D.Noise3D(floraSeed ^ 0x6A09E667F3BCC909UL, px + wx, py + 1.9f, pz + wz);
        float tendril01 = Math.Clamp(1.0f - MathF.Abs(ridge) * 1.35f, 0.0f, 1.0f);

        // Sheltered canyon floors and humid zones get boosted undergrowth cover even on moderate slopes.
        float shelterLift = (micro.Shelter01 * 0.16f) + (micro.Moisture01 * 0.10f);
        float modulated = (baseDensity * 0.78f) + (tendril01 * 0.24f) + (shelterLift * 0.40f);
        return Math.Clamp(modulated, 0.04f, 0.97f);
    }

    private static int PopulatePlanetoidTrees(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        int planetoidIndex,
        DragonSunLighting dragonSun,
        int candidateCount,
        ulong microTickIndex,
        RadialTreeInstance[] destination,
        int writeIndex)
    {
        FloatingPlanetoidEntry planet = planetoids.GetEntry(planetoidIndex);
        ulong floraSeed = HollowEarthSeedMirror.DeriveSubSeed(
            planet.Config.Seed ^ ((ulong)(planetoidIndex + 1) * 0xBF58476D1CE4E5B9UL),
            "planetoid_radial_flora"u8);

        float angularCell = MathF.Sqrt((4.0f * MathF.PI) / MathF.Max(1, candidateCount));
        float maxJitterAngle = angularCell * 0.28f;
        float heightScale = Math.Clamp(planet.Radius / 34.0f, 0.70f, 1.10f);

        for (int i = 0; i < candidateCount && writeIndex < destination.Length; i++)
        {
            ulong h0 = HollowEarthSeedMirror.SplitMix64(floraSeed ^ ((ulong)i * 0x9E3779B97F4A7C15UL));
            ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);

            if (UnitFloat(h0) > 0.72f)
            {
                continue;
            }

            Vector3 dir = SampleJitteredFibonacciDirection(i, candidateCount, maxJitterAngle, h0);
            float localSurfR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, dir);

            // Bracket and bisect exact EvaluateSdf == 0 outer planetoid surface.
            float lo = MathF.Max(1.0f, localSurfR - 0.55f); // solid interior (< 0)
            float hi = localSurfR + 0.55f;                  // cavity air (> 0)
            Vector3 loQuery = ResolvePlanetoidQueryPos(planet.Center + (dir * lo), in planet);
            Vector3 hiQuery = ResolvePlanetoidQueryPos(planet.Center + (dir * hi), in planet);
            if (PlanetoidGenerator.EvaluateSdf(loQuery, in planet.Config) >= -0.01f ||
                PlanetoidGenerator.EvaluateSdf(hiQuery, in planet.Config) <= 0.01f)
            {
                continue;
            }

            for (int iter = 0; iter < 8; iter++)
            {
                float mid = 0.5f * (lo + hi);
                Vector3 midQuery = ResolvePlanetoidQueryPos(planet.Center + (dir * mid), in planet);
                if (PlanetoidGenerator.EvaluateSdf(midQuery, in planet.Config) <= 0.0f)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            float exactR = 0.5f * (lo + hi);
            Vector3 rootPos = planet.Center + (dir * exactR);

            // Guard against a planetoid overlapping Hollow Earth crust (must remain inside open cavity).
            if (HollowSphereGenerator.EvaluateSdf(rootPos, in hollowConfig) <= 1.0f)
            {
                continue;
            }

            Vector3 rootQuery = ResolvePlanetoidQueryPos(rootPos, in planet);
            Vector3 surfaceNormal = PlanetoidGenerator.EvaluateSdfNormal(rootQuery, in planet.Config);
            if (Vector3.Dot(surfaceNormal, dir) <= 0.1f)
            {
                continue;
            }

            // Sunlit hemisphere + slope check via DragonSunLighting.
            DragonSunSample sunSample = dragonSun.EvaluateSurface(rootPos, surfaceNormal, microTickIndex);
            if (sunSample.Classification != RadialSurfaceClassification.SunlitSlope)
            {
                continue;
            }

            // Gravity at floating planetoid surface points inward (-normalize(pos - planet.Center));
            // therefore UpDirection = -gDir points radially outward from planet.Center.
            planetoids.EvaluateGravity(rootPos, out Vector3 gDir, out _, out int domPlanetoid);
            if (domPlanetoid != planetoidIndex || !IsFiniteUnitCandidate(gDir))
            {
                continue;
            }

            Vector3 upDir = Vector3.Normalize(-gDir);

            // Verify living soil/grass voxel directly under the root (along -dir into planetoid).
            Vector3 soilProbeQuery = ResolvePlanetoidQueryPos(rootPos - (dir * 0.55f), in planet);
            Voxel soilVoxel = PlanetoidGenerator.SamplePlanetoidVoxel(
                in planet.Config,
                (int)MathF.Floor(soilProbeQuery.X),
                (int)MathF.Floor(soilProbeQuery.Y),
                (int)MathF.Floor(soilProbeQuery.Z),
                out _,
                out _);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, dir);
            HollowBiomeKind treeBiome = micro.Biome;
            if (!IsPlantableForBiome(soilVoxel.Material, treeBiome))
            {
                continue;
            }

            // Verify solid footing and open cavity headroom along upDir.
            Vector3 footQuery = ResolvePlanetoidQueryPos(rootPos - (upDir * 0.45f), in planet);
            if (PlanetoidGenerator.EvaluateSdf(footQuery, in planet.Config) >= -0.05f)
            {
                continue;
            }

            ulong h2 = HollowEarthSeedMirror.SplitMix64(h1 ^ 0xA24BAED4963EE407UL);
            float planetMoisture = Math.Clamp(0.56f + (micro.Moisture01 * 0.40f), 0.52f, 0.96f);
            float archRoll = UnitFloat(h2);
            RadialFloraArchetype archetype;
            float heightMeters;
            float canopyRadius;
            float trunkRadius;
            float bio01;
            float vineDensity01;
            float vineLengthMeters;

            if (archRoll < 0.64f)
            {
                SelectSwampyLushTreeProfile(
                    heightScale,
                    planetMoisture,
                    shelter01: Math.Clamp(0.45f + (micro.Shelter01 * 0.45f), 0.45f, 0.92f),
                    h1,
                    h2,
                    out archetype,
                    out heightMeters,
                    out canopyRadius,
                    out trunkRadius,
                    out bio01,
                    out vineDensity01,
                    out vineLengthMeters);
                // Keep planetoid trees proportionally scaled to floating islands (while retaining lush hanging vines).
                heightMeters *= 0.68f;
                canopyRadius *= 0.72f;
                trunkRadius *= 0.72f;
                vineLengthMeters = Math.Clamp(vineLengthMeters * 0.85f, 2.2f, 8.8f);
            }
            else if (archRoll < 0.82f)
            {
                archetype = RadialFloraArchetype.SpiralJunglePalm;
                heightMeters = (4.6f + (UnitFloat(h1) * 4.8f)) * heightScale;
                canopyRadius = heightMeters * (0.42f + (UnitFloat(h1 >> 16) * 0.14f));
                trunkRadius = heightMeters * (0.044f + (UnitFloat(h1 >> 32) * 0.016f));
                bio01 = 0.28f + (UnitFloat(h2 >> 16) * 0.32f);
                vineDensity01 = Math.Clamp(0.30f + (planetMoisture * 0.36f), 0.28f, 0.72f);
                vineLengthMeters = heightMeters * (0.36f + (UnitFloat(h2 >> 24) * 0.20f));
            }
            else if (archRoll < 0.90f)
            {
                archetype = RadialFloraArchetype.MegafaunaHomeTree;
                heightMeters = (8.8f + (UnitFloat(h1) * 6.4f)) * heightScale;
                canopyRadius = heightMeters * (0.46f + (UnitFloat(h1 >> 16) * 0.14f));
                trunkRadius = heightMeters * (0.058f + (UnitFloat(h1 >> 32) * 0.020f));
                bio01 = 0.55f + (UnitFloat(h2 >> 16) * 0.32f);
                vineDensity01 = Math.Clamp(0.46f + (planetMoisture * 0.38f), 0.45f, 0.86f);
                vineLengthMeters = heightMeters * (0.38f + (UnitFloat(h2 >> 24) * 0.18f));
            }
            else
            {
                archetype = RadialFloraArchetype.BioluminescentMushroom;
                heightMeters = (2.6f + (UnitFloat(h1) * 2.8f)) * heightScale;
                canopyRadius = heightMeters * (0.46f + (UnitFloat(h1 >> 16) * 0.14f));
                trunkRadius = heightMeters * (0.054f + (UnitFloat(h1 >> 32) * 0.018f));
                bio01 = 0.68f + (UnitFloat(h2 >> 16) * 0.26f);
                vineDensity01 = 0.0f;
                vineLengthMeters = 0.0f;
            }

            float headProbeDist = MathF.Min(heightMeters, 4.0f);
            Vector3 headQuery = ResolvePlanetoidQueryPos(rootPos + (upDir * headProbeDist), in planet);
            if (PlanetoidGenerator.EvaluateSdf(headQuery, in planet.Config) <= 0.15f)
            {
                continue;
            }

            float hueRand = UnitFloat(h2 >> 32);
            float colorHue = archetype switch
            {
                RadialFloraArchetype.SwampCypress or
                RadialFloraArchetype.Mangrove or
                RadialFloraArchetype.HangingVineTree => treeBiome == HollowBiomeKind.AmethystCrystalGrove
                    ? 0.52f + (hueRand * 0.16f)
                    : 0.24f + (hueRand * 0.15f),
                RadialFloraArchetype.BioluminescentMushroom => 0.72f + (hueRand * 0.18f),
                _ => 0.22f + (hueRand * 0.18f)
            };
            Vector3 forwardDir = ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi);

            destination[writeIndex++] = new RadialTreeInstance(
                rootPosition: rootPos,
                upDirection: upDir,
                forwardDirection: forwardDir,
                heightMeters: heightMeters,
                canopyRadiusMeters: canopyRadius,
                trunkRadiusMeters: trunkRadius,
                planetoidIndex: planetoidIndex,
                isSmoothOrganic: true,
                archetype: archetype,
                colorHue01: colorHue,
                bioluminescence01: Math.Clamp(bio01, 0.20f, 0.90f),
                vineDensity01: Math.Clamp(vineDensity01, 0.0f, 1.0f),
                vineLengthMeters: MathF.Max(0.0f, vineLengthMeters));
        }

        return writeIndex;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SampleJitteredFibonacciDirection(
        int index,
        int totalCount,
        float maxJitterAngle,
        ulong hashBits)
    {
        float y = 1.0f - ((2.0f * (index + 0.5f)) / totalCount);
        float rHoriz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
        float phi = index * GoldenAngle;
        Vector3 baseDir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * rHoriz, y, MathF.Sin(phi) * rHoriz));

        BuildPoleSafeTangentBasis(baseDir, out Vector3 tangentU, out Vector3 tangentV);

        float jitterAngle = UnitFloat(hashBits >> 16) * TwoPi;
        float jitterMag = MathF.Tan(maxJitterAngle * UnitFloat(hashBits >> 40));
        Vector3 tangentOffset = ((tangentU * MathF.Cos(jitterAngle)) + (tangentV * MathF.Sin(jitterAngle))) * jitterMag;

        return Vector3.Normalize(baseDir + tangentOffset);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ComputeOrthogonalForward(Vector3 upDir, float yawRad)
    {
        BuildPoleSafeTangentBasis(upDir, out Vector3 tangentU, out Vector3 tangentV);
        return Vector3.Normalize((tangentU * MathF.Cos(yawRad)) + (tangentV * MathF.Sin(yawRad)));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BuildPoleSafeTangentBasis(Vector3 normal, out Vector3 tangentU, out Vector3 tangentV)
    {
        float ax = MathF.Abs(normal.X);
        float ay = MathF.Abs(normal.Y);
        float az = MathF.Abs(normal.Z);

        Vector3 seedAxis = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);

        tangentU = Vector3.Normalize(Vector3.Cross(seedAxis, normal));
        tangentV = Vector3.Normalize(Vector3.Cross(normal, tangentU));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateForestStandDensity01(
        in HollowTerrainMicroclimate micro,
        bool isOverworld,
        out float growthScale,
        out float canopyScale)
    {
        if (!isOverworld)
        {
            growthScale = 1.0f;
            canopyScale = 1.0f;
            return 0.68f;
        }

        float standPatch = micro.ForestStand01;
        bool cliffTolerantBiome =
            micro.Biome == HollowBiomeKind.VolcanicBasalt ||
            micro.Biome == HollowBiomeKind.AmethystCrystalGrove;
        float slopePenalty = cliffTolerantBiome
            ? Math.Clamp(1.0f - (micro.Slope01 * 0.45f), 0.35f, 1.0f)
            : Math.Clamp(1.0f - (micro.Slope01 * 0.90f), 0.05f, 1.0f);

        float fertileDrive =
            (micro.Fertility01 * 0.44f) +
            (micro.Moisture01 * 0.22f) +
            (micro.Shelter01 * 0.14f) +
            (standPatch * 0.46f) -
            0.12f;
        float rawDensity = Math.Clamp(fertileDrive * slopePenalty, 0.0f, 1.0f);

        // High-contrast ecological clustering: lush dense jungles vs sparse open woodlands and clearings.
        float density01 = rawDensity > 0.50f
            ? Math.Clamp(0.56f + ((rawDensity - 0.50f) * 0.92f), 0.0f, 0.96f)
            : Math.Clamp(rawDensity * 0.68f, 0.04f, 0.56f);

        if (micro.Biome == HollowBiomeKind.SunlitMesa || micro.Biome == HollowBiomeKind.VolcanicBasalt)
        {
            density01 = MathF.Max(density01, 0.18f * slopePenalty);
        }

        growthScale = Math.Clamp(
            0.56f + (micro.Fertility01 * 0.54f) + (micro.Shelter01 * 0.24f) + (standPatch * 0.18f) - (micro.Slope01 * 0.24f),
            0.48f,
            1.52f);
        canopyScale = Math.Clamp(
            0.76f + (micro.Moisture01 * 0.36f) + (micro.Shelter01 * 0.18f) - (micro.Slope01 * 0.14f),
            0.65f,
            1.38f);
        return density01;
    }

    private static void SelectFernProfile(
        float heightScale,
        float moisture01,
        float shelter01,
        ulong h1,
        ulong h2,
        out float heightMeters,
        out float canopyRadius,
        out float trunkRadius,
        out float bio01)
    {
        float bigChance = Math.Clamp(0.32f + (shelter01 * 0.16f) + (moisture01 * 0.12f), 0.25f, 0.60f);
        bool isGiantTreeFern = UnitFloat(h1 >> 40) < bigChance;
        if (isGiantTreeFern)
        {
            // Big tree-ferns / giant sweeping fronds
            heightMeters = (3.1f + (UnitFloat(h1) * 2.5f)) * heightScale;
            canopyRadius = heightMeters * (0.72f + (UnitFloat(h1 >> 16) * 0.22f));
            trunkRadius = heightMeters * 0.055f;
        }
        else
        {
            // Small ground ferns / lush undergrowth shrubs
            heightMeters = (0.55f + (UnitFloat(h1) * 0.85f)) * heightScale;
            canopyRadius = (0.58f + (UnitFloat(h1 >> 16) * 0.84f)) * heightScale;
            trunkRadius = 0.045f;
        }
        bio01 = 0.28f + (UnitFloat(h2 >> 16) * 0.42f);
    }

    private static void SelectMegaWorldTreeProfile(
        HollowBiomeKind treeBiome,
        float heightScale,
        float moisture01,
        ulong h1,
        ulong h2,
        out RadialFloraArchetype archetype,
        out float heightMeters,
        out float canopyRadius,
        out float trunkRadius,
        out float bio01,
        out float vineDensity01,
        out float vineLengthMeters)
    {
        float variantRoll = UnitFloat(h2 >> 40);
        archetype = treeBiome switch
        {
            HollowBiomeKind.AmethystCrystalGrove => variantRoll < 0.75f
                ? RadialFloraArchetype.WorldTreeMega
                : RadialFloraArchetype.ErdtreeAvatar,
            HollowBiomeKind.RedwoodHighlands => variantRoll < 0.75f
                ? RadialFloraArchetype.ErdtreeAvatar
                : RadialFloraArchetype.WorldTreeMega,
            _ => variantRoll < 0.50f
                ? RadialFloraArchetype.ErdtreeAvatar
                : RadialFloraArchetype.WorldTreeMega
        };

        // Towering 45m-90m+ trunks with sweeping luminous canopies and broad buttress roots.
        heightMeters = (48.0f + (UnitFloat(h1) * 44.0f)) * Math.Clamp(heightScale, 0.94f, 1.12f);
        canopyRadius = heightMeters * (0.48f + (UnitFloat(h1 >> 16) * 0.16f));
        trunkRadius = heightMeters * (0.064f + (UnitFloat(h1 >> 32) * 0.022f));
        bio01 = 0.80f + (UnitFloat(h2 >> 16) * 0.18f);
        vineDensity01 = Math.Clamp(0.46f + (moisture01 * 0.34f) + (UnitFloat(h1 >> 40) * 0.14f), 0.45f, 0.92f);
        vineLengthMeters = Math.Clamp(heightMeters * (0.16f + (UnitFloat(h2 >> 24) * 0.10f)), 8.0f, 24.0f);
    }

    private static void SelectSwampyLushTreeProfile(
        float heightScale,
        float moisture01,
        float shelter01,
        ulong h1,
        ulong h2,
        out RadialFloraArchetype archetype,
        out float heightMeters,
        out float canopyRadius,
        out float trunkRadius,
        out float bio01,
        out float vineDensity01,
        out float vineLengthMeters)
    {
        float speciesRoll = UnitFloat(h2 >> 24);
        float humidBoost = Math.Clamp((moisture01 * 0.25f) + (shelter01 * 0.15f), 0.0f, 0.38f);
        if (speciesRoll < 0.36f)
        {
            archetype = RadialFloraArchetype.HangingVineTree;
            heightMeters = (9.5f + (UnitFloat(h1) * 8.5f)) * heightScale;
            canopyRadius = heightMeters * (0.48f + (UnitFloat(h1 >> 16) * 0.14f));
            trunkRadius = heightMeters * (0.048f + (UnitFloat(h1 >> 32) * 0.020f));
            bio01 = 0.42f + (UnitFloat(h2 >> 16) * 0.32f);
            vineDensity01 = Math.Clamp(0.66f + humidBoost * 0.82f, 0.62f, 0.98f);
            vineLengthMeters = Math.Clamp(heightMeters * (0.40f + (UnitFloat(h2 >> 32) * 0.22f)), 3.6f, 11.0f);
        }
        else if (speciesRoll < 0.69f)
        {
            archetype = RadialFloraArchetype.SwampCypress;
            heightMeters = (11.0f + (UnitFloat(h1) * 11.0f)) * heightScale;
            canopyRadius = heightMeters * (0.46f + (UnitFloat(h1 >> 16) * 0.12f));
            trunkRadius = heightMeters * (0.062f + (UnitFloat(h1 >> 32) * 0.024f));
            bio01 = 0.34f + (UnitFloat(h2 >> 16) * 0.30f);
            vineDensity01 = Math.Clamp(0.56f + humidBoost * 0.85f, 0.54f, 0.94f);
            vineLengthMeters = Math.Clamp(heightMeters * (0.36f + (UnitFloat(h2 >> 32) * 0.20f)), 3.4f, 10.5f);
        }
        else
        {
            archetype = RadialFloraArchetype.Mangrove;
            heightMeters = (7.2f + (UnitFloat(h1) * 7.4f)) * heightScale;
            canopyRadius = heightMeters * (0.52f + (UnitFloat(h1 >> 16) * 0.16f));
            trunkRadius = heightMeters * (0.068f + (UnitFloat(h1 >> 32) * 0.026f));
            bio01 = 0.32f + (UnitFloat(h2 >> 16) * 0.28f);
            vineDensity01 = Math.Clamp(0.52f + humidBoost * 0.88f, 0.50f, 0.92f);
            vineLengthMeters = Math.Clamp(heightMeters * (0.38f + (UnitFloat(h2 >> 32) * 0.20f)), 2.8f, 8.2f);
        }
    }

    private static void SelectBiomeFloraProfile(
        HollowBiomeKind treeBiome,
        bool isOverworld,
        float heightScale,
        float fertility01,
        float moisture01,
        float shelter01,
        float slope01,
        ulong h1,
        ulong h2,
        out RadialFloraArchetype archetype,
        out float heightMeters,
        out float canopyRadius,
        out float trunkRadius,
        out float bio01,
        out float vineDensity01,
        out float vineLengthMeters)
    {
        vineDensity01 = 0.0f;
        vineLengthMeters = 0.0f;

        if (isOverworld &&
            fertility01 >= 0.55f &&
            slope01 <= 0.44f &&
            (treeBiome == HollowBiomeKind.EmeraldJungle ||
             treeBiome == HollowBiomeKind.RedwoodHighlands ||
             treeBiome == HollowBiomeKind.AmethystCrystalGrove) &&
            UnitFloat(h2 >> 48) < 0.018f)
        {
            SelectMegaWorldTreeProfile(
                treeBiome,
                heightScale,
                moisture01,
                h1,
                h2,
                out archetype,
                out heightMeters,
                out canopyRadius,
                out trunkRadius,
                out bio01,
                out vineDensity01,
                out vineLengthMeters);
            return;
        }

        float archRoll = UnitFloat(h2);
        // High fertility increases the likelihood of towering hero canopy trees; humid/sheltered zones boost ferns & swampy vines.
        float giantBonus = Math.Clamp((fertility01 - 0.50f) * 0.20f, -0.05f, 0.12f);
        float fernBoost = Math.Clamp(((shelter01 - 0.35f) * 0.22f) + ((moisture01 - 0.42f) * 0.16f), 0.0f, 0.24f);
        float humidFactor = Math.Clamp(((moisture01 - 0.40f) * 0.50f) + ((shelter01 - 0.35f) * 0.30f), 0.0f, 0.30f);

        switch (treeBiome)
        {
            case HollowBiomeKind.RedwoodHighlands:
                if (isOverworld && archRoll < 0.28f + giantBonus)
                {
                    archetype = RadialFloraArchetype.GiantRedwoodSpire;
                    heightMeters = (26.0f + (UnitFloat(h1) * 18.0f)) * Math.Clamp(heightScale, 0.72f, 1.38f);
                    canopyRadius = heightMeters * (0.28f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.068f + (UnitFloat(h1 >> 32) * 0.024f));
                    bio01 = 0.22f + (UnitFloat(h2 >> 16) * 0.24f);
                    if (moisture01 >= 0.44f || shelter01 >= 0.48f)
                    {
                        vineDensity01 = Math.Clamp(0.24f + (moisture01 * 0.42f), 0.22f, 0.65f);
                        vineLengthMeters = Math.Clamp(heightMeters * 0.22f, 3.2f, 9.5f);
                    }
                }
                else if ((moisture01 >= 0.42f || shelter01 >= 0.42f) && archRoll < 0.42f + (humidFactor * 0.20f))
                {
                    SelectSwampyLushTreeProfile(
                        heightScale,
                        moisture01,
                        shelter01,
                        h1,
                        h2,
                        out archetype,
                        out heightMeters,
                        out canopyRadius,
                        out trunkRadius,
                        out bio01,
                        out vineDensity01,
                        out vineLengthMeters);
                }
                else if (archRoll < 0.57f)
                {
                    archetype = RadialFloraArchetype.AlpineConiferPine;
                    heightMeters = (9.0f + (UnitFloat(h1) * 8.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.30f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.042f + (UnitFloat(h1 >> 32) * 0.014f));
                    bio01 = 0.18f + (UnitFloat(h2 >> 16) * 0.20f);
                }
                else if (archRoll < 0.69f - (fernBoost * 0.4f))
                {
                    archetype = RadialFloraArchetype.BioluminescentMushroom;
                    heightMeters = (3.0f + (UnitFloat(h1) * 4.5f)) * heightScale;
                    canopyRadius = heightMeters * (0.45f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.052f + (UnitFloat(h1 >> 32) * 0.018f));
                    bio01 = 0.65f + (UnitFloat(h2 >> 16) * 0.30f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;

            case HollowBiomeKind.AlpinePeaks:
                if (archRoll < 0.52f)
                {
                    archetype = RadialFloraArchetype.AlpineConiferPine;
                    heightMeters = (8.0f + (UnitFloat(h1) * 10.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.28f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.040f + (UnitFloat(h1 >> 32) * 0.014f));
                    bio01 = 0.15f + (UnitFloat(h2 >> 16) * 0.20f);
                }
                else if (moisture01 >= 0.50f && shelter01 >= 0.46f && archRoll < 0.61f)
                {
                    archetype = RadialFloraArchetype.HangingVineTree;
                    heightMeters = (7.2f + (UnitFloat(h1) * 5.8f)) * heightScale;
                    canopyRadius = heightMeters * (0.44f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.046f + (UnitFloat(h1 >> 32) * 0.016f));
                    bio01 = 0.35f + (UnitFloat(h2 >> 16) * 0.28f);
                    vineDensity01 = Math.Clamp(0.42f + (moisture01 * 0.38f), 0.40f, 0.84f);
                    vineLengthMeters = Math.Clamp(heightMeters * 0.36f, 2.5f, 6.5f);
                }
                else if (archRoll < 0.72f - (fernBoost * 0.35f))
                {
                    archetype = RadialFloraArchetype.BioluminescentMushroom;
                    heightMeters = (2.6f + (UnitFloat(h1) * 3.8f)) * heightScale;
                    canopyRadius = heightMeters * (0.44f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.050f + (UnitFloat(h1 >> 32) * 0.016f));
                    bio01 = 0.55f + (UnitFloat(h2 >> 16) * 0.30f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale * 0.85f, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;

            case HollowBiomeKind.SunlitMesa:
                if (archRoll < 0.50f - (fernBoost * 0.3f))
                {
                    archetype = RadialFloraArchetype.MesaSaguaroCactus;
                    heightMeters = (4.2f + (UnitFloat(h1) * 5.8f)) * heightScale;
                    canopyRadius = heightMeters * (0.34f + (UnitFloat(h1 >> 16) * 0.10f));
                    trunkRadius = heightMeters * (0.075f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.15f + (UnitFloat(h2 >> 16) * 0.15f);
                }
                else if (moisture01 >= 0.48f && shelter01 >= 0.45f && archRoll < 0.62f)
                {
                    archetype = UnitFloat(h2 >> 24) < 0.5f
                        ? RadialFloraArchetype.Mangrove
                        : RadialFloraArchetype.HangingVineTree;
                    heightMeters = (6.4f + (UnitFloat(h1) * 5.4f)) * heightScale;
                    canopyRadius = heightMeters * (0.48f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.054f + (UnitFloat(h1 >> 32) * 0.018f));
                    bio01 = 0.30f + (UnitFloat(h2 >> 16) * 0.25f);
                    vineDensity01 = Math.Clamp(0.40f + (moisture01 * 0.38f), 0.38f, 0.80f);
                    vineLengthMeters = Math.Clamp(heightMeters * 0.34f, 2.2f, 5.5f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale * 0.82f, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;

            case HollowBiomeKind.VolcanicBasalt:
                if (archRoll < 0.46f)
                {
                    archetype = RadialFloraArchetype.VolcanicBasaltVent;
                    heightMeters = (5.0f + (UnitFloat(h1) * 9.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.36f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.14f + (UnitFloat(h1 >> 32) * 0.05f));
                    bio01 = 0.65f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                else if (moisture01 >= 0.52f && shelter01 >= 0.46f && archRoll < 0.56f)
                {
                    archetype = RadialFloraArchetype.HangingVineTree;
                    heightMeters = (7.4f + (UnitFloat(h1) * 5.6f)) * heightScale;
                    canopyRadius = heightMeters * (0.45f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.050f + (UnitFloat(h1 >> 32) * 0.018f));
                    bio01 = 0.55f + (UnitFloat(h2 >> 16) * 0.30f);
                    vineDensity01 = Math.Clamp(0.45f + (moisture01 * 0.38f), 0.42f, 0.84f);
                    vineLengthMeters = Math.Clamp(heightMeters * 0.36f, 2.6f, 6.2f);
                }
                else if (archRoll < 0.72f - (fernBoost * 0.35f))
                {
                    archetype = RadialFloraArchetype.BioluminescentMushroom;
                    heightMeters = (2.8f + (UnitFloat(h1) * 4.2f)) * heightScale;
                    canopyRadius = heightMeters * (0.46f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.055f + (UnitFloat(h1 >> 32) * 0.018f));
                    bio01 = 0.72f + (UnitFloat(h2 >> 16) * 0.28f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale * 0.82f, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;

            case HollowBiomeKind.AmethystCrystalGrove:
                if (archRoll < 0.38f)
                {
                    archetype = RadialFloraArchetype.AmethystCrystalSpire;
                    heightMeters = (6.0f + (UnitFloat(h1) * 10.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.38f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.12f + (UnitFloat(h1 >> 32) * 0.04f));
                    bio01 = 0.78f + (UnitFloat(h2 >> 16) * 0.22f);
                }
                else if (isOverworld && archRoll < 0.47f + giantBonus)
                {
                    archetype = RadialFloraArchetype.MegafaunaHomeTree;
                    heightMeters = (18.0f + (UnitFloat(h1) * 14.0f)) * Math.Clamp(heightScale, 0.72f, 1.35f);
                    canopyRadius = heightMeters * (0.42f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.056f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.65f + (UnitFloat(h2 >> 16) * 0.30f);
                    vineDensity01 = Math.Clamp(0.42f + (moisture01 * 0.38f), 0.40f, 0.84f);
                    vineLengthMeters = Math.Clamp(heightMeters * 0.28f, 3.8f, 9.2f);
                }
                else if (archRoll < 0.63f)
                {
                    SelectSwampyLushTreeProfile(
                        heightScale,
                        MathF.Max(moisture01, 0.62f),
                        shelter01,
                        h1,
                        h2,
                        out archetype,
                        out heightMeters,
                        out canopyRadius,
                        out trunkRadius,
                        out bio01,
                        out vineDensity01,
                        out vineLengthMeters);
                    bio01 = Math.Clamp(bio01 + 0.18f, 0.45f, 0.94f);
                }
                else if (archRoll < 0.77f - (fernBoost * 0.4f))
                {
                    archetype = RadialFloraArchetype.BioluminescentMushroom;
                    heightMeters = (3.4f + (UnitFloat(h1) * 5.6f)) * heightScale;
                    canopyRadius = heightMeters * (0.48f + (UnitFloat(h1 >> 16) * 0.16f));
                    trunkRadius = heightMeters * (0.055f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.75f + (UnitFloat(h2 >> 16) * 0.25f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;

            default: // EmeraldJungle
                if (isOverworld && archRoll < 0.09f + giantBonus)
                {
                    archetype = RadialFloraArchetype.MegafaunaHomeTree;
                    heightMeters = (18.0f + (UnitFloat(h1) * 18.0f)) * Math.Clamp(heightScale, 0.72f, 1.38f);
                    canopyRadius = heightMeters * (0.44f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.058f + (UnitFloat(h1 >> 32) * 0.022f));
                    bio01 = 0.55f + (UnitFloat(h2 >> 16) * 0.35f);
                    if (moisture01 >= 0.44f || shelter01 >= 0.44f)
                    {
                        vineDensity01 = Math.Clamp(0.38f + (moisture01 * 0.44f), 0.35f, 0.85f);
                        vineLengthMeters = Math.Clamp(heightMeters * 0.26f, 3.8f, 9.8f);
                    }
                }
                else if (archRoll < 0.38f + (humidFactor * 0.45f))
                {
                    SelectSwampyLushTreeProfile(
                        heightScale,
                        MathF.Max(moisture01, 0.48f),
                        shelter01,
                        h1,
                        h2,
                        out archetype,
                        out heightMeters,
                        out canopyRadius,
                        out trunkRadius,
                        out bio01,
                        out vineDensity01,
                        out vineLengthMeters);
                }
                else if (archRoll < 0.62f)
                {
                    archetype = RadialFloraArchetype.SpiralJunglePalm;
                    heightMeters = (5.8f + (UnitFloat(h1) * 7.2f)) * heightScale;
                    canopyRadius = heightMeters * (0.42f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.040f + (UnitFloat(h1 >> 32) * 0.015f));
                    bio01 = 0.25f + (UnitFloat(h2 >> 16) * 0.35f);
                    if (moisture01 >= 0.46f || shelter01 >= 0.46f)
                    {
                        vineDensity01 = Math.Clamp(0.24f + (moisture01 * 0.36f), 0.22f, 0.64f);
                        vineLengthMeters = Math.Clamp(heightMeters * 0.34f, 1.8f, 5.2f);
                    }
                }
                else if (archRoll < 0.77f - (fernBoost * 0.40f))
                {
                    archetype = RadialFloraArchetype.BioluminescentMushroom;
                    heightMeters = (3.4f + (UnitFloat(h1) * 5.8f)) * heightScale;
                    canopyRadius = heightMeters * (0.48f + (UnitFloat(h1 >> 16) * 0.16f));
                    trunkRadius = heightMeters * (0.055f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.70f + (UnitFloat(h2 >> 16) * 0.30f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    SelectFernProfile(heightScale, moisture01, shelter01, h1, h2, out heightMeters, out canopyRadius, out trunkRadius, out bio01);
                }
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPlantableForBiome(MaterialId material, HollowBiomeKind biome) =>
        IsPlantableSoil(material) ||
        (biome == HollowBiomeKind.SunlitMesa && (material == MaterialId.SoilSand || material == MaterialId.RockSandstone || material == MaterialId.RockMudstone)) ||
        (biome == HollowBiomeKind.VolcanicBasalt && (material == MaterialId.RockBasalt || material == MaterialId.RockObsidian || material == MaterialId.RockAndesite || material == MaterialId.RockDacite || material == MaterialId.RockRhyolite || material == MaterialId.RockGranite || material == MaterialId.RockLimestone)) ||
        (biome == HollowBiomeKind.AlpinePeaks && (material == MaterialId.RockGranite || material == MaterialId.RockGneiss || material == MaterialId.RockDiorite || material == MaterialId.RockQuartzite || material == MaterialId.RockDolomite)) ||
        (biome == HollowBiomeKind.AmethystCrystalGrove && (material == MaterialId.GemAmethyst || material == MaterialId.GemCrystal || material == MaterialId.RockGranite || material == MaterialId.RockLimestone || material == MaterialId.RockMarble || material == MaterialId.RockBasalt));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPlantableSoil(MaterialId material) =>
        material == MaterialId.SoilHumus ||
        material == MaterialId.SoilLoam ||
        material == MaterialId.SoilPeat ||
        material == MaterialId.SoilSilt ||
        material == MaterialId.SoilClay;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ResolvePlanetoidQueryPos(Vector3 worldPos, in FloatingPlanetoidEntry planet) =>
        planet.Config.SphereCenter.Equals(planet.Center)
            ? worldPos
            : (worldPos - planet.Center) + planet.Config.SphereCenter;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteUnitCandidate(Vector3 v)
    {
        float lenSq = v.LengthSquared();
        return float.IsFinite(lenSq) && lenSq > 1e-6f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float UnitFloat(ulong bits) => (bits & 0xFFFFUL) / 65535.0f;
}

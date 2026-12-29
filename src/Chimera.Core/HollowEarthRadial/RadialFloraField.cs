using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    AmethystCrystalSpire = 8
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

    public bool IsOnHollowEarth => PlanetoidIndex < 0;
    public bool IsOnPlanetoid => PlanetoidIndex >= 0;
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
        float bioluminescence01 = 0.25f)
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
    }

    public bool Equals(RadialTreeInstance other) =>
        RootPosition.Equals(other.RootPosition) &&
        UpDirection.Equals(other.UpDirection) &&
        ForwardDirection.Equals(other.ForwardDirection) &&
        HeightMeters.Equals(other.HeightMeters) &&
        CanopyRadiusMeters.Equals(other.CanopyRadiusMeters) &&
        TrunkRadiusMeters.Equals(other.TrunkRadiusMeters) &&
        PlanetoidIndex == other.PlanetoidIndex &&
        IsSmoothOrganic == other.IsSmoothOrganic;

    public override bool Equals(object? obj) => obj is RadialTreeInstance other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(
            RootPosition,
            UpDirection,
            ForwardDirection,
            HeightMeters,
            CanopyRadiusMeters,
            TrunkRadiusMeters,
            PlanetoidIndex,
            IsSmoothOrganic);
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
    private const float LargeWorldInnerCellMeters = 6.5f;
    private const float LargeWorldOuterCellMeters = 42.0f;

    private readonly RadialTreeInstance[] _trees;
    private int _count;
    private int _hollowTreeCount;
    private readonly int _hollowCandidateCapacity;
    private readonly int[] _planetoidTreeCounts;
    private Vector3 _lastFocusDir = -Vector3.UnitY;

    public ulong Seed { get; }
    public ulong GenerationTickIndex { get; }
    public int Count => _count;
    public int HollowTreeCount => _hollowTreeCount;

    /// <summary>
    /// Zero-allocation read-only view of all generated radial tree instances.
    /// </summary>
    public ReadOnlySpan<RadialTreeInstance> AllTrees => _trees.AsSpan(0, _count);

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
        int maxCapacity = safeHollowCandidates + (planetoidCount * safePlanetoidCandidates);
        _trees = maxCapacity > 0 ? new RadialTreeInstance[maxCapacity] : Array.Empty<RadialTreeInstance>();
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

            // Tier 1: Inner Lush Jungle Ring (0..320m) at 6.5m cell spacing (all 9 biome archetypes).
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
                maxWriteIndex: localBudget,
                destination,
                writeIndex);

            // Tier 2: Outer 2 km Canopy & Spire Ring (320m..2000m) at 42.0m cell spacing (tall canopy & spires only).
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

            // Organic density gate (~68% of eligible sites) for natural glades & clearings.
            if (UnitFloat(h0) > 0.68f)
            {
                continue;
            }

            Vector3 dir = SampleJitteredFibonacciDirection(i, globalCount, maxJitterAngle, h0);
            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir);

            // Skip submerged overworld lake basins and river channels.
            if (isOverworld && localInnerR > waterTableRadius)
            {
                continue;
            }

            // Bracket and bisect exact EvaluateSdf == 0 inner surface.
            float lo = MathF.Max(1.0f, localInnerR - 0.55f); // cavity air (> 0)
            float hi = localInnerR + 0.55f;                  // solid crust (< 0)
            Vector3 posLo = hollowConfig.SphereCenter + (dir * lo);
            Vector3 posHi = hollowConfig.SphereCenter + (dir * hi);
            if (HollowSphereGenerator.EvaluateSdf(posLo, in hollowConfig) <= 0.01f ||
                HollowSphereGenerator.EvaluateSdf(posHi, in hollowConfig) >= -0.01f)
            {
                continue;
            }

            for (int iter = 0; iter < 8; iter++)
            {
                float mid = 0.5f * (lo + hi);
                Vector3 posMid = hollowConfig.SphereCenter + (dir * mid);
                if (HollowSphereGenerator.EvaluateSdf(posMid, in hollowConfig) >= 0.0f)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            float exactR = 0.5f * (lo + hi);
            Vector3 rootPos = hollowConfig.SphereCenter + (dir * exactR);

            // Smooth surface normal must face into cavity toward Dragon Sun.
            Vector3 surfaceNormal = HollowSphereGenerator.EvaluateSdfNormal(rootPos, in hollowConfig);
            if (Vector3.Dot(surfaceNormal, -dir) <= 0.1f)
            {
                continue;
            }

            // Only place trees on sunlit slopes classified by DragonSunLighting.
            DragonSunSample sunSample = dragonSun.EvaluateSurface(rootPos, surfaceNormal, microTickIndex);
            if (sunSample.Classification != RadialSurfaceClassification.SunlitSlope)
            {
                continue;
            }

            // Gravity at Hollow Earth shell must belong to Hollow Earth (domIdx == -1); UpDirection = -gDir.
            planetoids.EvaluateGravity(rootPos, out Vector3 gDir, out _, out int domPlanetoid);
            if (domPlanetoid != -1 || !IsFiniteUnitCandidate(gDir))
            {
                continue;
            }

            Vector3 upDir = Vector3.Normalize(-gDir);

            // Verify living soil/grass voxel directly under the root (along gDir into shell).
            Vector3 soilProbe = rootPos + (gDir * 0.55f);
            Voxel soilVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
                in hollowConfig,
                (int)MathF.Floor(soilProbe.X),
                (int)MathF.Floor(soilProbe.Y),
                (int)MathF.Floor(soilProbe.Z),
                out _,
                out _);
            HollowBiomeKind treeBiome = HollowSphereGenerator.EvaluateBiomeAt(in hollowConfig, dir, out _, out _, out _);
            if (!IsPlantableForBiome(soilVoxel.Material, treeBiome))
            {
                continue;
            }

            // Verify solid footing and open air headroom along upDir (never underwater).
            if (HollowSphereGenerator.EvaluateSdf(rootPos - (upDir * 0.45f), in hollowConfig) >= -0.05f)
            {
                continue;
            }

            ulong h2 = HollowEarthSeedMirror.SplitMix64(h1 ^ 0xA24BAED4963EE407UL);
            SelectBiomeFloraProfile(
                treeBiome,
                isOverworld,
                heightScale,
                h1,
                h2,
                out RadialFloraArchetype archetype,
                out float heightMeters,
                out float canopyRadius,
                out float trunkRadius,
                out float bio01);

            float headProbeDist = MathF.Min(heightMeters, 4.0f);
            if (HollowSphereGenerator.EvaluateSdf(rootPos + (upDir * headProbeDist), in hollowConfig) <= 0.15f)
            {
                continue;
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
                continue;
            }

            float hueRand = UnitFloat(h2 >> 32);
            float colorHue = treeBiome switch
            {
                HollowBiomeKind.EmeraldJungle => 0.15f + (hueRand * 0.18f),
                HollowBiomeKind.RedwoodHighlands => 0.25f + (hueRand * 0.15f),
                HollowBiomeKind.AlpinePeaks => 0.35f + (hueRand * 0.12f),
                HollowBiomeKind.SunlitMesa => 0.08f + (hueRand * 0.10f),
                HollowBiomeKind.VolcanicBasalt => 0.02f + (hueRand * 0.06f),
                HollowBiomeKind.AmethystCrystalGrove => 0.78f + (hueRand * 0.16f),
                _ => 0.20f + (hueRand * 0.20f)
            };
            bio01 = Math.Clamp(bio01 * 0.75f, 0.15f, 0.85f);
            Vector3 forwardDir = ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi);

            destination[writeIndex++] = new RadialTreeInstance(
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
                bioluminescence01: bio01);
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
        if (writeIndex >= writeCap)
        {
            return writeIndex;
        }

        float r = hollowConfig.InnerRadius;
        float dPhi = cellMeters / r;
        float centerPhi = MathF.Acos(Math.Clamp(focusDirection.Y, -1.0f, 1.0f));
        float centerTheta = MathF.Atan2(focusDirection.Z, focusDirection.X);
        if (centerTheta < 0.0f) centerTheta += TwoPi;

        float maxAngle = MathF.Min(MathF.PI, maxArcMeters / r);
        float cosMaxArc = MathF.Cos(maxAngle);
        float cosMinArc = minArcMeters > 0.0f ? MathF.Cos(MathF.Min(MathF.PI, minArcMeters / r)) : 2.0f;
        float sinCenterPhi = MathF.Sin(centerPhi);
        float cosCenterPhi = MathF.Cos(centerPhi);

        int phiSpan = (int)MathF.Ceiling(maxArcMeters / cellMeters) + 1;
        int centerPhiIdx = (int)MathF.Floor(centerPhi / dPhi);
        int maxPhiIdx = Math.Max(1, (int)MathF.Floor(MathF.PI / dPhi));

        for (int dp = -phiSpan; dp <= phiSpan && writeIndex < writeCap; dp++)
        {
            int pIdx = centerPhiIdx + dp;
            if (pIdx <= 0 || pIdx >= maxPhiIdx) continue;

            float phiBase = (pIdx + 0.5f) * dPhi;
            float sinPhiRaw = MathF.Sin(phiBase);
            float cosPhiBase = MathF.Cos(phiBase);
            float sinPhi = MathF.Max(0.12f, sinPhiRaw);
            float dTheta = cellMeters / (r * sinPhi);
            int maxThetaIdx = Math.Max(4, (int)MathF.Floor(TwoPi / dTheta));
            int centerThetaIdx = (int)MathF.Floor(centerTheta / dTheta);

            int thetaSpan;
            float denom = sinCenterPhi * sinPhiRaw;
            if (denom <= 1e-5f)
            {
                thetaSpan = maxThetaIdx / 2;
            }
            else
            {
                float cosDeltaTheta = (cosMaxArc - (cosCenterPhi * cosPhiBase)) / denom;
                if (cosDeltaTheta <= -1.0f)
                {
                    thetaSpan = maxThetaIdx / 2;
                }
                else if (cosDeltaTheta >= 1.0f)
                {
                    thetaSpan = 1;
                }
                else
                {
                    float deltaThetaMax = MathF.Acos(cosDeltaTheta);
                    thetaSpan = Math.Min(maxThetaIdx / 2, (int)MathF.Ceiling(deltaThetaMax / dTheta) + 1);
                }
            }

            int dtMin = -thetaSpan;
            int dtMax = (thetaSpan * 2 >= maxThetaIdx) ? (dtMin + maxThetaIdx - 1) : thetaSpan;

            for (int dt = dtMin; dt <= dtMax && writeIndex < writeCap; dt++)
            {
                int tIdx = ((centerThetaIdx + dt) % maxThetaIdx + maxThetaIdx) % maxThetaIdx;
                ulong cellKey = ((ulong)(uint)pIdx << 32) | (uint)tIdx;
                ulong h0 = HollowEarthSeedMirror.SplitMix64(floraSeed ^ tierSalt ^ (cellKey * 0xBF58476D1CE4E5B9UL));
                ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);
                if (UnitFloat(h0) > 0.82f) continue;

                float jitterPhi = (UnitFloat(h0 >> 16) - 0.5f) * dPhi * 0.72f;
                float jitterTheta = (UnitFloat(h0 >> 32) - 0.5f) * dTheta * 0.72f;
                float phi = Math.Clamp(phiBase + jitterPhi, 0.02f, MathF.PI - 0.02f);
                float theta = ((tIdx + 0.5f) * dTheta) + jitterTheta;
                float sp = MathF.Sin(phi);
                Vector3 dir = new(sp * MathF.Cos(theta), MathF.Cos(phi), sp * MathF.Sin(theta));

                float dotFocus = Vector3.Dot(dir, focusDirection);
                if (dotFocus < cosMaxArc || (minArcMeters > 0.0f && dotFocus >= cosMinArc)) continue;

                float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir);
                if (isOverworld && localInnerR > waterTableRadius) continue;

                HollowBiomeKind treeBiome = HollowSphereGenerator.EvaluateBiomeAt(in hollowConfig, dir, out _, out _, out _);
                ulong h2 = HollowEarthSeedMirror.SplitMix64(h1 ^ 0xA24BAED4963EE407UL);
                SelectBiomeFloraProfile(
                    treeBiome,
                    isOverworld,
                    heightScale,
                    h1,
                    h2,
                    out RadialFloraArchetype archetype,
                    out float heightMeters,
                    out float canopyRadius,
                    out float trunkRadius,
                    out float bio01);

                if (skipGroundFlora &&
                    (archetype == RadialFloraArchetype.TropicalFernCluster ||
                     archetype == RadialFloraArchetype.BioluminescentMushroom))
                {
                    continue;
                }

                float lo = MathF.Max(1.0f, localInnerR - 0.55f);
                float hi = localInnerR + 0.55f;
                if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * lo), in hollowConfig) <= 0.01f ||
                    HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * hi), in hollowConfig) >= -0.01f) continue;
                for (int iter = 0; iter < 8; iter++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (HollowSphereGenerator.EvaluateSdf(hollowConfig.SphereCenter + (dir * mid), in hollowConfig) >= 0.0f) lo = mid; else hi = mid;
                }

                Vector3 rootPos = hollowConfig.SphereCenter + (dir * (0.5f * (lo + hi)));
                Vector3 surfaceNormal = HollowSphereGenerator.EvaluateSdfNormal(rootPos, in hollowConfig);
                if (Vector3.Dot(surfaceNormal, -dir) <= 0.1f) continue;
                RadialSurfaceClassification sunClass = dragonSun.EvaluateSurface(rootPos, surfaceNormal, microTickIndex).Classification;
                bool allowGrazingCliff =
                    treeBiome == HollowBiomeKind.VolcanicBasalt ||
                    treeBiome == HollowBiomeKind.AmethystCrystalGrove;
                if (sunClass != RadialSurfaceClassification.SunlitSlope &&
                    !(allowGrazingCliff && sunClass == RadialSurfaceClassification.GrazingCliff))
                {
                    continue;
                }

                planetoids.EvaluateGravity(rootPos, out Vector3 gDir, out _, out int domPlanetoid);
                if (domPlanetoid != -1 || !IsFiniteUnitCandidate(gDir)) continue;

                Vector3 upDir = Vector3.Normalize(-gDir);
                Vector3 soilProbe = rootPos + (gDir * 0.55f);
                Voxel soilVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(in hollowConfig, (int)MathF.Floor(soilProbe.X), (int)MathF.Floor(soilProbe.Y), (int)MathF.Floor(soilProbe.Z), out _, out _);
                if (!IsPlantableForBiome(soilVoxel.Material, treeBiome)) continue;
                if (HollowSphereGenerator.EvaluateSdf(rootPos - (upDir * 0.45f), in hollowConfig) >= -0.05f) continue;
                if (HollowSphereGenerator.EvaluateSdf(rootPos + (upDir * MathF.Min(heightMeters, 4.0f)), in hollowConfig) <= 0.15f) continue;

                if (MathF.Abs(dir.Y) > 0.996f || dir.X > 0.996f)
                {
                    float arcToCardinal = MathF.Min(
                        MathF.Min(Vector3.Distance(dir, -Vector3.UnitY), Vector3.Distance(dir, Vector3.UnitY)),
                        Vector3.Distance(dir, Vector3.UnitX)) * r;
                    if (arcToCardinal < 16.0f) continue;
                }

                float hueRand = UnitFloat(h2 >> 32);
                float colorHue = treeBiome switch
                {
                    HollowBiomeKind.EmeraldJungle => 0.15f + (hueRand * 0.18f),
                    HollowBiomeKind.RedwoodHighlands => 0.25f + (hueRand * 0.15f),
                    HollowBiomeKind.AlpinePeaks => 0.35f + (hueRand * 0.12f),
                    HollowBiomeKind.SunlitMesa => 0.08f + (hueRand * 0.10f),
                    HollowBiomeKind.VolcanicBasalt => 0.02f + (hueRand * 0.06f),
                    HollowBiomeKind.AmethystCrystalGrove => 0.78f + (hueRand * 0.16f),
                    _ => 0.20f + (hueRand * 0.20f)
                };
                destination[writeIndex++] = new RadialTreeInstance(
                    rootPos,
                    upDir,
                    ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi),
                    heightMeters,
                    canopyRadius,
                    trunkRadius,
                    -1,
                    true,
                    archetype,
                    colorHue,
                    bio01);
            }
        }

        return writeIndex;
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
            HollowBiomeKind treeBiome = HollowSphereGenerator.EvaluateBiomeAt(in hollowConfig, dir, out _, out _, out _);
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

            float heightMeters = (4.4f + (UnitFloat(h1) * 4.6f)) * heightScale;
            float headProbeDist = MathF.Min(heightMeters, 4.0f);
            Vector3 headQuery = ResolvePlanetoidQueryPos(rootPos + (upDir * headProbeDist), in planet);
            if (PlanetoidGenerator.EvaluateSdf(headQuery, in planet.Config) <= 0.15f)
            {
                continue;
            }

            float canopyRadius = heightMeters * (0.40f + (UnitFloat(h1 >> 16) * 0.14f));
            float trunkRadius = heightMeters * (0.048f + (UnitFloat(h1 >> 32) * 0.020f));
            Vector3 forwardDir = ComputeOrthogonalForward(upDir, UnitFloat(h0 >> 32) * TwoPi);

            destination[writeIndex++] = new RadialTreeInstance(
                rootPosition: rootPos,
                upDirection: upDir,
                forwardDirection: forwardDir,
                heightMeters: heightMeters,
                canopyRadiusMeters: canopyRadius,
                trunkRadiusMeters: trunkRadius,
                planetoidIndex: planetoidIndex,
                isSmoothOrganic: true);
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

    private static void SelectBiomeFloraProfile(
        HollowBiomeKind treeBiome,
        bool isOverworld,
        float heightScale,
        ulong h1,
        ulong h2,
        out RadialFloraArchetype archetype,
        out float heightMeters,
        out float canopyRadius,
        out float trunkRadius,
        out float bio01)
    {
        float archRoll = UnitFloat(h2);
        switch (treeBiome)
        {
            case HollowBiomeKind.RedwoodHighlands:
                if (isOverworld && archRoll < 0.36f)
                {
                    archetype = RadialFloraArchetype.GiantRedwoodSpire;
                    heightMeters = 26.0f + (UnitFloat(h1) * 18.0f);
                    canopyRadius = heightMeters * (0.28f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.068f + (UnitFloat(h1 >> 32) * 0.024f));
                    bio01 = 0.22f + (UnitFloat(h2 >> 16) * 0.24f);
                }
                else if (archRoll < 0.56f)
                {
                    archetype = RadialFloraArchetype.AlpineConiferPine;
                    heightMeters = (9.0f + (UnitFloat(h1) * 8.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.30f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.042f + (UnitFloat(h1 >> 32) * 0.014f));
                    bio01 = 0.18f + (UnitFloat(h2 >> 16) * 0.20f);
                }
                else if (archRoll < 0.72f)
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
                    heightMeters = (1.6f + (UnitFloat(h1) * 2.2f)) * heightScale;
                    canopyRadius = heightMeters * (0.68f + (UnitFloat(h1 >> 16) * 0.22f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.25f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                break;

            case HollowBiomeKind.AlpinePeaks:
                if (archRoll < 0.62f)
                {
                    archetype = RadialFloraArchetype.AlpineConiferPine;
                    heightMeters = (8.0f + (UnitFloat(h1) * 10.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.28f + (UnitFloat(h1 >> 16) * 0.08f));
                    trunkRadius = heightMeters * (0.040f + (UnitFloat(h1 >> 32) * 0.014f));
                    bio01 = 0.15f + (UnitFloat(h2 >> 16) * 0.20f);
                }
                else if (archRoll < 0.76f)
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
                    heightMeters = (1.2f + (UnitFloat(h1) * 1.6f)) * heightScale;
                    canopyRadius = heightMeters * (0.58f + (UnitFloat(h1 >> 16) * 0.18f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.20f + (UnitFloat(h2 >> 16) * 0.25f);
                }
                break;

            case HollowBiomeKind.SunlitMesa:
                if (archRoll < 0.62f)
                {
                    archetype = RadialFloraArchetype.MesaSaguaroCactus;
                    heightMeters = (4.2f + (UnitFloat(h1) * 5.8f)) * heightScale;
                    canopyRadius = heightMeters * (0.34f + (UnitFloat(h1 >> 16) * 0.10f));
                    trunkRadius = heightMeters * (0.075f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.15f + (UnitFloat(h2 >> 16) * 0.15f);
                }
                else
                {
                    archetype = RadialFloraArchetype.TropicalFernCluster;
                    heightMeters = (1.2f + (UnitFloat(h1) * 1.6f)) * heightScale;
                    canopyRadius = heightMeters * (0.62f + (UnitFloat(h1 >> 16) * 0.20f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.18f + (UnitFloat(h2 >> 16) * 0.22f);
                }
                break;

            case HollowBiomeKind.VolcanicBasalt:
                if (archRoll < 0.55f)
                {
                    archetype = RadialFloraArchetype.VolcanicBasaltVent;
                    heightMeters = (5.0f + (UnitFloat(h1) * 9.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.36f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.14f + (UnitFloat(h1 >> 32) * 0.05f));
                    bio01 = 0.65f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                else if (archRoll < 0.80f)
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
                    heightMeters = (1.2f + (UnitFloat(h1) * 1.6f)) * heightScale;
                    canopyRadius = heightMeters * (0.55f + (UnitFloat(h1 >> 16) * 0.18f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.45f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                break;

            case HollowBiomeKind.AmethystCrystalGrove:
                if (archRoll < 0.52f)
                {
                    archetype = RadialFloraArchetype.AmethystCrystalSpire;
                    heightMeters = (6.0f + (UnitFloat(h1) * 10.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.38f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.12f + (UnitFloat(h1 >> 32) * 0.04f));
                    bio01 = 0.78f + (UnitFloat(h2 >> 16) * 0.22f);
                }
                else if (isOverworld && archRoll < 0.62f)
                {
                    archetype = RadialFloraArchetype.MegafaunaHomeTree;
                    heightMeters = 18.0f + (UnitFloat(h1) * 14.0f);
                    canopyRadius = heightMeters * (0.42f + (UnitFloat(h1 >> 16) * 0.12f));
                    trunkRadius = heightMeters * (0.056f + (UnitFloat(h1 >> 32) * 0.020f));
                    bio01 = 0.65f + (UnitFloat(h2 >> 16) * 0.30f);
                }
                else if (archRoll < 0.82f)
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
                    heightMeters = (1.5f + (UnitFloat(h1) * 2.0f)) * heightScale;
                    canopyRadius = heightMeters * (0.64f + (UnitFloat(h1 >> 16) * 0.20f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.45f + (UnitFloat(h2 >> 16) * 0.40f);
                }
                break;

            default: // EmeraldJungle
                if (isOverworld && archRoll < 0.12f)
                {
                    archetype = RadialFloraArchetype.MegafaunaHomeTree;
                    heightMeters = 18.0f + (UnitFloat(h1) * 18.0f);
                    canopyRadius = heightMeters * (0.44f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.058f + (UnitFloat(h1 >> 32) * 0.022f));
                    bio01 = 0.55f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                else if (archRoll < 0.46f)
                {
                    archetype = RadialFloraArchetype.SpiralJunglePalm;
                    heightMeters = (5.8f + (UnitFloat(h1) * 7.2f)) * heightScale;
                    canopyRadius = heightMeters * (0.42f + (UnitFloat(h1 >> 16) * 0.14f));
                    trunkRadius = heightMeters * (0.040f + (UnitFloat(h1 >> 32) * 0.015f));
                    bio01 = 0.25f + (UnitFloat(h2 >> 16) * 0.35f);
                }
                else if (archRoll < 0.70f)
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
                    heightMeters = (1.5f + (UnitFloat(h1) * 2.1f)) * heightScale;
                    canopyRadius = heightMeters * (0.65f + (UnitFloat(h1 >> 16) * 0.22f));
                    trunkRadius = heightMeters * 0.06f;
                    bio01 = 0.35f + (UnitFloat(h2 >> 16) * 0.45f);
                }
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPlantableForBiome(MaterialId material, HollowBiomeKind biome) =>
        IsPlantableSoil(material) ||
        (biome == HollowBiomeKind.SunlitMesa && (material == MaterialId.SoilSand || material == MaterialId.RockSandstone)) ||
        (biome == HollowBiomeKind.VolcanicBasalt && (material == MaterialId.RockBasalt || material == MaterialId.RockObsidian || material == MaterialId.RockGranite || material == MaterialId.RockLimestone)) ||
        (biome == HollowBiomeKind.AlpinePeaks && material == MaterialId.RockGranite) ||
        (biome == HollowBiomeKind.AmethystCrystalGrove && (material == MaterialId.GemAmethyst || material == MaterialId.GemCrystal || material == MaterialId.RockGranite || material == MaterialId.RockLimestone || material == MaterialId.RockBasalt));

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

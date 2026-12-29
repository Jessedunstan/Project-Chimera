using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Simulation;

/// <summary>
/// Soil &amp; micro-climate parameters sampled beneath a candidate tree root location.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct SoilFertilitySample : IEquatable<SoilFertilitySample>
{
    public float Moisture01 { get; }
    public float OrganicNitrogen01 { get; }
    public float MineralDepthMeters { get; }
    public float WindExposure01 { get; }
    public float SlopeDeg { get; }

    public SoilFertilitySample(
        float moisture01,
        float organicNitrogen01,
        float mineralDepthMeters,
        float windExposure01,
        float slopeDeg)
    {
        Moisture01 = Math.Clamp(moisture01, 0.0f, 1.0f);
        OrganicNitrogen01 = Math.Clamp(organicNitrogen01, 0.0f, 1.0f);
        MineralDepthMeters = Math.Clamp(mineralDepthMeters, 0.05f, 8.0f);
        WindExposure01 = Math.Clamp(windExposure01, 0.0f, 1.0f);
        SlopeDeg = Math.Clamp(slopeDeg, 0.0f, 80.0f);
    }

    public float ComputeCompositeFertility01()
    {
        float depthTerm = Math.Clamp(MineralDepthMeters / 3.0f, 0.0f, 1.0f);
        float slopePenalty = Math.Clamp(SlopeDeg / 45.0f, 0.0f, 1.0f) * 0.22f;
        return Math.Clamp(
            (0.42f * Moisture01) + (0.44f * OrganicNitrogen01) + (0.14f * depthTerm) - slopePenalty,
            0.05f,
            1.0f);
    }

    public bool Equals(SoilFertilitySample other) =>
        Moisture01 == other.Moisture01 &&
        OrganicNitrogen01 == other.OrganicNitrogen01 &&
        MineralDepthMeters == other.MineralDepthMeters &&
        WindExposure01 == other.WindExposure01 &&
        SlopeDeg == other.SlopeDeg;

    public override bool Equals(object? obj) => obj is SoilFertilitySample other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Moisture01, OrganicNitrogen01, MineralDepthMeters, WindExposure01, SlopeDeg);
}

/// <summary>
/// Vertical jungle/forest canopy stratum for layered emergent, mid-story, and understory generation.
/// </summary>
public enum ForestCanopyStratum : byte
{
    Auto = 0,
    Emergent = 1,
    MidStory = 2,
    Understory = 3
}

/// <summary>
/// Procedural botanical &amp; xenobotanical species catalog (14 distinct species, 0..13).
/// Preserves legacy 0=Oak, 1=Conifer, 2=Krummholz indices for full backward compatibility.
/// </summary>
public enum ProceduralTreeSpecies : byte
{
    AncientOak = 0,
    AlpineConifer = 1,
    WindblownKrummholz = 2,
    GiantRedwood = 3,
    WeepingWillow = 4,
    SavannaBaobab = 5,
    BanyanStrangler = 6,
    SilverBirch = 7,
    AlienCrystalSpire = 8,
    AlienBioluminescentWillow = 9,
    AlienSporeUmbrella = 10,
    AlienVoidTendril = 11,
    AlienFloatingCanopy = 12,
    AlienWorldTree = 13
}

/// <summary>
/// Macro canopy crown silhouette profile governing multi-order bough distribution and leaf-card clustering.
/// </summary>
public enum TreeCrownProfile : byte
{
    Dome = 0,
    Cone = 1,
    Umbrella = 2,
    Weeping = 3,
    CrystallineSpire = 4,
    TendrilCluster = 5,
    FloatingCanopy = 6,
    ColumnarMega = 7
}

/// <summary>
/// Anatomical branch segment role within the multi-order tree spline skeleton.
/// </summary>
public enum TreeBranchKind : byte
{
    Trunk = 0,
    ButtressRoot = 1,
    PrimaryBough = 2,
    SecondaryLimb = 3,
    TerminalTwig = 4,
    HangingTendril = 5,
    PropRoot = 6
}

/// <summary>
/// Bitmask flags describing foliage anchor cluster rendering &amp; lighting behavior.
/// </summary>
[Flags]
public enum TreeFoliageClusterFlags : byte
{
    None = 0,
    Bioluminescent = 1 << 0,
    HangingTendril = 1 << 1,
    CrystallineFacet = 1 << 2,
    FloatingCanopy = 1 << 3
}

/// <summary>
/// Procedural botanical genome synthesized purely from world seed + local SoilFertilitySample.
/// Supports normal forest trees as well as 45m-120m+ Giant Redwoods and Alien Mega-Trees.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeGenomeParams : IEquatable<TreeGenomeParams>
{
    public ulong Seed { get; }
    public byte SpeciesId { get; } // Maps to ProceduralTreeSpecies (0..13)
    public float TrunkHeightMeters { get; }
    public float TrunkRadiusMeters { get; }
    public float BranchingAngleRad { get; }
    public float CanopyRadiusMeters { get; }
    public float CanopyDensity01 { get; }
    public float WoodStiffnessGpa { get; }
    public float RootSpreadMeters { get; }
    public float BiomassScore { get; }

    public TreeGenomeParams(
        ulong seed,
        byte speciesId,
        float trunkHeightMeters,
        float trunkRadiusMeters,
        float branchingAngleRad,
        float canopyRadiusMeters,
        float canopyDensity01,
        float woodStiffnessGpa,
        float rootSpreadMeters,
        float biomassScore)
    {
        Seed = seed;
        SpeciesId = speciesId;
        TrunkHeightMeters = trunkHeightMeters;
        TrunkRadiusMeters = trunkRadiusMeters;
        BranchingAngleRad = branchingAngleRad;
        CanopyRadiusMeters = canopyRadiusMeters;
        CanopyDensity01 = canopyDensity01;
        WoodStiffnessGpa = woodStiffnessGpa;
        RootSpreadMeters = rootSpreadMeters;
        BiomassScore = biomassScore;
    }

    public bool Equals(TreeGenomeParams other) =>
        Seed == other.Seed &&
        SpeciesId == other.SpeciesId &&
        TrunkHeightMeters == other.TrunkHeightMeters &&
        TrunkRadiusMeters == other.TrunkRadiusMeters &&
        BranchingAngleRad == other.BranchingAngleRad &&
        CanopyRadiusMeters == other.CanopyRadiusMeters &&
        CanopyDensity01 == other.CanopyDensity01 &&
        WoodStiffnessGpa == other.WoodStiffnessGpa &&
        RootSpreadMeters == other.RootSpreadMeters &&
        BiomassScore == other.BiomassScore;

    public override bool Equals(object? obj) => obj is TreeGenomeParams other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Seed, SpeciesId, TrunkHeightMeters, TrunkRadiusMeters, CanopyRadiusMeters, BiomassScore);
}

/// <summary>
/// Authoritative per-species botanical &amp; visual baseline parameters (unmanaged blittable struct).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeSpeciesGenomeProfile
{
    public ProceduralTreeSpecies Species { get; }
    public TreeCrownProfile CrownProfile { get; }
    public MaterialId WoodMaterial { get; }
    public MaterialId FoliageMaterial { get; }
    public byte LeafCardStyleIndex { get; }
    public byte MaxBranchOrder { get; }
    public byte IsAlien { get; }
    public byte IsGiant { get; }
    public float MinHeightMeters { get; }
    public float MaxHeightMeters { get; }
    public float BaseRadiusRatio { get; }
    public float CanopyRadiusRatio { get; }
    public float CrownStartFraction { get; }
    public float ButtressFlareStrength { get; }
    public float BranchDroop { get; }
    public float BranchCurl { get; }
    public float BranchTwistRad { get; }
    public float PhyllotaxisSpiralAngleRad { get; }
    public float BarkHue01 { get; }
    public float BarkRoughness01 { get; }
    public Vector3 BarkColorLinear { get; }
    public Vector3 BarkHighlightLinear { get; }
    public float LeafHue01 { get; }
    public float SubsurfaceTranslucency01 { get; }
    public Vector3 LeafColorLinear { get; }
    public Vector3 LeafTipColorLinear { get; }
    public float BioluminescenceIntensity { get; }
    public Vector3 BioluminescenceColorLinear { get; }

    public TreeSpeciesGenomeProfile(
        ProceduralTreeSpecies species,
        TreeCrownProfile crownProfile,
        MaterialId woodMaterial,
        MaterialId foliageMaterial,
        byte leafCardStyleIndex,
        byte maxBranchOrder,
        byte isAlien,
        byte isGiant,
        float minHeightMeters,
        float maxHeightMeters,
        float baseRadiusRatio,
        float canopyRadiusRatio,
        float crownStartFraction,
        float buttressFlareStrength,
        float branchDroop,
        float branchCurl,
        float branchTwistRad,
        float phyllotaxisSpiralAngleRad,
        float barkHue01,
        float barkRoughness01,
        Vector3 barkColorLinear,
        Vector3 barkHighlightLinear,
        float leafHue01,
        float subsurfaceTranslucency01,
        Vector3 leafColorLinear,
        Vector3 leafTipColorLinear,
        float bioluminescenceIntensity,
        Vector3 bioluminescenceColorLinear)
    {
        Species = species;
        CrownProfile = crownProfile;
        WoodMaterial = woodMaterial;
        FoliageMaterial = foliageMaterial;
        LeafCardStyleIndex = leafCardStyleIndex;
        MaxBranchOrder = maxBranchOrder;
        IsAlien = isAlien;
        IsGiant = isGiant;
        MinHeightMeters = minHeightMeters;
        MaxHeightMeters = maxHeightMeters;
        BaseRadiusRatio = baseRadiusRatio;
        CanopyRadiusRatio = canopyRadiusRatio;
        CrownStartFraction = crownStartFraction;
        ButtressFlareStrength = buttressFlareStrength;
        BranchDroop = branchDroop;
        BranchCurl = branchCurl;
        BranchTwistRad = branchTwistRad;
        PhyllotaxisSpiralAngleRad = phyllotaxisSpiralAngleRad;
        BarkHue01 = barkHue01;
        BarkRoughness01 = barkRoughness01;
        BarkColorLinear = barkColorLinear;
        BarkHighlightLinear = barkHighlightLinear;
        LeafHue01 = leafHue01;
        SubsurfaceTranslucency01 = subsurfaceTranslucency01;
        LeafColorLinear = leafColorLinear;
        LeafTipColorLinear = leafTipColorLinear;
        BioluminescenceIntensity = bioluminescenceIntensity;
        BioluminescenceColorLinear = bioluminescenceColorLinear;
    }
}

/// <summary>
/// Seed-modulated per-tree morphological &amp; shader genome resolved deterministically from <see cref="TreeGenomeParams"/>.
/// Used by <c>MicroVoxelForestPresenter</c> for tapered bark shaders, Chlorophyll leaf-cards, and octahedral far LODs.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeVisualGenome
{
    public ProceduralTreeSpecies Species { get; }
    public TreeCrownProfile CrownProfile { get; }
    public MaterialId WoodMaterial { get; }
    public MaterialId FoliageMaterial { get; }
    public byte LeafCardStyleIndex { get; }
    public byte MaxBranchOrder { get; }
    public byte IsAlien { get; }
    public byte IsGiant { get; }
    public float BarkHue01 { get; }
    public float BarkRoughness01 { get; }
    public Vector3 BarkColorLinear { get; }
    public Vector3 BarkHighlightLinear { get; }
    public float LeafHue01 { get; }
    public float SubsurfaceTranslucency01 { get; }
    public Vector3 LeafColorLinear { get; }
    public Vector3 LeafTipColorLinear { get; }
    public float BioluminescenceIntensity { get; }
    public Vector3 BioluminescenceColorLinear { get; }
    public float BranchDroop { get; }
    public float BranchCurl { get; }
    public float BranchTwistRad { get; }
    public float PhyllotaxisSpiralAngleRad { get; }
    public float CrownStartFraction { get; }
    public float ButtressFlareStrength { get; }

    public TreeVisualGenome(
        ProceduralTreeSpecies species,
        TreeCrownProfile crownProfile,
        MaterialId woodMaterial,
        MaterialId foliageMaterial,
        byte leafCardStyleIndex,
        byte maxBranchOrder,
        byte isAlien,
        byte isGiant,
        float barkHue01,
        float barkRoughness01,
        Vector3 barkColorLinear,
        Vector3 barkHighlightLinear,
        float leafHue01,
        float subsurfaceTranslucency01,
        Vector3 leafColorLinear,
        Vector3 leafTipColorLinear,
        float bioluminescenceIntensity,
        Vector3 bioluminescenceColorLinear,
        float branchDroop,
        float branchCurl,
        float branchTwistRad,
        float phyllotaxisSpiralAngleRad,
        float crownStartFraction,
        float buttressFlareStrength)
    {
        Species = species;
        CrownProfile = crownProfile;
        WoodMaterial = woodMaterial;
        FoliageMaterial = foliageMaterial;
        LeafCardStyleIndex = leafCardStyleIndex;
        MaxBranchOrder = maxBranchOrder;
        IsAlien = isAlien;
        IsGiant = isGiant;
        BarkHue01 = barkHue01;
        BarkRoughness01 = barkRoughness01;
        BarkColorLinear = barkColorLinear;
        BarkHighlightLinear = barkHighlightLinear;
        LeafHue01 = leafHue01;
        SubsurfaceTranslucency01 = subsurfaceTranslucency01;
        LeafColorLinear = leafColorLinear;
        LeafTipColorLinear = leafTipColorLinear;
        BioluminescenceIntensity = bioluminescenceIntensity;
        BioluminescenceColorLinear = bioluminescenceColorLinear;
        BranchDroop = branchDroop;
        BranchCurl = branchCurl;
        BranchTwistRad = branchTwistRad;
        PhyllotaxisSpiralAngleRad = phyllotaxisSpiralAngleRad;
        CrownStartFraction = crownStartFraction;
        ButtressFlareStrength = buttressFlareStrength;
    }
}

/// <summary>
/// Tapered 3D branch spline segment in tree-local space (root at 0,0,0) for smooth tapered bark mesh synthesis.
/// Unmanaged 40-byte struct for 0-byte GC preallocated buffers.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TreeBranchSegment
{
    public Vector3 Start;
    public Vector3 End;
    public float StartRadius;
    public float EndRadius;
    public byte Order; // 0 = Trunk / Buttress, 1 = Primary Bough, 2 = Secondary Limb, 3 = Terminal Twig
    public TreeBranchKind SegmentKind;
    public byte MaterialKind; // 0 = Wood/Bark, 1 = Crystal, 2 = FungalStalk, 3 = VineTendril
    public byte SpeciesId;
    public ushort ParentIndex; // 0xFFFF for root base
    public ushort SplineSeed;
}

/// <summary>
/// Foliage cluster anchor with outward spherical canopy normal for Chlorophyll leaf-card lighting,
/// species UV/style index, and alien bioluminescent emission intensity.
/// Unmanaged 44-byte struct for 0-byte GC preallocated buffers.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TreeFoliageCluster
{
    public Vector3 Position;
    public Vector3 OutwardNormal; // Unit outward normal from crown center for Chlorophyll spherical lighting
    public float ClusterRadius;
    public float EmissiveIntensity;
    public float SubsurfaceTranslucency;
    public float ColorVariation01;
    public byte LeafCardStyleIndex;
    public byte Order;
    public TreeFoliageClusterFlags ClusterFlags;
    public byte SpeciesId;
}

/// <summary>
/// Summary output emitted by <see cref="ProceduralTreeGenomeEngine.GenerateTreeSkeleton"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeSkeletonResult
{
    public int BranchSegmentCount { get; }
    public int FoliageClusterCount { get; }
    public int ButtressRootCount { get; }
    public float MaxCanopyRadiusMeters { get; }
    public float PeakHeightMeters { get; }
    public Vector3 CanopyCenterLocal { get; }

    public TreeSkeletonResult(
        int branchSegmentCount,
        int foliageClusterCount,
        int buttressRootCount,
        float maxCanopyRadiusMeters,
        float peakHeightMeters,
        Vector3 canopyCenterLocal)
    {
        BranchSegmentCount = branchSegmentCount;
        FoliageClusterCount = foliageClusterCount;
        ButtressRootCount = buttressRootCount;
        MaxCanopyRadiusMeters = maxCanopyRadiusMeters;
        PeakHeightMeters = peakHeightMeters;
        CanopyCenterLocal = canopyCenterLocal;
    }
}

/// <summary>
/// One 1x1x1m rest-pose tree-local micro-voxel brick node (76 bytes unmanaged).
/// Coordinates are local to tree root (0, 0, 0).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TreeMicroVoxelNode
{
    public short CellX;
    public short CellY;
    public short CellZ;
    public MaterialId Material;
    public byte IsFoliage; // 0 = Wood/Bark, 1 = Living Leaf/Needle Cluster
    public MicroVoxelBrick8x8x8 Brick;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeChopResult
{
    public int CarvedMicroVoxels { get; }
    public float RemainingTrunkCrossSection01 { get; }
    public bool TreeFelled { get; }
    public int HitNodeIndex { get; }

    public TreeChopResult(int carvedMicroVoxels, float remainingTrunkCrossSection01, bool treeFelled, int hitNodeIndex)
    {
        CarvedMicroVoxels = carvedMicroVoxels;
        RemainingTrunkCrossSection01 = remainingTrunkCrossSection01;
        TreeFelled = treeFelled;
        HitNodeIndex = hitNodeIndex;
    }
}

/// <summary>
/// Pure C# Hybrid Procedural Tree &amp; Micro-Voxel Destruction Engine.
/// Synthesizes 14 distinct SpeedTree-grade botanical and alien species up to Giant 45m-125m+ mega-tree scale,
/// outputting multi-order tapered branch splines, Chlorophyll spherical-lit foliage anchor clusters,
/// and rest-pose 12.5 cm MicroVoxelBrick8x8x8 occupancy paired with inverse wind-deflection carving.
/// Strictly 0-byte steady-state GC allocation and zero Godot.* references.
/// </summary>
public static class ProceduralTreeGenomeEngine
{
    public const int MaxNodesPerTree = 512;
    public const int SpeciesCount = 14;
    public const int MaxBranchSegmentsPerTree = 512;
    public const int MaxFoliageClustersPerTree = 512;

    private const float GoldenAngleRad = 2.39996323f;

    private static readonly TreeSpeciesGenomeProfile[] s_speciesProfiles = BuildSpeciesProfiles();

    private static TreeSpeciesGenomeProfile[] BuildSpeciesProfiles()
    {
        return new[]
        {
            // 0: AncientOak — Broad gnarled oak dome, deeply furrowed warm brown bark, rich broadleaf clusters
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AncientOak, TreeCrownProfile.Dome,
                MaterialId.WoodOak, MaterialId.FloraLeaves,
                leafCardStyleIndex: 0, maxBranchOrder: 3, isAlien: 0, isGiant: 0,
                minHeightMeters: 5.5f, maxHeightMeters: 21.0f, baseRadiusRatio: 0.058f, canopyRadiusRatio: 0.56f,
                crownStartFraction: 0.44f, buttressFlareStrength: 0.65f,
                branchDroop: 0.14f, branchCurl: 0.24f, branchTwistRad: 0.35f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.08f, barkRoughness01: 0.88f,
                barkColorLinear: new Vector3(0.32f, 0.21f, 0.13f), barkHighlightLinear: new Vector3(0.46f, 0.34f, 0.22f),
                leafHue01: 0.29f, subsurfaceTranslucency01: 0.52f,
                leafColorLinear: new Vector3(0.18f, 0.48f, 0.16f), leafTipColorLinear: new Vector3(0.34f, 0.66f, 0.20f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 1: AlpineConifer — Tall straight spire with tiered downward-swept needle boughs
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlpineConifer, TreeCrownProfile.Cone,
                MaterialId.WoodPine, MaterialId.FloraNeedleLeaves,
                leafCardStyleIndex: 1, maxBranchOrder: 3, isAlien: 0, isGiant: 0,
                minHeightMeters: 5.0f, maxHeightMeters: 24.0f, baseRadiusRatio: 0.040f, canopyRadiusRatio: 0.26f,
                crownStartFraction: 0.24f, buttressFlareStrength: 0.42f,
                branchDroop: 0.28f, branchCurl: 0.10f, branchTwistRad: 0.12f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.06f, barkRoughness01: 0.82f,
                barkColorLinear: new Vector3(0.28f, 0.17f, 0.12f), barkHighlightLinear: new Vector3(0.42f, 0.26f, 0.18f),
                leafHue01: 0.38f, subsurfaceTranslucency01: 0.35f,
                leafColorLinear: new Vector3(0.11f, 0.34f, 0.21f), leafTipColorLinear: new Vector3(0.20f, 0.46f, 0.27f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 2: WindblownKrummholz — Stunted wind-flagged alpine survivor with asymmetric reaction wood
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.WindblownKrummholz, TreeCrownProfile.Dome,
                MaterialId.WoodOak, MaterialId.FloraLeaves,
                leafCardStyleIndex: 2, maxBranchOrder: 2, isAlien: 0, isGiant: 0,
                minHeightMeters: 2.2f, maxHeightMeters: 5.4f, baseRadiusRatio: 0.075f, canopyRadiusRatio: 0.46f,
                crownStartFraction: 0.40f, buttressFlareStrength: 0.55f,
                branchDroop: 0.18f, branchCurl: 0.58f, branchTwistRad: 0.95f, phyllotaxisSpiralAngleRad: 2.15f,
                barkHue01: 0.10f, barkRoughness01: 0.94f,
                barkColorLinear: new Vector3(0.44f, 0.37f, 0.29f), barkHighlightLinear: new Vector3(0.58f, 0.52f, 0.44f),
                leafHue01: 0.22f, subsurfaceTranslucency01: 0.42f,
                leafColorLinear: new Vector3(0.36f, 0.42f, 0.20f), leafTipColorLinear: new Vector3(0.48f, 0.52f, 0.25f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 3: GiantRedwood — Colossal 45m-118m+ Hyperion/Sequoiadendron with cathedral buttresses
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.GiantRedwood, TreeCrownProfile.ColumnarMega,
                MaterialId.WoodRedwood, MaterialId.FloraNeedleLeaves,
                leafCardStyleIndex: 3, maxBranchOrder: 3, isAlien: 0, isGiant: 1,
                minHeightMeters: 45.0f, maxHeightMeters: 118.0f, baseRadiusRatio: 0.044f, canopyRadiusRatio: 0.16f,
                crownStartFraction: 0.48f, buttressFlareStrength: 2.35f,
                branchDroop: 0.24f, branchCurl: 0.18f, branchTwistRad: 0.18f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.04f, barkRoughness01: 0.92f,
                barkColorLinear: new Vector3(0.42f, 0.18f, 0.10f), barkHighlightLinear: new Vector3(0.58f, 0.29f, 0.16f),
                leafHue01: 0.35f, subsurfaceTranslucency01: 0.48f,
                leafColorLinear: new Vector3(0.13f, 0.38f, 0.18f), leafTipColorLinear: new Vector3(0.26f, 0.54f, 0.24f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 4: WeepingWillow — Graceful wide arch scaffold with cascading pendulous leaf curtains
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.WeepingWillow, TreeCrownProfile.Weeping,
                MaterialId.WoodOak, MaterialId.FloraNeedleLeaves,
                leafCardStyleIndex: 4, maxBranchOrder: 3, isAlien: 0, isGiant: 0,
                minHeightMeters: 7.5f, maxHeightMeters: 19.0f, baseRadiusRatio: 0.052f, canopyRadiusRatio: 0.62f,
                crownStartFraction: 0.38f, buttressFlareStrength: 0.72f,
                branchDroop: 0.88f, branchCurl: 0.30f, branchTwistRad: 0.26f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.11f, barkRoughness01: 0.80f,
                barkColorLinear: new Vector3(0.35f, 0.28f, 0.18f), barkHighlightLinear: new Vector3(0.48f, 0.40f, 0.26f),
                leafHue01: 0.26f, subsurfaceTranslucency01: 0.72f,
                leafColorLinear: new Vector3(0.28f, 0.58f, 0.18f), leafTipColorLinear: new Vector3(0.50f, 0.74f, 0.26f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 5: SavannaBaobab — Iconic swollen bottle trunk with flat apical umbrella crown
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.SavannaBaobab, TreeCrownProfile.Umbrella,
                MaterialId.WoodOak, MaterialId.FloraLeaves,
                leafCardStyleIndex: 5, maxBranchOrder: 3, isAlien: 0, isGiant: 0,
                minHeightMeters: 10.0f, maxHeightMeters: 28.0f, baseRadiusRatio: 0.125f, canopyRadiusRatio: 0.58f,
                crownStartFraction: 0.74f, buttressFlareStrength: 1.35f,
                branchDroop: 0.04f, branchCurl: 0.22f, branchTwistRad: 0.20f, phyllotaxisSpiralAngleRad: 2.399963f,
                barkHue01: 0.07f, barkRoughness01: 0.64f,
                barkColorLinear: new Vector3(0.46f, 0.36f, 0.30f), barkHighlightLinear: new Vector3(0.62f, 0.52f, 0.44f),
                leafHue01: 0.23f, subsurfaceTranslucency01: 0.46f,
                leafColorLinear: new Vector3(0.26f, 0.48f, 0.15f), leafTipColorLinear: new Vector3(0.44f, 0.60f, 0.21f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 6: BanyanStrangler — Colossal cathedral umbrella with flared buttresses, hanging prop roots, & bioluminescent epiphyte vines
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.BanyanStrangler, TreeCrownProfile.Umbrella,
                MaterialId.WoodOak, MaterialId.FloraLeaves,
                leafCardStyleIndex: 6, maxBranchOrder: 3, isAlien: 0, isGiant: 1,
                minHeightMeters: 22.0f, maxHeightMeters: 58.0f, baseRadiusRatio: 0.068f, canopyRadiusRatio: 0.56f,
                crownStartFraction: 0.44f, buttressFlareStrength: 2.85f,
                branchDroop: 0.14f, branchCurl: 0.38f, branchTwistRad: 0.55f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.09f, barkRoughness01: 0.78f,
                barkColorLinear: new Vector3(0.39f, 0.33f, 0.25f), barkHighlightLinear: new Vector3(0.54f, 0.46f, 0.36f),
                leafHue01: 0.31f, subsurfaceTranslucency01: 0.62f,
                leafColorLinear: new Vector3(0.14f, 0.46f, 0.16f), leafTipColorLinear: new Vector3(0.28f, 0.64f, 0.22f),
                bioluminescenceIntensity: 1.35f, bioluminescenceColorLinear: new Vector3(0.18f, 0.88f, 0.72f)),

            // 7: SilverBirch — Slender white-barked curving column with luminous golden-green canopy
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.SilverBirch, TreeCrownProfile.Dome,
                MaterialId.WoodOak, MaterialId.FloraNeedleLeaves,
                leafCardStyleIndex: 7, maxBranchOrder: 3, isAlien: 0, isGiant: 0,
                minHeightMeters: 6.0f, maxHeightMeters: 17.5f, baseRadiusRatio: 0.026f, canopyRadiusRatio: 0.34f,
                crownStartFraction: 0.48f, buttressFlareStrength: 0.28f,
                branchDroop: 0.16f, branchCurl: 0.18f, branchTwistRad: 0.14f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.14f, barkRoughness01: 0.52f,
                barkColorLinear: new Vector3(0.84f, 0.82f, 0.78f), barkHighlightLinear: new Vector3(0.20f, 0.19f, 0.18f),
                leafHue01: 0.21f, subsurfaceTranslucency01: 0.78f,
                leafColorLinear: new Vector3(0.34f, 0.62f, 0.18f), leafTipColorLinear: new Vector3(0.64f, 0.78f, 0.24f),
                bioluminescenceIntensity: 0.0f, bioluminescenceColorLinear: Vector3.Zero),

            // 8: AlienCrystalSpire — Faceted prismatic mineral-flora obelisk with glowing crystal foliage shards
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienCrystalSpire, TreeCrownProfile.CrystallineSpire,
                MaterialId.GemCrystal, MaterialId.GemCrystal,
                leafCardStyleIndex: 8, maxBranchOrder: 3, isAlien: 1, isGiant: 0,
                minHeightMeters: 14.0f, maxHeightMeters: 52.0f, baseRadiusRatio: 0.046f, canopyRadiusRatio: 0.24f,
                crownStartFraction: 0.28f, buttressFlareStrength: 1.45f,
                branchDroop: -0.62f, branchCurl: 0.04f, branchTwistRad: 0.05f, phyllotaxisSpiralAngleRad: 1.5707963f,
                barkHue01: 0.56f, barkRoughness01: 0.14f,
                barkColorLinear: new Vector3(0.18f, 0.34f, 0.58f), barkHighlightLinear: new Vector3(0.46f, 0.84f, 0.96f),
                leafHue01: 0.52f, subsurfaceTranslucency01: 0.92f,
                leafColorLinear: new Vector3(0.24f, 0.82f, 0.98f), leafTipColorLinear: new Vector3(0.84f, 0.96f, 1.00f),
                bioluminescenceIntensity: 2.85f, bioluminescenceColorLinear: new Vector3(0.28f, 0.86f, 1.00f)),

            // 9: AlienBioluminescentWillow — Pandora-inspired luminous cyan-magenta weeping mega-willow
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienBioluminescentWillow, TreeCrownProfile.Weeping,
                MaterialId.FloraVine, MaterialId.FloraBioluminescentFungus,
                leafCardStyleIndex: 9, maxBranchOrder: 3, isAlien: 1, isGiant: 1,
                minHeightMeters: 24.0f, maxHeightMeters: 58.0f, baseRadiusRatio: 0.052f, canopyRadiusRatio: 0.52f,
                crownStartFraction: 0.40f, buttressFlareStrength: 2.55f,
                branchDroop: 0.95f, branchCurl: 0.42f, branchTwistRad: 0.48f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.72f, barkRoughness01: 0.46f,
                barkColorLinear: new Vector3(0.16f, 0.14f, 0.28f), barkHighlightLinear: new Vector3(0.32f, 0.48f, 0.78f),
                leafHue01: 0.54f, subsurfaceTranslucency01: 0.88f,
                leafColorLinear: new Vector3(0.12f, 0.78f, 0.86f), leafTipColorLinear: new Vector3(0.86f, 0.36f, 0.94f),
                bioluminescenceIntensity: 3.65f, bioluminescenceColorLinear: new Vector3(0.22f, 0.92f, 0.98f)),

            // 10: AlienSporeUmbrella — Monumental glowing mushroom/fungal parasol with ribbed under-gill glow
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienSporeUmbrella, TreeCrownProfile.Umbrella,
                MaterialId.WoodTowerCap, MaterialId.FloraSporeCap,
                leafCardStyleIndex: 10, maxBranchOrder: 2, isAlien: 1, isGiant: 0,
                minHeightMeters: 12.0f, maxHeightMeters: 46.0f, baseRadiusRatio: 0.068f, canopyRadiusRatio: 0.64f,
                crownStartFraction: 0.66f, buttressFlareStrength: 1.95f,
                branchDroop: 0.12f, branchCurl: 0.14f, branchTwistRad: 0.22f, phyllotaxisSpiralAngleRad: 0.785398f,
                barkHue01: 0.78f, barkRoughness01: 0.58f,
                barkColorLinear: new Vector3(0.68f, 0.62f, 0.74f), barkHighlightLinear: new Vector3(0.86f, 0.82f, 0.92f),
                leafHue01: 0.82f, subsurfaceTranslucency01: 0.84f,
                leafColorLinear: new Vector3(0.58f, 0.16f, 0.74f), leafTipColorLinear: new Vector3(0.98f, 0.48f, 0.68f),
                bioluminescenceIntensity: 2.65f, bioluminescenceColorLinear: new Vector3(0.92f, 0.34f, 0.78f)),

            // 11: AlienVoidTendril — Corkscrew helical obsidian-violet tendrils with pulsing void-amber lantern pods
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienVoidTendril, TreeCrownProfile.TendrilCluster,
                MaterialId.FloraVine, MaterialId.FloraBioluminescentFungus,
                leafCardStyleIndex: 11, maxBranchOrder: 3, isAlien: 1, isGiant: 0,
                minHeightMeters: 14.0f, maxHeightMeters: 48.0f, baseRadiusRatio: 0.044f, canopyRadiusRatio: 0.44f,
                crownStartFraction: 0.30f, buttressFlareStrength: 1.85f,
                branchDroop: -0.18f, branchCurl: 0.94f, branchTwistRad: 1.85f, phyllotaxisSpiralAngleRad: 2.094395f,
                barkHue01: 0.76f, barkRoughness01: 0.32f,
                barkColorLinear: new Vector3(0.11f, 0.08f, 0.16f), barkHighlightLinear: new Vector3(0.38f, 0.16f, 0.58f),
                leafHue01: 0.88f, subsurfaceTranslucency01: 0.76f,
                leafColorLinear: new Vector3(0.52f, 0.14f, 0.84f), leafTipColorLinear: new Vector3(1.00f, 0.64f, 0.18f),
                bioluminescenceIntensity: 3.10f, bioluminescenceColorLinear: new Vector3(0.76f, 0.28f, 1.00f)),

            // 12: AlienFloatingCanopy — Tiered levitating foliage discs tethered by diamagnetic vine filaments
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienFloatingCanopy, TreeCrownProfile.FloatingCanopy,
                MaterialId.ShatteredSpireStone, MaterialId.FloraBioluminescentFungus,
                leafCardStyleIndex: 12, maxBranchOrder: 3, isAlien: 1, isGiant: 1,
                minHeightMeters: 28.0f, maxHeightMeters: 60.0f, baseRadiusRatio: 0.040f, canopyRadiusRatio: 0.48f,
                crownStartFraction: 0.42f, buttressFlareStrength: 2.35f,
                branchDroop: -0.24f, branchCurl: 0.28f, branchTwistRad: 0.65f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.50f, barkRoughness01: 0.38f,
                barkColorLinear: new Vector3(0.74f, 0.80f, 0.86f), barkHighlightLinear: new Vector3(0.32f, 0.92f, 0.84f),
                leafHue01: 0.46f, subsurfaceTranslucency01: 0.90f,
                leafColorLinear: new Vector3(0.10f, 0.78f, 0.62f), leafTipColorLinear: new Vector3(0.42f, 1.00f, 0.88f),
                bioluminescenceIntensity: 2.95f, bioluminescenceColorLinear: new Vector3(0.18f, 0.96f, 0.76f)),

            // 13: AlienWorldTree — Colossal 55m-125m+ Mega-Yggdrasil with golden-cyan bioluminescent cloud canopy
            new TreeSpeciesGenomeProfile(
                ProceduralTreeSpecies.AlienWorldTree, TreeCrownProfile.ColumnarMega,
                MaterialId.WoodRedwood, MaterialId.FloraLeaves,
                leafCardStyleIndex: 13, maxBranchOrder: 3, isAlien: 1, isGiant: 1,
                minHeightMeters: 55.0f, maxHeightMeters: 125.0f, baseRadiusRatio: 0.048f, canopyRadiusRatio: 0.28f,
                crownStartFraction: 0.44f, buttressFlareStrength: 3.10f,
                branchDroop: 0.08f, branchCurl: 0.32f, branchTwistRad: 0.42f, phyllotaxisSpiralAngleRad: GoldenAngleRad,
                barkHue01: 0.11f, barkRoughness01: 0.70f,
                barkColorLinear: new Vector3(0.42f, 0.32f, 0.20f), barkHighlightLinear: new Vector3(0.84f, 0.68f, 0.30f),
                leafHue01: 0.14f, subsurfaceTranslucency01: 0.94f,
                leafColorLinear: new Vector3(0.86f, 0.70f, 0.18f), leafTipColorLinear: new Vector3(0.42f, 0.98f, 0.88f),
                bioluminescenceIntensity: 3.85f, bioluminescenceColorLinear: new Vector3(0.96f, 0.78f, 0.28f))
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix64(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Hash01(ulong state)
    {
        return (Mix64(state) >> 40) * (1.0f / 16777216.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
    {
        float lenSq = v.LengthSquared();
        return lenSq > 1e-8f ? v / MathF.Sqrt(lenSq) : fallback;
    }

    /// <summary>
    /// Returns the authoritative species genome baseline for any <see cref="ProceduralTreeSpecies"/>.
    /// Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TreeSpeciesGenomeProfile GetSpeciesProfile(ProceduralTreeSpecies species)
    {
        int idx = (int)species;
        if ((uint)idx >= (uint)s_speciesProfiles.Length)
            idx = 0;
        return s_speciesProfiles[idx];
    }

    /// <summary>
    /// Returns the authoritative species genome baseline for any raw <see cref="TreeGenomeParams.SpeciesId"/>.
    /// Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TreeSpeciesGenomeProfile GetSpeciesProfile(byte speciesId)
    {
        int idx = speciesId < s_speciesProfiles.Length ? speciesId : 0;
        return s_speciesProfiles[idx];
    }

    /// <summary>
    /// Maps any of the 22 <see cref="UniversalTreeSpeciesId"/> catalog entries to its corresponding
    /// high-detail <see cref="ProceduralTreeSpecies"/> morphology.
    /// </summary>
    public static ProceduralTreeSpecies MapUniversalSpecies(UniversalTreeSpeciesId universalSpecies)
    {
        return universalSpecies switch
        {
            UniversalTreeSpeciesId.TowerCap => ProceduralTreeSpecies.AlienSporeUmbrella,
            UniversalTreeSpeciesId.Fungiwood => ProceduralTreeSpecies.AlienVoidTendril,
            UniversalTreeSpeciesId.SporeTree => ProceduralTreeSpecies.AlienSporeUmbrella,
            UniversalTreeSpeciesId.GoblinCap => ProceduralTreeSpecies.AlienSporeUmbrella,
            UniversalTreeSpeciesId.BlackCap => ProceduralTreeSpecies.AlienVoidTendril,
            UniversalTreeSpeciesId.BloodThorn => ProceduralTreeSpecies.AlienVoidTendril,
            UniversalTreeSpeciesId.Oak => ProceduralTreeSpecies.AncientOak,
            UniversalTreeSpeciesId.Birch => ProceduralTreeSpecies.SilverBirch,
            UniversalTreeSpeciesId.Spruce => ProceduralTreeSpecies.AlpineConifer,
            UniversalTreeSpeciesId.DarkOak => ProceduralTreeSpecies.AncientOak,
            UniversalTreeSpeciesId.Acacia => ProceduralTreeSpecies.SavannaBaobab,
            UniversalTreeSpeciesId.Jungle => ProceduralTreeSpecies.GiantRedwood,
            UniversalTreeSpeciesId.Mangrove => ProceduralTreeSpecies.BanyanStrangler,
            UniversalTreeSpeciesId.AnimaTree => ProceduralTreeSpecies.AlienBioluminescentWillow,
            UniversalTreeSpeciesId.GauranlenTree => ProceduralTreeSpecies.AlienWorldTree,
            UniversalTreeSpeciesId.SaguaroCactus => ProceduralTreeSpecies.AlienCrystalSpire,
            UniversalTreeSpeciesId.WillowTree => ProceduralTreeSpecies.WeepingWillow,
            UniversalTreeSpeciesId.CavernBamboo => ProceduralTreeSpecies.AlienCrystalSpire,
            UniversalTreeSpeciesId.TeakTree => ProceduralTreeSpecies.BanyanStrangler,
            UniversalTreeSpeciesId.CrimsonFungus => ProceduralTreeSpecies.AlienSporeUmbrella,
            UniversalTreeSpeciesId.WarpedFungus => ProceduralTreeSpecies.AlienFloatingCanopy,
            UniversalTreeSpeciesId.ChorusPlant => ProceduralTreeSpecies.AlienVoidTendril,
            _ => ProceduralTreeSpecies.AncientOak
        };
    }

    /// <summary>
    /// Backward-compatible deterministic genome generator from world seed + coordinate + soil sample.
    /// Preserves canonical Oak/Conifer/Krummholz ecological bands while organically introducing diverse
    /// terrestrial &amp; rare Giant/Alien specimens where deep soils or seed anomalies align.
    /// Strictly 0-byte GC allocation.
    /// </summary>
    public static TreeGenomeParams GenerateGenome(ulong worldSeed, int rootX, int rootZ, in SoilFertilitySample soil)
    {
        ulong treeSeed = Mix64(worldSeed ^ ((ulong)(uint)rootX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)rootZ * 0xD1B54A32D192ED03UL));
        float fertility = soil.ComputeCompositeFertility01();
        float windStress = soil.WindExposure01;
        float speciesRoll = Hash01(treeSeed ^ 0x517CC1B727220A95UL);
        float anomalyRoll = Hash01(treeSeed ^ 0xA24BAED4963EE407UL);

        ProceduralTreeSpecies species;
        bool useLegacyCompactScale = false;

        if (windStress > 0.68f || fertility < 0.28f)
        {
            if (windStress <= 0.72f && soil.MineralDepthMeters >= 1.5f && soil.SlopeDeg < 14.0f && speciesRoll < 0.22f)
                species = ProceduralTreeSpecies.SavannaBaobab;
            else
            {
                species = ProceduralTreeSpecies.WindblownKrummholz;
                useLegacyCompactScale = true;
            }
        }
        else if (soil.OrganicNitrogen01 >= 0.55f && soil.Moisture01 >= 0.45f)
        {
            if (soil.MineralDepthMeters >= 3.8f && soil.Moisture01 >= 0.72f && windStress < 0.25f && anomalyRoll < 0.14f)
            {
                species = ProceduralTreeSpecies.GiantRedwood;
            }
            else if (soil.Moisture01 >= 0.87f && soil.SlopeDeg <= 8.0f && soil.OrganicNitrogen01 >= 0.70f && speciesRoll < 0.45f)
            {
                species = speciesRoll < 0.28f ? ProceduralTreeSpecies.WeepingWillow : ProceduralTreeSpecies.BanyanStrangler;
            }
            else if (soil.MineralDepthMeters >= 2.2f && windStress < 0.22f && anomalyRoll < 0.015f)
            {
                int alienIdx = 8 + ((int)(Mix64(treeSeed ^ 0x7F4A7C15UL) % 6UL));
                species = (ProceduralTreeSpecies)alienIdx;
            }
            else if (soil.OrganicNitrogen01 < 0.80f && speciesRoll < 0.20f)
            {
                species = ProceduralTreeSpecies.SilverBirch;
            }
            else
            {
                species = ProceduralTreeSpecies.AncientOak;
                useLegacyCompactScale = true;
            }
        }
        else
        {
            if (soil.OrganicNitrogen01 >= 0.46f && soil.Moisture01 >= 0.45f && speciesRoll < 0.18f)
            {
                species = ProceduralTreeSpecies.SilverBirch;
            }
            else if (soil.MineralDepthMeters >= 2.0f && anomalyRoll < 0.012f)
            {
                int alienIdx = 8 + ((int)(Mix64(treeSeed ^ 0x94D049BBUL) % 5UL));
                species = (ProceduralTreeSpecies)alienIdx;
            }
            else
            {
                species = ProceduralTreeSpecies.AlpineConifer;
                useLegacyCompactScale = true;
            }
        }

        return BuildGenomeInternal(treeSeed, in soil, species, scaleMultiplier: 1.0f, useLegacyCompactScale);
    }

    /// <summary>
    /// Biome-aware deterministic genome generator mapping surface, old-growth, fungal, crystal, and
    /// anomalous biomes/groves across all 14 <see cref="ProceduralTreeSpecies"/> including 45m-125m+ Giant
    /// and Alien varieties. Strictly 0-byte GC allocation.
    /// </summary>
    public static TreeGenomeParams GenerateGenome(
        ulong worldSeed,
        int rootX,
        int rootZ,
        in SoilFertilitySample soil,
        BiomeId biome,
        float weirdness = 0.0f,
        bool allowGiant = true)
    {
        return GenerateGenome(worldSeed, rootX, rootZ, in soil, biome, weirdness, allowGiant, ForestCanopyStratum.Auto);
    }

    /// <summary>
    /// Stratum- and biome-aware deterministic genome generator mapping emergent mega-canopy (35-60m+),
    /// mid-story (12-28m), and dense understory (3-11m) species across all 14 <see cref="ProceduralTreeSpecies"/>.
    /// Strictly 0-byte GC allocation.
    /// </summary>
    public static TreeGenomeParams GenerateGenome(
        ulong worldSeed,
        int rootX,
        int rootZ,
        in SoilFertilitySample soil,
        BiomeId biome,
        float weirdness,
        bool allowGiant,
        ForestCanopyStratum stratum)
    {
        ulong treeSeed = Mix64(worldSeed ^ ((ulong)(uint)rootX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)rootZ * 0xD1B54A32D192ED03UL) ^ ((ulong)stratum * 0x94D049BB133111EBUL));
        float fertility = soil.ComputeCompositeFertility01();
        float windStress = soil.WindExposure01;
        float speciesRoll = Hash01(treeSeed ^ 0x517CC1B727220A95UL);

        ProceduralTreeSpecies species;
        bool useLegacyCompactScale = false;
        float scaleMultiplier = 1.0f;
        float minHeightOverride = 0.0f;
        float maxHeightOverride = 0.0f;

        switch (biome)
        {
            case BiomeId.GiantRedwoodCanopyGrove:
                if (allowGiant && speciesRoll < 0.72f)
                {
                    species = speciesRoll < 0.30f
                        ? ProceduralTreeSpecies.AlienWorldTree
                        : ProceduralTreeSpecies.GiantRedwood;
                    if (stratum == ForestCanopyStratum.Emergent)
                    {
                        minHeightOverride = 35.0f;
                        maxHeightOverride = 60.0f;
                    }
                }
                else if (speciesRoll < 0.86f)
                {
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                }
                else
                {
                    species = ProceduralTreeSpecies.AlpineConifer;
                }
                break;

            case BiomeId.OldGrowthTaiga:
                if (allowGiant && speciesRoll < 0.45f)
                {
                    species = speciesRoll < 0.25f ? ProceduralTreeSpecies.GiantRedwood : ProceduralTreeSpecies.AlienWorldTree;
                }
                else if (windStress > 0.72f)
                {
                    species = ProceduralTreeSpecies.WindblownKrummholz;
                    useLegacyCompactScale = true;
                }
                else if (speciesRoll < 0.72f)
                {
                    species = ProceduralTreeSpecies.AlpineConifer;
                    useLegacyCompactScale = soil.MineralDepthMeters < 2.2f;
                }
                else if (speciesRoll < 0.88f)
                {
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                }
                else
                {
                    species = ProceduralTreeSpecies.SilverBirch;
                }
                break;

            case BiomeId.PandoraFloatingIslands:
                if (allowGiant || stratum == ForestCanopyStratum.Emergent)
                {
                    species = speciesRoll < 0.45f ? ProceduralTreeSpecies.AlienWorldTree : ProceduralTreeSpecies.AlienFloatingCanopy;
                    minHeightOverride = 35.0f;
                    maxHeightOverride = 60.0f;
                }
                else if (speciesRoll < 0.34f)
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                else if (speciesRoll < 0.62f)
                    species = ProceduralTreeSpecies.AlienCrystalSpire;
                else if (speciesRoll < 0.84f)
                    species = ProceduralTreeSpecies.AlienVoidTendril;
                else
                    species = ProceduralTreeSpecies.AlienSporeUmbrella;
                break;

            case BiomeId.MushroomFields:
                if (speciesRoll < 0.50f)
                    species = ProceduralTreeSpecies.AlienSporeUmbrella;
                else if (speciesRoll < 0.80f)
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                else
                    species = ProceduralTreeSpecies.AlienVoidTendril;
                break;

            case BiomeId.SubterraneanCrystalGrotto:
                species = speciesRoll < 0.72f
                    ? ProceduralTreeSpecies.AlienCrystalSpire
                    : ProceduralTreeSpecies.AlienBioluminescentWillow;
                break;

            case BiomeId.Jungle:
            case BiomeId.BambooJungle:
                if (stratum == ForestCanopyStratum.Understory)
                {
                    // Dense tropical understory (3.5m - 10.5m): glowing spore umbrellas, void tendrils, weeping saplings, lush broadleaves
                    if (speciesRoll < 0.30f)
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;
                    else if (speciesRoll < 0.56f)
                        species = ProceduralTreeSpecies.AlienVoidTendril;
                    else if (speciesRoll < 0.78f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.90f)
                        species = ProceduralTreeSpecies.WeepingWillow;
                    else
                        species = ProceduralTreeSpecies.AncientOak;

                    minHeightOverride = 3.5f;
                    maxHeightOverride = 10.5f;
                }
                else if (stratum == ForestCanopyStratum.MidStory)
                {
                    // Mid-story canopy (12m - 27m): spreading banyans, luminous willows, fungal parasols
                    if (speciesRoll < 0.36f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.62f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.78f)
                        species = ProceduralTreeSpecies.WeepingWillow;
                    else if (speciesRoll < 0.90f)
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;
                    else
                        species = ProceduralTreeSpecies.AlienVoidTendril;

                    minHeightOverride = 12.0f;
                    maxHeightOverride = 27.0f;
                }
                else if (stratum == ForestCanopyStratum.Emergent || allowGiant)
                {
                    // Emergent Avatar-style mega-trees (35m - 60m): colossal buttressed banyans, bioluminescent mega-willows, floating canopies
                    if (speciesRoll < 0.40f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.68f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.82f)
                        species = ProceduralTreeSpecies.AlienFloatingCanopy;
                    else if (speciesRoll < 0.92f)
                        species = ProceduralTreeSpecies.AlienWorldTree;
                    else
                        species = ProceduralTreeSpecies.GiantRedwood;

                    minHeightOverride = 35.0f;
                    maxHeightOverride = 60.0f;
                }
                else
                {
                    if (speciesRoll < 0.42f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.70f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.88f)
                        species = ProceduralTreeSpecies.WeepingWillow;
                    else
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;

                    minHeightOverride = 12.0f;
                    maxHeightOverride = 28.0f;
                }
                break;

            case BiomeId.Swamp:
            case BiomeId.MangroveSwamp:
            case BiomeId.DfMarsh:
                if (stratum == ForestCanopyStratum.Emergent || allowGiant)
                {
                    species = speciesRoll < 0.52f ? ProceduralTreeSpecies.BanyanStrangler : ProceduralTreeSpecies.AlienBioluminescentWillow;
                    minHeightOverride = 35.0f;
                    maxHeightOverride = 56.0f;
                }
                else if (speciesRoll < 0.28f)
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                else if (speciesRoll < 0.48f)
                    species = ProceduralTreeSpecies.AlienSporeUmbrella;
                else if (speciesRoll < 0.74f)
                    species = ProceduralTreeSpecies.WeepingWillow;
                else
                    species = ProceduralTreeSpecies.BanyanStrangler;
                break;

            case BiomeId.BirchForest:
                if (stratum == ForestCanopyStratum.Emergent || allowGiant)
                {
                    species = speciesRoll < 0.55f ? ProceduralTreeSpecies.AlienFloatingCanopy : ProceduralTreeSpecies.BanyanStrangler;
                    minHeightOverride = 35.0f;
                    maxHeightOverride = 56.0f;
                }
                else if (speciesRoll < 0.62f)
                    species = ProceduralTreeSpecies.SilverBirch;
                else if (speciesRoll < 0.82f)
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                else
                {
                    species = ProceduralTreeSpecies.AncientOak;
                    useLegacyCompactScale = true;
                }
                break;

            case BiomeId.Savanna:
            case BiomeId.DfShrubland:
                if (speciesRoll < 0.68f)
                    species = ProceduralTreeSpecies.SavannaBaobab;
                else if (windStress > 0.55f)
                {
                    species = ProceduralTreeSpecies.WindblownKrummholz;
                    useLegacyCompactScale = true;
                }
                else
                {
                    species = ProceduralTreeSpecies.AncientOak;
                    useLegacyCompactScale = true;
                }
                break;

            case BiomeId.DarkForest:
                if (stratum == ForestCanopyStratum.Emergent || allowGiant)
                {
                    species = speciesRoll < 0.45f
                        ? ProceduralTreeSpecies.AlienWorldTree
                        : (speciesRoll < 0.75f ? ProceduralTreeSpecies.BanyanStrangler : ProceduralTreeSpecies.GiantRedwood);
                    minHeightOverride = 35.0f;
                    maxHeightOverride = 60.0f;
                }
                else if (speciesRoll < 0.30f)
                    species = ProceduralTreeSpecies.AlienSporeUmbrella;
                else if (speciesRoll < 0.54f)
                    species = ProceduralTreeSpecies.AlienVoidTendril;
                else if (speciesRoll < 0.76f)
                    species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                else
                {
                    species = ProceduralTreeSpecies.AncientOak;
                    useLegacyCompactScale = true;
                }
                break;

            case BiomeId.Taiga:
            case BiomeId.SnowyTundra:
            case BiomeId.StonyShore:
                if (windStress > 0.68f || fertility < 0.28f)
                {
                    species = ProceduralTreeSpecies.WindblownKrummholz;
                    useLegacyCompactScale = true;
                }
                else if (speciesRoll < 0.18f)
                    species = ProceduralTreeSpecies.AlienCrystalSpire;
                else if (speciesRoll < 0.32f)
                    species = ProceduralTreeSpecies.SilverBirch;
                else
                {
                    species = ProceduralTreeSpecies.AlpineConifer;
                    useLegacyCompactScale = true;
                }
                break;

            case BiomeId.WindsweptHills:
            case BiomeId.Meadow:
                if (windStress > 0.55f || fertility < 0.32f)
                {
                    species = ProceduralTreeSpecies.WindblownKrummholz;
                    useLegacyCompactScale = true;
                }
                else if (speciesRoll < 0.24f)
                    species = ProceduralTreeSpecies.AlienCrystalSpire;
                else if (speciesRoll < 0.64f)
                {
                    species = ProceduralTreeSpecies.AlpineConifer;
                    useLegacyCompactScale = true;
                }
                else
                    species = ProceduralTreeSpecies.SilverBirch;
                break;

            default:
                // Temperate Forest / FlowerForest / CherryGrove / Plains / SiltBasin:
                // Pervasive 35-60m emergent mega-trees, hanging bioluminescent vines, & floating/alien canopy species alongside terrestrial stands
                if (windStress > 0.68f || fertility < 0.28f)
                {
                    if (windStress <= 0.72f && soil.MineralDepthMeters >= 1.5f && soil.SlopeDeg < 14.0f && speciesRoll < 0.22f)
                        species = ProceduralTreeSpecies.SavannaBaobab;
                    else
                    {
                        species = ProceduralTreeSpecies.WindblownKrummholz;
                        useLegacyCompactScale = true;
                    }
                }
                else if (stratum == ForestCanopyStratum.Emergent || (allowGiant && soil.Moisture01 >= 0.45f))
                {
                    if (speciesRoll < 0.32f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.58f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.76f)
                        species = ProceduralTreeSpecies.AlienFloatingCanopy;
                    else if (speciesRoll < 0.90f)
                        species = ProceduralTreeSpecies.AlienWorldTree;
                    else
                        species = ProceduralTreeSpecies.GiantRedwood;

                    minHeightOverride = 35.0f;
                    maxHeightOverride = 60.0f;
                }
                else if (stratum == ForestCanopyStratum.MidStory)
                {
                    if (speciesRoll < 0.28f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.50f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.68f)
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;
                    else if (speciesRoll < 0.84f)
                        species = ProceduralTreeSpecies.AncientOak;
                    else
                        species = ProceduralTreeSpecies.AlpineConifer;

                    minHeightOverride = 12.0f;
                    maxHeightOverride = 27.0f;
                }
                else if (stratum == ForestCanopyStratum.Understory)
                {
                    if (speciesRoll < 0.26f)
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;
                    else if (speciesRoll < 0.48f)
                        species = ProceduralTreeSpecies.AlienVoidTendril;
                    else if (speciesRoll < 0.68f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.85f)
                        species = ProceduralTreeSpecies.AncientOak;
                    else
                        species = ProceduralTreeSpecies.AlpineConifer;

                    minHeightOverride = 3.5f;
                    maxHeightOverride = 10.5f;
                }
                else if (soil.OrganicNitrogen01 >= 0.55f && soil.Moisture01 >= 0.45f)
                {
                    if (speciesRoll < 0.26f)
                        species = ProceduralTreeSpecies.AlienBioluminescentWillow;
                    else if (speciesRoll < 0.48f)
                        species = ProceduralTreeSpecies.BanyanStrangler;
                    else if (speciesRoll < 0.66f)
                        species = ProceduralTreeSpecies.AlienSporeUmbrella;
                    else if (speciesRoll < 0.80f)
                        species = ProceduralTreeSpecies.SilverBirch;
                    else
                    {
                        species = ProceduralTreeSpecies.AncientOak;
                        useLegacyCompactScale = true;
                    }
                }
                else if (soil.OrganicNitrogen01 >= 0.46f && soil.Moisture01 >= 0.45f && speciesRoll < 0.28f)
                {
                    species = ProceduralTreeSpecies.SilverBirch;
                }
                else
                {
                    species = ProceduralTreeSpecies.AlpineConifer;
                    useLegacyCompactScale = true;
                }
                break;
        }

        if (stratum == ForestCanopyStratum.Emergent && minHeightOverride <= 0.0f)
        {
            minHeightOverride = 35.0f;
            maxHeightOverride = 60.0f;
        }
        else if (stratum == ForestCanopyStratum.Understory && minHeightOverride <= 0.0f)
        {
            minHeightOverride = 3.2f;
            maxHeightOverride = 10.5f;
        }
        else if (stratum == ForestCanopyStratum.MidStory && minHeightOverride <= 0.0f)
        {
            minHeightOverride = 11.5f;
            maxHeightOverride = 26.0f;
        }

        return BuildGenomeInternal(treeSeed, in soil, species, scaleMultiplier, useLegacyCompactScale, minHeightOverride, maxHeightOverride);
    }

    /// <summary>
    /// Explicit species-targeted procedural genome generator supporting full SpeedTree-grade variety
    /// and Giant 45m-125m+ mega-trees. Strictly 0-byte GC allocation.
    /// </summary>
    public static TreeGenomeParams GenerateGenome(
        ulong worldSeed,
        int rootX,
        int rootZ,
        in SoilFertilitySample soil,
        ProceduralTreeSpecies species,
        float scaleMultiplier = 1.0f)
    {
        ulong treeSeed = Mix64(worldSeed ^ ((ulong)(uint)rootX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)rootZ * 0xD1B54A32D192ED03UL) ^ ((ulong)species * 0xBF58476D1CE4E5B9UL));
        return BuildGenomeInternal(treeSeed, in soil, species, scaleMultiplier, useLegacyCompactScale: false);
    }

    /// <summary>
    /// Explicit <see cref="UniversalTreeSpeciesId"/>-targeted procedural genome generator bridging
    /// DF/MC/RW flora species directly into SpeedTree-level branch &amp; chlorophyll foliage skeletons.
    /// </summary>
    public static TreeGenomeParams GenerateGenome(
        ulong worldSeed,
        int rootX,
        int rootZ,
        in SoilFertilitySample soil,
        UniversalTreeSpeciesId universalSpecies,
        float scaleMultiplier = 1.0f)
    {
        ProceduralTreeSpecies mapped = MapUniversalSpecies(universalSpecies);
        ulong treeSeed = Mix64(worldSeed ^ ((ulong)(uint)rootX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)rootZ * 0xD1B54A32D192ED03UL) ^ ((ulong)universalSpecies * 0x94D049BB133111EBUL));
        return BuildGenomeInternal(treeSeed, in soil, mapped, scaleMultiplier, useLegacyCompactScale: false);
    }

    private static TreeGenomeParams BuildGenomeInternal(
        ulong treeSeed,
        in SoilFertilitySample soil,
        ProceduralTreeSpecies species,
        float scaleMultiplier,
        bool useLegacyCompactScale,
        float minHeightOverride = 0.0f,
        float maxHeightOverride = 0.0f)
    {
        TreeSpeciesGenomeProfile profile = GetSpeciesProfile(species);

        float jitterH = Hash01(treeSeed ^ 1UL);
        float jitterR = Hash01(treeSeed ^ 2UL);
        float jitterA = Hash01(treeSeed ^ 3UL);
        float jitterC = Hash01(treeSeed ^ 4UL);

        float fertility = soil.ComputeCompositeFertility01();
        float windStress = soil.WindExposure01;
        float clampedScale = Math.Clamp(scaleMultiplier, 0.25f, 2.0f);

        float trunkHeight;
        float trunkRadius;
        float branchingAngleRad;
        float canopyRadius;

        if (minHeightOverride > 0.0f && maxHeightOverride >= minHeightOverride)
        {
            float windDwarf = profile.IsGiant != 0 ? (1.0f - windStress * 0.08f) : (1.0f - windStress * 0.24f);
            float growthT = Math.Clamp((fertility * 0.65f) + (jitterH * 0.35f), 0.0f, 1.0f);
            float rawHeight = (minHeightOverride + ((maxHeightOverride - minHeightOverride) * growthT)) * windDwarf * clampedScale;
            trunkHeight = Math.Clamp(rawHeight, minHeightOverride * 0.96f, maxHeightOverride);

            float radiusT = 0.86f + (jitterR * 0.28f) + (windStress * 0.08f);
            float minR = trunkHeight >= 34.0f ? 1.15f : 0.16f;
            trunkRadius = Math.Clamp(trunkHeight * profile.BaseRadiusRatio * radiusT, minR, 6.2f);

            float canopyT = 0.84f + (fertility * 0.26f) + (jitterC * 0.18f);
            canopyRadius = Math.Clamp(trunkHeight * profile.CanopyRadiusRatio * canopyT * (1.0f - windStress * 0.18f), 1.4f, 34.0f);
        }
        else if (useLegacyCompactScale)
        {
            // Keep standard surface forest stands balanced with existing chunk spacing & axe felling curves
            float heightScale = 1.0f - (windStress * 0.42f);
            trunkHeight = (2.8f + (fertility * 7.2f) + (jitterH * 1.4f)) * heightScale * clampedScale;
            trunkHeight = Math.Clamp(trunkHeight, 2.4f, 16.5f);
            trunkRadius = Math.Clamp((0.24f + (fertility * 0.34f) + (jitterR * 0.08f) + (windStress * 0.04f)) * clampedScale, 0.22f, 0.85f);
            canopyRadius = Math.Clamp((1.35f + (fertility * 2.55f) + (jitterC * 0.45f)) * (1.0f - windStress * 0.28f) * clampedScale, 1.0f, 5.4f);
        }
        else
        {
            float windDwarf = profile.IsGiant != 0 ? (1.0f - windStress * 0.14f) : (1.0f - windStress * 0.34f);
            float growthT = Math.Clamp((fertility * 0.72f) + (jitterH * 0.28f), 0.0f, 1.0f);
            trunkHeight = (profile.MinHeightMeters + ((profile.MaxHeightMeters - profile.MinHeightMeters) * growthT)) * windDwarf * clampedScale;
            trunkHeight = Math.Clamp(trunkHeight, 1.8f, 145.0f);

            float radiusT = 0.86f + (jitterR * 0.28f) + (windStress * 0.10f);
            trunkRadius = Math.Clamp(trunkHeight * profile.BaseRadiusRatio * radiusT, 0.16f, 6.2f);

            float canopyT = 0.82f + (fertility * 0.26f) + (jitterC * 0.18f);
            canopyRadius = Math.Clamp(trunkHeight * profile.CanopyRadiusRatio * canopyT * (1.0f - windStress * 0.22f), 1.0f, 34.0f);
        }

        branchingAngleRad = profile.CrownProfile switch
        {
            TreeCrownProfile.Cone => 0.46f + (jitterA * 0.14f),
            TreeCrownProfile.CrystallineSpire => 0.34f + (jitterA * 0.12f),
            TreeCrownProfile.Umbrella => 0.92f + (jitterA * 0.18f),
            TreeCrownProfile.Weeping => 0.76f + (jitterA * 0.18f),
            TreeCrownProfile.ColumnarMega => 0.68f + (fertility * 0.14f) + (jitterA * 0.12f),
            TreeCrownProfile.TendrilCluster => 0.58f + (jitterA * 0.24f),
            TreeCrownProfile.FloatingCanopy => 0.74f + (jitterA * 0.18f),
            _ => species == ProceduralTreeSpecies.WindblownKrummholz
                ? 0.78f + (windStress * 0.25f)
                : 0.62f + (fertility * 0.22f) + (jitterA * 0.14f)
        };

        float canopyDensity = Math.Clamp(0.36f + (fertility * 0.56f) - (windStress * 0.16f), 0.24f, 0.98f);

        RawMaterialProperties woodProps = MaterialRegistry.GetProperties(profile.WoodMaterial);
        float baseGpa = woodProps.TensileYoungsModulusPa > 1e6f ? (woodProps.TensileYoungsModulusPa / 1e9f) : 11.0f;
        float alienBoost = profile.IsAlien != 0 ? 4.5f : 0.0f;
        float giantBoost = profile.IsGiant != 0 ? 5.0f : 0.0f;
        float stiffnessGpa = Math.Clamp((baseGpa * 0.35f) + (windStress * 3.8f) + (fertility * 1.2f) + alienBoost + giantBoost, 5.0f, 34.0f);

        float rootSpread = Math.Clamp(
            0.55f + (trunkRadius * (1.55f + profile.ButtressFlareStrength * 0.65f)) + (windStress * 0.55f),
            0.6f,
            (profile.IsGiant != 0 || profile.ButtressFlareStrength >= 2.2f) ? 18.5f : 14.5f);
        float biomass = trunkHeight * trunkRadius * trunkRadius * 12.0f + canopyRadius * canopyRadius * canopyDensity * 4.5f;

        return new TreeGenomeParams(
            treeSeed,
            (byte)species,
            trunkHeight,
            trunkRadius,
            branchingAngleRad,
            canopyRadius,
            canopyDensity,
            stiffnessGpa,
            rootSpread,
            biomass);
    }

    /// <summary>
    /// Deterministically resolves per-tree visual &amp; morphological genome attributes
    /// (bark hue/roughness, leaf-card hue/translucency/bioluminescence, droop/curl/twist, phyllotaxis angle)
    /// from <see cref="TreeGenomeParams"/> with zero heap allocations.
    /// </summary>
    public static TreeVisualGenome ResolveVisualGenome(in TreeGenomeParams genome)
    {
        TreeSpeciesGenomeProfile p = GetSpeciesProfile(genome.SpeciesId);
        ulong s = genome.Seed;

        float barkShift = (Hash01(s ^ 0x101UL) - 0.5f) * 0.14f;
        float leafShift = (Hash01(s ^ 0x102UL) - 0.5f) * 0.16f;
        float roughShift = (Hash01(s ^ 0x103UL) - 0.5f) * 0.10f;
        float droopShift = (Hash01(s ^ 0x104UL) - 0.5f) * 0.12f;
        float curlShift = (Hash01(s ^ 0x105UL) - 0.5f) * 0.14f;
        float twistShift = (Hash01(s ^ 0x106UL) - 0.5f) * 0.20f;
        float glowScale = 0.85f + (Hash01(s ^ 0x107UL) * 0.35f);

        Vector3 barkCol = Vector3.Clamp(
            p.BarkColorLinear * new Vector3(1.0f + barkShift, 1.0f + barkShift * 0.6f, 1.0f - barkShift * 0.5f),
            new Vector3(0.03f), new Vector3(0.98f));
        Vector3 barkHi = Vector3.Clamp(
            p.BarkHighlightLinear * new Vector3(1.0f + barkShift, 1.0f + barkShift * 0.5f, 1.0f - barkShift * 0.4f),
            new Vector3(0.04f), new Vector3(1.0f));
        Vector3 leafCol = Vector3.Clamp(
            p.LeafColorLinear * new Vector3(1.0f - leafShift * 0.5f, 1.0f + leafShift * 0.7f, 1.0f + leafShift * 0.4f),
            new Vector3(0.03f), new Vector3(1.0f));
        Vector3 leafTip = Vector3.Clamp(
            p.LeafTipColorLinear * new Vector3(1.0f + leafShift * 0.4f, 1.0f + leafShift * 0.5f, 1.0f - leafShift * 0.3f),
            new Vector3(0.05f), new Vector3(1.0f));

        return new TreeVisualGenome(
            p.Species,
            p.CrownProfile,
            p.WoodMaterial,
            p.FoliageMaterial,
            p.LeafCardStyleIndex,
            p.MaxBranchOrder,
            p.IsAlien,
            p.IsGiant,
            Math.Clamp(p.BarkHue01 + barkShift * 0.25f, 0.0f, 1.0f),
            Math.Clamp(p.BarkRoughness01 + roughShift, 0.05f, 1.0f),
            barkCol,
            barkHi,
            Math.Clamp(p.LeafHue01 + leafShift * 0.25f, 0.0f, 1.0f),
            p.SubsurfaceTranslucency01,
            leafCol,
            leafTip,
            p.BioluminescenceIntensity > 0.0f ? p.BioluminescenceIntensity * glowScale : 0.0f,
            p.BioluminescenceColorLinear,
            p.BranchDroop + droopShift,
            Math.Clamp(p.BranchCurl + curlShift, 0.0f, 1.25f),
            p.BranchTwistRad + twistShift,
            p.PhyllotaxisSpiralAngleRad,
            p.CrownStartFraction,
            p.ButtressFlareStrength);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputeTrunkOffset(in TreeGenomeParams genome, in TreeVisualGenome visual, float t, out float leanX, out float leanZ)
    {
        if (genome.SpeciesId == (byte)ProceduralTreeSpecies.WindblownKrummholz)
        {
            leanX = t * t * (0.65f + (Hash01(genome.Seed ^ 11UL) * 0.35f));
            leanZ = t * t * 0.25f;
        }
        else if (visual.Species == ProceduralTreeSpecies.AlienVoidTendril)
        {
            float spiralAng = (t * MathF.PI * 3.2f) + (Hash01(genome.Seed ^ 15UL) * MathF.Tau);
            float spiralAmp = MathF.Sin(t * MathF.PI) * Math.Clamp(genome.TrunkHeightMeters * 0.055f, 0.18f, 1.85f);
            leanX = MathF.Cos(spiralAng) * spiralAmp;
            leanZ = MathF.Sin(spiralAng) * spiralAmp;
        }
        else
        {
            float bendScale = visual.CrownProfile == TreeCrownProfile.ColumnarMega || visual.CrownProfile == TreeCrownProfile.Cone
                ? genome.TrunkHeightMeters * 0.014f
                : genome.TrunkHeightMeters * 0.042f;
            float s = MathF.Sin(t * MathF.PI) * Math.Clamp(bendScale, 0.08f, 2.2f);
            float s2 = MathF.Sin(t * MathF.Tau) * Math.Clamp(bendScale * 0.35f, 0.03f, 0.85f);
            leanX = s * (Hash01(genome.Seed ^ 11UL) - 0.5f) + s2 * (Hash01(genome.Seed ^ 17UL) - 0.5f);
            leanZ = s * (Hash01(genome.Seed ^ 13UL) - 0.5f) + s2 * (Hash01(genome.Seed ^ 19UL) - 0.5f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateTrunkRadiusAtHeight(in TreeGenomeParams genome, in TreeVisualGenome visual, float heightMeters)
    {
        float h = MathF.Max(0.0f, heightMeters);
        float totalH = MathF.Max(1.0f, genome.TrunkHeightMeters);
        float t = Math.Clamp(h / totalH, 0.0f, 1.0f);

        float flareZoneH = Math.Clamp(totalH * 0.12f, 0.72f, 7.5f);
        float flareFactor = h < flareZoneH ? (1.0f - (h / flareZoneH)) : 0.0f;
        float flare = flareFactor * flareFactor * (genome.RootSpreadMeters * 0.24f) * Math.Clamp(0.45f + (visual.ButtressFlareStrength * 0.30f), 0.45f, 1.35f);

        float taperRate = visual.CrownProfile switch
        {
            TreeCrownProfile.Cone => 0.86f,
            TreeCrownProfile.CrystallineSpire => 0.88f,
            TreeCrownProfile.ColumnarMega => 0.82f,
            _ => 0.62f
        };

        float bottleSwell = visual.Species == ProceduralTreeSpecies.SavannaBaobab
            ? genome.TrunkRadiusMeters * 0.42f * MathF.Sin(Math.Clamp(t * 1.25f, 0.0f, 1.0f) * MathF.PI)
            : 0.0f;

        return MathF.Max(0.09f, (genome.TrunkRadiusMeters * (1.0f - (t * taperRate))) + bottleSwell + flare);
    }

    /// <summary>
    /// Generates multi-order tapered branch splines (buttress roots -> trunk -> primary boughs -> secondary limbs -> terminal twigs / hanging tendrils)
    /// and spherical-lit foliage anchor clusters into preallocated caller spans with strictly 0-byte GC allocation.
    /// </summary>
    public static TreeSkeletonResult GenerateTreeSkeleton(
        in TreeGenomeParams genome,
        Span<TreeBranchSegment> outBranches,
        Span<TreeFoliageCluster> outFoliageClusters)
    {
        TreeVisualGenome visual = ResolveVisualGenome(in genome);
        return GenerateTreeSkeleton(in genome, in visual, outBranches, outFoliageClusters);
    }

    /// <summary>
    /// Generates multi-order tapered branch splines and Chlorophyll foliage anchor clusters using an explicit <see cref="TreeVisualGenome"/>.
    /// Strictly 0-byte GC allocation.
    /// </summary>
    public static TreeSkeletonResult GenerateTreeSkeleton(
        in TreeGenomeParams genome,
        in TreeVisualGenome visual,
        Span<TreeBranchSegment> outBranches,
        Span<TreeFoliageCluster> outFoliageClusters)
    {
        int branchCount = 0;
        int foliageCount = 0;
        int buttressCount = 0;
        float peakHeight = genome.TrunkHeightMeters;
        float maxCanopyRad = genome.CanopyRadiusMeters;

        if (outBranches.IsEmpty && outFoliageClusters.IsEmpty)
            return default;

        byte materialKind = visual.WoodMaterial switch
        {
            MaterialId.GemCrystal or MaterialId.ShatteredSpireStone => 1,
            MaterialId.WoodTowerCap => 2,
            MaterialId.FloraVine => 3,
            _ => 0
        };

        float canopyBaseY = genome.TrunkHeightMeters * visual.CrownStartFraction;
        Vector3 canopyCenter = new Vector3(0.0f, (canopyBaseY + genome.TrunkHeightMeters) * 0.54f, 0.0f);
        ComputeTrunkOffset(in genome, in visual, 0.72f, out float midLeanX, out float midLeanZ);
        canopyCenter.X = midLeanX;
        canopyCenter.Z = midLeanZ;

        // -----------------------------------------------------------------
        // 1. Main Trunk Spline (Order 0, SegmentKind = Trunk)
        // -----------------------------------------------------------------
        int trunkSubdivs = Math.Clamp((int)MathF.Ceiling(genome.TrunkHeightMeters * 0.45f), 5, 20);
        int trunkStartIdx = branchCount;
        Span<Vector3> trunkPoints = stackalloc Vector3[21];
        Span<float> trunkRadii = stackalloc float[21];

        for (int i = 0; i <= trunkSubdivs; i++)
        {
            float t = i / (float)trunkSubdivs;
            float hy = t * genome.TrunkHeightMeters;
            ComputeTrunkOffset(in genome, in visual, t, out float lx, out float lz);
            trunkPoints[i] = new Vector3(lx, hy, lz);
            trunkRadii[i] = EvaluateTrunkRadiusAtHeight(in genome, in visual, hy);
        }

        for (int i = 0; i < trunkSubdivs && branchCount < outBranches.Length; i++)
        {
            ushort parentIdx = i == 0 ? (ushort)0xFFFF : (ushort)(trunkStartIdx + i - 1);
            outBranches[branchCount++] = new TreeBranchSegment
            {
                Start = trunkPoints[i],
                End = trunkPoints[i + 1],
                StartRadius = trunkRadii[i],
                EndRadius = trunkRadii[i + 1],
                Order = 0,
                SegmentKind = TreeBranchKind.Trunk,
                MaterialKind = materialKind,
                SpeciesId = genome.SpeciesId,
                ParentIndex = parentIdx,
                SplineSeed = (ushort)((genome.Seed >> (i & 15)) & 0xFFFFUL)
            };
        }

        // -----------------------------------------------------------------
        // 2. Flared Buttress Roots (Order 0, SegmentKind = ButtressRoot)
        // -----------------------------------------------------------------
        bool isColossalButtress = visual.ButtressFlareStrength >= 2.2f || genome.TrunkHeightMeters >= 30.0f;
        int targetButtresses = isColossalButtress
            ? (visual.ButtressFlareStrength >= 2.6f ? 10 : 8)
            : (visual.ButtressFlareStrength >= 1.5f ? 7 : (visual.ButtressFlareStrength >= 0.75f ? 5 : 3));
        float buttressHeight = isColossalButtress
            ? Math.Clamp(genome.TrunkHeightMeters * 0.17f, 1.2f, 10.5f)
            : Math.Clamp(genome.TrunkHeightMeters * 0.095f, 0.48f, 6.8f);
        float buttressReach = isColossalButtress
            ? Math.Clamp(genome.RootSpreadMeters * (0.86f + visual.ButtressFlareStrength * 0.30f), 1.4f, 17.5f)
            : Math.Clamp(genome.RootSpreadMeters * (0.78f + visual.ButtressFlareStrength * 0.28f), 0.55f, 13.5f);
        int buttressSteps = isColossalButtress ? 4 : (visual.IsGiant != 0 ? 3 : 2);

        for (int r = 0; r < targetButtresses && branchCount + buttressSteps <= outBranches.Length; r++)
        {
            float azim = (r * (MathF.Tau / targetButtresses)) + (Hash01(genome.Seed ^ (ulong)(210 + r)) * 0.42f);
            Vector3 radialDir = new Vector3(MathF.Cos(azim), 0.0f, MathF.Sin(azim));
            float rootJitter = 0.78f + 0.44f * Hash01(genome.Seed ^ (ulong)(240 + r));
            float reach = buttressReach * rootJitter;
            float attachH = buttressHeight * (0.70f + 0.40f * Hash01(genome.Seed ^ (ulong)(270 + r)));
            float attachT = Math.Clamp(attachH / MathF.Max(1.0f, genome.TrunkHeightMeters), 0.0f, 1.0f);
            ComputeTrunkOffset(in genome, in visual, attachT, out float ax, out float az);

            Vector3 prev = new Vector3(ax, attachH, az) + (radialDir * (genome.TrunkRadiusMeters * 0.35f));
            float prevR = MathF.Max(0.11f, genome.TrunkRadiusMeters * (isColossalButtress ? 0.58f : 0.48f));

            for (int s = 1; s <= buttressSteps; s++)
            {
                float sf = s / (float)buttressSteps;
                float curveOut = MathF.Pow(sf, 0.85f) * reach;
                float curveY = attachH * (1.0f - MathF.Pow(sf, 0.68f)) - (sf >= 0.99f ? 0.25f : 0.0f);
                Vector3 next = new Vector3(ax, 0.0f, az) + (radialDir * curveOut) + new Vector3(0.0f, curveY, 0.0f);
                float nextR = MathF.Max(0.08f, prevR * 0.62f);

                outBranches[branchCount++] = new TreeBranchSegment
                {
                    Start = prev,
                    End = next,
                    StartRadius = prevR,
                    EndRadius = nextR,
                    Order = 0,
                    SegmentKind = TreeBranchKind.ButtressRoot,
                    MaterialKind = materialKind,
                    SpeciesId = genome.SpeciesId,
                    ParentIndex = (ushort)trunkStartIdx,
                    SplineSeed = (ushort)((genome.Seed ^ (ulong)(r * 31 + s)) & 0xFFFFUL)
                };
                prev = next;
                prevR = nextR;
            }
            buttressCount++;
        }

        // -----------------------------------------------------------------
        // 3. Multi-Order Boughs -> Secondary Limbs -> Twigs -> Foliage Clusters
        // -----------------------------------------------------------------
        int boughCount = ComputePrimaryBoughCount(in genome, in visual, outBranches.Length);
        int boughSteps = visual.IsGiant != 0 ? 4 : 3;
        bool multiTierSpreading = (visual.IsGiant != 0 || genome.TrunkHeightMeters >= 28.0f)
            && visual.CrownProfile != TreeCrownProfile.Cone
            && visual.CrownProfile != TreeCrownProfile.CrystallineSpire;
        float crownSpanY = MathF.Max(0.8f, genome.TrunkHeightMeters * (0.96f - visual.CrownStartFraction));
        TreeFoliageClusterFlags baseFlags = BuildBaseClusterFlags(in visual);

        for (int b = 0; b < boughCount && branchCount < outBranches.Length; b++)
        {
            float crownT = boughCount == 1 ? 0.5f : b / (float)(boughCount - 1);
            int tierIdx = b & 3;
            float originFrac;
            if (visual.CrownProfile == TreeCrownProfile.FloatingCanopy)
            {
                // Snap primary tethers into 3-4 levitating canopy disc tiers
                int tier = b % 4;
                originFrac = tier == 0 ? 0.46f : (tier == 1 ? 0.64f : (tier == 2 ? 0.80f : 0.94f));
            }
            else if (multiTierSpreading)
            {
                // Multi-tier spreading jungle canopy shelves (4 distinct tiers from lower sub-crown to emergent dome)
                float tierBase = tierIdx switch
                {
                    0 => visual.CrownStartFraction,
                    1 => Math.Clamp(visual.CrownStartFraction + 0.17f, 0.42f, 0.72f),
                    2 => Math.Clamp(visual.CrownStartFraction + 0.34f, 0.58f, 0.86f),
                    _ => 0.93f
                };
                float tierJitter = (Hash01(genome.Seed ^ (ulong)(150 + b)) - 0.5f) * 0.05f;
                originFrac = Math.Clamp(tierBase + tierJitter, 0.25f, 0.97f);
            }
            else if (visual.CrownProfile == TreeCrownProfile.Umbrella)
            {
                originFrac = Math.Clamp(visual.CrownStartFraction + (0.55f + 0.45f * crownT) * (0.97f - visual.CrownStartFraction), 0.15f, 0.98f);
            }
            else
            {
                originFrac = Math.Clamp(visual.CrownStartFraction + (crownT * (0.96f - visual.CrownStartFraction)), 0.15f, 0.97f);
            }

            float originY = originFrac * genome.TrunkHeightMeters;
            ComputeTrunkOffset(in genome, in visual, originFrac, out float ox, out float oz);
            Vector3 boughOrigin = new Vector3(ox, originY, oz);

            // Find parent trunk segment index
            int trunkSegIdx = Math.Clamp((int)(originFrac * trunkSubdivs), 0, Math.Max(0, trunkSubdivs - 1));
            ushort parentTrunkSeg = (ushort)(trunkStartIdx + trunkSegIdx);

            float azim = (b * visual.PhyllotaxisSpiralAngleRad) + ((Hash01(genome.Seed ^ (ulong)(30 + b)) - 0.5f) * 0.45f);
            float pitchScale = visual.CrownProfile switch
            {
                TreeCrownProfile.Cone => MathF.Max(0.18f, MathF.Cos(genome.BranchingAngleRad) * 0.35f),
                TreeCrownProfile.Umbrella => 0.35f + (0.25f * crownT),
                TreeCrownProfile.CrystallineSpire => 0.95f,
                TreeCrownProfile.FloatingCanopy => 0.25f,
                _ => MathF.Cos(genome.BranchingAngleRad) * 0.85f
            };

            Vector3 horizDir = new Vector3(MathF.Cos(azim), 0.0f, MathF.Sin(azim));
            Vector3 perpHoriz = new Vector3(-horizDir.Z, 0.0f, horizDir.X);
            Vector3 boughDir = SafeNormalize(
                (horizDir * MathF.Sin(genome.BranchingAngleRad)) + new Vector3(0.0f, pitchScale, 0.0f),
                Vector3.UnitY);

            float profileLenScale = multiTierSpreading
                ? (tierIdx == 0 ? 1.08f : (tierIdx == 1 ? 1.16f : (tierIdx == 2 ? 0.94f : 0.72f)))
                : visual.CrownProfile switch
                {
                    TreeCrownProfile.Cone => 1.15f - (0.82f * crownT),
                    TreeCrownProfile.ColumnarMega => (1.05f - (0.58f * crownT)) * (0.85f + 0.30f * MathF.Sin(crownT * MathF.PI)),
                    TreeCrownProfile.Umbrella => 0.85f + (0.28f * crownT),
                    TreeCrownProfile.CrystallineSpire => 0.92f - (0.55f * crownT),
                    _ => 0.78f + (0.32f * MathF.Sin(crownT * MathF.PI))
                };
            float boughLen = MathF.Max(0.65f, genome.CanopyRadiusMeters * profileLenScale * (0.78f + 0.36f * Hash01(genome.Seed ^ (ulong)(60 + b))));
            float trunkRAtOrigin = EvaluateTrunkRadiusAtHeight(in genome, in visual, originY);
            float boughBaseR = MathF.Max(0.08f, trunkRAtOrigin * (visual.IsGiant != 0 ? 0.38f : 0.44f));

            Vector3 prevPt = boughOrigin;
            float prevR = boughBaseR;
            ushort prevSegIdx = parentTrunkSeg;

            for (int step = 1; step <= boughSteps && branchCount < outBranches.Length; step++)
            {
                float sf = step / (float)boughSteps;
                float stepLen = boughLen / boughSteps;

                float droopOffset = -visual.BranchDroop * sf * sf * (visual.CrownProfile == TreeCrownProfile.Weeping ? 0.95f : 0.42f);
                float curlPhase = (sf * MathF.Tau) + (b * 1.1f);
                float curlAmp = visual.BranchCurl * 0.38f;
                Vector3 stepDir = SafeNormalize(
                    boughDir
                    + new Vector3(0.0f, droopOffset, 0.0f)
                    + (perpHoriz * (MathF.Sin(curlPhase) * curlAmp)),
                    boughDir);

                Vector3 nextPt = prevPt + (stepDir * stepLen);
                if (nextPt.Y < 0.45f) nextPt.Y = 0.45f;
                float nextR = MathF.Max(0.045f, boughBaseR * (1.0f - (0.64f * sf)));

                int thisBoughSegIdx = branchCount;
                outBranches[branchCount++] = new TreeBranchSegment
                {
                    Start = prevPt,
                    End = nextPt,
                    StartRadius = prevR,
                    EndRadius = nextR,
                    Order = 1,
                    SegmentKind = TreeBranchKind.PrimaryBough,
                    MaterialKind = materialKind,
                    SpeciesId = genome.SpeciesId,
                    ParentIndex = prevSegIdx,
                    SplineSeed = (ushort)((genome.Seed ^ (ulong)(b * 17 + step)) & 0xFFFFUL)
                };

                // Banyan Strangler prop roots descending from mid-boughs
                if (visual.Species == ProceduralTreeSpecies.BanyanStrangler && step == 2 && (b & 1) == 0 && branchCount + 2 <= outBranches.Length)
                {
                    Vector3 propMid = new Vector3(nextPt.X, nextPt.Y * 0.5f, nextPt.Z) + (perpHoriz * 0.22f);
                    Vector3 propGround = new Vector3(nextPt.X * 1.04f, -0.20f, nextPt.Z * 1.04f);
                    float propR = MathF.Max(0.08f, nextR * 0.52f);
                    int propFirstIdx = branchCount;
                    outBranches[branchCount++] = new TreeBranchSegment
                    {
                        Start = nextPt,
                        End = propMid,
                        StartRadius = propR,
                        EndRadius = propR * 0.92f,
                        Order = 1,
                        SegmentKind = TreeBranchKind.PropRoot,
                        MaterialKind = materialKind,
                        SpeciesId = genome.SpeciesId,
                        ParentIndex = (ushort)thisBoughSegIdx,
                        SplineSeed = (ushort)(b * 7 + 1)
                    };
                    outBranches[branchCount++] = new TreeBranchSegment
                    {
                        Start = propMid,
                        End = propGround,
                        StartRadius = propR * 0.92f,
                        EndRadius = propR * 1.15f,
                        Order = 1,
                        SegmentKind = TreeBranchKind.PropRoot,
                        MaterialKind = materialKind,
                        SpeciesId = genome.SpeciesId,
                        ParentIndex = (ushort)propFirstIdx,
                        SplineSeed = (ushort)(b * 7 + 2)
                    };
                }

                // Order 2: Secondary Limbs spawning from outer 65% of primary bough
                if (visual.MaxBranchOrder >= 2 && step >= 2 && branchCount < outBranches.Length)
                {
                    int secCount = visual.IsGiant != 0 ? 2 : (step == boughSteps ? 2 : 1);
                    for (int s = 0; s < secCount && branchCount < outBranches.Length; s++)
                    {
                        float sideSign = (s & 1) == 0 ? 1.0f : -1.0f;
                        float yawOffset = sideSign * (0.48f + 0.28f * Hash01(genome.Seed ^ (ulong)(400 + b * 11 + step * 3 + s)));
                        Vector3 secBaseDir = RotateAroundY(stepDir, yawOffset);
                        float secPitchLift = visual.CrownProfile == TreeCrownProfile.Weeping ? -0.35f : 0.18f;
                        Vector3 secDir = SafeNormalize(secBaseDir + new Vector3(0.0f, secPitchLift, 0.0f), stepDir);

                        float secLen = boughLen * (0.38f + 0.16f * Hash01(genome.Seed ^ (ulong)(500 + b * 7 + s)));
                        Vector3 secMid = nextPt + (secDir * (secLen * 0.55f));
                        Vector3 secTip = secMid + (SafeNormalize(secDir + new Vector3(0.0f, -visual.BranchDroop * 0.35f, 0.0f), secDir) * (secLen * 0.45f));
                        if (secMid.Y < 0.6f) secMid.Y = 0.6f;
                        if (secTip.Y < 0.6f) secTip.Y = 0.6f;

                        float secR0 = MathF.Max(0.035f, nextR * 0.66f);
                        float secRMid = MathF.Max(0.024f, secR0 * 0.68f);
                        float secR1 = MathF.Max(0.016f, secRMid * 0.58f);

                        int secSegIdx = branchCount;
                        outBranches[branchCount++] = new TreeBranchSegment
                        {
                            Start = nextPt,
                            End = secMid,
                            StartRadius = secR0,
                            EndRadius = secRMid,
                            Order = 2,
                            SegmentKind = TreeBranchKind.SecondaryLimb,
                            MaterialKind = materialKind,
                            SpeciesId = genome.SpeciesId,
                            ParentIndex = (ushort)thisBoughSegIdx,
                            SplineSeed = (ushort)((genome.Seed ^ (ulong)(b * 23 + s)) & 0xFFFFUL)
                        };

                        if (branchCount < outBranches.Length)
                        {
                            int prevSecIdx = secSegIdx;
                            secSegIdx = branchCount;
                            outBranches[branchCount++] = new TreeBranchSegment
                            {
                                Start = secMid,
                                End = secTip,
                                StartRadius = secRMid,
                                EndRadius = secR1,
                                Order = 2,
                                SegmentKind = TreeBranchKind.SecondaryLimb,
                                MaterialKind = materialKind,
                                SpeciesId = genome.SpeciesId,
                                ParentIndex = (ushort)prevSecIdx,
                                SplineSeed = (ushort)((genome.Seed ^ (ulong)(b * 29 + s)) & 0xFFFFUL)
                            };
                        }

                        // Order 3: Terminal Twigs or Hanging Tendrils + Foliage Anchor Clusters
                        if (visual.MaxBranchOrder >= 3 && branchCount < outBranches.Length)
                        {
                            EmitTwigsAndClusters(
                                in genome, in visual, in canopyCenter,
                                secTip, secDir, secR1, boughLen * 0.28f,
                                (ushort)secSegIdx, materialKind, baseFlags,
                                b * 37 + step * 13 + s,
                                outBranches, ref branchCount,
                                outFoliageClusters, ref foliageCount,
                                ref peakHeight, ref maxCanopyRad);
                        }
                        else
                        {
                            TryAddFoliageCluster(
                                in genome, in visual, in canopyCenter,
                                secTip, secDir,
                                ComputeClusterRadius(in genome, in visual, order: 2),
                                order: 2, baseFlags, b * 19 + s,
                                outFoliageClusters, ref foliageCount,
                                ref peakHeight, ref maxCanopyRad);
                        }
                    }
                }

                // Tip foliage anchor cluster on primary bough end
                if (step == boughSteps)
                {
                    TryAddFoliageCluster(
                        in genome, in visual, in canopyCenter,
                        nextPt + new Vector3(0.0f, visual.CrownProfile == TreeCrownProfile.Weeping ? -0.15f : 0.22f, 0.0f),
                        stepDir,
                        ComputeClusterRadius(in genome, in visual, order: 1),
                        order: 1, baseFlags, b * 41 + 9,
                        outFoliageClusters, ref foliageCount,
                        ref peakHeight, ref maxCanopyRad);
                }

                prevPt = nextPt;
                prevR = nextR;
                prevSegIdx = (ushort)thisBoughSegIdx;
            }
        }

        // -----------------------------------------------------------------
        // 4. Apical Crown Cap & Floating Canopy Discs
        // -----------------------------------------------------------------
        ComputeTrunkOffset(in genome, in visual, 1.0f, out float topX, out float topZ);
        Vector3 apexPos = new Vector3(topX, genome.TrunkHeightMeters + (visual.CrownProfile == TreeCrownProfile.Cone ? 0.35f : 0.25f), topZ);
        float apexRadius = ComputeClusterRadius(in genome, in visual, order: 0) * 1.18f;
        TryAddFoliageCluster(
            in genome, in visual, in canopyCenter,
            apexPos, Vector3.UnitY, apexRadius, order: 0,
            baseFlags, 777,
            outFoliageClusters, ref foliageCount,
            ref peakHeight, ref maxCanopyRad);

        if (visual.CrownProfile == TreeCrownProfile.FloatingCanopy)
        {
            int ringClusters = Math.Min(12, Math.Max(4, outFoliageClusters.Length - foliageCount));
            for (int f = 0; f < ringClusters; f++)
            {
                float ang = f * (MathF.Tau / ringClusters);
                float tierY = genome.TrunkHeightMeters * (0.64f + (0.18f * (f % 3)));
                float ringR = genome.CanopyRadiusMeters * (0.55f + 0.30f * Hash01(genome.Seed ^ (ulong)(900 + f)));
                Vector3 discPos = new Vector3(topX + MathF.Cos(ang) * ringR, tierY, topZ + MathF.Sin(ang) * ringR);
                TryAddFoliageCluster(
                    in genome, in visual, in canopyCenter,
                    discPos, Vector3.UnitY,
                    ComputeClusterRadius(in genome, in visual, order: 2) * 1.25f,
                    order: 2, baseFlags | TreeFoliageClusterFlags.FloatingCanopy, 950 + f,
                    outFoliageClusters, ref foliageCount,
                    ref peakHeight, ref maxCanopyRad);
            }
        }

        return new TreeSkeletonResult(
            branchCount,
            foliageCount,
            buttressCount,
            maxCanopyRad,
            peakHeight,
            canopyCenter);
    }

    private static void EmitTwigsAndClusters(
        in TreeGenomeParams genome,
        in TreeVisualGenome visual,
        in Vector3 canopyCenter,
        Vector3 origin,
        Vector3 parentDir,
        float parentRadius,
        float twigLen,
        ushort parentSegIdx,
        byte materialKind,
        TreeFoliageClusterFlags baseFlags,
        int seedTag,
        Span<TreeBranchSegment> outBranches,
        ref int branchCount,
        Span<TreeFoliageCluster> outFoliageClusters,
        ref int foliageCount,
        ref float peakHeight,
        ref float maxCanopyRad)
    {
        bool isPureWeeping = visual.CrownProfile == TreeCrownProfile.Weeping
                          || visual.Species == ProceduralTreeSpecies.AlienVoidTendril;
        bool emitBiolumVineDrape = visual.BioluminescenceIntensity > 0.0f
                                && (visual.IsGiant != 0
                                    || visual.Species == ProceduralTreeSpecies.BanyanStrangler
                                    || visual.Species == ProceduralTreeSpecies.AlienFloatingCanopy
                                    || visual.Species == ProceduralTreeSpecies.AlienWorldTree
                                    || visual.Species == ProceduralTreeSpecies.AlienSporeUmbrella);
        bool isMegaHeight = genome.TrunkHeightMeters >= 28.0f;
        int twigCount = 2;

        for (int tw = 0; tw < twigCount && branchCount < outBranches.Length; tw++)
        {
            float yaw = (tw == 0 ? 0.52f : -0.52f) + ((Hash01(genome.Seed ^ (ulong)(700 + seedTag + tw)) - 0.5f) * 0.3f);
            Vector3 twigDir = RotateAroundY(parentDir, yaw);

            if (isPureWeeping || (emitBiolumVineDrape && tw == 1))
            {
                // Multi-segment cascading hanging bioluminescent vine tendril / void curl
                int tendrilSteps = isMegaHeight ? 4 : 2;
                float tendrilSegLen = isMegaHeight
                    ? Math.Clamp(twigLen * 1.15f, 0.85f, 3.2f)
                    : Math.Clamp(twigLen * 0.85f, 0.45f, 2.6f);
                Vector3 cur = origin;
                float curR = MathF.Max(0.014f, parentRadius * 0.72f);
                ushort curParent = parentSegIdx;

                for (int ts = 0; ts < tendrilSteps && branchCount < outBranches.Length; ts++)
                {
                    Vector3 dropDir = visual.Species == ProceduralTreeSpecies.AlienVoidTendril
                        ? SafeNormalize(twigDir + new Vector3(MathF.Sin(ts + seedTag) * 0.55f, 0.32f, MathF.Cos(ts + seedTag) * 0.55f), Vector3.UnitY)
                        : SafeNormalize(new Vector3(twigDir.X * 0.22f, -0.96f, twigDir.Z * 0.22f), -Vector3.UnitY);

                    Vector3 nxt = cur + (dropDir * tendrilSegLen);
                    float minTipY = isMegaHeight ? 3.0f : 1.35f;
                    if (nxt.Y < minTipY) nxt.Y = minTipY;
                    float nxtR = MathF.Max(0.008f, curR * 0.68f);

                    int segId = branchCount;
                    outBranches[branchCount++] = new TreeBranchSegment
                    {
                        Start = cur,
                        End = nxt,
                        StartRadius = curR,
                        EndRadius = nxtR,
                        Order = 3,
                        SegmentKind = TreeBranchKind.HangingTendril,
                        MaterialKind = 3, // FloraVine shader accent
                        SpeciesId = genome.SpeciesId,
                        ParentIndex = curParent,
                        SplineSeed = (ushort)((seedTag * 19 + ts) & 0xFFFF)
                    };

                    TryAddFoliageCluster(
                        in genome, in visual, in canopyCenter,
                        nxt, dropDir,
                        ComputeClusterRadius(in genome, in visual, order: 3) * 0.88f,
                        order: 3, baseFlags | TreeFoliageClusterFlags.HangingTendril, seedTag * 17 + tw * 5 + ts,
                        outFoliageClusters, ref foliageCount,
                        ref peakHeight, ref maxCanopyRad);

                    cur = nxt;
                    curR = nxtR;
                    curParent = (ushort)segId;
                }
            }
            else
            {
                Vector3 finalDir = SafeNormalize(
                    twigDir + new Vector3(0.0f, visual.CrownProfile == TreeCrownProfile.CrystallineSpire ? 0.55f : 0.16f, 0.0f),
                    twigDir);
                Vector3 tip = origin + (finalDir * Math.Clamp(twigLen, 0.32f, 2.8f));
                if (tip.Y < 1.25f) tip.Y = 1.25f;

                outBranches[branchCount++] = new TreeBranchSegment
                {
                    Start = origin,
                    End = tip,
                    StartRadius = MathF.Max(0.015f, parentRadius * 0.72f),
                    EndRadius = MathF.Max(0.008f, parentRadius * 0.35f),
                    Order = 3,
                    SegmentKind = TreeBranchKind.TerminalTwig,
                    MaterialKind = materialKind,
                    SpeciesId = genome.SpeciesId,
                    ParentIndex = parentSegIdx,
                    SplineSeed = (ushort)((seedTag * 13 + tw) & 0xFFFF)
                };

                TryAddFoliageCluster(
                    in genome, in visual, in canopyCenter,
                    tip, finalDir,
                    ComputeClusterRadius(in genome, in visual, order: 3),
                    order: 3, baseFlags, seedTag * 23 + tw,
                    outFoliageClusters, ref foliageCount,
                    ref peakHeight, ref maxCanopyRad);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ComputePrimaryBoughCount(in TreeGenomeParams genome, in TreeVisualGenome visual, int branchBudget)
    {
        if (genome.SpeciesId == (byte)ProceduralTreeSpecies.WindblownKrummholz)
            return 4;
        if (visual.IsGiant != 0 || genome.TrunkHeightMeters >= 28.0f)
        {
            float maxGiant = branchBudget >= 384 ? 22.0f : 15.0f;
            float minGiant = branchBudget >= 384 ? 12.0f : 10.0f;
            return (int)Math.Clamp(minGiant + (genome.CanopyDensity01 * (maxGiant - minGiant)), minGiant, maxGiant);
        }
        if (visual.CrownProfile == TreeCrownProfile.Cone || visual.CrownProfile == TreeCrownProfile.CrystallineSpire)
            return (int)Math.Clamp(7.0f + (genome.CanopyDensity01 * 6.0f), 6.0f, 14.0f);
        return (int)Math.Clamp(5.0f + (genome.CanopyDensity01 * 5.0f), 5.0f, 10.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeClusterRadius(in TreeGenomeParams genome, in TreeVisualGenome visual, byte order)
    {
        float baseR = 0.48f + (genome.CanopyRadiusMeters * 0.28f * genome.CanopyDensity01);
        float orderScale = order switch
        {
            0 => 1.22f,
            1 => 1.00f,
            2 => 0.84f,
            _ => 0.68f
        };
        float maxCap = visual.IsGiant != 0 ? 5.2f : 2.15f;
        return Math.Clamp(baseR * orderScale, 0.36f, maxCap);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TreeFoliageClusterFlags BuildBaseClusterFlags(in TreeVisualGenome visual)
    {
        TreeFoliageClusterFlags flags = TreeFoliageClusterFlags.None;
        if (visual.IsAlien != 0 || visual.BioluminescenceIntensity > 0.0f)
            flags |= TreeFoliageClusterFlags.Bioluminescent;
        if (visual.CrownProfile == TreeCrownProfile.CrystallineSpire)
            flags |= TreeFoliageClusterFlags.CrystallineFacet;
        if (visual.CrownProfile == TreeCrownProfile.FloatingCanopy)
            flags |= TreeFoliageClusterFlags.FloatingCanopy;
        return flags;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void TryAddFoliageCluster(
        in TreeGenomeParams genome,
        in TreeVisualGenome visual,
        in Vector3 canopyCenter,
        Vector3 position,
        Vector3 branchDir,
        float clusterRadius,
        byte order,
        TreeFoliageClusterFlags flags,
        int seedTag,
        Span<TreeFoliageCluster> outFoliageClusters,
        ref int foliageCount,
        ref float peakHeight,
        ref float maxCanopyRad)
    {
        float topY = position.Y + clusterRadius;
        if (topY > peakHeight) peakHeight = topY;
        float radialXZ = MathF.Sqrt((position.X * position.X) + (position.Z * position.Z)) + clusterRadius;
        if (radialXZ > maxCanopyRad) maxCanopyRad = radialXZ;

        if (foliageCount >= outFoliageClusters.Length) return;

        Vector3 radialFromCenter = SafeNormalize(position - canopyCenter, Vector3.UnitY);
        Vector3 outwardNormal = SafeNormalize((radialFromCenter * 0.74f) + (SafeNormalize(branchDir, Vector3.UnitY) * 0.26f), Vector3.UnitY);

        outFoliageClusters[foliageCount++] = new TreeFoliageCluster
        {
            Position = position,
            OutwardNormal = outwardNormal,
            ClusterRadius = clusterRadius,
            EmissiveIntensity = visual.BioluminescenceIntensity,
            SubsurfaceTranslucency = visual.SubsurfaceTranslucency01,
            ColorVariation01 = Hash01(genome.Seed ^ (ulong)(800 + seedTag)),
            LeafCardStyleIndex = visual.LeafCardStyleIndex,
            Order = order,
            ClusterFlags = flags,
            SpeciesId = genome.SpeciesId
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 RotateAroundY(Vector3 v, float angleRad)
    {
        float c = MathF.Cos(angleRad);
        float s = MathF.Sin(angleRad);
        return new Vector3((v.X * c) - (v.Z * s), v.Y, (v.X * s) + (v.Z * c));
    }

    /// <summary>
    /// Rasterizes a procedural tree into 12.5 cm rest-pose <see cref="TreeMicroVoxelNode"/> bricks.
    /// Guarantees seamless trunk connectivity from <c>CellY=0</c> up through the crown and populates
    /// multi-order branches and porous Chlorophyll / alien foliage clusters with 0-byte heap allocation.
    /// </summary>
    public static int RasterizeTreeToMicroBricks(in TreeGenomeParams genome, Span<TreeMicroVoxelNode> outNodes)
    {
        int nodeCount = 0;
        if (outNodes.IsEmpty) return 0;

        TreeVisualGenome visual = ResolveVisualGenome(in genome);
        MaterialId woodMat = visual.WoodMaterial;
        MaterialId foliageMat = visual.FoliageMaterial;

        Span<TreeBranchSegment> branches = stackalloc TreeBranchSegment[224];
        Span<TreeFoliageCluster> clusters = stackalloc TreeFoliageCluster[192];
        TreeSkeletonResult skel = GenerateTreeSkeleton(in genome, in visual, branches, clusters);

        int lastIdx = -1;

        // 1. Rasterize Trunk (Order 0, Trunk) first so base & choppable kerf plane are always 100% populated & 6-connected
        for (int i = 0; i < skel.BranchSegmentCount && nodeCount < outNodes.Length; i++)
        {
            ref readonly TreeBranchSegment seg = ref branches[i];
            if (seg.SegmentKind != TreeBranchKind.Trunk) continue;
            RasterizeBranchSegment(in seg, woodMat, outNodes, ref nodeCount, ref lastIdx);
        }

        // 2. Rasterize Buttress Roots & Prop Roots
        for (int i = 0; i < skel.BranchSegmentCount && nodeCount < outNodes.Length; i++)
        {
            ref readonly TreeBranchSegment seg = ref branches[i];
            if (seg.SegmentKind != TreeBranchKind.ButtressRoot && seg.SegmentKind != TreeBranchKind.PropRoot) continue;
            RasterizeBranchSegment(in seg, woodMat, outNodes, ref nodeCount, ref lastIdx);
        }

        // 3. Rasterize Primary Boughs, Secondary Limbs, and Twigs/Tendrils
        for (int i = 0; i < skel.BranchSegmentCount && nodeCount < outNodes.Length; i++)
        {
            ref readonly TreeBranchSegment seg = ref branches[i];
            if (seg.SegmentKind == TreeBranchKind.Trunk || seg.SegmentKind == TreeBranchKind.ButtressRoot || seg.SegmentKind == TreeBranchKind.PropRoot)
                continue;
            // Skip sub-12.5cm ultra-thin twig needles when node budget is tight
            if (seg.Order >= 3 && seg.StartRadius < 0.04f && nodeCount > (outNodes.Length * 3) / 4)
                continue;
            RasterizeBranchSegment(in seg, woodMat, outNodes, ref nodeCount, ref lastIdx);
        }

        // 4. Rasterize Foliage Anchor Clusters (porosity modulated by CanopyDensity01 & crown profile)
        float verticalSquash = visual.CrownProfile switch
        {
            TreeCrownProfile.Umbrella => 1.75f,
            TreeCrownProfile.Weeping => 0.72f,
            TreeCrownProfile.CrystallineSpire => 0.68f,
            TreeCrownProfile.FloatingCanopy => 1.85f,
            _ => 1.35f
        };

        for (int c = 0; c < skel.FoliageClusterCount && nodeCount < outNodes.Length; c++)
        {
            ref readonly TreeFoliageCluster cl = ref clusters[c];
            float cappedR = MathF.Min(cl.ClusterRadius, 2.2f);
            RasterizeFoliageCluster(
                cl.Position.X, cl.Position.Y, cl.Position.Z,
                cappedR, verticalSquash,
                foliageMat,
                genome.Seed ^ (ulong)(100 + c),
                genome.CanopyDensity01,
                outNodes, ref nodeCount, ref lastIdx);
        }

        return nodeCount;
    }

    private static void RasterizeBranchSegment(
        in TreeBranchSegment seg,
        MaterialId woodMat,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount,
        ref int lastIdx)
    {
        Vector3 delta = seg.End - seg.Start;
        float len = delta.Length();
        if (len < 1e-5f) return;

        // Overlap steps strictly <= 0.11m for trunk/boughs so 12.5cm sub-voxels stay 6-connected
        float maxRadius = MathF.Max(seg.StartRadius, seg.EndRadius);
        float stepMeters = seg.SegmentKind == TreeBranchKind.Trunk
            ? 0.095f
            : Math.Clamp(maxRadius * 0.65f, 0.095f, 0.25f);
        int steps = Math.Max(1, (int)MathF.Ceiling(len / stepMeters));

        for (int s = 0; s <= steps; s++)
        {
            float t = s / (float)steps;
            Vector3 p = Vector3.Lerp(seg.Start, seg.End, t);
            if (p.Y < 0.0f) continue;

            float r = MathF.Max(0.09f, seg.StartRadius + ((seg.EndRadius - seg.StartRadius) * t));
            RasterizeSubSphere(p.X, p.Y, p.Z, r, verticalSquash: 1.0f, woodMat, isFoliage: 0, outNodes, ref nodeCount, ref lastIdx);
            if (nodeCount >= outNodes.Length) return;
        }
    }

    private static void RasterizeFoliageCluster(
        float cx, float cy, float cz,
        float radius,
        float invScaleY,
        MaterialId foliageMat,
        ulong clusterSeed,
        float density01,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount,
        ref int lastIdx)
    {
        float step = MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        int rx = (int)MathF.Ceiling(radius / step);
        float rSq = radius * radius;

        for (int dy = -rx; dy <= rx; dy++)
        {
            float py = cy + (dy * step);
            if (py < 0.0f) continue;
            float nyd = (dy * step) * invScaleY;
            float nydSq = nyd * nyd;
            if (nydSq > rSq) continue;

            for (int dz = -rx; dz <= rx; dz++)
            {
                float pz = cz + (dz * step);
                float dzm = dz * step;
                float yzSq = nydSq + (dzm * dzm);
                if (yzSq > rSq) continue;

                for (int dx = -rx; dx <= rx; dx++)
                {
                    float dxm = dx * step;
                    float distSq = yzSq + (dxm * dxm);
                    if (distSq > rSq) continue;

                    // Porous chlorophyll canopy edge gaps driven by CanopyDensity01 & deterministic micro-hash
                    float radial01 = MathF.Sqrt(distSq) / radius;
                    if (radial01 > 0.55f)
                    {
                        ulong microHash = clusterSeed ^ ((ulong)(uint)(dx + 32) * 73856093UL) ^ ((ulong)(uint)(dy + 32) * 19349663UL) ^ ((ulong)(uint)(dz + 32) * 83492791UL);
                        if (Hash01(microHash) > (density01 * 0.92f)) continue;
                    }

                    SetSubVoxelAtLocalMeters(cx + dxm, py, pz, foliageMat, isFoliage: 1, outNodes, ref nodeCount, ref lastIdx);
                }
            }
        }
    }

    private static void RasterizeSubSphere(
        float cx, float cy, float cz,
        float radius,
        float verticalSquash,
        MaterialId mat,
        byte isFoliage,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount,
        ref int lastIdx)
    {
        float step = MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        int rSteps = (int)MathF.Ceiling(radius / step);
        float rSq = radius * radius;

        for (int dy = -rSteps; dy <= rSteps; dy++)
        {
            float py = cy + (dy * step);
            if (py < 0.0f) continue;
            float dym = dy * step * verticalSquash;
            float dySq = dym * dym;
            if (dySq > rSq) continue;

            for (int dz = -rSteps; dz <= rSteps; dz++)
            {
                float dzm = dz * step;
                float yzSq = dySq + (dzm * dzm);
                if (yzSq > rSq) continue;

                for (int dx = -rSteps; dx <= rSteps; dx++)
                {
                    float dxm = dx * step;
                    if ((dxm * dxm) + yzSq > rSq) continue;
                    SetSubVoxelAtLocalMeters(cx + dxm, py, cz + dzm, mat, isFoliage, outNodes, ref nodeCount, ref lastIdx);
                }
            }
        }
    }

    private static void SetSubVoxelAtLocalMeters(
        float lx, float ly, float lz,
        MaterialId mat,
        byte isFoliage,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount,
        ref int lastIdx)
    {
        if (ly < 0.0f) return;

        // Center X/Z around root (0,0,0) -> shift by +0.5m so trunk centered at (0,y,0) occupies CellX=0, subX=3..4 symmetrically
        float shiftedX = lx + 0.5f;
        float shiftedZ = lz + 0.5f;

        short cellX = (short)MathF.Floor(shiftedX);
        short cellY = (short)MathF.Floor(ly);
        short cellZ = (short)MathF.Floor(shiftedZ);

        int subX = Math.Clamp((int)MathF.Floor((shiftedX - cellX) * 8.0f), 0, 7);
        int subY = Math.Clamp((int)MathF.Floor((ly - cellY) * 8.0f), 0, 7);
        int subZ = Math.Clamp((int)MathF.Floor((shiftedZ - cellZ) * 8.0f), 0, 7);

        int targetIdx = -1;
        if ((uint)lastIdx < (uint)nodeCount)
        {
            ref readonly var cached = ref outNodes[lastIdx];
            if (cached.CellX == cellX && cached.CellY == cellY && cached.CellZ == cellZ && cached.IsFoliage == isFoliage)
                targetIdx = lastIdx;
        }

        if (targetIdx < 0)
        {
            for (int i = 0; i < nodeCount; i++)
            {
                if (outNodes[i].CellX == cellX && outNodes[i].CellY == cellY && outNodes[i].CellZ == cellZ && outNodes[i].IsFoliage == isFoliage)
                {
                    targetIdx = i;
                    break;
                }
            }
        }

        if (targetIdx < 0)
        {
            if (nodeCount >= outNodes.Length) return;
            targetIdx = nodeCount++;
            outNodes[targetIdx] = new TreeMicroVoxelNode
            {
                CellX = cellX,
                CellY = cellY,
                CellZ = cellZ,
                Material = mat,
                IsFoliage = isFoliage,
                Brick = MicroVoxelBrick8x8x8.Empty
            };
        }

        lastIdx = targetIdx;
        outNodes[targetIdx].Brick.SetSubVoxel(subX, subY, subZ, true);
    }

    /// <summary>
    /// Euler-Bernoulli cantilever beam wind deflection for a given height along the tree.
    /// Zero at root (y = 0); quadratic curvature scaled by inverse wood stiffness.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateWindDeflection(float localHeightY, float trunkHeightMeters, float woodStiffnessGpa, Vector2 windVelocityMs)
    {
        if (localHeightY <= 0.0f || windVelocityMs.LengthSquared() < 1e-6f)
            return Vector3.Zero;

        float hNorm = Math.Clamp(localHeightY / MathF.Max(1.0f, trunkHeightMeters), 0.0f, 1.4f);
        float cantileverFlex = hNorm * hNorm;
        float compliance = 0.068f / MathF.Max(1.5f, woodStiffnessGpa);
        float dx = windVelocityMs.X * cantileverFlex * compliance * trunkHeightMeters;
        float dz = windVelocityMs.Y * cantileverFlex * compliance * trunkHeightMeters;
        float lateralMag = MathF.Sqrt((dx * dx) + (dz * dz));
        float arcDropY = -MathF.Min(1.85f, lateralMag * 0.14f);
        return new Vector3(dx, arcDropY, dz);
    }

    /// <summary>
    /// Transforms a world-space axe hit position BACK into the tree's rest-pose local micro-voxel frame
    /// using the inverse of <see cref="EvaluateWindDeflection"/>, then carves overlapping 12.5 cm bricks along
    /// the wood grain (<see cref="MicroVoxelBrick8x8x8.CarveAnisotropicFracture"/>) and checks remaining trunk cross-section.
    /// </summary>
    public static unsafe TreeChopResult ApplyAxeStrike(
        Vector3 worldHitPos,
        Vector3 treeRootWorldPos,
        Vector2 currentWindMs,
        float strikeRadiusMeters,
        in TreeGenomeParams genome,
        Span<TreeMicroVoxelNode> nodes,
        int nodeCount,
        out MicroVoxelBrick8x8x8 chippedSplinters)
    {
        chippedSplinters = MicroVoxelBrick8x8x8.Empty;
        Vector3 rel = worldHitPos - treeRootWorldPos;
        Vector3 windOffset = EvaluateWindDeflection(MathF.Max(0.0f, rel.Y), genome.TrunkHeightMeters, genome.WoodStiffnessGpa, currentWindMs);
        Vector3 restPos = rel - windOffset;

        // Match shifted brick frame (+0.5m in X/Z so cell 0 spans [-0.5..+0.5])
        float shiftedX = restPos.X + 0.5f;
        float shiftedY = restPos.Y;
        float shiftedZ = restPos.Z + 0.5f;

        int safeCount = Math.Clamp(nodeCount, 0, nodes.Length);
        int carvedTotal = 0;
        int firstHitIdx = -1;
        short hitCellY = (short)Math.Clamp(MathF.Floor(shiftedY), 0.0f, short.MaxValue - 1);

        for (int i = 0; i < safeCount; i++)
        {
            ref TreeMicroVoxelNode node = ref nodes[i];
            if (node.Brick.IsEmpty) continue;

            float nearX = Math.Clamp(shiftedX, node.CellX, node.CellX + 1.0f);
            float nearY = Math.Clamp(shiftedY, node.CellY, node.CellY + 1.0f);
            float nearZ = Math.Clamp(shiftedZ, node.CellZ, node.CellZ + 1.0f);

            float dx = shiftedX - nearX;
            float dy = shiftedY - nearY;
            float dz = shiftedZ - nearZ;
            if ((dx * dx) + (dy * dy) + (dz * dz) > (strikeRadiusMeters * strikeRadiusMeters))
                continue;

            Vector3 localImpact = new Vector3(
                shiftedX - node.CellX,
                shiftedY - node.CellY,
                shiftedZ - node.CellZ);

            MicroVoxelBrick8x8x8 beforeBrick = node.Brick;
            int carved = node.IsFoliage == 0
                ? node.Brick.CarveAnisotropicFracture(localImpact, Vector3.UnitY, strikeRadiusMeters, anisotropyRatio: 2.4f)
                : node.Brick.CarveSphere(localImpact, strikeRadiusMeters);

            if (carved > 0)
            {
                carvedTotal += carved;
                if (firstHitIdx < 0)
                    firstHitIdx = i;
                for (int s = 0; s < 8; s++)
                    chippedSplinters.SliceMask[s] |= beforeBrick.SliceMask[s] & ~node.Brick.SliceMask[s];
            }
        }

        // Compute remaining cross-section ratio strictly on the actual strike plane hitCellY / kerfSlice
        int kerfSlice = Math.Clamp((int)MathF.Floor((shiftedY - hitCellY) * 8.0f), 0, 7);
        int remainingCols = 0;
        for (int i = 0; i < safeCount; i++)
        {
            if (nodes[i].IsFoliage == 0 && nodes[i].CellY == hitCellY)
                remainingCols += BitOperations.PopCount(nodes[i].Brick.SliceMask[kerfSlice]);
        }

        float estHeight = hitCellY + ((kerfSlice + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
        TreeVisualGenome visual = ResolveVisualGenome(in genome);
        float expectedR = EvaluateTrunkRadiusAtHeight(in genome, in visual, estHeight);
        float expectedCols = MathF.Max(4.0f, MathF.PI * expectedR * expectedR / (MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters));

        float remainingRatio = Math.Clamp(remainingCols / expectedCols, 0.0f, 1.0f);
        bool felled = remainingCols <= 1 || remainingRatio < 0.25f;

        return new TreeChopResult(carvedTotal, remainingRatio, felled, firstHitIdx);
    }

    public static int CountTotalOccupiedSubVoxels(ReadOnlySpan<TreeMicroVoxelNode> nodes, int nodeCount)
    {
        int safeCount = Math.Clamp(nodeCount, 0, nodes.Length);
        int sum = 0;
        for (int i = 0; i < safeCount; i++)
            sum += nodes[i].Brick.PopCount();
        return sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong PackCellKey(short x, short y, short z)
    {
        return (ulong)(ushort)x
             | ((ulong)(ushort)y << 16)
             | ((ulong)(ushort)z << 32)
             | (1UL << 48);
    }

    /// <summary>
    /// Separates a chopped tree's 12.5cm micro-voxels into rooted vs detached physical bodies via 6-connected flood-fill.
    /// Rooted stump voxels remain in <paramref name="nodes"/>; detached upper crown/trunk voxels are moved into
    /// <paramref name="detachedNodes"/> so the tree physically splits into independent bodies.
    /// Uses pooled buffers for 0-byte steady-state GC allocation.
    /// </summary>
    public static unsafe int SplitTreeConnectedBodies(
        Span<TreeMicroVoxelNode> nodes,
        int nodeCount,
        Span<TreeMicroVoxelNode> detachedNodes,
        out int detachedNodeCount)
    {
        detachedNodeCount = 0;
        int safeCount = Math.Clamp(nodeCount, 0, nodes.Length);
        if (safeCount == 0) return 0;

        int tableSize = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, safeCount * 2));
        int tableMask = tableSize - 1;

        ulong[] hashKeys = ArrayPool<ulong>.Shared.Rent(tableSize);
        int[] hashHead = ArrayPool<int>.Shared.Rent(tableSize);
        int[] nextSameCell = ArrayPool<int>.Shared.Rent(safeCount);
        ulong[] visited = ArrayPool<ulong>.Shared.Rent(safeCount * 8);
        int[] queue = ArrayPool<int>.Shared.Rent(safeCount * 512);

        try
        {
            Array.Clear(hashKeys, 0, tableSize);
            Array.Fill(hashHead, -1, 0, tableSize);
            Array.Fill(nextSameCell, -1, 0, safeCount);
            Array.Clear(visited, 0, safeCount * 8);

            int qHead = 0;
            int qTail = 0;

            for (int i = 0; i < safeCount; i++)
            {
                if (nodes[i].Brick.IsEmpty) continue;

                ulong key = PackCellKey(nodes[i].CellX, nodes[i].CellY, nodes[i].CellZ);
                int slot = (int)(Mix64(key) & (uint)tableMask);
                while (hashKeys[slot] != 0UL && hashKeys[slot] != key)
                {
                    slot = (slot + 1) & tableMask;
                }
                hashKeys[slot] = key;
                nextSameCell[i] = hashHead[slot];
                hashHead[slot] = i;

                if (nodes[i].CellY == 0)
                {
                    ulong slice0 = nodes[i].Brick.SliceMask[0];
                    if (slice0 != 0UL)
                    {
                        for (int sz = 0; sz < 8; sz++)
                        {
                            for (int sx = 0; sx < 8; sx++)
                            {
                                ulong bit = 1UL << ((sz << 3) | sx);
                                if ((slice0 & bit) == 0UL) continue;
                                int vIdx = i << 3;
                                if ((visited[vIdx] & bit) == 0UL)
                                {
                                    visited[vIdx] |= bit;
                                    queue[qTail++] = (i << 9) | (sz << 3) | sx;
                                }
                            }
                        }
                    }
                }
            }

            ReadOnlySpan<int> dxDir = stackalloc int[] { 1, -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> dyDir = stackalloc int[] { 0, 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> dzDir = stackalloc int[] { 0, 0, 0, 0, 1, -1 };

            while (qHead < qTail)
            {
                int packed = queue[qHead++];
                int nIdx = packed >> 9;
                int sy = (packed >> 6) & 7;
                int sz = (packed >> 3) & 7;
                int sx = packed & 7;

                ref readonly var cur = ref nodes[nIdx];
                for (int d = 0; d < 6; d++)
                {
                    int nx = sx + dxDir[d];
                    int ny = sy + dyDir[d];
                    int nz = sz + dzDir[d];
                    short cx = cur.CellX, cy = cur.CellY, cz = cur.CellZ;
                    if (nx < 0) { nx += 8; cx--; } else if (nx >= 8) { nx -= 8; cx++; }
                    if (ny < 0) { ny += 8; cy--; } else if (ny >= 8) { ny -= 8; cy++; }
                    if (nz < 0) { nz += 8; cz--; } else if (nz >= 8) { nz -= 8; cz++; }

                    ulong nKey = PackCellKey(cx, cy, cz);
                    int slot = (int)(Mix64(nKey) & (uint)tableMask);
                    while (hashKeys[slot] != 0UL && hashKeys[slot] != nKey)
                    {
                        slot = (slot + 1) & tableMask;
                    }
                    if (hashKeys[slot] != nKey) continue;

                    ulong bit = 1UL << ((nz << 3) | nx);
                    for (int nextNodeIdx = hashHead[slot]; nextNodeIdx >= 0; nextNodeIdx = nextSameCell[nextNodeIdx])
                    {
                        if ((nodes[nextNodeIdx].Brick.SliceMask[ny] & bit) == 0UL) continue;
                        int vIdx = (nextNodeIdx << 3) + ny;
                        if ((visited[vIdx] & bit) == 0UL)
                        {
                            visited[vIdx] |= bit;
                            queue[qTail++] = (nextNodeIdx << 9) | (ny << 6) | (nz << 3) | nx;
                        }
                    }
                }
            }

            int detachedSubVoxels = 0;
            for (int i = 0; i < safeCount; i++)
            {
                if (nodes[i].Brick.IsEmpty) continue;
                var detBrick = MicroVoxelBrick8x8x8.Empty;
                int localDetached = 0;

                for (int sy = 0; sy < 8; sy++)
                {
                    ulong solidSlice = nodes[i].Brick.SliceMask[sy];
                    ulong unvisitedSlice = solidSlice & ~visited[(i << 3) + sy];
                    if (unvisitedSlice == 0UL) continue;

                    nodes[i].Brick.SliceMask[sy] = solidSlice & ~unvisitedSlice;
                    detBrick.SliceMask[sy] = unvisitedSlice;
                    int bits = BitOperations.PopCount(unvisitedSlice);
                    localDetached += bits;
                    detachedSubVoxels += bits;
                }

                if (localDetached > 0 && detachedNodeCount < detachedNodes.Length)
                {
                    detachedNodes[detachedNodeCount++] = new TreeMicroVoxelNode
                    {
                        CellX = nodes[i].CellX,
                        CellY = nodes[i].CellY,
                        CellZ = nodes[i].CellZ,
                        Material = nodes[i].Material,
                        IsFoliage = nodes[i].IsFoliage,
                        Brick = detBrick
                    };
                }
            }

            return detachedSubVoxels;
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(hashKeys);
            ArrayPool<int>.Shared.Return(hashHead);
            ArrayPool<int>.Shared.Return(nextSameCell);
            ArrayPool<ulong>.Shared.Return(visited);
            ArrayPool<int>.Shared.Return(queue);
        }
    }
}

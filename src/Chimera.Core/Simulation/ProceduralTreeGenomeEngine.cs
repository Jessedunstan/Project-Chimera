using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
/// Procedural botanical genome synthesized purely from world seed + local SoilFertilitySample.
/// Zero pre-baked tree meshes; all trunks, branches, and canopy foliage rasterize into 12.5 cm MicroVoxelBrick8x8x8 nodes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TreeGenomeParams : IEquatable<TreeGenomeParams>
{
    public ulong Seed { get; }
    public byte SpeciesId { get; } // 0 = Broadleaf Oak, 1 = Boreal Conifer, 2 = Wind-Pruned Krummholz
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
/// Uses rest-pose tree-local 12.5 cm MicroVoxelBrick8x8x8 occupancy paired with inverse wind-deflection transforms
/// so swaying branches never smear across static world voxel boundaries when struck by an axe.
/// Strictly 0-byte steady-state GC allocation.
/// </summary>
public static class ProceduralTreeGenomeEngine
{
    public const int MaxNodesPerTree = 512;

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

    public static TreeGenomeParams GenerateGenome(ulong worldSeed, int rootX, int rootZ, in SoilFertilitySample soil)
    {
        ulong treeSeed = Mix64(worldSeed ^ ((ulong)(uint)rootX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)rootZ * 0xD1B54A32D192ED03UL));
        float jitterH = Hash01(treeSeed ^ 1UL);
        float jitterR = Hash01(treeSeed ^ 2UL);
        float jitterA = Hash01(treeSeed ^ 3UL);

        float fertility = soil.ComputeCompositeFertility01();
        float windStress = soil.WindExposure01;

        byte speciesId;
        if (windStress > 0.68f || fertility < 0.28f)
            speciesId = 2; // Wind-pruned krummholz
        else if (soil.OrganicNitrogen01 >= 0.55f && soil.Moisture01 >= 0.45f)
            speciesId = 0; // Broadleaf Oak
        else
            speciesId = 1; // Boreal Conifer

        // Wind exposure dwarfs height & crowns while thickening reaction wood stiffness
        float heightScale = 1.0f - (windStress * 0.42f);
        float trunkHeight = (2.8f + (fertility * 7.2f) + (jitterH * 1.4f)) * heightScale;
        trunkHeight = Math.Clamp(trunkHeight, 2.5f, 11.8f);

        float trunkRadius = Math.Clamp(0.24f + (fertility * 0.34f) + (jitterR * 0.08f) + (windStress * 0.04f), 0.22f, 0.72f);
        float branchingAngleRad = speciesId switch
        {
            0 => 0.62f + (fertility * 0.22f) + (jitterA * 0.14f), // Broad open oak crown
            1 => 0.44f + (jitterA * 0.12f),                        // Tighter conifer tiers
            _ => 0.78f + (windStress * 0.25f)                      // Bowed gnarled limbs
        };

        float canopyRadius = Math.Clamp((1.35f + (fertility * 2.55f)) * (1.0f - windStress * 0.30f), 1.0f, 4.2f);
        float canopyDensity = Math.Clamp(0.32f + (fertility * 0.60f) - (windStress * 0.18f), 0.22f, 0.96f);

        // Conifers/oak heartwood + wind-hardened reaction wood scale Euler-Bernoulli stiffness
        MaterialId primaryWood = speciesId == 1 ? MaterialId.WoodPine : MaterialId.WoodOak;
        RawMaterialProperties woodProps = MaterialRegistry.GetProperties(primaryWood);
        float baseGpa = woodProps.TensileYoungsModulusPa > 1e6f ? (woodProps.TensileYoungsModulusPa / 1e9f) : 10.5f;
        float stiffnessGpa = Math.Clamp((baseGpa * 0.35f) + (windStress * 3.8f) + (fertility * 1.2f), 5.0f, 16.0f);

        float rootSpread = Math.Clamp(0.55f + (trunkRadius * 1.6f) + (windStress * 0.55f), 0.6f, 2.2f);
        float biomass = trunkHeight * trunkRadius * trunkRadius * 12.0f + canopyRadius * canopyRadius * canopyDensity * 4.5f;

        return new TreeGenomeParams(
            treeSeed,
            speciesId,
            trunkHeight,
            trunkRadius,
            branchingAngleRad,
            canopyRadius,
            canopyDensity,
            stiffnessGpa,
            rootSpread,
            biomass);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputeTrunkLean(in TreeGenomeParams genome, float t, out float leanX, out float leanZ)
    {
        if (genome.SpeciesId == 2)
        {
            leanX = t * t * 0.65f;
            leanZ = t * t * 0.25f;
        }
        else
        {
            float s = MathF.Sin(t * MathF.PI) * 0.12f;
            leanX = s * (Hash01(genome.Seed ^ 11UL) - 0.5f);
            leanZ = s * (Hash01(genome.Seed ^ 13UL) - 0.5f);
        }
    }

    public static int RasterizeTreeToMicroBricks(in TreeGenomeParams genome, Span<TreeMicroVoxelNode> outNodes)
    {
        int nodeCount = 0;
        if (outNodes.IsEmpty) return 0;

        MaterialId woodMat = genome.SpeciesId == 1 ? MaterialId.WoodPine : MaterialId.WoodOak;
        MaterialId foliageMat = genome.SpeciesId == 1 ? MaterialId.FloraNeedleLeaves : MaterialId.FloraLeaves;

        // 1. Tapering trunk + root buttress flares at 12.5 cm resolution
        int maxSubY = Math.Min(96, (int)MathF.Ceiling(genome.TrunkHeightMeters / MicroVoxelBrick8x8x8.SubVoxelSizeMeters));
        for (int sy = 0; sy < maxSubY; sy++)
        {
            float hy = (sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
            float t = Math.Clamp(hy / MathF.Max(1.0f, genome.TrunkHeightMeters), 0.0f, 1.0f);

            ComputeTrunkLean(in genome, t, out float leanX, out float leanZ);

            float flare = hy < 0.85f ? (1.0f - (hy / 0.85f)) * (genome.RootSpreadMeters * 0.32f) : 0.0f;
            float r = (genome.TrunkRadiusMeters * (1.0f - (t * 0.62f))) + flare;
            r = MathF.Max(0.14f, r);

            RasterizeSubSphere(leanX, hy, leanZ, r, verticalSquash: 1.0f, woodMat, isFoliage: 0, outNodes, ref nodeCount);
        }

        // 2. Primary structural branches radiating off upper trunk (anchored along trunk lean curve)
        int branchCount = genome.SpeciesId == 2 ? 3 : (genome.CanopyDensity01 > 0.65f ? 6 : 4);
        int branchSteps = 8;
        float startY = genome.TrunkHeightMeters * 0.48f;
        float spanY = genome.TrunkHeightMeters * 0.45f;

        for (int b = 0; b < branchCount; b++)
        {
            float frac = (b + 0.5f) / branchCount;
            float azim = (b * 2.399963f) + (Hash01(genome.Seed ^ (ulong)(30 + b)) * 0.75f);
            float originY = startY + (frac * spanY);
            float tOrigin = Math.Clamp(originY / MathF.Max(1.0f, genome.TrunkHeightMeters), 0.0f, 1.0f);
            ComputeTrunkLean(in genome, tOrigin, out float originLeanX, out float originLeanZ);
            Vector3 branchOrigin = new Vector3(originLeanX, originY, originLeanZ);

            Vector3 dir = Vector3.Normalize(new Vector3(
                MathF.Cos(azim) * MathF.Sin(genome.BranchingAngleRad),
                MathF.Cos(genome.BranchingAngleRad) * 0.85f,
                MathF.Sin(azim) * MathF.Sin(genome.BranchingAngleRad)));

            float branchLen = genome.CanopyRadiusMeters * (0.72f + 0.28f * Hash01(genome.Seed ^ (ulong)(60 + b)));
            float baseRadius = MathF.Max(0.13f, genome.TrunkRadiusMeters * 0.44f);

            for (int step = 1; step <= branchSteps; step++)
            {
                float sFrac = step / (float)branchSteps;
                Vector3 p = branchOrigin + (dir * (branchLen * sFrac));
                float br = MathF.Max(0.12f, baseRadius * (1.0f - (0.55f * sFrac)));
                RasterizeSubSphere(p.X, p.Y, p.Z, br, verticalSquash: 1.0f, woodMat, isFoliage: 0, outNodes, ref nodeCount);
            }

            // 3. Canopy foliage clusters anchored around branch tips
            Vector3 tip = branchOrigin + (dir * branchLen);
            float clusterRadius = Math.Clamp(0.55f + (genome.CanopyRadiusMeters * 0.34f * genome.CanopyDensity01), 0.42f, 1.45f);
            RasterizeFoliageCluster(tip.X, tip.Y + 0.2f, tip.Z, clusterRadius, foliageMat, genome.Seed ^ (ulong)(100 + b), genome.CanopyDensity01, outNodes, ref nodeCount);
        }

        // Apical crown cluster anchored to top of leaning trunk
        ComputeTrunkLean(in genome, 1.0f, out float topLeanX, out float topLeanZ);
        float crownRadius = Math.Clamp(0.65f + (genome.CanopyRadiusMeters * 0.42f * genome.CanopyDensity01), 0.50f, 1.65f);
        RasterizeFoliageCluster(topLeanX, genome.TrunkHeightMeters + 0.25f, topLeanZ, crownRadius, foliageMat, genome.Seed ^ 777UL, genome.CanopyDensity01, outNodes, ref nodeCount);

        return nodeCount;
    }

    private static void RasterizeFoliageCluster(
        float cx, float cy, float cz,
        float radius,
        MaterialId foliageMat,
        ulong clusterSeed,
        float density01,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount)
    {
        float step = MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        int rx = (int)MathF.Ceiling(radius / step);
        float rSq = radius * radius;
        float invScaleY = 1.35f; // Obovoid natural leaf crown cushion

        for (int dy = -rx; dy <= rx; dy++)
        {
            float py = cy + (dy * step);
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

                    SetSubVoxelAtLocalMeters(cx + dxm, py, pz, foliageMat, isFoliage: 1, outNodes, ref nodeCount);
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
        ref int nodeCount)
    {
        float step = MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        int rSteps = (int)MathF.Ceiling(radius / step);
        float rSq = radius * radius;

        for (int dy = -rSteps; dy <= rSteps; dy++)
        {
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
                    SetSubVoxelAtLocalMeters(cx + dxm, cy + (dy * step), cz + dzm, mat, isFoliage, outNodes, ref nodeCount);
                }
            }
        }
    }

    private static void SetSubVoxelAtLocalMeters(
        float lx, float ly, float lz,
        MaterialId mat,
        byte isFoliage,
        Span<TreeMicroVoxelNode> outNodes,
        ref int nodeCount)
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
        for (int i = 0; i < nodeCount; i++)
        {
            if (outNodes[i].CellX == cellX && outNodes[i].CellY == cellY && outNodes[i].CellZ == cellZ && outNodes[i].IsFoliage == isFoliage)
            {
                targetIdx = i;
                break;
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
        float arcDropY = -MathF.Min(0.30f, lateralMag * 0.14f);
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
        short hitCellY = (short)Math.Clamp(MathF.Floor(shiftedY), 0.0f, 32.0f);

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
        float t = Math.Clamp(estHeight / MathF.Max(1.0f, genome.TrunkHeightMeters), 0.0f, 1.0f);
        float flare = estHeight < 0.85f ? (1.0f - (estHeight / 0.85f)) * (genome.RootSpreadMeters * 0.32f) : 0.0f;
        float expectedR = MathF.Max(0.14f, (genome.TrunkRadiusMeters * (1.0f - (t * 0.62f))) + flare);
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

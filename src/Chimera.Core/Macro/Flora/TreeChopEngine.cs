using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;

namespace Chimera.Core.Macro.Flora;

/// <summary>Tuning values of tree felling. Every value comes from a slider (1010 to 1016) or from the platform gravity slider.</summary>
public readonly struct TreeFellingSettings
{
    /// <summary>Largest number of voxels in a falling tree body (buffer capacity). A larger tree is not felled.</summary>
    public int MaxBodyVoxels { get; }
    /// <summary>Leaf cells further than this from the falling wood stay in place (they belong to another tree).</summary>
    public int CanopyReachCells { get; }
    /// <summary>Cells that one micro-voxel pile deposit may visit before it stops.</summary>
    public int PileSearchCells { get; }
    /// <summary>Time limit of one fall, in 60 Hz ticks. The body lands where it is when the limit comes.</summary>
    public int MaxFallTicks { get; }
    /// <summary>Cells that the fluid displacement search may visit for one landed voxel.</summary>
    public int FluidDisplaceSearchCells { get; }
    /// <summary>Largest number of 1 m cells in one load-bearing section (buffer capacity).</summary>
    public int MaxSectionCells { get; }
    /// <summary>Gravity, m/s² (the mobile platform gravity slider, at least 9.81).</summary>
    public float GravityMs2 { get; }

    public TreeFellingSettings(int maxBodyVoxels, int canopyReachCells, int pileSearchCells, int maxFallTicks, int fluidDisplaceSearchCells, int maxSectionCells, float gravityMs2)
    {
        MaxBodyVoxels = Math.Max(8, maxBodyVoxels);
        CanopyReachCells = Math.Max(0, canopyReachCells);
        PileSearchCells = Math.Max(1, pileSearchCells);
        MaxFallTicks = Math.Max(1, maxFallTicks);
        FluidDisplaceSearchCells = Math.Max(1, fluidDisplaceSearchCells);
        MaxSectionCells = Math.Max(1, maxSectionCells);
        GravityMs2 = MathF.Max(9.81f, gravityMs2);
    }

    public static TreeFellingSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static TreeFellingSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new TreeFellingSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreeFellMaxBodyVoxels)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreeCanopyReachCells)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreePileSearchCells)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreeFallMaxSeconds) * 60f),
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreeFluidDisplaceSearchCells)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.TreeSectionMaxCells)),
            MobilePlatformSettings.FromBank(bank).GravityMs2);
    }
}

/// <summary>
/// Sub-voxel tree chopping. A strike that the <see cref="UniversalKineticStrikerEngine"/> does not deflect cuts a volume
/// V = E_k * sharpness / U_y out of the struck 1 m cell, where U_y = tau_y * gamma_y / 2 is the shear strain energy
/// density of the wood at yield (material data). The cut is a notch at the struck face: the micro-voxels nearest to the
/// hit point go first, measured as depth into the face plus height from the hit point (a 45 degree V, the two axe swing
/// angles) plus the distance along the face times shear / tensile fracture (the edge cuts across the face easily).
/// Pure functions, zero heap allocation.
/// </summary>
public static class TreeChopEngine
{
    public const int SubDim = MicroVoxelBrick8x8x8.SubDim;
    public const int SubVoxelsPerCell = MicroVoxelBrick8x8x8.TotalSubVoxels;
    public const float MicroVoxelVolumeM3 = MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;

    /// <summary>A trunk or branch voxel that grew in the world: wood, not placed by a player and not a building.</summary>
    public static bool IsNaturalWood(in Voxel v) =>
        v.IsSolid && MaterialRegistry.IsWood(v.Material) && !v.IsArchitectural && !v.IsPlayerBuilt;

    /// <summary>A canopy voxel that grew in the world (leaves, vines, fungus caps).</summary>
    public static bool IsNaturalCanopy(in Voxel v) =>
        v.IsSolid && !v.IsArchitectural && !v.IsPlayerBuilt &&
        v.Material is MaterialId.FloraLeaves or MaterialId.FloraNeedleLeaves or MaterialId.FloraVine or MaterialId.FloraPlumpHelmet or MaterialId.FloraSporeCap or MaterialId.FloraBioluminescentFungus;

    public static bool IsNaturalTree(in Voxel v) => IsNaturalWood(in v) || IsNaturalCanopy(in v);

    /// <summary>Mass of one micro-voxel of a material, kg (Law X: m = V * rho).</summary>
    public static float MicroVoxelMassKg(MaterialId material) => MicroVoxelVolumeM3 * MaterialRegistry.GetProperties(material).SolidDensity;

    /// <summary>Shear strain energy density at yield, J/m³: U_y = tau_y * gamma_y / 2 (yield in kPa, strain in 1e-5 units).</summary>
    public static float ShearYieldEnergyDensityJm3(in RawMaterialProperties p) =>
        0.5f * (p.ShearYield * 1000f) * (p.ShearStrainAtYield * 1e-5f);

    /// <summary>
    /// Micro-voxels that one strike cuts out of the wood (a fraction; the caller keeps the remainder for the next strike).
    /// Zero when the striker engine says the strike deflects.
    /// </summary>
    public static float MicroVoxelsCutPerStrike(in StrikerGeometry striker, in RawMaterialProperties wood)
    {
        var outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(in striker, in wood);
        if (outcome.StrikeType == DfStrikeResultType.Deflected) return 0f;
        float u = ShearYieldEnergyDensityJm3(in wood);
        if (u <= 0f) return 0f;
        float volume = striker.KineticEnergyJoules * striker.SharpnessRatio / u;
        return volume / MicroVoxelVolumeM3;
    }

    /// <summary>
    /// The struck cell and the hit point in cell-local metres [0, 1] from a ray hit: origin + direction * distance.
    /// The face is the hit normal (a unit axis vector that points out of the struck cell).
    /// </summary>
    public static Vector3 LocalHitPoint(Vector3 rayOrigin, Vector3 rayDirection, float distance, int cellX, int cellY, int cellZ)
    {
        Vector3 hit = rayOrigin + (rayDirection * distance) - new Vector3(cellX, cellY, cellZ);
        return Vector3.Clamp(hit, Vector3.Zero, Vector3.One);
    }

    /// <summary>Axis (0 X, 1 Y, 2 Z) and sign of a face normal.</summary>
    public static (int Axis, int Sign) FaceOf(Vector3 normal)
    {
        float ax = MathF.Abs(normal.X), ay = MathF.Abs(normal.Y), az = MathF.Abs(normal.Z);
        if (ax >= ay && ax >= az) return (0, normal.X >= 0f ? 1 : -1);
        if (ay >= az) return (1, normal.Y >= 0f ? 1 : -1);
        return (2, normal.Z >= 0f ? 1 : -1);
    }

    /// <summary>
    /// Removes up to <paramref name="count"/> solid micro-voxels from the brick, nearest to the hit point first (notch
    /// cost described on the class). Returns the number removed.
    /// </summary>
    public static int CarveNotch(ref MicroVoxelBrick8x8x8 brick, Vector3 localHit, Vector3 faceNormal, int count, in RawMaterialProperties wood)
    {
        if (count <= 0) return 0;
        var (axis, sign) = FaceOf(faceNormal);
        int vertical = axis == 1 ? 2 : 1;          // a strike on a top or bottom face (a log end) uses Z as its "height"
        int lateral = 3 - axis - vertical;
        float lateralWeight = wood.TensileFracture > 0f ? wood.ShearFracture / wood.TensileFracture : 1f;

        Span<int> keys = stackalloc int[SubVoxelsPerCell];
        Span<float> p = stackalloc float[3];
        Span<float> h = stackalloc float[3] { localHit.X, localHit.Y, localHit.Z };
        int n = 0;
        for (int y = 0; y < SubDim; y++)
            for (int z = 0; z < SubDim; z++)
                for (int x = 0; x < SubDim; x++)
                {
                    if (!brick.GetSubVoxel(x, y, z)) continue;
                    p[0] = (x + 0.5f) / SubDim;
                    p[1] = (y + 0.5f) / SubDim;
                    p[2] = (z + 0.5f) / SubDim;
                    float depth = sign > 0 ? 1f - p[axis] : p[axis];
                    float cost = depth + MathF.Abs(p[vertical] - h[vertical]) + (MathF.Abs(p[lateral] - h[lateral]) * lateralWeight);
                    keys[n++] = ((int)(cost * 65536f) << 9) | (y << 6) | (z << 3) | x;
                }

        Span<int> used = keys[..n];
        used.Sort();
        int removed = Math.Min(count, n);
        for (int i = 0; i < removed; i++)
        {
            int index = used[i] & 511;
            brick.SetSubVoxel(index & 7, index >> 6, (index >> 3) & 7, false);
        }
        return removed;
    }

    /// <summary>Solid micro-voxels in one horizontal layer (y) of a brick.</summary>
    public static int LayerCount(in MicroVoxelBrick8x8x8 brick, int layer)
    {
        int c = 0;
        for (int z = 0; z < SubDim; z++)
            for (int x = 0; x < SubDim; x++)
                if (brick.GetSubVoxel(x, layer, z)) c++;
        return c;
    }

    /// <summary>The layer with the fewest solid micro-voxels (the lowest of equal layers): the weakest horizontal section.</summary>
    public static int WeakestLayer(in MicroVoxelBrick8x8x8 brick, out int count)
    {
        int best = 0;
        count = int.MaxValue;
        for (int y = 0; y < SubDim; y++)
        {
            int c = LayerCount(in brick, y);
            if (c < count) { count = c; best = y; }
        }
        return best;
    }
}

/// <summary>
/// Puts micro-voxels (wood chips, broken voxels) on the ground as a pile: a micro-voxel brick in an air cell, filled from
/// the bottom layer up. A full pile cell becomes a solid voxel of the material and the pile goes on in the cell above.
/// The pile goes up out of solid or fluid cells and down through air to the ground. Mass is conserved: the return value
/// is the count that did not fit in the search bound or in loaded chunks. Simulation worker only (it writes voxels).
/// </summary>
public static class MicroVoxelPile
{
    public static int Deposit(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z, MaterialId material, int count, int maxCells)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(pool);
        int remaining = count;
        for (int visited = 0; remaining > 0 && visited < maxCells; visited++)
        {
            if (!world.TryGetChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _), out _)) break; // never create a chunk
            Voxel v = world.GetVoxel(x, y, z);
            if (!v.IsAir) { y++; continue; }

            bool hasPile = pool.TryGetBrick(x, y, z, out var brick, out var pileMaterial);
            if (hasPile && pileMaterial != material) { y++; continue; }

            if (!hasPile)
            {
                // Fall through empty air to the ground; a pile of the same material below is filled first.
                bool belowFree = world.GetVoxel(x, y - 1, z).IsAir &&
                    (!pool.TryGetBrick(x, y - 1, z, out var belowPile, out var belowMaterial) || (belowMaterial == material && !belowPile.IsFull));
                if (belowFree) { y--; continue; }
                brick = MicroVoxelBrick8x8x8.Empty;
            }
            for (int ly = 0; ly < TreeChopEngine.SubDim && remaining > 0; ly++)
                for (int lz = 0; lz < TreeChopEngine.SubDim && remaining > 0; lz++)
                    for (int lx = 0; lx < TreeChopEngine.SubDim && remaining > 0; lx++)
                    {
                        if (brick.GetSubVoxel(lx, ly, lz)) continue;
                        brick.SetSubVoxel(lx, ly, lz, true);
                        remaining--;
                    }

            if (brick.IsFull)
            {
                pool.RemoveBrick(x, y, z);
                world.SetVoxel(x, y, z, Voxel.CreateSolid(material));
                y++;
            }
            else
            {
                pool.UpdateBrick(x, y, z, in brick, material);
            }
        }
        return remaining;
    }
}

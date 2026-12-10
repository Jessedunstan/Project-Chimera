using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Architecture;

/// <summary>What one construction step does to its world cell.</summary>
public enum BlueprintBuildAction : byte
{
    /// <summary>Removes the voxel (doorways, windows, interior air).</summary>
    ClearToAir = 0,

    /// <summary>Places a solid voxel of <see cref="BlueprintLayoutCell.Material"/>.</summary>
    PlaceSolid = 1,

    /// <summary>Fills the cell with a fluid (water channels, magma basins).</summary>
    PlaceFluid = 2
}

/// <summary>
/// One resolved cell of a rotated blueprint. Coordinates are relative to the placement origin.
/// </summary>
public readonly struct BlueprintLayoutCell
{
    public readonly int RelX;
    public readonly int RelY;
    public readonly int RelZ;
    public readonly MaterialId Material;
    public readonly BlueprintBuildAction Action;

    public BlueprintLayoutCell(int relX, int relY, int relZ, MaterialId material, BlueprintBuildAction action)
    {
        RelX = relX;
        RelY = relY;
        RelZ = relZ;
        Material = material;
        Action = action;
    }
}

/// <summary>One construction step in world coordinates.</summary>
public readonly struct BlueprintBuildStep
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly MaterialId Material;
    public readonly BlueprintBuildAction Action;

    /// <summary>True for a support voxel below the blueprint that connects the foundation to the ground.</summary>
    public readonly bool IsFoundationPlinth;

    public BlueprintBuildStep(int x, int y, int z, MaterialId material, BlueprintBuildAction action, bool isFoundationPlinth = false)
    {
        X = x;
        Y = y;
        Z = z;
        Material = material;
        Action = action;
        IsFoundationPlinth = isFoundationPlinth;
    }
}

/// <summary>
/// A blueprint resolved for one rotation: each cell appears once (the last blueprint entry for a cell wins),
/// and the cells are in build order. Build order is bottom layer first. Inside one layer: clear, then solid, then fluid.
/// Resolve once per (blueprint, rotation); placement checks and site creation then need no new resolve.
/// </summary>
public sealed class BlueprintLayout
{
    private readonly BlueprintLayoutCell[] _cells;
    private readonly BlueprintLayoutCell[] _foundation;

    public StructureBlueprint Blueprint { get; }
    public int RotationSteps { get; }
    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }

    /// <summary>All cells in build order.</summary>
    public ReadOnlySpan<BlueprintLayoutCell> Cells => _cells;

    /// <summary>The solid cells of the lowest layer. These cells carry the structure and must reach the ground.</summary>
    public ReadOnlySpan<BlueprintLayoutCell> FoundationCells => _foundation;

    private BlueprintLayout(StructureBlueprint blueprint, int rotationSteps, BlueprintLayoutCell[] cells, BlueprintLayoutCell[] foundation)
    {
        Blueprint = blueprint;
        RotationSteps = rotationSteps;
        (DimX, DimY, DimZ) = blueprint.GetRotatedDimensions(rotationSteps);
        _cells = cells;
        _foundation = foundation;
    }

    public static BlueprintLayout Resolve(StructureBlueprint blueprint, int rotationSteps = 0)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        int rotation = (rotationSteps % 4 + 4) % 4;

        // Last entry for a cell wins. This is the same result as a sequential StampToWorld.
        var finalCells = new Dictionary<(int X, int Y, int Z), MaterialId>(blueprint.Voxels.Count);
        for (int i = 0; i < blueprint.Voxels.Count; i++)
        {
            var bv = blueprint.Voxels[i];
            var (rx, ry, rz) = blueprint.TransformVoxel(bv.RelX, bv.RelY, bv.RelZ, 0, 0, 0, rotation);
            finalCells[(rx, ry, rz)] = bv.Material;
        }

        var cells = new BlueprintLayoutCell[finalCells.Count];
        int n = 0;
        int lowestSolidY = int.MaxValue;
        foreach (var kv in finalCells)
        {
            var action = ClassifyAction(kv.Value);
            cells[n++] = new BlueprintLayoutCell(kv.Key.X, kv.Key.Y, kv.Key.Z, kv.Value, action);
            if (action == BlueprintBuildAction.PlaceSolid && kv.Key.Y < lowestSolidY)
            {
                lowestSolidY = kv.Key.Y;
            }
        }

        Array.Sort(cells, CompareBuildOrder);

        int foundationCount = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].Action == BlueprintBuildAction.PlaceSolid && cells[i].RelY == lowestSolidY) foundationCount++;
        }

        var foundation = new BlueprintLayoutCell[foundationCount];
        int f = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].Action == BlueprintBuildAction.PlaceSolid && cells[i].RelY == lowestSolidY) foundation[f++] = cells[i];
        }

        return new BlueprintLayout(blueprint, rotation, cells, foundation);
    }

    public static BlueprintBuildAction ClassifyAction(MaterialId material)
    {
        if (material == MaterialId.None) return BlueprintBuildAction.ClearToAir;
        if (material == MaterialId.LiquidWater || material == MaterialId.LiquidMagma) return BlueprintBuildAction.PlaceFluid;
        return BlueprintBuildAction.PlaceSolid;
    }

    private static int CompareBuildOrder(BlueprintLayoutCell a, BlueprintLayoutCell b)
    {
        if (a.RelY != b.RelY) return a.RelY.CompareTo(b.RelY);
        if (a.Action != b.Action) return ((byte)a.Action).CompareTo((byte)b.Action);
        if (a.RelZ != b.RelZ) return a.RelZ.CompareTo(b.RelZ);
        return a.RelX.CompareTo(b.RelX);
    }
}

public enum BlueprintPlacementVerdict : byte
{
    Valid = 0,

    /// <summary>One or more foundation cells cannot reach solid ground within the permitted plinth depth.</summary>
    FoundationUnsupported = 1,

    /// <summary>One or more foundation cells are in a fluid.</summary>
    FoundationSubmerged = 2
}

/// <summary>Result of a placement check. The check does not change the world.</summary>
public readonly struct BlueprintPlacementReport
{
    public readonly BlueprintPlacementVerdict Verdict;
    public readonly int FoundationCells;

    /// <summary>Foundation cells that reach solid ground, directly or through a plinth.</summary>
    public readonly int SupportedFoundationCells;

    public readonly int SubmergedFoundationCells;

    /// <summary>Support voxels that the site will add below the foundation.</summary>
    public readonly int PlinthVoxels;

    /// <summary>Existing solid voxels (terrain) that the structure will replace or clear.</summary>
    public readonly int TerrainVoxelsReplaced;

    public bool IsValid => Verdict == BlueprintPlacementVerdict.Valid;

    public BlueprintPlacementReport(BlueprintPlacementVerdict verdict, int foundationCells, int supportedFoundationCells, int submergedFoundationCells, int plinthVoxels, int terrainVoxelsReplaced)
    {
        Verdict = verdict;
        FoundationCells = foundationCells;
        SupportedFoundationCells = supportedFoundationCells;
        SubmergedFoundationCells = submergedFoundationCells;
        PlinthVoxels = plinthVoxels;
        TerrainVoxelsReplaced = terrainVoxelsReplaced;
    }
}

/// <summary>
/// A blueprint that is placed in the world and is under construction.
/// The site holds the ordered construction steps: foundation plinths first, then the blueprint cells from the bottom layer up.
/// Each executed step writes one real voxel into <see cref="VoxelWorld"/> (Law IV: Voxel Primacy).
/// Step execution makes no heap allocation.
/// </summary>
public sealed class BlueprintConstructionSite
{
    private readonly BlueprintBuildStep[] _steps;
    private readonly bool[] _done;
    private readonly short[] _claimOwner;

    public BlueprintLayout Layout { get; }
    public int OriginX { get; }
    public int OriginY { get; }
    public int OriginZ { get; }

    public ReadOnlySpan<BlueprintBuildStep> Steps => _steps;
    public int TotalSteps => _steps.Length;

    /// <summary>Index of the lowest step that is not done (all steps below it are done). Equal to <see cref="TotalSteps"/> when the site is complete.</summary>
    public int NextStepIndex { get; private set; }

    /// <summary>Number of steps that changed a voxel.</summary>
    public int VoxelsWritten { get; private set; }

    public bool IsComplete => NextStepIndex >= _steps.Length;
    public float Progress01 => _steps.Length == 0 ? 1f : (float)CompletedSteps / _steps.Length;

    /// <summary>Number of steps that are done (in order or out of order).</summary>
    public int CompletedSteps { get; private set; }

    /// <summary>Value of <see cref="GetClaimOwner"/> for a step that no builder has claimed.</summary>
    public const int NoClaim = -1;

    private BlueprintConstructionSite(BlueprintLayout layout, int originX, int originY, int originZ, BlueprintBuildStep[] steps)
    {
        Layout = layout;
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        _steps = steps;
        _done = new bool[steps.Length];
        _claimOwner = new short[steps.Length];
        Array.Fill(_claimOwner, (short)NoClaim);
    }

    /// <summary>
    /// A foundation plinth can go down a maximum of the structure's own height.
    /// The limit comes from the blueprint, so a tall structure can bridge a deeper dip than a low one.
    /// </summary>
    public static int MaxPlinthDepth(BlueprintLayout layout) => layout.DimY;

    /// <summary>
    /// Checks whether <paramref name="layout"/> can be built with its origin at the given world cell.
    /// The origin is the minimum corner of the structure; the lowest blueprint layer is at <paramref name="originY"/>.
    /// Makes no heap allocation and does not change the world.
    /// </summary>
    public static BlueprintPlacementReport EvaluatePlacement(VoxelWorld world, BlueprintLayout layout, int originX, int originY, int originZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(layout);

        int maxDepth = MaxPlinthDepth(layout);
        var foundation = layout.FoundationCells;
        int supported = 0;
        int submerged = 0;
        int plinths = 0;

        for (int i = 0; i < foundation.Length; i++)
        {
            int x = originX + foundation[i].RelX;
            int y = originY + foundation[i].RelY;
            int z = originZ + foundation[i].RelZ;

            if (world.GetVoxel(x, y, z).IsFluid)
            {
                submerged++;
                continue;
            }

            int depth = MeasurePlinthDepth(world, x, y, z, maxDepth);
            if (depth >= 0)
            {
                supported++;
                plinths += depth;
            }
        }

        int replaced = 0;
        var cells = layout.Cells;
        for (int i = 0; i < cells.Length; i++)
        {
            var current = world.GetVoxel(originX + cells[i].RelX, originY + cells[i].RelY, originZ + cells[i].RelZ);
            if (current.IsSolid && !(cells[i].Action == BlueprintBuildAction.PlaceSolid && current.Material == cells[i].Material))
            {
                replaced++;
            }
        }

        var verdict = submerged > 0
            ? BlueprintPlacementVerdict.FoundationSubmerged
            : supported < foundation.Length
                ? BlueprintPlacementVerdict.FoundationUnsupported
                : BlueprintPlacementVerdict.Valid;

        return new BlueprintPlacementReport(verdict, foundation.Length, supported, submerged, plinths, replaced);
    }

    /// <summary>
    /// Creates the construction site and its ordered steps. Call <see cref="EvaluatePlacement"/> first:
    /// this method does not reject an invalid placement.
    /// </summary>
    public static BlueprintConstructionSite Create(VoxelWorld world, BlueprintLayout layout, int originX, int originY, int originZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(layout);

        int maxDepth = MaxPlinthDepth(layout);
        var foundation = layout.FoundationCells;
        var plinthSteps = new List<BlueprintBuildStep>();

        for (int i = 0; i < foundation.Length; i++)
        {
            int x = originX + foundation[i].RelX;
            int y = originY + foundation[i].RelY;
            int z = originZ + foundation[i].RelZ;
            int depth = MeasurePlinthDepth(world, x, y, z, maxDepth);
            for (int d = depth; d >= 1; d--)
            {
                plinthSteps.Add(new BlueprintBuildStep(x, y - d, z, foundation[i].Material, BlueprintBuildAction.PlaceSolid, isFoundationPlinth: true));
            }
        }

        // Plinths go in from the ground up, so that no plinth voxel is in the air.
        plinthSteps.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));

        var cells = layout.Cells;
        var steps = new BlueprintBuildStep[plinthSteps.Count + cells.Length];
        plinthSteps.CopyTo(steps, 0);
        for (int i = 0; i < cells.Length; i++)
        {
            steps[plinthSteps.Count + i] = new BlueprintBuildStep(
                originX + cells[i].RelX,
                originY + cells[i].RelY,
                originZ + cells[i].RelZ,
                cells[i].Material,
                cells[i].Action);
        }

        return new BlueprintConstructionSite(layout, originX, originY, originZ, steps);
    }

    public bool TryPeekNextStep(out BlueprintBuildStep step)
    {
        if (IsComplete)
        {
            step = default;
            return false;
        }

        step = _steps[NextStepIndex];
        return true;
    }

    /// <summary>
    /// Executes the next step. Returns true if the step changed a voxel.
    /// A step whose cell already has the correct content completes with no change.
    /// </summary>
    public bool ExecuteNextStep(VoxelWorld world, out BlueprintBuildStep step)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (IsComplete)
        {
            step = default;
            return false;
        }

        int index = NextStepIndex;
        step = _steps[index];
        ExecuteStep(world, index, out bool modified);
        return modified;
    }

    public bool IsStepDone(int index) => _done[index];

    /// <summary>The builder id that claimed the step, or <see cref="NoClaim"/>.</summary>
    public int GetClaimOwner(int index) => _claimOwner[index];

    /// <summary>
    /// World Y of the lowest layer that still has a pending step. Builders work on this layer only, so that
    /// no voxel is placed above an incomplete layer. Returns <see cref="int.MaxValue"/> when the site is complete.
    /// </summary>
    public int ActiveLayerY => IsComplete ? int.MaxValue : _steps[NextStepIndex].Y;

    /// <summary>True if the step is pending and is in the active (lowest incomplete) layer or below it.</summary>
    public bool IsStepPlaceable(int index) => !_done[index] && _steps[index].Y <= ActiveLayerY;

    /// <summary>Reserves a pending, unclaimed step for one builder. Returns false if the step is done or claimed.</summary>
    public bool TryClaimStep(int index, int builderId)
    {
        if (_done[index] || _claimOwner[index] != NoClaim) return false;
        _claimOwner[index] = checked((short)builderId);
        return true;
    }

    /// <summary>Removes the reservation of a step (for example when the builder has no material for it).</summary>
    public void ReleaseClaim(int index) => _claimOwner[index] = NoClaim;

    /// <summary>
    /// Executes one specific pending step (builders place their claimed steps in this way).
    /// Returns false if the step was done before. <paramref name="modified"/> is true if the voxel changed.
    /// </summary>
    public bool ExecuteStep(VoxelWorld world, int index, out bool modified)
    {
        ArgumentNullException.ThrowIfNull(world);
        modified = false;
        if (_done[index]) return false;

        modified = ApplyStep(world, in _steps[index], playerBuilt: true);
        if (modified) VoxelsWritten++;

        _done[index] = true;
        _claimOwner[index] = NoClaim;
        CompletedSteps++;
        while (NextStepIndex < _steps.Length && _done[NextStepIndex]) NextStepIndex++;
        return true;
    }

    /// <summary>
    /// The single rule for writing a blueprint voxel into the world.
    /// Solids are architectural voxels (sharp 90-degree masonry); soil and flora stay natural.
    /// A solid step replaces terrain that is in its cell. Returns true if the voxel changed.
    /// A builder's step passes <paramref name="playerBuilt"/> = true (the solid gets <see cref="VoxelFlags.PlayerBuilt"/>);
    /// a structure stamp keeps the default.
    /// </summary>
    public static bool ApplyStep(VoxelWorld world, in BlueprintBuildStep step, bool playerBuilt = false)
    {
        Voxel current = world.GetVoxel(step.X, step.Y, step.Z);
        switch (step.Action)
        {
            case BlueprintBuildAction.ClearToAir:
                return !current.IsAir && world.SetVoxel(step.X, step.Y, step.Z, Voxel.Air);

            case BlueprintBuildAction.PlaceFluid:
                if (current.IsFluid && current.Material == step.Material) return false;
                Voxel fluid = step.Material == MaterialId.LiquidMagma
                    ? Voxel.CreateFluid(MaterialId.LiquidMagma, MoltenMagmaTemperatureK, MoltenMagmaBioluminescence)
                    : Voxel.CreateFluid(step.Material);
                return world.SetVoxel(step.X, step.Y, step.Z, fluid);

            default:
                if (current.IsSolid)
                {
                    if (current.Material == step.Material) return false;
                    world.SetVoxel(step.X, step.Y, step.Z, Voxel.Air);
                }
                return world.PlaceOrSealVoxel(step.X, step.Y, step.Z, step.Material, out _, playerBuilt: playerBuilt);
        }
    }

    // Same magma voxel state as CavernRegionCarver and SubterraneanHydrologyCoupler write (1,450 K basaltic melt).
    private const ushort MoltenMagmaTemperatureK = 1450;
    private const byte MoltenMagmaBioluminescence = 200;

    /// <summary>
    /// Returns the number of support voxels needed below a foundation cell: 0 if the cell stands on solid ground,
    /// or -1 if no solid ground is within <paramref name="maxDepth"/> voxels.
    /// </summary>
    private static int MeasurePlinthDepth(VoxelWorld world, int x, int y, int z, int maxDepth)
    {
        for (int d = 1; d <= maxDepth + 1; d++)
        {
            if (world.GetVoxel(x, y - d, z).IsSolid)
            {
                return d - 1;
            }
        }

        return -1;
    }
}

/// <summary>
/// The colony's list of active construction sites. Fixed capacity; stepping makes no heap allocation.
/// </summary>
public sealed class ColonyConstructionLedger
{
    /// <summary>Buffer capacity for concurrent sites.</summary>
    public const int MaxActiveSites = 16;

    private readonly BlueprintConstructionSite?[] _sites = new BlueprintConstructionSite?[MaxActiveSites];

    public int ActiveSiteCount { get; private set; }
    public int CompletedSiteCount { get; private set; }

    /// <summary>The site that completed most recently, or null.</summary>
    public BlueprintConstructionSite? LastCompletedSite { get; private set; }

    public BlueprintConstructionSite? GetActiveSite(int index) =>
        (uint)index < (uint)ActiveSiteCount ? _sites[index] : null;

    public bool TryAddSite(BlueprintConstructionSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (ActiveSiteCount >= MaxActiveSites) return false;
        _sites[ActiveSiteCount++] = site;
        return true;
    }

    /// <summary>
    /// Advances each active site by a maximum of <paramref name="stepsPerSite"/> construction steps.
    /// Writes the steps that changed a voxel into <paramref name="modified"/> (as many as fit) and returns their total count.
    /// Removes completed sites from the active list.
    /// </summary>
    public int StepAssembly(VoxelWorld world, int stepsPerSite, Span<BlueprintBuildStep> modified)
    {
        ArgumentNullException.ThrowIfNull(world);
        int modifiedCount = 0;

        for (int s = 0; s < ActiveSiteCount; s++)
        {
            var site = _sites[s]!;
            for (int n = 0; n < stepsPerSite && !site.IsComplete; n++)
            {
                if (site.ExecuteNextStep(world, out var step))
                {
                    if (modifiedCount < modified.Length) modified[modifiedCount] = step;
                    modifiedCount++;
                }
            }

        }

        RetireCompletedSites();
        return modifiedCount;
    }

    /// <summary>
    /// Removes the complete sites from the active list. Call this after builders execute steps on the sites
    /// directly (<see cref="BlueprintConstructionSite.ExecuteStep"/>). Returns the number of sites retired.
    /// </summary>
    public int RetireCompletedSites()
    {
        int retired = 0;
        for (int s = 0; s < ActiveSiteCount; s++)
        {
            var site = _sites[s]!;
            if (!site.IsComplete) continue;

            LastCompletedSite = site;
            CompletedSiteCount++;
            ActiveSiteCount--;
            _sites[s] = _sites[ActiveSiteCount];
            _sites[ActiveSiteCount] = null;
            s--;
            retired++;
        }

        return retired;
    }
}

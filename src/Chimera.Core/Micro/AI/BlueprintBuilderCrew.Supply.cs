using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.AI;

/// <summary>Why a construction site makes no progress. A higher value is the more important reason.</summary>
public enum BuildWaitReason : byte
{
    None = 0,

    /// <summary>The stockpile has no units of <see cref="BuildSiteStatus.ReasonMaterial"/>. Quarriers get it, if a source is in range.</summary>
    MissingMaterial = 1,

    /// <summary>The next voxels are out of reach of all work cells, and scaffolds are off (slider).</summary>
    ScaffoldsOff = 2,

    /// <summary>The next voxels are out of reach, and no stair of scaffold voxels fits on the ring around the footprint.</summary>
    NoRoomForScaffold = 3,

    /// <summary>The stockpile has no units of the material, and no source voxel is in the search range of the quarriers.</summary>
    NoSourceInRange = 4,

    /// <summary>All builders are disabled (<see cref="BlueprintBuilderCrew.SetBuilderEnabled"/>): no builder is free.</summary>
    NoBuilderFree = 5
}

/// <summary>What the player can read about one construction site (Commander Building Mode part 3).</summary>
public readonly record struct BuildSiteStatus(
    int BuiltSteps,
    int TotalSteps,
    int ScaffoldVoxelsUp,
    MaterialId MissingMaterial,
    int MissingUnits,
    int QuarriersAtWork,
    BuildWaitReason Reason,
    MaterialId ReasonMaterial,
    int DisabledBuilders,
    BuildSiteMissingLines MissingLines);

/// <summary>
/// The materials that a site needs and the stock does not hold, top 4 by units (more units first; equal units: lower
/// material id first). Fixed size: no heap allocation.
/// </summary>
public readonly record struct BuildSiteMissingLines(
    int Count,
    BlueprintMaterialRequirement Line0,
    BlueprintMaterialRequirement Line1,
    BlueprintMaterialRequirement Line2,
    BlueprintMaterialRequirement Line3)
{
    /// <summary>Buffer capacity: the number of lines.</summary>
    public const int Capacity = 4;

    public BlueprintMaterialRequirement this[int index] => index switch
    {
        0 => Line0,
        1 => Line1,
        2 => Line2,
        3 => Line3,
        _ => throw new ArgumentOutOfRangeException(nameof(index), index, "Use 0 to 3.")
    };
}

/// <summary>A voxel that a quarrier removed with pick strikes (for the strike consequences on the Godot side).</summary>
public readonly record struct StrikeRemovalEvent(int X, int Y, int Z, MaterialId Material, ulong Tick);

internal enum CrewTripKind : byte
{
    Blueprint = 0,
    ScaffoldBuild = 1,
    ScaffoldStrip = 2,
    Quarry = 3
}

/// <summary>
/// Scaffolds and the quarry supply loop of the builder crew (Commander Building Mode part 3).
///
/// Scaffolds: a builder places a voxel only from a work cell whose feet height + reach is at or above the voxel.
/// When no work cell reaches the next voxels, the crew plans a stair of scaffold voxels on the ring around the footprint
/// (step k is a column with its top k - 1 voxels above the ground level, so each step is 1 voxel higher than the last).
/// Scaffold voxels are real <see cref="ScaffoldMaterial"/> voxels from the stockpile. The crew keeps their cells in a
/// registry, so that they are never taken for blueprint or terrain. When the site is complete, the crew removes the
/// scaffold from the top down and carries the units back to the stockpile.
///
/// Supply loop: when the stockpile lacks a material, a free builder quarries the nearest exposed voxel of that material
/// around the stockpile, with pick strikes through <see cref="VoxelWorld.MineVoxelWithStriker(int,int,int,in StrikerGeometry,out MaterialId,out VoxelExcavationOutcome,float,float,float)"/>
/// (the Hero mining path), and carries the block to the stockpile.
/// </summary>
public sealed partial class BlueprintBuilderCrew
{
    /// <summary>Buffer capacity of the scaffold registry (cells of all scaffolds together).</summary>
    public const int MaxScaffoldCells = 128;

    /// <summary>
    /// The preferred scaffold material: a wood of the material registry, distinct from the oak beams of the catalog roofs.
    /// A new stair uses it if the stock holds enough; else the first wood that the stock holds, else the first wood that a
    /// quarrier can find in range (<see cref="MaterialRegistry.IsWood"/>).
    /// </summary>
    public const MaterialId ScaffoldMaterial = MaterialId.WoodPine;

    // The wood materials of the registry, in id order (computed once).
    private static readonly MaterialId[] WoodMaterials = Array.FindAll(Enum.GetValues<MaterialId>(), MaterialRegistry.IsWood);

    /// <summary>Buffer capacity of the strike removal queue that the Godot side drains each tick.</summary>
    public const int MaxStrikeRemovals = 64;
    private readonly StrikeRemovalEvent[] _strikeRemovals = new StrikeRemovalEvent[MaxStrikeRemovals];
    private int _strikeRemovalHead;
    private int _strikeRemovalCount;

    /// <summary>Strike removals that were lost because the queue was full (the oldest record goes).</summary>
    public int StrikeRemovalsDropped { get; private set; }


    private const byte ScaffoldFree = 0;
    private const byte ScaffoldPlanned = 1;
    private const byte ScaffoldBuildClaimed = 2;
    private const byte ScaffoldPlaced = 3;
    private const byte ScaffoldStripClaimed = 4;

    private readonly int[] _scaffoldX = new int[MaxScaffoldCells];
    private readonly int[] _scaffoldY = new int[MaxScaffoldCells];
    private readonly int[] _scaffoldZ = new int[MaxScaffoldCells];
    private readonly byte[] _scaffoldState = new byte[MaxScaffoldCells];
    private readonly byte[] _scaffoldPlan = new byte[MaxScaffoldCells];

    // One stair plan for each site: the site, the ring index of the stair base and the number of steps.
    private readonly BlueprintConstructionSite?[] _planSite = new BlueprintConstructionSite?[ColonyConstructionLedger.MaxActiveSites];
    private readonly int[] _planStart = new int[ColonyConstructionLedger.MaxActiveSites];
    private readonly int[] _planSteps = new int[ColonyConstructionLedger.MaxActiveSites];
    private readonly MaterialId[] _planMaterial = new MaterialId[ColonyConstructionLedger.MaxActiveSites];
    private readonly int[] _planBaseY = new int[ColonyConstructionLedger.MaxActiveSites];

    private MaterialId CellMaterial(int cell) => _planMaterial[_scaffoldPlan[cell]];

    /// <summary>The scaffold material of the stair of <paramref name="site"/>, or <see cref="MaterialId.None"/> if it has no stair.</summary>
    public MaterialId GetScaffoldMaterial(BlueprintConstructionSite site)
    {
        for (int p = 0; p < _planSite.Length; p++)
        {
            if (_planSite[p] == site) return _planMaterial[p];
        }
        return MaterialId.None;
    }

    /// <summary>The voxel that builder <paramref name="builderIndex"/> quarries now, if it is a quarrier.</summary>
    public bool TryGetQuarryTarget(int builderIndex, out int x, out int y, out int z, out MaterialId material)
    {
        var b = _builders[builderIndex];
        x = b.QuarryX;
        y = b.QuarryY;
        z = b.QuarryZ;
        material = b.QuarryMaterial;
        return b.Kind == CrewTripKind.Quarry;
    }

    /// <summary>Scaffold cells planned (not yet placed) now.</summary>
    public int ScaffoldCellsPlanned => CountScaffoldCells(ScaffoldPlanned) + CountScaffoldCells(ScaffoldBuildClaimed);

    /// <summary>Blueprint voxels placed by a builder that stood on a scaffold voxel, since creation.</summary>
    public int UnitsPlacedFromScaffold { get; private set; }

    /// <summary>
    /// Copies the voxels that quarriers removed by pick strikes (oldest first) into <paramref name="destination"/> and
    /// removes them from the queue. The Godot side runs the same consequences as for a Hero strike (breach, cave-in, debris).
    /// </summary>
    public int DrainStrikeRemovals(Span<StrikeRemovalEvent> destination)
    {
        int n = Math.Min(destination.Length, _strikeRemovalCount);
        for (int i = 0; i < n; i++)
        {
            destination[i] = _strikeRemovals[_strikeRemovalHead];
            _strikeRemovalHead = (_strikeRemovalHead + 1) % MaxStrikeRemovals;
        }
        _strikeRemovalCount -= n;
        return n;
    }

    private void EnqueueStrikeRemoval(in StrikeRemovalEvent record)
    {
        if (_strikeRemovalCount == MaxStrikeRemovals)
        {
            _strikeRemovalHead = (_strikeRemovalHead + 1) % MaxStrikeRemovals;
            _strikeRemovalCount--;
            StrikeRemovalsDropped++;
        }
        _strikeRemovals[(_strikeRemovalHead + _strikeRemovalCount) % MaxStrikeRemovals] = record;
        _strikeRemovalCount++;
    }

    /// <summary>The material for a new stair of <paramref name="cells"/> voxels (see <see cref="ScaffoldMaterial"/>).</summary>
    private MaterialId ChooseScaffoldMaterial(VoxelWorld world, ColonyConstructionLedger ledger, ConstructionMaterialStockpile stockpile, int cells, ulong tick)
    {
        if (stockpile.IsUnlimited || stockpile.GetUnits(ScaffoldMaterial) >= cells) return ScaffoldMaterial;
        for (int i = 0; i < WoodMaterials.Length; i++)
        {
            if (stockpile.GetUnits(WoodMaterials[i]) >= cells) return WoodMaterials[i];
        }
        for (int i = 0; i < WoodMaterials.Length; i++)
        {
            if (stockpile.GetUnits(WoodMaterials[i]) > 0) return WoodMaterials[i];
        }
        for (int i = 0; i < WoodMaterials.Length; i++)
        {
            QuarrySearches++;
            if (TryFindQuarrySource(world, ledger, stockpile.Position, WoodMaterials[i], tick, out _, out _, out _, out _)) return WoodMaterials[i];
        }
        return ScaffoldMaterial;
    }

    private BuildWaitReason _reasonThisRound;
    private MaterialId _reasonMaterialThisRound;
    private MaterialId _noSourceMaterial;
    private ulong _noSourceUntilTick;

    /// <summary>Tuning values (sliders 870 to 874). Set before the first step.</summary>
    public BuilderCrewSettings Settings { get; set; } = BuilderCrewSettings.Default;

    /// <summary>The most important wait reason of the last round in which a builder looked for work.</summary>
    public BuildWaitReason WaitingReason { get; private set; }

    /// <summary>The material of <see cref="WaitingReason"/>, or <see cref="MaterialId.None"/>.</summary>
    public MaterialId WaitingMaterial { get; private set; }

    /// <summary>Scaffold voxels that the crew placed since creation.</summary>
    public int ScaffoldUnitsPlaced { get; private set; }

    /// <summary>Scaffold voxels that the crew removed and carried back to the stockpile since creation.</summary>
    public int ScaffoldUnitsReturned { get; private set; }

    /// <summary>Blocks that quarriers took out of the world and carried to the stockpile since creation.</summary>
    public int UnitsQuarried { get; private set; }

    /// <summary>Searches for a quarry source since creation (telemetry; a failed search waits for the retry time).</summary>
    public int QuarrySearches { get; private set; }

    /// <summary>Voxels that quarry searches read since creation (telemetry: the cost of the searches).</summary>
    public long QuarryCellsRead { get; private set; }

    /// <summary>Path requests of all builders since creation (telemetry).</summary>
    public int PathRequests { get; private set; }

    /// <summary>Number of "no source in range" reports. The crew reports a material once, not on each search.</summary>
    public int NoSourceReports { get; private set; }

    /// <summary>The material of the last "no source in range" report, or <see cref="MaterialId.None"/> after a source was found.</summary>
    public MaterialId NoSourceMaterial => _noSourceMaterial;

    /// <summary>Scaffold voxels that are in the world now.</summary>
    public int ScaffoldVoxelsUp
    {
        get
        {
            int count = 0;
            for (int i = 0; i < MaxScaffoldCells; i++)
            {
                if (_scaffoldState[i] == ScaffoldPlaced || _scaffoldState[i] == ScaffoldStripClaimed) count++;
            }
            return count;
        }
    }

    /// <summary>Builders that quarry a material now.</summary>
    public int QuarriersAtWork
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _builders.Length; i++)
            {
                if (_builders[i].Kind == CrewTripKind.Quarry) count++;
            }
            return count;
        }
    }

    /// <summary>True if the cell is a scaffold voxel (placed or planned) of the crew.</summary>
    public bool IsScaffoldCell(int x, int y, int z) => FindScaffoldCell(x, y, z) >= 0;

    /// <summary>The status of one site for the HUD. Makes no heap allocation.</summary>
    public BuildSiteStatus GetSiteStatus(BlueprintConstructionSite? site, ConstructionMaterialStockpile stockpile)
    {
        ArgumentNullException.ThrowIfNull(stockpile);
        MaterialId missing = MissingMaterial;
        int missingUnits = 0;
        if (site != null && missing != MaterialId.None)
        {
            var steps = site.Steps;
            for (int i = site.NextStepIndex; i < steps.Length; i++)
            {
                if (!site.IsStepDone(i) && site.GetClaimOwner(i) == BlueprintConstructionSite.NoClaim && steps[i].Material == missing && steps[i].Action != BlueprintBuildAction.ClearToAir)
                {
                    missingUnits++;
                }
            }
            missingUnits += CountPlannedScaffoldCells(missing);
            missingUnits = Math.Max(0, missingUnits - stockpile.GetUnits(missing));
        }

        return new BuildSiteStatus(
            site?.CompletedSteps ?? 0,
            site?.TotalSteps ?? 0,
            ScaffoldVoxelsUp,
            missing,
            missingUnits,
            QuarriersAtWork,
            WaitingReason,
            WaitingMaterial,
            _builders.Length - CountEnabledBuilders(),
            CollectMissingLines(site, stockpile));
    }

    // Buffer capacity: the distinct materials of one site that the collection counts.
    private const int MaxMissingMaterialsCounted = 32;

    private BuildSiteMissingLines CollectMissingLines(BlueprintConstructionSite? site, ConstructionMaterialStockpile stockpile)
    {
        if (site == null) return default;
        Span<MaterialId> materials = stackalloc MaterialId[MaxMissingMaterialsCounted];
        Span<int> units = stackalloc int[MaxMissingMaterialsCounted];
        int distinct = 0;

        var steps = site.Steps;
        for (int i = site.NextStepIndex; i < steps.Length; i++)
        {
            if (site.IsStepDone(i) || site.GetClaimOwner(i) != BlueprintConstructionSite.NoClaim || steps[i].Action == BlueprintBuildAction.ClearToAir) continue;
            AddUnit(materials, units, ref distinct, steps[i].Material);
        }
        for (int i = 0; i < MaxScaffoldCells; i++)
        {
            if (_scaffoldState[i] == ScaffoldPlanned && _planSite[_scaffoldPlan[i]] == site) AddUnit(materials, units, ref distinct, CellMaterial(i));
        }

        Span<BlueprintMaterialRequirement> top = stackalloc BlueprintMaterialRequirement[BuildSiteMissingLines.Capacity];
        int count = 0;
        for (int i = 0; i < distinct; i++)
        {
            int short_ = units[i] - stockpile.GetUnits(materials[i]);
            if (stockpile.IsUnlimited || short_ <= 0) continue;
            var line = new BlueprintMaterialRequirement(materials[i], short_);

            // Insertion into the sorted top list.
            int at = count;
            while (at > 0 && (top[at - 1].Units < line.Units || (top[at - 1].Units == line.Units && top[at - 1].Material > line.Material))) at--;
            if (at >= BuildSiteMissingLines.Capacity) continue;
            for (int j = Math.Min(count, BuildSiteMissingLines.Capacity - 1); j > at; j--) top[j] = top[j - 1];
            top[at] = line;
            count = Math.Min(count + 1, BuildSiteMissingLines.Capacity);
        }

        return new BuildSiteMissingLines(count, top[0], top[1], top[2], top[3]);
    }

    private static void AddUnit(Span<MaterialId> materials, Span<int> units, ref int distinct, MaterialId material)
    {
        for (int i = 0; i < distinct; i++)
        {
            if (materials[i] == material) { units[i]++; return; }
        }
        if (distinct == materials.Length) return;
        materials[distinct] = material;
        units[distinct++] = 1;
    }

    private int CountEnabledBuilders()
    {
        int count = 0;
        for (int i = 0; i < _builders.Length; i++)
        {
            if (_builders[i].Enabled) count++;
        }
        return count;
    }

    /// <summary>
    /// A disabled builder: ends its trip (unplaced units go back to the stock, claims are released), carries home
    /// what it took out of the world, then stands still.
    /// </summary>
    private void StepDisabled(Builder b, ulong tick, VoxelWorld world, ConstructionMaterialStockpile stockpile)
    {
        if (b.Activity != BuilderActivity.Idle && b.Activity != BuilderActivity.ReturningToStockpile)
        {
            ReturnUnusedMaterials(b, stockpile);
            ClearTrip(b, tick);
        }

        if (b.ReturnUnits > 0)
        {
            if (!AdvanceTo(b, b.MusterPosition, tick, world))
            {
                b.Activity = BuilderActivity.ReturningToStockpile;
                return;
            }
            if (b.ReturnIsScaffold) ScaffoldUnitsReturned += b.ReturnUnits;
            stockpile.Deposit(b.ReturnMaterial, b.ReturnUnits);
            b.ReturnUnits = 0;
            b.ReturnMaterial = MaterialId.None;
            b.ReturnIsScaffold = false;
        }

        b.Locomotion.CancelPath();
        b.Velocity = Vector3.Zero;
        b.LegSwing = 0f;
        b.ArmSwing = 0f;
        b.Activity = BuilderActivity.Idle;
        Ground(b, world);
    }

    private void BeginClaimRound()
    {
        MissingMaterial = _missingMaterialThisRound;
        _missingMaterialThisRound = MaterialId.None;
        WaitingReason = _reasonThisRound;
        WaitingMaterial = _reasonMaterialThisRound;
        _reasonThisRound = BuildWaitReason.None;
        _reasonMaterialThisRound = MaterialId.None;
    }

    private void NoteReason(BuildWaitReason reason, MaterialId material)
    {
        if (reason <= _reasonThisRound) return;
        _reasonThisRound = reason;
        _reasonMaterialThisRound = material;
    }

    // ---------------------------------------------------------------- ring geometry

    private static int RingLength(BlueprintConstructionSite site) => (2 * (site.Layout.DimX + 2)) + (2 * (site.Layout.DimZ + 2)) - 4;

    /// <summary>Cell <paramref name="index"/> of the closed loop of cells around the footprint. Cells that follow are 4-neighbours.</summary>
    private static void RingCell(BlueprintConstructionSite site, int index, out int x, out int z)
    {
        int minX = site.OriginX - 1;
        int maxX = site.OriginX + site.Layout.DimX;
        int minZ = site.OriginZ - 1;
        int maxZ = site.OriginZ + site.Layout.DimZ;
        int w = maxX - minX + 1;
        int d = maxZ - minZ + 1;
        int i = ((index % RingLength(site)) + RingLength(site)) % RingLength(site);

        if (i < w) { x = minX + i; z = minZ; return; }
        i -= w;
        if (i < d - 1) { x = maxX; z = minZ + 1 + i; return; }
        i -= d - 1;
        if (i < w - 1) { x = maxX - 1 - i; z = maxZ; return; }
        i -= w - 1;
        x = minX;
        z = maxZ - 1 - i;
    }

    /// <summary>The highest voxel that a builder can reach from a work cell on the ring of the site, or int.MinValue.</summary>
    private int ResolveMaxReachY(VoxelWorld world, BlueprintConstructionSite site, ulong tick)
    {
        int best = int.MinValue;
        int ring = RingLength(site);
        for (int r = 0; r < ring; r++)
        {
            RingCell(site, r, out int x, out int z);
            if (!TryResolveStandCell(world, x, site.OriginY, z, site.Layout.DimY, out var stand)) continue;
            if (IsBlockedStand(stand, tick)) continue;
            best = Math.Max(best, (int)MathF.Floor(stand.Y) + Settings.ReachAboveFeetVoxels);
        }
        return best;
    }

    // ---------------------------------------------------------------- scaffold plan

    private int FindScaffoldCell(int x, int y, int z)
    {
        for (int i = 0; i < MaxScaffoldCells; i++)
        {
            if (_scaffoldState[i] != ScaffoldFree && _scaffoldX[i] == x && _scaffoldY[i] == y && _scaffoldZ[i] == z) return i;
        }
        return -1;
    }

    private int CountScaffoldCells(byte state)
    {
        int count = 0;
        for (int i = 0; i < MaxScaffoldCells; i++)
        {
            if (_scaffoldState[i] == state) count++;
        }
        return count;
    }

    private int CountPlannedScaffoldCells(MaterialId material)
    {
        int count = 0;
        for (int i = 0; i < MaxScaffoldCells; i++)
        {
            if (_scaffoldState[i] == ScaffoldPlanned && CellMaterial(i) == material) count++;
        }
        return count;
    }

    private bool IsColumnUnderScaffoldWork(int x, int z)
    {
        for (int i = 0; i < MaxScaffoldCells; i++)
        {
            byte state = _scaffoldState[i];
            if ((state == ScaffoldPlanned || state == ScaffoldBuildClaimed) && _scaffoldX[i] == x && _scaffoldZ[i] == z) return true;
        }
        return false;
    }

    /// <summary>
    /// Makes sure that the stair of the site has the steps for a builder with feet at <paramref name="neededFeetY"/>.
    /// Returns false if no stair fits (a non-air cell in the way, a fluid below, or a full registry).
    /// </summary>
    private bool TryPlanScaffold(VoxelWorld world, ColonyConstructionLedger ledger, ConstructionMaterialStockpile stockpile, BlueprintConstructionSite site, int neededFeetY, ulong tick)
    {
        int plan = -1;
        int freePlan = -1;
        for (int p = 0; p < _planSite.Length; p++)
        {
            if (_planSite[p] == site) { plan = p; break; }
            if (_planSite[p] == null && freePlan < 0) freePlan = p;
        }

        int ring = RingLength(site);
        if (plan >= 0)
        {
            int neededSteps = neededFeetY - _planBaseY[plan];
            if (_planSteps[plan] >= neededSteps) return true;
            if (neededSteps + 1 > ring) return false;
            if (!ValidateStair(world, ledger, site, _planStart[plan], _planBaseY[plan], _planSteps[plan] + 1, neededSteps, out int cells) || cells > CountScaffoldCells(ScaffoldFree)) return false;
            AddStairCells(world, site, plan, _planSteps[plan] + 1, neededSteps);
            return true;
        }

        if (freePlan < 0) return false;

        // The smallest stair: each ring cell is a possible base, at the real ground level of its column. On a slope the
        // uphill side needs fewer steps; a column on the downhill side gets a post of scaffold voxels down to the ground.
        int bestStart = -1, bestBase = 0, bestSteps = 0, bestCells = int.MaxValue;
        int freeCells = CountScaffoldCells(ScaffoldFree);
        for (int start = 0; start < ring; start++)
        {
            RingCell(site, start, out int bx, out int bz);
            if (!TryResolveStandCell(world, bx, site.OriginY, bz, site.Layout.DimY, out var baseStand) || IsBlockedStand(baseStand, tick)) continue;
            int baseY = (int)MathF.Floor(baseStand.Y);
            int steps = neededFeetY - baseY;
            if (steps <= 0 || steps + 1 > ring) continue;
            if (!ValidateStair(world, ledger, site, start, baseY, 1, steps, out int cells) || cells > freeCells || cells >= bestCells) continue;
            bestStart = start; bestBase = baseY; bestSteps = steps; bestCells = cells;
        }
        if (bestStart < 0) return false;

        _planSite[freePlan] = site;
        _planStart[freePlan] = bestStart;
        _planBaseY[freePlan] = bestBase;
        _planSteps[freePlan] = 0;
        _planMaterial[freePlan] = ChooseScaffoldMaterial(world, ledger, stockpile, bestCells, tick);
        AddStairCells(world, site, freePlan, 1, bestSteps);
        return true;
    }

    /// <summary>
    /// Checks the stair steps <paramref name="fromStep"/> to <paramref name="toStep"/>: each column top is free to stand on
    /// (2 air cells above it) and the air cells below the top rest on solid ground. A scaffold never replaces a non-air voxel.
    /// </summary>
    private bool ValidateStair(VoxelWorld world, ColonyConstructionLedger ledger, BlueprintConstructionSite site, int start, int groundFeetY, int fromStep, int toStep, out int newCells)
    {
        newCells = 0;
        int lowestY = groundFeetY - site.Layout.DimY - 1;
        for (int k = fromStep; k <= toStep; k++)
        {
            RingCell(site, start + k, out int x, out int z);
            int topY = groundFeetY + k - 1;
            if (!world.GetVoxel(x, topY + 1, z).IsAir || !world.GetVoxel(x, topY + 2, z).IsAir) return false;

            // A stair cell or its head room must not be a cell of another stair or of a blueprint (this or another site).
            if (IsReservedCell(ledger, x, topY + 1, z) || IsReservedCell(ledger, x, topY + 2, z)) return false;

            int y = topY;
            while (y >= lowestY && world.GetVoxel(x, y, z).IsAir)
            {
                if (IsReservedCell(ledger, x, y, z)) return false;
                newCells++;
                y--;
            }
            if (y < lowestY || !world.GetVoxel(x, y, z).IsSolid) return false;
        }
        return true;
    }

    private bool IsReservedCell(ColonyConstructionLedger ledger, int x, int y, int z) =>
        FindScaffoldCell(x, y, z) >= 0 || IsBlueprintCell(ledger, x, y, z);

    private void AddStairCells(VoxelWorld world, BlueprintConstructionSite site, int plan, int fromStep, int toStep)
    {
        int groundFeetY = _planBaseY[plan];
        int slot = 0;
        for (int k = fromStep; k <= toStep; k++)
        {
            RingCell(site, _planStart[plan] + k, out int x, out int z);
            int topY = groundFeetY + k - 1;
            int bottom = topY;
            while (world.GetVoxel(x, bottom - 1, z).IsAir) bottom--;
            for (int y = bottom; y <= topY; y++)
            {
                while (_scaffoldState[slot] != ScaffoldFree) slot++;
                _scaffoldX[slot] = x;
                _scaffoldY[slot] = y;
                _scaffoldZ[slot] = z;
                _scaffoldPlan[slot] = (byte)plan;
                _scaffoldState[slot] = ScaffoldPlanned;
            }
        }
        _planSteps[plan] = toStep;
    }

    // ---------------------------------------------------------------- scaffold trips

    /// <summary>
    /// Reserves scaffold work for one trip: the removal of a scaffold whose site is complete (top down), or else the
    /// planned scaffold cells (bottom up), up to the carry capacity. Takes the scaffold units out of the stock.
    /// </summary>
    private bool TryClaimScaffoldWork(Builder b, ConstructionMaterialStockpile stockpile)
    {
        int claims = 0;
        float loadKg = 0f;
        float unitKg = 0f;

        // Removal: the highest placed cells of a complete site first.
        while (claims < MaxClaimsPerTrip && (claims == 0 || loadKg + unitKg <= _carryCapacityKg))
        {
            int best = -1;
            for (int i = 0; i < MaxScaffoldCells; i++)
            {
                if (_scaffoldState[i] != ScaffoldPlaced || !_planSite[_scaffoldPlan[i]]!.IsComplete) continue;
                if (best < 0 || _scaffoldY[i] > _scaffoldY[best]) best = i;
            }
            if (best < 0) break;
            unitKg = ConstructionMaterialStockpile.GetUnitMassKg(CellMaterial(best));
            if (claims > 0 && loadKg + unitKg > _carryCapacityKg) break;
            _scaffoldState[best] = ScaffoldStripClaimed;
            b.Claims[claims++] = best;
            loadKg += unitKg;
        }

        if (claims > 0)
        {
            StartScaffoldTrip(b, CrewTripKind.ScaffoldStrip, claims, units: 0);
            return true;
        }

        // Construction: the lowest planned cells first.
        while (claims < MaxClaimsPerTrip && (claims == 0 || loadKg + unitKg <= _carryCapacityKg))
        {
            int best = -1;
            for (int i = 0; i < MaxScaffoldCells; i++)
            {
                if (_scaffoldState[i] != ScaffoldPlanned) continue;
                if (best < 0 || _scaffoldY[i] < _scaffoldY[best]) best = i;
            }
            if (best < 0) break;
            MaterialId wood = CellMaterial(best);
            unitKg = ConstructionMaterialStockpile.GetUnitMassKg(wood);
            if (claims > 0 && loadKg + unitKg > _carryCapacityKg) break;
            if (stockpile.Withdraw(wood, 1) == 0)
            {
                _missingMaterialThisRound = wood;
                NoteReason(BuildWaitReason.MissingMaterial, wood);
                break;
            }
            _scaffoldState[best] = ScaffoldBuildClaimed;
            b.Claims[claims++] = best;
            loadKg += unitKg;
        }

        if (claims == 0) return false;
        StartScaffoldTrip(b, CrewTripKind.ScaffoldBuild, claims, units: claims);
        return true;
    }

    private static void StartScaffoldTrip(Builder b, CrewTripKind kind, int claims, int units)
    {
        b.Kind = kind;
        b.Site = null;
        b.ClaimCount = claims;
        b.NextClaim = 0;
        b.UnitsToLoad = units;
        b.CarriedUnits = 0;
        b.PathFailures = 0;
    }

    private bool BeginScaffoldHaul(Builder b, ulong tick, VoxelWorld world)
    {
        int first = b.Claims[b.NextClaim];
        var site = _planSite[_scaffoldPlan[first]]!;
        int maxY = _scaffoldY[first];
        for (int c = b.NextClaim; c < b.ClaimCount; c++) maxY = Math.Max(maxY, _scaffoldY[b.Claims[c]]);

        bool building = b.Kind == CrewTripKind.ScaffoldBuild;
        return TryResolveSiteStandPosition(world, site, _scaffoldX[first], _scaffoldZ[first], maxY, _scaffoldX[first], _scaffoldZ[first], avoidScaffoldWork: building, b, tick, out b.StandPosition);
    }

    private void StepScaffoldWork(Builder b, ulong tick, VoxelWorld world, ConstructionMaterialStockpile stockpile, Span<BlueprintBuildStep> modified, ref int modifiedCount)
    {
        Ground(b, world);
        if (b.NextClaim >= b.ClaimCount)
        {
            FinishTrip(b, tick, stockpile);
            return;
        }

        int cell = b.Claims[b.NextClaim];
        int x = _scaffoldX[cell];
        int y = _scaffoldY[cell];
        int z = _scaffoldZ[cell];
        FaceToward(b, new Vector3(x + 0.5f, b.Position.Y, z + 0.5f));

        bool strip = b.Kind == CrewTripKind.ScaffoldStrip;
        int above = strip ? FindScaffoldCell(x, y + 1, z) : -1;
        bool ready = strip
            ? above < 0 || _scaffoldState[above] == ScaffoldPlanned || _scaffoldState[above] == ScaffoldBuildClaimed
            : world.GetVoxel(x, y - 1, z).IsSolid;
        if (!ready)
        {
            if (b.Activity != BuilderActivity.WaitingForLayer) SetActivity(b, BuilderActivity.WaitingForLayer, tick);
            b.ArmSwing = 0f;
            return;
        }

        BuilderActivity work = strip ? BuilderActivity.Dismantling : BuilderActivity.Placing;
        if (b.Activity != work) SetActivity(b, work, tick);
        b.ArmSwing = WorkSwing(tick);
        if (tick - b.ActivityTick < (ulong)WorkCycleTicks) return;

        Voxel current = world.GetVoxel(x, y, z);
        MaterialId wood = CellMaterial(cell);
        if (!strip)
        {
            if (current.IsAir && world.SetVoxel(x, y, z, Voxel.CreateSolid(wood)))
            {
                _scaffoldState[cell] = ScaffoldPlaced;
                ScaffoldUnitsPlaced++;
                if (modifiedCount < modified.Length) modified[modifiedCount] = new BlueprintBuildStep(x, y, z, wood, BlueprintBuildAction.PlaceSolid);
                modifiedCount++;
            }
            else
            {
                // A scaffold never replaces a non-air voxel: the cell leaves the plan and the unit goes back.
                _scaffoldState[cell] = ScaffoldFree;
                stockpile.Deposit(wood, 1);
            }
            b.CarriedUnits = Math.Max(0, b.CarriedUnits - 1);
        }
        else
        {
            if (current.IsSolid && current.Material == wood && !current.IsArchitectural && (b.ReturnUnits == 0 || b.ReturnMaterial == wood) && world.SetVoxel(x, y, z, Voxel.Air))
            {
                b.ReturnMaterial = wood;
                b.ReturnIsScaffold = true;
                b.ReturnUnits++;
                if (modifiedCount < modified.Length) modified[modifiedCount] = new BlueprintBuildStep(x, y, z, wood, BlueprintBuildAction.ClearToAir);
                modifiedCount++;
            }
            _scaffoldState[cell] = ScaffoldFree;
            ReleaseEmptyPlans();
        }

        b.NextClaim++;
        b.ActivityTick = tick;
        if (b.NextClaim >= b.ClaimCount)
        {
            FinishTrip(b, tick, stockpile);
        }
    }

    private void ReturnUnusedScaffoldClaims(Builder b, ConstructionMaterialStockpile stockpile)
    {
        for (int c = b.NextClaim; c < b.ClaimCount; c++)
        {
            int cell = b.Claims[c];
            if (_scaffoldState[cell] == ScaffoldBuildClaimed)
            {
                stockpile.Deposit(CellMaterial(cell), 1);
                _scaffoldState[cell] = ScaffoldPlanned;
            }
            else if (_scaffoldState[cell] == ScaffoldStripClaimed)
            {
                _scaffoldState[cell] = ScaffoldPlaced;
            }
        }
    }

    /// <summary>A plan of a complete site with no cells left is free for a new site.</summary>
    private void ReleaseEmptyPlans()
    {
        for (int p = 0; p < _planSite.Length; p++)
        {
            if (_planSite[p] == null || !_planSite[p]!.IsComplete) continue;
            bool empty = true;
            for (int i = 0; i < MaxScaffoldCells && empty; i++)
            {
                if (_scaffoldState[i] != ScaffoldFree && _scaffoldPlan[i] == p) empty = false;
            }
            if (empty) _planSite[p] = null;
        }
    }

    // ---------------------------------------------------------------- quarry supply loop

    /// <summary>
    /// Makes the builder a quarrier for the material that the stockpile lacks, if the open demand is more than the
    /// stock and the blocks that are on the way. Returns true if the builder walks to a source.
    /// </summary>
    private bool TryBeginQuarry(Builder b, ulong tick, VoxelWorld world, ColonyConstructionLedger ledger, ConstructionMaterialStockpile stockpile)
    {
        MaterialId material = _missingMaterialThisRound != MaterialId.None ? _missingMaterialThisRound : MissingMaterial;
        if (material == MaterialId.None || !Settings.QuarryEnabled || stockpile.IsUnlimited) return false;

        if (material == _noSourceMaterial && tick < _noSourceUntilTick)
        {
            NoteReason(BuildWaitReason.NoSourceInRange, material);
            return false;
        }

        NoteReason(BuildWaitReason.MissingMaterial, material);
        if (CountOpenDemand(ledger, stockpile, material) <= 0) return false;

        // Flora and other organic materials are not quarried: a pick would cut a crop or a mushroom cap of the flora
        // engine. Such a material counts as "no source in range" at once.
        if (!IsQuarryable(material))
        {
            if (_noSourceMaterial != material) NoSourceReports++;
            _noSourceMaterial = material;
            _noSourceUntilTick = tick + (ulong)(WorkCycleTicks * Settings.NoSourceRetryWorkCycles);
            NoteReason(BuildWaitReason.NoSourceInRange, material);
            return false;
        }

        QuarrySearches++;
        if (!TryFindQuarrySource(world, ledger, stockpile.Position, material, tick, out int qx, out int qy, out int qz, out Vector3 stand))
        {
            if (_noSourceMaterial != material) NoSourceReports++;
            _noSourceMaterial = material;
            _noSourceUntilTick = tick + (ulong)(WorkCycleTicks * Settings.NoSourceRetryWorkCycles);
            NoteReason(BuildWaitReason.NoSourceInRange, material);
            return false;
        }

        if (_noSourceMaterial == material) _noSourceMaterial = MaterialId.None;
        b.Kind = CrewTripKind.Quarry;
        b.Site = null;
        b.QuarryX = qx;
        b.QuarryY = qy;
        b.QuarryZ = qz;
        b.QuarryMaterial = material;
        b.QuarryDamage = 0f;
        b.QuarryStrikes = 0;
        b.StandPosition = stand;
        b.PathFailures = 0;
        SetActivity(b, BuilderActivity.HaulingToSite, tick);
        return true;
    }

    /// <summary>
    /// Materials that a builder may take out of the world with a pick: soil, rock, ore, metal and gem, and wood (felling
    /// a tree is intended: scaffold wood comes from it). Not flora or other organic materials, fluids or gas.
    /// </summary>
    public static bool IsQuarryable(MaterialId material)
    {
        if (MaterialRegistry.IsWood(material)) return true;
        if (!MaterialRegistry.TryGetProperties(material, out var props)) return false;
        return props.Category is MaterialCategory.Soil or MaterialCategory.SedimentaryRock or MaterialCategory.MetamorphicRock
            or MaterialCategory.IgneousExtrusiveRock or MaterialCategory.IgneousIntrusiveRock or MaterialCategory.Metal
            or MaterialCategory.Ore or MaterialCategory.Gem;
    }

    /// <summary>Units of the material that the active sites (and the planned scaffolds) need, less the stock and the blocks on the way.</summary>
    private int CountOpenDemand(ColonyConstructionLedger ledger, ConstructionMaterialStockpile stockpile, MaterialId material)
    {
        int pending = 0;
        for (int s = 0; s < ledger.ActiveSiteCount; s++)
        {
            var site = ledger.GetActiveSite(s)!;
            var steps = site.Steps;
            for (int i = site.NextStepIndex; i < steps.Length; i++)
            {
                if (!site.IsStepDone(i) && site.GetClaimOwner(i) == BlueprintConstructionSite.NoClaim && steps[i].Material == material && steps[i].Action != BlueprintBuildAction.ClearToAir)
                {
                    pending++;
                }
            }
        }
        pending += CountPlannedScaffoldCells(material);

        int onTheWay = 0;
        for (int i = 0; i < _builders.Length; i++)
        {
            var other = _builders[i];
            if (other.Kind == CrewTripKind.Quarry && other.QuarryMaterial == material) onTheWay++;
            if (other.ReturnMaterial == material) onTheWay += other.ReturnUnits;
        }

        return pending - stockpile.GetUnits(material) - onTheWay;
    }

    /// <summary>
    /// Finds the exposed voxel of the material nearest to the stockpile, inside the search cube, that a builder can strike
    /// from a free work cell beside it. Refuses architectural voxels (structures and the shelter), scaffold voxels,
    /// blueprint cells of active sites and the targets of other quarriers.
    /// </summary>
    private bool TryFindQuarrySource(VoxelWorld world, ColonyConstructionLedger ledger, Vector3 center, MaterialId material, ulong tick, out int qx, out int qy, out int qz, out Vector3 stand)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);
        int r = Settings.QuarrySearchRadiusVoxels;
        long bestDistanceSq = long.MaxValue;
        qx = qy = qz = 0;
        stand = default;

        // Shells of growing Chebyshev radius around the stockpile. The search stops when the nearest cell of the next
        // shell (distance = shell radius) is not nearer than the best source found.
        for (int shell = 0; shell <= r; shell++)
        {
            if ((long)shell * shell >= bestDistanceSq) break;
            for (int dy = -shell; dy <= shell; dy++)
            {
                for (int dz = -shell; dz <= shell; dz++)
                {
                    bool fullRow = dy == -shell || dy == shell || dz == -shell || dz == shell;
                    int step = fullRow || shell == 0 ? 1 : 2 * shell; // inside the shell only the two end cells of a row
                    for (int dx = -shell; dx <= shell; dx += step)
                    {
                        long distanceSq = ((long)dx * dx) + ((long)dy * dy) + ((long)dz * dz);
                        if (distanceSq >= bestDistanceSq) continue;

                        int x = cx + dx, y = cy + dy, z = cz + dz;
                        QuarryCellsRead++;
                        Voxel v = world.GetVoxel(x, y, z);
                        if (!v.IsSolid || v.Material != material || v.IsArchitectural || v.IsPlayerBuilt) continue;
                        if (FindScaffoldCell(x, y, z) >= 0 || IsQuarryTarget(x, y, z) || IsBlueprintCell(ledger, x, y, z)) continue;
                        if (!TryResolveQuarryStand(world, x, y, z, tick, out var candidate)) continue;

                        bestDistanceSq = distanceSq;
                        qx = x;
                        qy = y;
                        qz = z;
                        stand = candidate;
                    }
                }
            }
        }

        return bestDistanceSq != long.MaxValue;
    }

    /// <summary>A work cell in a 4-neighbour column with an open face toward the voxel and the voxel in reach.</summary>
    private bool TryResolveQuarryStand(VoxelWorld world, int x, int y, int z, ulong tick, out Vector3 stand)
    {
        for (int n = 0; n < 4; n++)
        {
            int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0);
            int nz = z + (n == 2 ? 1 : n == 3 ? -1 : 0);
            // The open side, and the body and head cells of the work cell, must be air: no builder stands in water or magma.
            if (!world.GetVoxel(nx, y, nz).IsAir) continue;

            for (int footY = y - 1; footY >= y - Settings.ReachAboveFeetVoxels - 1; footY--)
            {
                if (!world.GetVoxel(nx, footY, nz).IsSolid || !world.GetVoxel(nx, footY + 1, nz).IsAir || !world.GetVoxel(nx, footY + 2, nz).IsAir) continue;
                var candidate = new Vector3(nx + 0.5f, footY + 1.0f, nz + 0.5f);
                if (IsBlockedStand(candidate, tick)) break;
                stand = candidate;
                return true;
            }
        }

        stand = default;
        return false;
    }

    private bool IsQuarryTarget(int x, int y, int z)
    {
        for (int i = 0; i < _builders.Length; i++)
        {
            var b = _builders[i];
            if (b.Kind == CrewTripKind.Quarry && b.QuarryX == x && b.QuarryY == y && b.QuarryZ == z) return true;
        }
        return false;
    }

    private static bool IsBlueprintCell(ColonyConstructionLedger ledger, int x, int y, int z)
    {
        for (int s = 0; s < ledger.ActiveSiteCount; s++)
        {
            var site = ledger.GetActiveSite(s)!;
            if (x < site.OriginX - 1 || x > site.OriginX + site.Layout.DimX || z < site.OriginZ - 1 || z > site.OriginZ + site.Layout.DimZ) continue;
            var steps = site.Steps;
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i].X == x && steps[i].Y == y && steps[i].Z == z) return true;
            }
        }
        return false;
    }

    /// <summary>One pick strike for each work cycle, through the same striker path as the Hero. The block goes to the stockpile.</summary>
    private void StepQuarrying(Builder b, ulong tick, VoxelWorld world, Span<BlueprintBuildStep> modified, ref int modifiedCount)
    {
        Ground(b, world);
        FaceToward(b, new Vector3(b.QuarryX + 0.5f, b.Position.Y, b.QuarryZ + 0.5f));
        b.ArmSwing = WorkSwing(tick);
        if (tick - b.ActivityTick < (ulong)WorkCycleTicks) return;
        b.ActivityTick = tick;

        Voxel target = world.GetVoxel(b.QuarryX, b.QuarryY, b.QuarryZ);
        if (!target.IsSolid || target.Material != b.QuarryMaterial || target.IsArchitectural || target.IsPlayerBuilt)
        {
            ClearTrip(b, tick); // another event took the voxel: look again at the stockpile
            return;
        }

        var pick = StrikerGeometry.CreatePickaxe();
        var props = MaterialRegistry.GetProperties(b.QuarryMaterial);
        float macroWorkScale = UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in pick, in props);
        bool excavated = world.MineVoxelWithStriker(b.QuarryX, b.QuarryY, b.QuarryZ, in pick, out MaterialId mined, out VoxelExcavationOutcome outcome, b.QuarryDamage, macroWorkScale: macroWorkScale);
        b.QuarryStrikes++;

        if (excavated)
        {
            if (modifiedCount < modified.Length) modified[modifiedCount] = new BlueprintBuildStep(b.QuarryX, b.QuarryY, b.QuarryZ, mined, BlueprintBuildAction.ClearToAir);
            modifiedCount++;
            UnitsQuarried++;
            EnqueueStrikeRemoval(new StrikeRemovalEvent(b.QuarryX, b.QuarryY, b.QuarryZ, mined, tick));
            ClearTrip(b, tick);
            b.ReturnMaterial = mined;
            b.ReturnUnits = 1;
            return;
        }

        b.QuarryDamage += outcome.DamageDealt;

        // Give up after a multiple (slider) of the strikes that the material needs: the pick cannot break it. The
        // material then counts as "no source in range" until the retry time, as when a search finds nothing.
        float expectedStrikes = UniversalKineticStrikerEngine.CalculateMacroVoxelStrikeCount(in props);
        if (b.QuarryStrikes >= MathF.Ceiling(expectedStrikes * Settings.QuarryGiveUpFactor))
        {
            MaterialId material = b.QuarryMaterial;
            BlockStand(b.StandPosition, tick);
            ClearTrip(b, tick);
            if (_noSourceMaterial != material) NoSourceReports++;
            _noSourceMaterial = material;
            _noSourceUntilTick = tick + (ulong)(WorkCycleTicks * Settings.NoSourceRetryWorkCycles);
            NoteReason(BuildWaitReason.NoSourceInRange, material);
        }
    }
}

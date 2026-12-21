using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Refined architectural and structural outputs produced by minimal workstations.
/// </summary>
public enum RefinedMaterialKind : byte
{
    None = 0,
    ThinBrickWall = 1,
    StoneSlab = 2,
    BentMetalBracket = 3,
    MetalPipe = 4,
    KilnFiredTile = 5,
    PlanedTimberBeam = 6,
    RunedAlloyFrame = 7,
    ArcaneConduitPipe = 8
}

/// <summary>
/// Minimal physical workstation classes for refining raw materials into calibrated structural components.
/// </summary>
public enum MinimalWorkstationKind : byte
{
    None = 0,
    Furnace = 1,
    GrinderWorkbench = 2
}

/// <summary>
/// Execution lifecycle state of a minimal workstation slot.
/// </summary>
public enum MinimalWorkstationState : byte
{
    Idle = 0,
    Processing = 1,
    ReadyToRetrieve = 2
}

/// <summary>
/// Calibrated physical dimensions (in millimeters and cubic centimeters) of a refined structural component.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct StructuralDimensionsMm
{
    public int WidthMm { get; init; }
    public int HeightMm { get; init; }
    public int ThicknessMm { get; init; }
    public int WallThicknessMm { get; init; }
    public int VolumeCm3 { get; init; }

    public StructuralDimensionsMm(int widthMm, int heightMm, int thicknessMm, int wallThicknessMm, int volumeCm3)
    {
        WidthMm = widthMm;
        HeightMm = heightMm;
        ThicknessMm = thicknessMm;
        WallThicknessMm = wallThicknessMm;
        VolumeCm3 = volumeCm3;
    }
}

/// <summary>
/// Authoritative unmanaged specification of a raw-to-refined recipe.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RefinedRecipeSpec
{
    public byte RecipeId { get; init; }
    public RefinedMaterialKind OutputKind { get; init; }
    public MinimalWorkstationKind RequiredStation { get; init; }
    public byte RequiresMasterUnlock { get; init; }
    public byte RequiredMasterProfession { get; init; }
    private readonly byte _pad0;
    public MaterialId InputMaterial { get; init; }
    public int InputUnits { get; init; }
    public int OutputUnits { get; init; }
    public int ProcessTicks60Hz { get; init; }
    public float MinTemperatureK { get; init; }
    public StructuralDimensionsMm Dimensions { get; init; }

    public RefinedRecipeSpec(
        byte recipeId,
        RefinedMaterialKind outputKind,
        MinimalWorkstationKind requiredStation,
        MaterialId inputMaterial,
        int inputUnits,
        int outputUnits,
        int processTicks60Hz,
        float minTemperatureK,
        byte requiresMasterUnlock,
        byte requiredMasterProfession,
        StructuralDimensionsMm dimensions)
    {
        RecipeId = recipeId;
        OutputKind = outputKind;
        RequiredStation = requiredStation;
        RequiresMasterUnlock = requiresMasterUnlock;
        RequiredMasterProfession = requiredMasterProfession;
        _pad0 = 0;
        InputMaterial = inputMaterial;
        InputUnits = inputUnits;
        OutputUnits = outputUnits;
        ProcessTicks60Hz = processTicks60Hz;
        MinTemperatureK = minTemperatureK;
        Dimensions = dimensions;
    }
}

/// <summary>
/// Unmanaged runtime state of one minimal workstation slot in the 60 Hz simulation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MinimalWorkstationSlot
{
    public int StationId;
    public MinimalWorkstationKind Kind;
    public byte SelectedRecipeId;
    public MinimalWorkstationState State;
    private byte _pad0;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public int LinkedPhysicalWorkstationIndex;
    public MaterialId InsertedMaterial;
    public RefinedMaterialKind OutputKind;
    private byte _pad1;
    public int InsertedCount;
    public int RemainingTicks;
    public int OutputCount;
    public StructuralDimensionsMm OutputDimensions;
}

/// <summary>
/// Static zero-allocation catalog of all standard and master-unlocked refined material recipes.
/// </summary>
public static class RefinedRecipeCatalog
{
    private static readonly RefinedRecipeSpec[] Recipes =
    {
        new(
            recipeId: 1,
            outputKind: RefinedMaterialKind.ThinBrickWall,
            requiredStation: MinimalWorkstationKind.Furnace,
            inputMaterial: MaterialId.SoilClay,
            inputUnits: 2,
            outputUnits: 4,
            processTicks60Hz: 180,
            minTemperatureK: 1173.15f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 4, // Potter
            dimensions: new StructuralDimensionsMm(240, 120, 60, 60, 1728)),
        new(
            recipeId: 2,
            outputKind: RefinedMaterialKind.StoneSlab,
            requiredStation: MinimalWorkstationKind.GrinderWorkbench,
            inputMaterial: MaterialId.RockGranite,
            inputUnits: 1,
            outputUnits: 2,
            processTicks60Hz: 120,
            minTemperatureK: 293.15f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 3, // Mason
            dimensions: new StructuralDimensionsMm(500, 500, 80, 80, 20000)),
        new(
            recipeId: 3,
            outputKind: RefinedMaterialKind.BentMetalBracket,
            requiredStation: MinimalWorkstationKind.GrinderWorkbench,
            inputMaterial: MaterialId.MetalIron,
            inputUnits: 1,
            outputUnits: 4,
            processTicks60Hz: 150,
            minTemperatureK: 293.15f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 2, // Smith
            dimensions: new StructuralDimensionsMm(150, 150, 12, 12, 270)),
        new(
            recipeId: 4,
            outputKind: RefinedMaterialKind.MetalPipe,
            requiredStation: MinimalWorkstationKind.Furnace,
            inputMaterial: MaterialId.MetalCopper,
            inputUnits: 1,
            outputUnits: 2,
            processTicks60Hz: 240,
            minTemperatureK: 1358.15f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 2, // Smith
            dimensions: new StructuralDimensionsMm(60, 1000, 60, 4, 704)),
        new(
            recipeId: 5,
            outputKind: RefinedMaterialKind.KilnFiredTile,
            requiredStation: MinimalWorkstationKind.Furnace,
            inputMaterial: MaterialId.SoilClay,
            inputUnits: 3,
            outputUnits: 6,
            processTicks60Hz: 210,
            minTemperatureK: 1250.0f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 4, // Potter
            dimensions: new StructuralDimensionsMm(300, 300, 20, 20, 1800)),
        new(
            recipeId: 6,
            outputKind: RefinedMaterialKind.PlanedTimberBeam,
            requiredStation: MinimalWorkstationKind.GrinderWorkbench,
            inputMaterial: MaterialId.WoodOak,
            inputUnits: 1,
            outputUnits: 2,
            processTicks60Hz: 120,
            minTemperatureK: 293.15f,
            requiresMasterUnlock: 0,
            requiredMasterProfession: 1, // Craftsman
            dimensions: new StructuralDimensionsMm(120, 1000, 120, 120, 14400)),
        new(
            recipeId: 7,
            outputKind: RefinedMaterialKind.RunedAlloyFrame,
            requiredStation: MinimalWorkstationKind.Furnace,
            inputMaterial: MaterialId.MetalSteel,
            inputUnits: 2,
            outputUnits: 1,
            processTicks60Hz: 360,
            minTemperatureK: 1550.0f,
            requiresMasterUnlock: 1,
            requiredMasterProfession: 2, // Smith
            dimensions: new StructuralDimensionsMm(400, 400, 40, 25, 2800)),
        new(
            recipeId: 8,
            outputKind: RefinedMaterialKind.ArcaneConduitPipe,
            requiredStation: MinimalWorkstationKind.GrinderWorkbench,
            inputMaterial: MaterialId.MetalBronze,
            inputUnits: 2,
            outputUnits: 2,
            processTicks60Hz: 300,
            minTemperatureK: 293.15f,
            requiresMasterUnlock: 1,
            requiredMasterProfession: 5, // Mage
            dimensions: new StructuralDimensionsMm(80, 1000, 80, 6, 1395))
    };

    public static ReadOnlySpan<RefinedRecipeSpec> All => Recipes;

    public static ReadOnlySpan<RefinedRecipeSpec> GetRecipes() => Recipes;

    public static bool TryGetRecipe(byte recipeId, out RefinedRecipeSpec recipe)
    {
        for (int i = 0; i < Recipes.Length; i++)
        {
            if (Recipes[i].RecipeId == recipeId)
            {
                recipe = Recipes[i];
                return true;
            }
        }
        recipe = default;
        return false;
    }

    public static bool TryGetRecipeByOutput(RefinedMaterialKind kind, out RefinedRecipeSpec recipe)
    {
        for (int i = 0; i < Recipes.Length; i++)
        {
            if (Recipes[i].OutputKind == kind)
            {
                recipe = Recipes[i];
                return true;
            }
        }
        recipe = default;
        return false;
    }
}

/// <summary>
/// Deterministic 60 Hz fixed-capacity (64 slots) refining workstation engine with 0-byte steady-state GC allocation.
/// </summary>
public sealed class RefinedWorkstationEngine
{
    public const int MaxSlots = 64;

    private readonly MinimalWorkstationSlot[] _slots = new MinimalWorkstationSlot[MaxSlots];
    private int _slotCount;

    public int SlotCount => _slotCount;

    public ReadOnlySpan<MinimalWorkstationSlot> Slots => _slots.AsSpan(0, _slotCount);

    public bool TryGetSlot(int stationId, out MinimalWorkstationSlot slot)
    {
        int idx = FindSlotIndex(stationId);
        if (idx < 0)
        {
            slot = default;
            return false;
        }
        slot = _slots[idx];
        return true;
    }

    public int RegisterWorkstation(MinimalWorkstationKind kind, int vx, int vy, int vz, int physicalIndex = -1)
    {
        if (kind == MinimalWorkstationKind.None)
            return -1;

        for (int i = 0; i < _slotCount; i++)
        {
            if (_slots[i].Kind == kind &&
                _slots[i].VoxelX == vx &&
                _slots[i].VoxelY == vy &&
                _slots[i].VoxelZ == vz)
            {
                _slots[i].LinkedPhysicalWorkstationIndex = physicalIndex;
                return _slots[i].StationId;
            }
        }

        if (_slotCount >= MaxSlots)
            return -1;

        int stationId = _slotCount + 1;
        _slots[_slotCount++] = new MinimalWorkstationSlot
        {
            StationId = stationId,
            Kind = kind,
            VoxelX = vx,
            VoxelY = vy,
            VoxelZ = vz,
            LinkedPhysicalWorkstationIndex = physicalIndex,
            SelectedRecipeId = 0,
            State = MinimalWorkstationState.Idle,
            InsertedMaterial = MaterialId.None,
            InsertedCount = 0,
            RemainingTicks = 0,
            OutputKind = RefinedMaterialKind.None,
            OutputCount = 0,
            OutputDimensions = default
        };
        return stationId;
    }

    public bool TrySelectOutput(int stationId, byte recipeId, ulong unlockedMasterRecipeMask)
    {
        int idx = FindSlotIndex(stationId);
        if (idx < 0)
            return false;

        ref var slot = ref _slots[idx];
        if (slot.State != MinimalWorkstationState.Idle)
            return false;

        if (!RefinedRecipeCatalog.TryGetRecipe(recipeId, out var recipe))
            return false;

        if (recipe.RequiredStation != slot.Kind)
            return false;

        if (recipe.RequiresMasterUnlock != 0 && (unlockedMasterRecipeMask & (1UL << recipeId)) == 0)
            return false;

        slot.SelectedRecipeId = recipeId;
        return true;
    }

    public bool TryInsertRawInput(int stationId, MaterialId rawMaterial, int units)
    {
        int idx = FindSlotIndex(stationId);
        if (idx < 0)
            return false;

        ref var slot = ref _slots[idx];
        if (slot.State != MinimalWorkstationState.Idle || slot.SelectedRecipeId == 0)
            return false;

        if (!RefinedRecipeCatalog.TryGetRecipe(slot.SelectedRecipeId, out var recipe))
            return false;

        if (rawMaterial != recipe.InputMaterial || units < recipe.InputUnits || recipe.InputUnits <= 0)
            return false;

        int batches = units / recipe.InputUnits;
        if (batches <= 0)
            return false;

        slot.State = MinimalWorkstationState.Processing;
        slot.InsertedMaterial = rawMaterial;
        slot.InsertedCount = units;
        slot.OutputKind = recipe.OutputKind;
        slot.OutputCount = batches * recipe.OutputUnits;
        slot.OutputDimensions = recipe.Dimensions;
        slot.RemainingTicks = Math.Max(1, batches * recipe.ProcessTicks60Hz);
        return true;
    }

    public bool TryRetrieveRefinedOutput(int stationId, out RefinedMaterialKind outputKind, out int units, out StructuralDimensionsMm dims)
    {
        int idx = FindSlotIndex(stationId);
        if (idx < 0)
        {
            outputKind = RefinedMaterialKind.None;
            units = 0;
            dims = default;
            return false;
        }

        ref var slot = ref _slots[idx];
        if (slot.State != MinimalWorkstationState.ReadyToRetrieve)
        {
            outputKind = RefinedMaterialKind.None;
            units = 0;
            dims = default;
            return false;
        }

        outputKind = slot.OutputKind;
        units = slot.OutputCount;
        dims = slot.OutputDimensions;

        slot.State = MinimalWorkstationState.Idle;
        slot.InsertedMaterial = MaterialId.None;
        slot.InsertedCount = 0;
        slot.RemainingTicks = 0;
        slot.OutputKind = RefinedMaterialKind.None;
        slot.OutputCount = 0;
        slot.OutputDimensions = default;
        return true;
    }

    public void Step60Hz(ulong microTickIndex, InWorldWorkstationManager? physicalStations = null)
    {
        _ = microTickIndex;
        ReadOnlySpan<PhysicalWorkstationRecord> activePhysical = physicalStations != null
            ? physicalStations.ActiveStations
            : ReadOnlySpan<PhysicalWorkstationRecord>.Empty;

        for (int i = 0; i < _slotCount; i++)
        {
            ref var slot = ref _slots[i];
            if (slot.State != MinimalWorkstationState.Processing)
                continue;

            int tickProgress = 1;
            int physIdx = slot.LinkedPhysicalWorkstationIndex;
            if ((uint)physIdx < (uint)activePhysical.Length)
            {
                ref readonly var phys = ref activePhysical[physIdx];
                if (slot.Kind == MinimalWorkstationKind.Furnace &&
                    phys.StationType == WorkstationType.ForgeHearth &&
                    phys.OperatingTemperatureK >= 900.0f)
                {
                    tickProgress = 2;
                }
                else if (slot.Kind == MinimalWorkstationKind.GrinderWorkbench &&
                         phys.StationType == WorkstationType.Grindstone &&
                         phys.RotationSpeedRpm >= 30.0f)
                {
                    tickProgress = 2;
                }
            }

            slot.RemainingTicks = Math.Max(0, slot.RemainingTicks - tickProgress);
            if (slot.RemainingTicks == 0)
            {
                slot.State = MinimalWorkstationState.ReadyToRetrieve;
            }
        }
    }

    private int FindSlotIndex(int stationId)
    {
        for (int i = 0; i < _slotCount; i++)
        {
            if (_slots[i].StationId == stationId)
                return i;
        }
        return -1;
    }
}

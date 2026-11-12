using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Bitflags classifying functional simulation capabilities of an item archetype.
/// </summary>
[Flags]
public enum SimItemClassification : uint
{
    None = 0,
    Tool = 1 << 0,
    WeaponEdged = 1 << 1,
    WeaponBlunt = 1 << 2,
    BallisticMissile = 1 << 3,
    EngineeringMechanism = 1 << 4,
    RunicProsthetic = 1 << 5,
    AlchemicalConsumable = 1 << 6,
    LightingUtility = 1 << 7,
    OrganicGib = 1 << 8,
    CropOrFood = 1 << 9,
    SolidVoxelBlock = 1 << 10,
    WearableContainer = 1 << 11
}

/// <summary>
/// Immutable unmanaged definition of a simulated item archetype in Chimera.Core.
/// Pure C# data layout without Godot dependencies.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SimItemArchetypeDefinition : IEquatable<SimItemArchetypeDefinition>
{
    public SimItemArchetypeId ArchetypeId { get; }
    public MaterialId DefaultMaterial { get; }
    public float BaseMassKg { get; }
    public float BaseSharpnessRatio { get; }
    public float BaseContactAreaMm2 { get; }
    public float YieldStressKpa { get; }
    public SimItemClassification Classification { get; }

    public SimItemArchetypeDefinition(
        SimItemArchetypeId archetypeId,
        MaterialId defaultMaterial,
        float baseMassKg,
        float baseSharpnessRatio,
        float baseContactAreaMm2,
        float yieldStressKpa,
        SimItemClassification classification)
    {
        ArchetypeId = archetypeId;
        DefaultMaterial = defaultMaterial;
        BaseMassKg = baseMassKg;
        BaseSharpnessRatio = baseSharpnessRatio;
        BaseContactAreaMm2 = baseContactAreaMm2;
        YieldStressKpa = yieldStressKpa;
        Classification = classification;
    }

    public bool Equals(SimItemArchetypeDefinition other) => ArchetypeId == other.ArchetypeId;
    public override bool Equals(object? obj) => obj is SimItemArchetypeDefinition other && Equals(other);
    public override int GetHashCode() => (int)ArchetypeId;
}

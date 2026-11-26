using System;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Bitflags classifying unmanaged runtime interaction capabilities of physical items in Project Chimera.
/// Purges string matching and hardcoded hotbar slot branching from presentation and controller loops.
/// Follows Law I (Model-View isolation) and Law V (Zero hardcoding).
/// </summary>
[Flags]
public enum SimItemCapabilityFlags : uint
{
    None = 0,
    StrikingTool = 1 << 0,
    VoxelPlacer = 1 << 1,
    ConsumableIngest = 1 << 2,
    WearableApparel = 1 << 3,
    RespiratoryApparatus = 1 << 4,
    FluidContainer = 1 << 5,
    RunicTransducer = 1 << 6,
    ArcaneFocus = 1 << 7,
    WeaponEdged = 1 << 8,
    WeaponBlunt = 1 << 9,
    BallisticMissile = 1 << 10
}

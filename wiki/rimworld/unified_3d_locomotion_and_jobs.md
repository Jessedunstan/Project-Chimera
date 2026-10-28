---
title: "RimWorld Unified 3D Locomotion & Voxel Job Driver"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-28"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/simulation/voxels_and_kinematics.md"
---

# Unified 3D Locomotion & Voxel Job Driver

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > 3D Locomotion & Jobs

---

## 1. Unified Creature Presentation & Navigation

To guarantee cross-system compatibility between Rain World creatures and RimWorld humanoids in the 3D voxel sandbox:
- **Shared Pathfinding Bridge:** Both species use [`ZeroAllocPathfinderSteering`](../../src/Chimera.Core/Navigation/ZeroAllocPathfinderSteering.cs) connecting directly to [`VoxelPathfinder`](../../src/Chimera.Core/Navigation/VoxelPathfinder.cs).
- **Physical Capacity Coupling:** Move speed is directly modulated in real-time by bodily health:
  $$\text{Speed}_{\text{mps}} = 4.60 \times \text{Capacity}_{\text{Moving}}$$
  Paralysis (e.g. spine destroyed or both legs severed) reduces speed to $0.0\text{ m/s}$, immediately halting steering.
- **Auto-Step-Up:** Both humanoids and beasts auto-step up 1-block voxel stairs if head clearance is open.

```mermaid
flowchart TD
    Health["PawnHealthSet\n(Legs, Spine, Consciousness)"] --> MovingCap["Moving Capacity [0, 1]"]
    MovingCap --> MoveSpeed["Locomotion Speed (m/s)"]
    MoveSpeed --> LocomotionEngine["UnifiedHumanoidLocomotionEngine\n(60Hz Micro-Tick)"]
    Steering["ZeroAllocPathfinderSteering"] --> LocomotionEngine
    VoxelTerrain["VoxelWorld (3D Voxel Chunks)"] --> LocomotionEngine
    LocomotionEngine --> SweptPhysics["Swept 1-Block Auto-Step-Up & Position"]
    LocomotionEngine --> LimbSwing["Procedural Limb Swing Angles (sin(progress))"]
    LimbSwing --> Presentation["DoubleBufferedSnapshot -> Godot Voxel Rig"]
```

---

## 2. 3D Voxel Job Driver (`PawnJobDriver3D.cs`)

RimWorld psychological needs directly command physical 3D actions in the voxel world:

| Urgency / Trigger | High-Priority Job | Destination Voxel | Action upon Arrival |
|---|---|---|---|
| `IsInMentalBreak == true` | `ExecuteBreakDirective` | Dynamic Target Entity / Structure | Attacks target (Berserk), ignites wood (Fire-spree), or collapses (Catatonia). |
| `FoodSaturation < 0.30` | `SeekFood` | Food pantry, hearth, or berry bush | Ingests meal ($+0.85$ saturation); returns to Idle. |
| `RestEnergy < 0.28` | `SeekBed` | Nearest claimed bed or shelter den | Enters sleep; restores energy to $1.0$. |
| `JoyLevel < 0.35` | `SeekRecreation` | Tavern table, campfire, shrine | Gains joy ($+0.40$); dampens tolerance. |
| All needs fulfilled | `Idle` | Colony territory boundary | Wanders or performs assigned crafting. |

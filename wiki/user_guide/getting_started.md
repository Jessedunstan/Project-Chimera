---
title: "Player & Playtester Getting Started Guide"
category: "user_guide"
status: "stable"
last_updated: "2026-10-28"
owner_role: "reference-coordinator"
source_files:
  - "run_game.bat"
  - "run_game.ps1"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs"
depends_on:
  - "wiki/README.md"
  - "wiki/presentation/godot_voxel_rendering.md"
---

# Player & Playtester Getting Started Guide

[Wiki Home](../README.md) > User Guide > Getting Started

---

## 1. Quick Play Launch (No Setup Required)

Project Chimera includes portable run scripts configured with the local .NET 8 SDK and Godot 4.7.2 Mono engine.

To launch the live interactive game window immediately:

- **Windows Explorer:** Double-click [`run_game.bat`](../../run_game.bat) in the project root directory.
- **PowerShell:** Run `./run_game.ps1`.

The launcher will verify and build the C# solution, mount the Godot presentation viewport, generate the 3D voxel terrain, and spawn active simulation creatures.

---

## 2. Interactive Camera Controls & View Modes

Project Chimera provides two distinct operational perspectives tailored for strategy and action. Toggle between them anytime using **`[Tab]`** or **`[H]`**.

### Mode A: Dwarf Fortress Commander RTS Mode (Default)
A high-altitude tactical camera designed for world inspection, structural engineering, and ecological oversight:
- **`[W]` `[A]` `[S]` `[D]`**: Planar camera pan across the voxel landscape.
- **`[Q]` / `[E]`**: Lower or raise camera elevation vertically.
- **`[Mouse Wheel]`**: Zoom in and out smoothly between 5m and 160m.
- **`[Right-Click Drag]`** or **`[Middle-Click Drag]`**: Orbit perspective 360° around the ground focus point.

### Mode B: Hero Mode (1st Person & 3rd Person)
Locks perspective to the playable hero avatar with deterministic swept AABB physics:
- **`[Mouse Freelook]`**: Aim and look in 3D.
- **`[W]` `[A]` `[S]` `[D]`**: Avatar movement with automatic 1-block step-up over voxel slopes.
- **`[Space]`**: Jump.
- **`[Tab]`**: Cycles between Commander Orbit -> Hero 3rd Person -> Hero 1st Person.
- **`[Esc]`**: Releases captured mouse cursor to interact with system windows.

---

## 3. Destructible Voxel Terrain Interaction

Terrain in Project Chimera is 100% destructible and utilizes continuous 3D Amanatides & Woo Fast DDA raycasting:
- **`[Left Mouse Click]`**: Mine/destroy the targeted voxel block up to 12 meters away. The terrain immediately re-meshes via greedy quad meshing with zero lag.
- **`[Right Mouse Click]` (in Hero Mode)**: Place a solid limestone block in the adjacent air face.

---

## 4. Understanding the Ecological Simulation & Creatures

When the world boots, you will observe 4 autonomous realized creatures on the surface terrain:
- **Apex Predator (Red Capsule):** Aggressive carnivore that actively tracks, hunts, and pursues prey across 3D terrain when hunger rises above 40%.
- **Primary Consumers / Prey (Green & Cyan Capsules):** Agile herbivores that forage calmly until a predator enters their perception radius, triggering dynamic evasive fleeing.
- **Secondary Consumer / Scavenger (Yellow Capsule):** Opportunistic scavenger balancing caution and feeding.

All creatures utilize the pure C# `VoxelPathfinder` to calculate multi-point paths around walls, navigate terrain obstacles, and step up 1-block inclines.

---

## 5. Surviving the Rain World Hazard Cycle

The simulation runs a parameterized environmental cycle tracking barometric pressure and diluvian downpour risk:

```mermaid
stateDiagram-v2
    [*] --> Calm: Cycle Start
    Calm --> PrecycleTremor: Earth-Tremor Warning (Audio Rumble + Amber Banner)
    PrecycleTremor --> WaterAccumulation: Surface Flooding (Orange Countdown)
    WaterAccumulation --> LethalDownpour: Catastrophic Crush (>15,000 N, Red Alert)
    LethalDownpour --> ShelterHibernation: Safe in Stone Vault Alpha (Vault Sealed)
    ShelterHibernation --> Calm: Reset Cycle
```

### Hazard Alert Indicators:
1. **Calm:** Creatures hunt and forage. The stone shelter vault door displays a welcoming green emissive glow.
2. **Precycle Tremors:** Low-frequency earth-tremor audio rumbles shake the ground and an **Amber Tactical Banner** warns:  
   `⚠ TACTICAL WARNING: PRECYCLE EARTH-TREMOR DETECTED — SEEK SHELTER IMMEDIATELY`.  
   Creatures will break off hunting/foraging and flee toward the surface stone shelter vault.
3. **Water Accumulation:** An **Orange Alert Banner** counts down remaining seconds until shelter door lockout.
4. **Lethal Downpour:** A **Crimson Emergency Banner** alerts:  
   `☠ DELUGE EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH) — VAULT LOCKED`.  
   The shelter door seals shut with glowing red lights. Unshielded entities outside suffer lethal hydraulic crush damage!

---

## 6. Real-Time HUD Status Overlay

The top-left tactical HUD displays continuous simulation telemetry:
- **FPS & Camera Mode:** Current framerate and active view controller.
- **Greedy Mesh Count:** Real-time quad and triangle count rendered on the GPU.
- **Hazard Phase & Crush Force:** Current cycle phase, downpour kinetic force in Newtons ($N$), and seconds to lethal onset.
- **Stone Vault Alpha Status:** Door lock state and occupancy count (`X / 4`).
- **Creature Telemetry:** Dynamic internal behavior state (`Hunting`, `Fleeing`, `ShelterSeeking`, `InShelter`) per entity.

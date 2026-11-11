# Scenario 07: 3D Subterranean Fog of War, Top-Down 2D HUD Minimap & Anti-Cheat Occlusion

## Overview
A dedicated 3D Proving Ground for pure C# 3D Subterranean Fog of War, real procedural seed terrain (Seed: `1337UL`), autonomous colony scouts, live top-down 2D HUD Minimap, line-of-sight (LOS) raycasting with solid rock occlusion, anti-cheat Z-slice cutaway pitch-black stone (`#08080A`), and multi-benefit greedy mesh culling that skips 100% undiscovered subterranean chunks to eliminate GPU memory overhead.

## Core Systems & Innovations

### 1. 100% Authentic Procedural Seed Terrain & Caverns (Seed: 1337UL)
- Completely eliminates hardcoded flat floors and box mountain rooms.
- Generates natural rolling topography, granite, limestone, and basalt rock strata via `GeologicalStratigraphyGenerator`.
- Carves genuine Dwarf Fortress 3-tier subterranean cavern networks via `DfCavernStratigraphyGenerator` and `CavernRegionCarver`.
- Safe grounded surface spawn resolved via `SpawnPointResolver.FindSafeSurfaceSpawn` with solid footing and 2-block open-air headroom (Law IV & Law V compliant).

### 2. Natural First-Person Vision & Dual-Mode Camera [V]
- **Hero First-Person Mode:** Avatar has natural, unobstructed eye sight. In-world shader darkening is disabled (`u_fog_enabled = false`), eliminating dark block artifacts in front of the avatar.
- **Commander Orbit Mode [V]:** Camera lifts into strategic colony overview. Lowering Z-slice plane [Q/E] exposes anti-cheat cutaway stone (`#08080A`) for undiscovered subterranean chambers and rock, preventing players from peeking at hidden ores before digging.

### 3. Friendly Autonomous Colony NPC Scouts ("Bron", "Thrain", "Vond")
- 3 friendly colony scouts equipped with `HumanoidVoxelRigNode` articulated rigs and billboard nameplates.
- Autonomous wander locomotion across surface topography and cavern entrances.
- Each scout functions as an active mobile exploration probe (12m radius) whose line-of-sight updates the shared colony discovery mask in real time.

### 4. Top-Down 2D HUD Minimap Card
- Top-right corner 200x200 HUD panel displaying:
  - **Unexplored Columns:** Solid black shroud (`#05070A`).
  - **Explored Columns:** Muted, desaturated topographical elevation tint (cloudy day memory).
  - **Active Line of Sight:** Vibrant illuminated surface colors around Hero and Scouts.
  - **Dynamic Overlay:** Active vision radar rings (12m–14m), Hero heading chevron, Scout pins (S1, S2, S3), and placed Torches (amber diamonds).
  - Real-time coordinates and scout status telemetry.

### 5. Multi-Benefit Synergy: Zero-VRAM Greedy Mesher Cull
- `VoxelWorld.RemeshDirty(_mesher, chunkMeshes, _fowEngine)` filter:
  - If a chunk's discovery mask is 100% undiscovered, greedy quad generation and GPU upload are completely skipped.
  - Eliminates VRAM allocation for deep underground caverns, magma pools, and unmined mountain interiors until colonists excavate toward them.

## Controls
- **[WASD]:** Hero avatar locomotion / Commander pan
- **[V / F5]:** Toggle Camera Mode between Hero First-Person and Commander Orbit
- **[LMB]:** Mine targeted voxel block / excavate tunnel
- **[RMB]:** Place selected block from hotbar
- **[1..6]:** Select building material (Granite, Limestone, Basalt, Gold, Adamantine, Loam)
- **[F]:** Place stationary torch on targeted surface
- **[Q / E]:** Lower / raise Z-Slice cutaway plane
- **[T]:** Toggle Debug Full Reveal mode
- **[R]:** Reset terrain and clear fog of war
- **[F12]:** Capture instant proof screenshot
- **[ESC]:** Toggle mouse capture

## Launching
Run the 1-click batch launcher from repo root:
```cmd
Launch_DesignLab_Scenario_07_FogOfWar.bat
```

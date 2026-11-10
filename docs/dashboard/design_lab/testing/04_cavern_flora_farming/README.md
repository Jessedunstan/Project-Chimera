# Scenario 04: Subterranean Cavern Flora & Agriculture (DF Cavern Layer 1 Spore Forest)

## Overview
Implements **Dwarf Fortress Subterranean Agriculture & Cavern Ecology** in an isolated 3D Proving Ground.
Models the authentic Dwarf Fortress subterranean ecology featuring:
1. **Plump Helmet 4-Stage Growth Cycle:** Plump Helmets (`MaterialId.FloraPlumpHelmet`) require subterranean mud silt beds (`MudSiltDepth.MoistSilt` or `ArableSporeSoil`) to root and grow. They advance through 4 discrete developmental stages:
   - **Stage 0: Spores / Mycelium (0% - 25%):** Initial rooting web embedded within the mud silt patina.
   - **Stage 1: Fungal Sprout / Pinhead (25% - 50%):** Emerging tender purple button.
   - **Stage 2: Stalk & Immature Cap (50% - 90%):** Fleshy pale stem with developing helmet dome.
   - **Stage 3: Mature Fruiting Body (90% - 100%):** Plump, harvestable DF staple mushroom with active bioluminescence.
2. **Mud Silt Substrate Invariant:** Crops planted on barren rock (`CleanBedrock`) completely refuse to grow or stall out. Growth rates scale with mud silt quality (`ArableSporeSoil` = 1.25x, `MoistSilt` = 1.0x, `LightDust` = 0.4x).
3. **Tower Cap Giant Mushroom Ecosystem:** Massive subterranean spore trees with pale ivory fungal wood trunks (`WoodTowerCap`) and sprawling luminescent canopies (`FloraSporeCap`) that can be tactically foraged for cap meat and tree spores.
4. **Floating Spore Particle Shaders & Shelf Fungi:** Tower Cap canopies emit drifting glowing spore dust into the cavern vault, while wall-clinging emerald shelf fungi (`FloraBioluminescentFungus`) provide natural ambient lighting.
5. **Autonomous Dwarf Harvesters & Subterranean Food Stockpile:** Two autonomous Dwarf colonists (`Urist McHarvester` [Master Farmer] and `Dorik McPlanter` [Herbalist]) actively scan the farm beds for mature Plump Helmets, walk to crops with bobbing locomotion, play tactile picking animations, carry glowing purple crops in hand, haul them to a physical food stockpile on pallets and barrels, and dynamically stack wooden crates. Dwarf labor can be toggled via `[D]` or UI.
6. **Tactile In-World Controls:** Left-click harvesting of mature mushrooms and canopy foraging; right-click planting of spores on fertile silt; interactive growth speed acceleration (1x, 5x, 25x, 50x) and 1-click batch harvesting.

## Architecture
- **Engine:** `CavernFloraSimEngine` (pure C#, 60Hz discrete micro-ticks, 0-byte steady-state GC allocation).
- **Data Structures:** `PlumpHelmetCrop`, `HarvestYield`, `CanopyYield` (unmanaged, cache-line aligned structs).
- **Substrate Coupling:** Direct integration with `MudSiltDepth` (bits 6..7 of `VoxelCustomData`).
- **3D Godot Proving Ground:** `Scenes/CavernFloraProvingGround.tscn` & `CavernFloraProvingGround.cs` in real procedural seed terrain (`seed: 1337UL`, cavern floor $Y = 10\text{m}$).
- **1-Click Launcher:** `Launch_DesignLab_Scenario_04_Flora.bat`.

## Invariant Guarantees
1. **Zero Steady-State Allocations:** GC alloc delta is strictly 0 bytes across 1,000+ continuous simulation ticks.
2. **Zero Fake Primitive Meshes:** All crops, tree trunks, and canopies exist as discrete voxels in `VoxelWorld` with authentic material IDs (`FloraPlumpHelmet`, `WoodTowerCap`, `FloraSporeCap`, `FloraBioluminescentFungus`).
3. **Deterministic Mechanics:** Identical seeds and tick counts produce identical growth stages and harvest yields.

## Pre-Built Proving Ground Layout
- **Cavern Floor ($Y = 10\text{m}$):** Vaulted underground hall extending $32\text{m} \times 32\text{m}$ with a vaulted stone ceiling at $Y = 23\text{m}$.
- **Mud Silt Agricultural Beds:** Central arable soil rows irrigated by an authentic stone water canal.
- **Stage Progression Demo:** 4 side-by-side demonstration rows showcasing Spores, Sprouts, Stalks, and Mature Plump Helmets simultaneously.
- **Giant Tower Caps:** 4 towering giant mushrooms placed at cavern corners emitting floating purple spore particles.
- **Wall Shelf Fungi:** Clinging bioluminescent clusters illuminating natural rock walls.

## Verification & Benchmarks
- **xUnit Test Suite:** 8/8 tests passing in `Chimera.Staging.CavernFlora.dll`.
- **GC Allocation:** 0 bytes per tick in inner loop.
- **Automated GPU Proof:** 4 real-time in-game screenshots captured to this dossier.

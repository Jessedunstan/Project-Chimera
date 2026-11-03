---
title: "Project Chimera — Hybrid Menu Architecture (Minecraft + Dwarf Fortress + RimWorld)"
category: "presentation"
status: "stable"
last_updated: "2026-11-03"
owner_role: "reference-coordinator"
source_files:
  - "src/Chimera.Core/Micro/AI/ArchitectDesignationOrder.cs"
  - "src/Chimera.Core/Micro/AI/PawnJobDriver3D.cs"
  - "src/Chimera.Presentation.Godot/Scripts/UI/CreativeInventoryMenu.cs"
  - "src/Chimera.Presentation.Godot/Scripts/UI/HeroInventoryMenu.cs"
  - "src/Chimera.Presentation.Godot/Scripts/UI/ArchitectMenu.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
depends_on:
  - "wiki/architecture/model_view_isolation.md"
  - "wiki/presentation/godot_voxel_rendering.md"
  - "wiki/simulation/voxels_and_kinematics.md"
---

# Project Chimera — Hybrid Menu Architecture

## 1. Overview & Design Vision

Project Chimera's user interface is a unified synthesis of three legendary sandbox simulation interfaces:
1. **Minecraft Java Core:** First-person tactile inventory, 27-slot backpack, 8-slot continuous hotbar, instant 1-click creative block placement/excavation, and searchable creative item palette.
2. **Dwarf Fortress (v50 / Steam & Classic 0.47):** Anatomical wound dolls (head, throat, torso, hands, feet), layered equipment inspection, discrete Z-level stratigraphy slicing (`Q`/`E`), and fortress construction orders.
3. **RimWorld:** Bottom Architect dock (`[Orders]`, `[Structure]`, `[Production]`, `[Zones]`, `[Security]`), continuous mood curves, need bars (Food, Rest, Joy, Mood), and mental break threshold telemetry.

```mermaid
flowchart TD
    ModeSelect["Game Mode Selector\n(MainMenu.cs / GameManager.cs)"]

    ModeSelect -->|Creative Mode| CreativeGrid["CreativeInventoryMenu.cs\n(Minecraft-style Unlimited Palette + Search + Color Swatches)"]
    ModeSelect -->|Survival Mode| HeroSheet["HeroInventoryMenu.cs\n(27-Slot Backpack + DF Wound Doll + RimWorld Needs)"]
    ModeSelect -->|Commander RTS Mode| ArchitectDock["ArchitectMenu.cs\n(DF / RimWorld Bottom Dock: Orders, Structure, Production, Zones, Security)"]
```

---

## 2. The Creative Inventory Menu (`CreativeInventoryMenu.cs`)

Accessed via `Key.E` whenever `GameManager.IsCreativeMode` is true.

### Features & Invariants:
- **Zero-Hardcoding Compliance:** The grid dynamically populates from `MaterialRegistry.AllMaterials`, querying `RawMaterialProperties` and `VoxelColorPalette.GetBaseColor` at runtime.
- **Categorized Tabs:**
  - `All`: Full material catalog with real-time text searching.
  - `Rocks`: Sedimentary, Metamorphic, Igneous Intrusive, and Igneous Extrusive rocks (Limestone, Granite, Basalt, Sandstone, Obsidian, Marble, Quartzite, etc.).
  - `Soils`: Loam, Sand, Silt, Clay, Peat, Humus, and subterranean floor silts.
  - `Metals & Ores`: Iron, Steel, Copper, Bronze, Gold, Silver, Platinum, Adamantine, Hematite, Magnetite, Malachite.
  - `Wood & Flora`: Oak Wood, Pine Wood, Bone, and subterranean Plump Helmet mushroom spores.
  - `Fluids`: Liquid Water, Solid Ice, and incandescent Liquid Magma.
- **Continuous Physics Inspection:** Hovering over any item displays live physical properties:
  - Solid Density ($\text{kg/m}^3$)
  - Compressive & Shear Yield Tensors ($\text{kPa}$)
  - Thermal Melting & Boiling Points ($\text{K}$)
  - Tip Hardness & Max Edge
- **Instant Hotbar Equipping:** Clicking any item equips it for immediate block placement.
- **Creative 1-Click Mining:** Left-clicking in Creative Mode issues `VoxelEditAction.IsInstant = true`, removing blocks on tick 0 without striker tool wear.

---

## 3. The Hero Survival Character Sheet (`HeroInventoryMenu.cs`)

Accessed via `Key.E` in `HeroFirstPerson` mode under standard survival play.

### Three-Column Layout:
1. **Left Column — Backpack & Tool Maintenance:**
   - 3x9 Survival Backpack grid (27 inventory slots).
   - 1x8 Hotbar strip synchronized with keys `1` through `8`.
   - Tool Maintenance: Whetstone hone button `[R]` (restores sharpness, abrades $0.05\%$ mass), and Anvil Reforge button `[F]` (consumes $1$ metal ingot, restores pristine mass).
2. **Center Column — Dwarf Fortress Anatomical Doll:**
   - Head & Skull (Brain, Eyes, Throat, Jaw).
   - Torso & Internal Organs (Spine, Ribs, Heart, Lungs, Stomach).
   - Appendages (Arms, Hands, Legs, Feet).
   - Colonist capacities: Consciousness $\%$, Manipulation $\%$, Movement $\%$, Blood Loss $\%$, and Pain $\%$.
3. **Right Column — RimWorld Needs & DF Skills:**
   - Continuous Need Bars: Food / Hunger ($0..100\%$), Rest / Energy ($0..100\%$), Recreation ($0..100\%$), Mood ($0..100\%$).
   - Mental Break thresholds (Minor $35\%$, Major $20\%$, Extreme $5\%$).
   - Dwarf Fortress Skills: Mining, Masonry, Blacksmithing, Agriculture, Combat.

---

## 4. The Dwarf Fortress & RimWorld Architect Dock (`ArchitectMenu.cs`)

Docked along the bottom of the screen in `CommanderOrbit` mode.

### Category Specifications:
| Category | Actions / Materials | Description |
|---|---|---|
| `[⛏ Orders]` | Mine Voxel, Clear Silt, Fell Flora, Smooth Rock, Deconstruct | Dispatches `ArchitectDesignationOrder` (`PawnJobKind.MineVoxel`, `ClearSilt`, `FellFlora`, `SmoothRock`) to `PawnJobDriver3D` for autonomous 3D colonist pathfinding and execution. |
| `[🧱 Structure]` | Limestone, Granite Bastion, Basalt Wall, Oak Timber, Marble Tile, Loam | Selects structural building blocks (`PawnJobKind.ConstructStructure`); dispatches autonomous colonist construction in Survival Commander mode or instant placement in Creative mode. |
| `[⚙ Production]` | Mason Bench, Metalsmith Forge, Smelter, Ferment Still, Crop Plot | Designates workshop crafting stations and agricultural plots. |
| `[📦 Zones]` | Ore Stockpile, Stone Stockpile, Growing Zone, Living Quarters, Refuge Bunker | Designates spatial storage, farming, and shelter zones. |
| `[🛡 Security]` | Minecart Rail, Buffer Stop, Ballista, Spike Trap, Drawbridge | Constructs defensive siege ballistics, traps, and transport networks. |

### Autonomous 3D Colonist Job Execution (`ArchitectDesignationOrder.cs` & `PawnJobDriver3D.cs`):
- **Lock-Free Order Dispatch:** Clicking voxels in `CommanderOrbit` mode with an active `[⛏ Orders]` or `[🧱 Structure]` selection enqueues an unmanaged `ArchitectDesignationOrder` into `MainWorld._pendingArchitectOrders`, which is drained into `PawnJobDriver3D`'s 64-slot zero-allocation ring buffer on the 60Hz simulation thread.
- **Adjacent Stand-Position Resolution:** `PawnJobDriver3D.TryResolveAdjacentStandPosition` evaluates 35 ordered foot offsets around target voxel $(x, y, z)$ via `VoxelPathfinder.IsValidStandPosition`, ensuring the colonist pathfinds to a walkable adjacent block and never stands inside a wall being constructed.
- **Tactile Voxel Interaction:** Upon reaching interaction range ($2.25\text{m}$), `ExecuteArchitectGoalInteraction` strikes rock with a workSpeed-scaled `StrikerGeometry.CreatePickaxe`, clears floor silt while preserving plastic strain bits `0..5`, fells flora/mushrooms with a battleaxe striker, dresses rough stone into smooth marble, or constructs solid walls via `VoxelWorld.PlaceOrSealVoxel`.

---

## 5. Z-Level Stratigraphy Slicing Engine

Dwarf Fortress stratigraphy is sliced along the continuous vertical Y-axis:
- **Instantaneous GPU Discard:** Handled directly in `voxel_terrain.gdshader` and `voxel_fluid.gdshader` where fragments at $y > u\_slice\_y$ are discarded on the rasterizer.
- **Surface Auto-Calibration:** When loading a world, `_currentSliceY` is initialized to `groundY + 2.0f`, ensuring the whole surface is visible on boot while the very first decrement immediately cuts into the mountain mantle.
- **Controls:**
  - `Q`: Step slice DOWN 1 level (deeper into stone / caverns).
  - `E` (Commander Mode): Step slice UP 1 level (towards sky).
  - `PageUp` / `PageDown`: Step slice up / down.
  - `Ctrl + WheelUp` / `Ctrl + WheelDown`: High-speed continuous slice scroll.
- **Visual Feedback:** Tactical HUD displays `Z-Slice: Y = Xm` alongside stratum notifications (Soil Mantle, Cavern 1 Spore Forest, Cavern 2 Sunken Sea).

---

## 6. Tri-Mode Camera & Minecraft Swept AABB Hero Kinematics (`CameraController.cs`)

`CameraController` supports three seamless camera perspectives cycled via `Tab` (or `H`), with `F5` toggling directly between 1st-Person and 3rd-Person:
- **`HeroFirstPerson`:** Camera positioned at canonical Minecraft eye height ($1.38\text{m}$ above feet); hero rig hidden to prevent view occlusion.
- **`HeroThirdPerson`:** Over-the-shoulder orbital chase camera with MouseWheel zoom ($1.8\text{m}..10.0\text{m}$, default $4.2\text{m}$), `VoxelRaycast.Cast` spring-arm anti-clipping against solid cave walls, and an articulated `HumanoidVoxelRigNode` displaying procedural walk/sprint leg-and-arm swings and right-arm mining/building swings.
- **`CommanderOrbit`:** Free-pan RTS orbit camera with Z-level slicing (`Q`/`E`) and bottom `ArchitectMenu` dock.
- **WASD Movement:** Authoritative horizontal vector relative to camera yaw ($\theta_{\text{yaw}}$) in both `HeroFirstPerson` and `HeroThirdPerson`.
- **Space Jump:** Velocity loft $v_y = 8.65\text{ m/s}$ cleanly clearing 1-block steps.
- **Shift Sprint:** Sprint velocity multiplier ($6.2\text{ m/s}$ in Survival, $13.6\text{ m/s}$ in Creative).
- **Zero-Allocation Simulation:** Kinematic inputs are evaluated by pure C# `AabbVoxelCollider` at 60Hz and published to presentation via `DoubleBufferedSnapshot<WorldRenderSnapshot>`.

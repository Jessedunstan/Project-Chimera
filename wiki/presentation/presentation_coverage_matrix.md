---
title: "Project Chimera — Simulation-to-Presentation Coverage Matrix"
category: "presentation"
status: "stable"
last_updated: "2026-11-03"
owner_role: "reference-coordinator"
source_files:
  - "src/Chimera.Core/Presentation/WorldRenderSnapshot.cs"
  - "src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/presentation/godot_voxel_rendering.md"
---

# Project Chimera — Simulation-to-Presentation Coverage Matrix

[Wiki Home](../README.md) > Presentation > Coverage Matrix

This living matrix tracks the **bi-directional actualization** between pure C# simulation engines in `Chimera.Core` and the Godot 4.7.2 Mono presentation layer. It ensures that every mechanical breakthrough in Core is visible, tangible, and interactable in the game view, enforced programmatically by [`scripts/audit_bridge_coverage.ps1`](../../scripts/audit_bridge_coverage.ps1) and `SpatialAndBridgeSentinelTests.cs`.

---

## 1. Systemic Coverage Dashboard

```mermaid
pie title Presentation Actualization Status
    "🟢 Fully Rendered & Verified" : 35
    "🟡 Core Ready (Presentation Hook In Flight)" : 0
    "⚪ Simulation Staged / Planned" : 2
```

---

## 2. Granular Feature Coverage Matrix

### 2.1 Minecraft Java Voxel Sandboxing & Kinematics
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Sparse 16x16x16 Voxel Chunks** | `VoxelWorld.cs`, `VoxelChunk.cs`, `GreedyVoxelMesher.cs` | `VoxelWorldPresentation.cs`, `VoxelChunkNode.cs` | 🟢 Fully Rendered | Meshed via `GreedyVoxelMesher` ($85\%$ polygon reduction) with dual-surface solid/fluid geometry. |
| **Fast 3D DDA & 3D Placement Preview Cursor** | `VoxelRaycast.cs`, `VoxelPlacementRules.cs`, `UniversalKineticStrikerEngine.cs` | `MainWorld._UnhandledInput`, `_placementPreviewBox` (`MainWorld.cs`) | 🟢 Fully Rendered | 1.02m translucent placement preview cube snapping to `PlacementVoxel` with continuous procedural breathing pulse, color-coded placement validation (Crimson for body collision, Amber for invalid crop floor, Neon Cyan for valid), and procedural 22kHz tactile audio click/thud playback. |
| **Fluid Kinematics & Splash GPU Particles** | `AabbVoxelCollider.cs`, `FluidSubmersionState.cs` | `FluidImmersionPresenter.cs`, `_fluidSplashParticles` (`MainWorld.cs`) | 🟢 Fully Rendered | Dual-surface fluid shaders, full-screen water/magma tint, real-time breath HUD bubble meter, and reactive radial droplet/ember `GpuParticles3D` splash bursts on fluid surface transition. |
| **Swept AABB Kinematics** | `AabbVoxelCollider.cs`, `KinematicBodyState.cs` | `CameraController.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Simulation-authoritative movement bridge active at 60 Hz with $0.58\text{m} \times 1.55\text{m}$ bounding box. |
| **1-Block Auto-Step-Up** | `AabbVoxelCollider.cs` | `CameraController.cs` | 🟢 Fully Rendered | Swept obstacle detection elevates body onto 1-block steps. |
| **Procedural Spawning & Session Persistence** | `SpawnPointResolver.cs` | `PlayerSessionPersistence.cs`, `MainWorld.cs` | 🟢 Fully Rendered | $\pm 500\text{m}$ seeded ground search with 2-block open-air headroom; saves/restores exact 3D coordinates and hotbar state. |
| **Voxel Primacy Shelter Construction** | `VoxelShelterBuilder.cs`, `VoxelWorld.cs` | `VoxelWorldPresentation.cs`, `voxel_terrain.gdshader` | 🟢 Fully Rendered | Physical limestone/granite/oak starter shelter built directly in `VoxelWorld` with zero fake primitive `BoxMesh` props. |
| **Single-Pass 3D Caverns & Stratigraphy** | `GeologicalStratigraphyGenerator.cs`, `DfCavernStratigraphyGenerator.cs` | `MainWorld.cs`, `VoxelWorldPresentation.cs` | 🟢 Fully Rendered | Single-pass 3D density noise caverns with $\ge 8\text{m}$ solid mountain roof preservation and 3-tier DF caverns (Y: -4 to 4). |
| **Interactive Right-Click Fort Construction** | `VoxelRaycast.cs`, `VoxelPlacementRules.cs` | `MainWorld._UnhandledInput` | 🟢 Fully Rendered | Mouse right-click places solid blocks or seals pressurized aquifer breaches via `PlaceOrSealVoxel`. |
| **Z-Level Cutaway Slicing & Bayer Dither** | `VoxelWorld.cs` | `voxel_terrain.gdshader`, `MainWorld.cs` | 🟢 Fully Rendered | Dynamic surface-calibrated GPU discard slicing (`u_slice_y`, `Q/E`) and 4x4 Bayer ray-tube dither dissolve. |
| **Infinite Minecraft-Scale Chunk Streaming** | `VoxelChunkStreamer.cs`, `VoxelWorld.cs` | `VoxelWorldPresentation.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Worker-thread chunk load/unload, object pooling, nearest-first priority, and 108,889+ quads rendered. |
| **Main Menu & Hybrid UI Architecture** | `WorldConfig.cs` | `MainMenu.cs`, `CreativeInventoryMenu.cs`, `HeroInventoryMenu.cs`, `ArchitectMenu.cs` | 🟢 Fully Rendered | Seed creator, Survival/Creative toggle, [E] Creative Palette / 27-slot Hero Backpack + DF Wound Doll, and [Tab] Architect Dock. |
| **Sim-Item Archetype Registry & Micro-Voxel Catalog** | `SimItemArchetypeRegistry.cs`, `SimItemOwnershipEngine.cs` | `MicroVoxelItemCatalog.cs`, `TactileHotbarHud.cs`, `ItemViewerGalleryModal.cs`, `HeroFirstPersonArmNode3D.cs` | 🟢 Fully Rendered | 55 unmanaged item archetypes paired with discrete micro-voxel topology, 32x32 pixel art icons, dynamic tip-sharpening mass wear, 5-class kinematic swing poses, Mode [3] surface-conforming 3D Gaussian Splat sheen overlay, and 100% bidirectional parity gate. |
| **Minecraft-Style Command Chat Engine** | `MinecraftCommandChat.cs` | `MasterSpecimenHub.cs`, `MainWorld.cs` | 🟢 Fully Rendered | In-game command chat (`[T]` / `[/]`) routing simulation overrides (`/focus`, `/surge`, `/morph`, `/spore`, `/steam`, `/light`) without polluting character locomotion keys. |
| **Seed Cartographer & Landmark Pre-Cache** | `GeologicalFormationScanner.cs`, `VoxelChunkStreamer.cs` | `tools/ChimeraCartographer`, `cartographer.html`, `MainWorld.cs` | 🟢 Fully Rendered | Scans 32x32 chunks in <50ms, clusters contiguous lakes, exposes 3-tier DF cavern X-ray & Z-slices, Runic Waypoint Beacons, and registers high-relief landmarks for background chunk pre-caching. |
| **Far-LOD Horizon Mountain Impostors** | `HorizonMountainEvaluator.cs` | `HorizonMountainImpostorRenderer.cs`, `horizon_mountain.gdshader` | 🟢 Fully Rendered | 1-draw-call `MultiMeshInstance3D` projecting distant mountain peaks up to 600m beyond the 8-chunk voxel boundary with 4x4 Bayer dither cross-fade and Rayleigh/Mie atmospheric haze. |
| **Tactical Radar Mini-Map & Cavern Sonar HUD** | `MiniMapElevationSampler.cs`, `SubterraneanFogOfWarEngine.cs` | `MiniMapHudNode2D.cs`, `MainWorld.cs` | 🟢 Fully Rendered | 0-alloc RGBA span radar in top-right HUD; auto-switches between Surface Topography and 3-tier Subterranean Cavern Sonar, masks unexplored Fog-of-War chunks, and tracks `[M]` toggle / `[N]` zoom (32m/64m/128m). |
| **Universal 19-Species Tree Growth & Arboretum** | `UniversalTreeSpeciesId.cs`, `ProceduralTreeGrowthEngine.cs` | `TreeArboretumProvingGround.cs`, `MainWorld.cs` | 🟢 Fully Rendered | 19 canonical species across DF, MC, RimWorld with substrate moisture/silt sensitivity, sky-down headroom clearance, and discrete micro-voxel foliage quads. |
| **Commander Holographic Blueprint Projector** | `StructureBlueprint.cs`, `BlueprintCatalog.cs` | `HolographicBlueprintProjector.cs`, `ArchitectMenu.cs` | 🟢 Fully Rendered | Translucent glowing cyan (`#00e5ff`) 3D hologram projection conforming to discrete voxels with 90° rotation (`[R]`), footprint collision, and instant voxel stamping. |
| **Subterranean Troglodyte AI & Flood Evacuation** | `TroglodyteKinematics.cs`, `TroglodyteState.cs`, `TroglodyteSensoryEvaluator.cs` | `TroglodyteVoxelRigNode.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Cavern Layer 1 wild troglodytes with autonomous Tower Cap trunk climbing, canopy nesting, channel swimming, and dynamic in-situ voxel floodwater detection triggering emergent evacuation into high canopies. |
| **Agent Gravity Grounding & Anti-Ghost Kinematics** | `AgentGravityGrounding.cs`, `AabbVoxelCollider.cs` | `HumanoidVoxelRigNode.cs`, `TroglodyteVoxelRigNode.cs` | 🟢 Fully Rendered | Downward gravitational acceleration ($g = 9.81\text{ m/s}^2$) with swept AABB obstacle elevation and footing clearance, eliminating floating/flying actors. |

---

### 2.2 Dwarf Fortress Macro-Physics & Engineering
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Material Tensors & Masonry Shader** | `DfMaterialTensor.cs`, `DfMaterialManifest.cs` | `voxel_terrain.gdshader`, `VoxelColorPalette.cs` | 🟢 Fully Rendered | Running-bond brick masonry, directional chamfer bevels, outer grout lines, and micro-grain noise. |
| **Universal Kinetic Striker & Hotbar Wear** | `UniversalKineticStrikerEngine.cs`, `StrikerGeometry.cs` | `MainWorld.cs` (Hotbar Keys [1-8], [R] Hone, [F] Anvil Reforge) | 🟢 Fully Rendered | Newton's 3rd law edge blunting, abrasive mass erosion on honing, anvil ingot reforging, and F3 debug telemetry. |
| **Structural Integrity & Cave-Ins** | `DfStructuralIntegrityScanner.cs` | `MainWorld._pendingEdits`, `WorldRenderSnapshot.CaveInEvents` | 🟢 Fully Rendered | No-floating-blocks invariant enforced; falling debris simulation with kinetic energy $E_k = m g h$. |
| **Conserved Subterranean Hydrology & Mud Silt** | `DfSubterraneanHydrologyEngine.cs`, `SubterraneanHydrologyCoupler.cs` | `VoxelChunkNode.FluidMeshInstance`, `voxel_fluid.gdshader`, `VoxelColorPalette.cs` | 🟢 Fully Rendered | 0-7 pressurized water/magma, 1Hz `SynchronizeMudSiltToVoxelWorld`, upward floor mud patina darkening, and breach sealing. |
| **Pressurized Hydrology & Material Shear Breach** | `DfPressurizedHydrologyEngine.cs`, `VoxelWorld.EvaluateHydrostaticBreach` | `DesignLabWorld.cs`, `voxel_fluid.gdshader` | 🟢 Fully Rendered | Hydrostatic head pressure ($P = \rho g h$), U-tube jets, dirt dam blowouts under 39.24 kPa head vs 4,800 kPa granite containment. |
| **Z-Level Cutaway Solid Capping** | `VoxelSliceCapRenderer.cs`, `VoxelWorld.cs` | `VoxelWorldPresentation.cs`, `MainWorld.cs`, `voxel_terrain.gdshader` | 🟢 Fully Rendered | Generates solid authentic top cap quads at slice cut boundary with 0.38 cutaway darkening and CCW outward normals. |
| **Subterranean Spore Flora & Agriculture** | `DfSubterraneanEcosystemEngine.cs`, `DfSubterraneanFloraCell.cs` | `MainWorld.cs` (Hotbar Slot [7] Plump Helmet Planting) | 🟢 Fully Rendered | Requires `MudSiltDepth.ArableSporeSoil` or soil floor; wild cavern sprouting and interactive mushroom farming live. |
| **Subterranean Spore Bioluminescence & Cave Lighting Gradients** | `SporeBioluminescenceEngine.cs`, `SporeEmitterNode` | `MainWorld.cs`, `SporeBioluminescenceLight` (`OmniLight3D`), `CavernSporeParticles` | 🟢 Fully Rendered | Evaluates enzymatic luciferin-luciferase kinetics (40% RH quenching threshold, 90% peak synthesis) and combined Beer-Lambert exponential extinction with quadratic distance falloff across Plump Helmets (505nm cyan, 6.5 Lux) and Cave Wheat (580nm amber, 2.4 Lux) with zero GC alloc. |
| **Thermodynamics & Heat Diffusion** | `DfThermodynamicsEngine.cs` | `voxel_terrain.gdshader` (Emission) | 🟢 Fully Rendered | Thermal radiance and incandescent glow active in shader. |
| **Tissue Anatomy & Severed Limb Gibs** | `DfBodyPartAnatomy.cs`, `DfAnatomicalDamageEvaluator.cs`, `SeveredLimbRenderEvent` | `HumanoidVoxelRigNode.cs`, `SeveredVoxelLimbNode.cs`, `severed_tissue_cap.gdshader` | 🟢 Fully Rendered | Procedural contact combat IK, dismemberment unparenting, and concentric tissue cap shader active. |
| **Atmospheric Weather & Precipitations** | `DfAtmosphericWeatherEngine.cs`, `DfAtmosphericCell.cs` | `GPUParticles3D` (`_weatherParticles`), `[T]` Cycle Toggle | 🟢 Fully Rendered | 60Hz weather engine projected into `WorldRenderSnapshot.Environment`; Rain, Snow, Blood Rain, and Thrilling Sludge. |
| **Rotational Power Grids & Minecarts** | `DfMechanicalPowerGrid.cs`, `DfMinecart.cs`, `DfMinecartKinematicsEngine.cs` | `MechanicalAndMinecartPresenter.cs`, `MainWorld.cs` | 🟢 Fully Rendered | 8-paddle oak/iron waterwheel, interlocking brass gear assembly with clutch toggle, Archimedes screw pump, 3D rail circuit, and forged iron minecart with 60Hz kinematics & gold/magma ore payload. |
| **Physical In-World Dwarven Forge Workstation** | `DwarvenForgeStation.cs`, `UniversalKineticStrikerEngine.cs` | `MainWorld.cs`, `VoxelShelterBuilder.cs` | 🟢 Fully Rendered | Heavy Iron Anvil (`MetalIron`), Sandstone Grindstone (`RockSandstone`), Bronze Quench Trough (`MetalBronze`), and Basalt Forge Hearth (`RockBasalt`). Live in-world heating (>1150K FCC austenite), anvil hammer shaping, martensitic water quenching (62 HRC), and edge honing. |
| **Dwarven Runic Anvil Inscription & Runesmithing Kinetics** | `RunicAnvilInscriptionEngine.cs`, `RunicInscriptionState` | `MainWorld.cs` (Shelter Anvil Corner, HUD Inscription Telemetry, `--capture-runesmithing-proof`) | 🟢 Fully Rendered | Physical kinetic hammer strike transfer ($E \ge 120\text{ J}$); 4-blow progress (25%/blow); permanent metallurgical alterations: Rune of Cleaving (+0.35 sharpness, 8mm² tip), Rune of Endurance (+60% durability), Rune of Weightlessness (-15% mass) with zero GC alloc. |
| **Subterranean Minecart Track Switching & Gravitational Kinetic Braking** | `MinecartTrackSwitchingEngine.cs`, `MinecartTrackSwitchState` | `MainWorld.cs` (Shelter Rail Terminal, HUD Telemetry, `--capture-minecart-switch-proof`) | 🟢 Fully Rendered | Momentum conservation through turnout switch points; frictional retarder braking dissipating kinetic energy ($4,335\text{ J}$) into thermal brake shoe heat ($294.0\text{ K}$) with 0-byte steady-state GC alloc. |
| **Dwarven Mechanical Gear Assemblies & Axle Torque Transmission** | `DwarvenGearAssemblyEngine.cs`, `DwarvenGearAssemblyState` | `MainWorld.cs` (Shelter Mechanical Wing, HUD Telemetry, `--capture-gear-assembly-proof`) | 🟢 Fully Rendered | Involute brass tooth kinetics ($R = 2.5:1$, 98% efficiency), mechanical clutch dog isolation, axle torsional shear stress ($34.9\text{ MPa}$), and frictional heat dissipation with 0-byte steady-state GC alloc. |
| **Deep Cavern Geothermal Steam Vent Kinetics & Turbine Power** | `GeothermalSteamVentEngine.cs`, `GeothermalSteamVentState` | `MainWorld.cs` (Shelter Geothermal Flume, HUD Telemetry, `--capture-steam-vent-proof`) | 🟢 Fully Rendered | Choked supersonic nozzle flow ($543\text{ m/s}$), automatic safety pressure relief valve ($2,000\text{ kPa}$ pop), and impulse turbine power generation ($1,897.6\text{ kW}$ at $1,728\text{ RPM}$) with 0-byte steady-state GC alloc. |
| **Subterranean Acoustic Resonance & Seismic Cavern Echoes** | `SubterraneanAcousticResonanceEngine.cs`, `SubterraneanAcousticResonanceState` | `MainWorld.cs` (Cavern Chamber, HUD Telemetry, `--capture-acoustic-echo-proof`) | 🟢 Fully Rendered | Sabine room reverberation ($RT_{60} = 14.2\text{ s}$), Helmholtz infrasound cavity resonance ($1.6\text{ Hz}$), and discrete round-trip wall echo latency ($128\text{ ms}$) with 0-byte steady-state GC alloc. |
| **In-World Blast Furnace Smelting & Sand Molds** | `DwarvenBlastFurnaceStation.cs`, `SmeltingThermodynamicsEngine.cs` | `MainWorld.cs`, `VoxelShelterBuilder.cs` | 🟢 Fully Rendered | Obsidian Crucible stack, leather blast bellows, tap-hole, and sand ingot mold bed. High-temperature flux calcination, slag separation, continuous decarburization to crucible steel, and tapping molten metal into cast ingots. |
| **Storage Crate Containers & Inventory Transfer** | `SimItemContainer.cs`, `ItemSpatialLocationKind.cs` | `ContainerStorageMenu.cs`, `MainWorld.cs` | 🟢 Fully Rendered | 18-slot in-world Oak Storage Crate (`WoodOak`) placed in shelter interior; dual-grid tactile UI with hero backpack transfer, mass meters, quality tints, and raycast detection. |
| **Bronze Runic Alembic Distillation Workstation** | `DwarvenAlembicStation.cs`, `SimItemInstanceRecord.cs` | `MainWorld.cs`, `DwarvenAlembicPresenter.cs` | 🟢 Fully Rendered | Dual-retort bronze workstation (`MetalBronze`) and west-wing copper boiler (`MetalCopper`). Live in-world distillation of Plump Helmet wine into Cinder Tincture and Cave Wheat into Berserker Draught; left-click crop harvesting spawns physical in-world item drops with mass and quality. |
| **Respiratory Spore Inhalation & Gas Mask Filtration** | `SubterraneanSporeInhalationEngine.cs`, `ColonistRespiratoryState.cs` | `MainWorld.cs`, `ColonistHudNode2D.cs` | 🟢 Fully Rendered | 60Hz evaluation of airborne fungal spore density across Cavern Layer 1; models lung accumulation, bronchospasm cough audio, and 95% particulate filtration via equipped Dwarven Gas Mask. |
| **Deterministic Headless Proof Harvester & Watchdog** | `scripts/capture_scene_proof.ps1` | `MainWorld.SafeQuitAutomatedCapture`, `World.tscn` | 🟢 Fully Rendered | Automated 1080p GPU framebuffer visual proof harvester with asynchronous file logging, watchdog timer kill, SAPI COM thread teardown rescue, and PNG magic byte validation. |
| **Geothermal Thermocouple Magma Energy Grid** | `GeothermalThermocoupleEngine.cs`, `GeothermalThermocoupleState` | `MainWorld.cs` (Anchor at magma edge, Seebeck telemetry, grid torque) | 🟢 Fully Rendered | Blittable 52-byte unmanaged struct converting geothermal temperature gradients ($\Delta T = T_{\text{hot}} - T_{\text{cold}}$) into mechanical/runic torque via Seebeck coefficient ($\alpha = 420\,\mu\text{V/K}$) and Carnot efficiency $\eta = 1 - \frac{T_c}{T_h}$; continuous power injection into `DfMechanicalPowerGrid`. |
| **Dwarven Hunting Crossbow & Ballistic Bolt Flight** | `CrossbowBallisticEngine.cs`, `CrossbowBoltState`, `DwarvenCrossbowDeviceState` | `MainWorld.cs` (First-person viewmodel, bolt flight vector, rock embedding) | 🟢 Fully Rendered | Pure C# unmanaged blittable structs simulating high-speed flight ($78\text{ m/s}$), continuous quadratic aerodynamic drag ($F_{\text{drag}} = \frac{1}{2}\rho v^2 C_d A$), gravity drop, swept continuous raycasting, rock face embedding, and kinetic impact sound. |
| **Subterranean Aquifer Sluice Gate & Inverted Siphon Air-Trap** | `AquiferDrainageEngine.cs`, `SluiceGateDeviceState`, `InvertedSiphonAirTrapState` | `MainWorld.cs` (`TriggerSluiceGateInteraction`, `_targetedBlockTelemetry`), `VoxelShelterBuilder.cs` (West Drainage Flume & Inverted U-bend Hood) | 🟢 Fully Rendered | Torricelli orifice discharge ($Q = C_d A \sqrt{2 g \Delta h}$), 0-byte steady-state GC alloc, solid granite sump basin, bronze sluice gate toggle on right-click, and hydrostatic diving-bell siphon air-trap (DF Law XI). |
| **Colonist 3D Thought Bubbles & Dynamic Social Webs** | `ColonistVisualThoughtEngine.cs`, `ColonistVisualThoughtState`, `SocialInteractionEvent` | `MainWorld.cs` (3D head-anchor tracking, reticle telemetry, `--capture-colonist-thought-proof`), `ColonistHudNode2D.cs` | 🟢 Fully Rendered | RimWorld micro-psychology anchored to 3D world space (`HeadAnchorPosition`); continuous need tracking (`FoodSaturation`, `RestEnergy`, `JoyLevel`, `AcuteClaustrophobiaSeverity`), bilateral opinion web, staged mental break cascades, and 0-byte steady-state GC alloc across 60Hz discrete ticks. |
| **Subterranean Cavern Lizards & Verlet Drag Kinematics** | `CavernLizardEcologyEngine.cs`, `CavernLizardState` | `MainWorld.cs` (Red Apex and Pink Climber kinematics, reticle telemetry, `--capture-lizard-proof`) | 🟢 Fully Rendered | Rain World multi-tier predatory hierarchy; Red Apex (1250 N bite force, carcass drag), Green Armored, and Pink Climbers (wall-climbing vertical ascent); stiff Verlet distance constraint pulling dragged prey with 0-byte steady-state GC alloc. |
| **Tactile Structural Timber Framing & Stone Arch Masonry** | `StructuralTimberFramingEngine.cs`, `StructuralFramingJoint` | `MainWorld.cs` (Cantilever beam, knee brace, and voussoir arch tracking, `--capture-framing-proof`), `VoxelShelterBuilder.cs` (Colony timber colonnade and granite arch) | 🟢 Fully Rendered | Real discrete voxels (Law IV); Oak posts, cantilever beams, and diagonal knee braces (halves cantilever arm, reducing bending moment by 50-75%); true granite voussoir arch with keystone redirecting vertical loads to lateral parabolic thrust with 0 N·m bending moment. |
| **Dwarven Runic Mechanical Networks & Traps** | `RunicMechanicalNetworkEngine.cs`, `RunicMechanismDevice` | `MainWorld.cs` (Pressure plate, sprung spike trap, and linkage lever tracking, `--capture-mechanisms-proof`), `VoxelShelterBuilder.cs` (Entrance mechanical defense flume) | 🟢 Fully Rendered | Anti-Redstone Invariant compliance; mass-activated granite pressure plates ($m \ge 45\text{ kg}$), mechanical linkage levers, and sprung steel spike traps discharging authentic spring potential energy ($E = 2,756\text{ J}$) with 0-byte steady-state GC alloc. |
| **Fluid Slurry Alluvial Fan Erosion & Sediment Transport** | `FluidSlurryErosionEngine.cs`, `SlurryCellRecord` | `DesignLabWorld.cs`, `voxel_fluid.gdshader`, `35_fluid_slurry_and_alluvial_erosion` | 🟢 Fully Rendered | Shields parameter bed shear stress ($\theta = \frac{\tau_b}{(\rho_s - \rho_w) g D}$), Rouse profile suspended sediment concentration, 0-byte steady-state GC alloc, and authentic alluvial fan formation of arable `SoilSilt` in cavern spillways. |
| **Structural Crack Lattice Propagation & Griffith Energy Release** | `StructuralCrackPropagationEngine.cs`, `CrackGraphNode` | `DesignLabWorld.cs`, `36_structural_crack_propagation` | 🟢 Fully Rendered | Griffith energy release criterion ($G = \frac{\sigma^2 \pi a}{E} \ge G_c$), plane-strain stress intensity $K_I$, dynamic lattice crack graph routing along rock grain boundaries, and 0-byte steady-state GC alloc across 60Hz discrete ticks. |
| **Granular Debris Flow & Dynamic Angle of Repose Avalanche** | `GranularAvalanchePhysicsEngine.cs`, `GranularCellState` | `DesignLabWorld.cs`, `38_granular_debris_and_talus_avalanche` | 🟢 Fully Rendered | Continuous Mohr-Coulomb angle of repose stability ($32^\circ$ sand to $45^\circ$ angular granite), mass-conserved cellular avalanching, and dynamic talus kinetic impact forces ($F_{\text{impact}} = \frac{1}{2}\rho_{\text{bulk}} v^2 A$) with 0-byte steady-state GC alloc. |


---

### 2.3 RimWorld Micro-Psychology & Social Dynamics
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Continuous Needs & Mood ODE** | `PawnNeedTracker.cs`, `ContinuousMoodModel.cs` | Tactical HUD & `HeroInventoryMenu.cs` | 🟢 Fully Rendered | Real-time Food, Rest, Joy, and Mood displayed on HUD and Hero Inspection UI. |
| **Mental Break State Machine** | `AdvancedMentalBreakSystem.cs` | Emissive Alert & Rig Animation | 🟢 Fully Rendered | Displays break state in HUD; triggers procedural agitated swing. |
| **3D Need-Driven & Architect Job Driver** | `PawnJobDriver3D.cs`, `ArchitectDesignationOrder.cs` | `MainWorld.cs` (60Hz Worker Loop), `ArchitectMenu.cs` | 🟢 Fully Rendered | Colonist autonomously walks between dining table, bed, shrine, and executes Commander Architect orders (`MineVoxel`, `ClearSilt`, `FellFlora`, `SmoothRock`, `ConstructStructure`). |
| **Compound Voxel Humanoid Rig** | `PawnVoxelRigDescriptor.cs` | `HumanoidVoxelRigNode.cs` | 🟢 Fully Rendered | 6 articulated cuboid boxes with shoulder/hip procedural swings. |
| **Procedural Contact IK & Dismemberment** | `WorldRenderSnapshot.cs`, `DfAnatomicalDamageEvaluator.cs` | `ProceduralContactIkSolver.cs`, `HumanoidVoxelRigNode.cs`, `SeveredVoxelLimbNode.cs` | 🟢 Fully Rendered | Two-bone analytical IK for hands, cranial/jaw bite aiming to defender sockets, dynamic unparenting with swept AABB tumbling. |
| **Runic Grafts & Fantasy Alchemy** | `RunicAugmentationRegistry.cs`, `FantasyAlchemicalRegistry.cs` | `HumanoidVoxelRigNode.cs`, `VoxelWorldPresentation.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Dwarven Clockwork Arm, Mythril Runic Spine dorsal brace, faceted Dragon-Eye wyrm jewel, and 2-compartment pharmacokinetic `C_p(t)` telemetry live on 3D humanoid rigs. |

---

### 2.4 Rain World Autonomous Ecosystem & Hazards
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Trophic Food Web & Spawning** | `AutonomousOffscreenEcosystem.cs`, `EcologyRealizer.cs` | `CreatureRenderProjector.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Spawns Apex Predator, Preys, Scavenger into active world. |
| **Emergent Natural Hazards (Replaces Rain Clocks)** | `DiluvianRainHazardEngine.cs`, `DfSubterraneanHydrologyEngine.cs` | Tactical Banner & Audio Alerts | 🟢 Fully Rendered | Occasional natural disasters (flood inundation, seismic tremors). Constant cyclic rain timer is retired per Anti-Den Mandate. |
| **Procedural Seismic Tremor Sound** | `DiluvianRainHazardEngine.cs` | `AudioStreamGeneratorPlayback` | 🟢 Fully Rendered | Real-time modulated brownian rumble scaled to crush force. |
| **Animal Natural Disaster Sensing (Anti-Den)** | `VoxelPathfinder.cs`, `ZeroAllocPathfinderSteering.cs` | Creature Capsule Transforms | 🟢 Fully Rendered | Creatures dynamically sense hazard gradients: rising floods trigger steering toward high ground ($\nabla Y$); cave-in tremors trigger evacuating overhangs. Mandatory den saves excluded. |
| **3D VoxelPathfinder Waypoint Steering** | `VoxelPathfinder.cs`, `ZeroAllocPathfinderSteering.cs` | Creature Capsule Transforms | 🟢 Fully Rendered | Creatures navigate around cliffs, obstacles, and up 1-block steps. |
| **Segmented Creature Verlet Ragdoll** | `SegmentedCreatureVoxelRigNode.cs` | Godot 3D Multi-Chunk Rig | 🟢 Fully Rendered | Derives segment yaw/pitch from adjacent body chunks. |
| **Dropbug, Centipede, Vulture & Scavenger** | `DropbugAmbushEngine.cs`, `CentipedeKinematicsEngine.cs`, `VultureKinematicsAndHarpoonEngine.cs`, `ScavengerTribeAndBallisticsEngine.cs` | `ApexCavernEcologyPresenter.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Specialized multi-limb 3D voxel rigs for inverted ceiling Dropbugs, 8-segment bi-directional electro-Centipedes, 1.5Hz flapping King Vultures with twin harpoons, and antlered Scavenger tribes. |

---

### 2.5 Audio, Music & Immersion
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Procedural Ambient Music Synthesizer** | `RecreationKind.Music` | `AmbientMusicManager.cs` (`AudioStreamGenerator`) | 🟢 Fully Rendered | Real-time C418/Rain World style modal pentatonic ambient synth; adaptive to surface/cavern/shelter/storm. |
| **Custom Music Track Loader** | `Audio/Music/*.ogg, *.mp3, *.wav` | `AmbientMusicManager.cs` (`AudioStreamPlayer`) | 🟢 Fully Rendered | Auto-scans and loops custom soundtrack files with crossfading and fallback to procedural synth. |
| **Zero-Starvation Audio Watchdog** | `AmbientMusicManager.cs` | Buffer Priming & Silence Pushing | 🟢 Fully Rendered | Feeds zero-amplitude frames during rests to eliminate WASAPI device re-activation cycles. |
| **Interactive Music Controls** | Presentation Input Event | `AmbientMusicManager.HandleInput` | 🟢 Fully Rendered | [M] Mute, [N] Skip/Next, [[] Vol-, []] Vol+ with live tactical HUD telemetry. |
| **Fluid Immersion & Submersion Hazards** | `FluidSubmersionState.cs`, `AabbVoxelCollider.cs` | `FluidImmersionPresenter.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Full-screen dynamic underwater / magma tint overlay, centered animated breath bubbles (`🫧 Breath: [●●●●●○○○○○]`), drowning alarm, magma warning banners, and surface recovery tracking. |

---

## 3. Protocol for Maintaining this Matrix

1. **Before Closing Any Session:** The agent runs `chimera-bridge-sentinel` (`.\scripts\audit_bridge_coverage.ps1`) to review any new methods or fields added to `Chimera.Core`.
2. **Flagging Gaps:** If Core has a feature with no presentation projection, it must be logged above with an explicit next sprint assignment.
3. **Purity Verification:** Run `dotnet test Chimera.sln` to confirm zero compiler errors and zero Godot dependencies in Core.

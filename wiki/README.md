---
title: "Project Chimera — Living Wiki Front Door & Master Index"
category: "index"
status: "stable"
last_updated: "2027-01-02"
owner_role: "reference-coordinator"
source_files:
  - "docs/PRD_MASTER.md"
  - "HANDOFF_STATE.md"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/roadmap/waterfall_milestones.md"
---

# Project Chimera — Living Software Engineering Wiki

Welcome to the **Project Chimera Living Wiki**. This wiki is the definitive, continuously updated Single Source of Truth (SSOT) for the architecture, simulation models, mathematical specifications, presentation systems, and development roadmap of Project Chimera.

---

## 1. Executive Summary & Vision

**Project Chimera** is a 3D Voxel Sandbox Simulation Engine built in **pure C# (.NET 8.0)** and presented via **Godot 4.7.2 Mono**. It synthesizes four legendary simulation paradigms into a single unified architecture:

```mermaid
flowchart TD
    Chimera["PROJECT CHIMERA\n(Unified 3D Voxel Engine & Multi-Tier Simulation)"]
    
    MC["Minecraft Java Core\n(Voxel Sandboxing, Greedy Meshing,\nSwept AABB Kinematics, 3D Raycasting)"]
    DF["Dwarf Fortress\n(Macro Geology, Raw Material Yield Tensors,\nHistorical Event Ledger, Deterministic Prng)"]
    RW["RimWorld\n(Continuous Mood Curves, Mental Breaks,\nThought Memory Pools, Dynamic Social Webs)"]
    RN["Rain World\n(Autonomous Food Webs, Trophic Biomass,\nFear/Aggression Memory, Disaster Hazard Sensing)"]

    Chimera --> MC
    Chimera --> DF
    Chimera --> RW
    Chimera --> RN
```

### The Universal Slider Invariant
> **"Everything is a continuous mathematical slider."**  
> Entity properties, material densities, metabolic costs, magic spell vectors, and social bonds operate on continuous scales rather than hardcoded discrete branches. Scaling parameters automatically transforms physics, behaviors, particle properties, and shader uniforms.

---

## 2. Master Wiki Directory & Navigation Index

```text
wiki/
├── 📖 README.md                                  # You are here (Home Hub & Master Index)
├── 🎮 user_guide/
│   ├── getting_started.md                       # Player & Playtester Guide: Controls, Cameras, Mining, & Survival
│   └── cartographer_guide.md                    # Seed Cartographer CLI/GUI: Formation Finder & Chunkbase Parity
├── 🛠️ operations/
│   ├── developer_runbook.md                     # Developer Runbook: Toolchains, Build Commands, Godot Editor, & CI
│   └── antigravity_citadel_operator_guide.md    # Antigravity Skills, Swarms, Demiurge, & Citadel Exchange Guide
├── 🏛️ architecture/
│   ├── application_block_diagram.md             # Complete Class, Interface, & Struct Block Diagram
│   └── model_view_isolation.md                  # Pure C# Core vs Godot 4 Presentation Decoupling
├── 🔬 simulation/
│   ├── geology_and_materials.md                 # DF 4-Tier Stratigraphy & Mechanical Yield Tensors
│   ├── psychology_and_social.md                 # RimWorld Continuous Mood, FSM Breaks, & Social Webs
│   ├── ecology_and_food_webs.md                 # Rain World Trophic Biomass, Shelters, & Rain Hazard
│   ├── voxels_and_kinematics.md                 # Sparse Voxel Chunks, 3D DDA, Swept AABB, & 3D A*
│   └── slider_math_engine.md                    # Universal Slider Math, Thermodynamics, & Kleiber's Law
├── ⛏️ dwarf_fortress/
│   └── README.md                                # Dedicated DF Macro-Simulation Sub-Wiki (Materials, Fluids, Heat, Caverns, Sliders)
├── 🧠 rimworld/
│   └── README.md                                # Dedicated RimWorld Micro-Psychology Sub-Wiki (Anatomy, Needs, FSM, Social, Storyteller, Sliders)
├── 🌧️ rain_world/
│   └── README.md                                # Dedicated Rain World Autonomous Ecosystem Sub-Wiki (Anatomy, Physics, AI, 3D Voxel, Sliders)
├── 🎙️ narrative/
│   └── director_and_voice_pipeline.md           # Decoupled Triad, Ollama Streaming, Tension Curves, & Procedural Directives
├── 🎮 presentation/
│   ├── godot_voxel_rendering.md                 # Godot 4 Greedy Chunk Meshing, Shaders, & Cameras
│   ├── hybrid_menu_architecture.md              # Unified Menus: Creative Unlimited Palette, Hero Sheet, & DF/RimWorld Architect Dock
│   └── presentation_coverage_matrix.md          # Core-to-Godot Bi-Directional Actualization Matrix
├── 🗺️ roadmap/
│   └── waterfall_milestones.md                  # Waterfall Roadmap, Phase Dependencies, & Risk Gates
└── ⚙️ meta/
    ├── wiki_guidelines.md                       # Living Wiki Protocol & Atomic Update Rules for LLMs
    └── swarm_coordination.md                    # 8-Role Specialized Swarm & Cross-Chat Lifecycle
```

---

## 3. High-Level Architecture Block Diagram Preview

The system enforces strict Model-View isolation. `Chimera.Core` contains **ZERO** references to Godot assemblies or audio backends:

```mermaid
flowchart LR
    subgraph SimulationCore["Chimera.Core (.NET 8 Pure C#)"]
        direction TB
        VoxelSim["VoxelWorld (16x16x16 Chunks)"]
        NavSim["VoxelPathfinder (3D A* Grid)"]
        PhysSim["AabbVoxelCollider (Swept AABB)"]
        EcoSim["EcologyRealizer & FoodWeb"]
        MoodSim["ContinuousMoodModel & FSM"]
        GeoSim["GeologicalStratigraphy & Materials"]
    end

    subgraph MemoryBoundary["Lock-Free Atomic Bridge"]
        DBS["DoubleBufferedSnapshot<WorldRenderSnapshot>\nInterlocked.Exchange / Volatile.Read"]
    end

    subgraph PresentationGodot["Chimera.Presentation.Godot (Godot 4.7.2 Mono)"]
        direction TB
        MW["MainWorld.cs (Bootstrap & Loop)"]
        VWP["VoxelWorldPresentation (ArrayMeshes)"]
        GVM["GreedyVoxelMesher (Quad Merging)"]
        Cam["CameraController (RTS & Hero Orbit)"]
        Shader["voxel_terrain.gdshader (Thermal/Biolum)"]
    end

    SimulationCore -->|Publishes 60 Hz State| DBS
    DBS -->|Reads Immutable Frames| PresentationGodot
```

*For complete class hierarchies, structs, interfaces, and function signatures, see [wiki/architecture/application_block_diagram.md](architecture/application_block_diagram.md).*

---

## 4. Master Waterfall Roadmap Overview

Development progresses through disciplined, sequential waterfall phases:

```mermaid
flowchart LR
    P1["P1: Macro Sim\n(DF Geology/Ledgers)"] --> P2["P2: Micro Sim\n(RimWorld Mood)"]
    P2 --> P3["P3: Ecology\n(Rain World Hazard)"]
    P3 --> P4["P4: Slider Math\n(Thermodynamics)"]
    P4 --> P5["P5: Voxel Sandbox\n(Minecraft Physics)"]
    P5 --> P6["P6: 3D Pathfinder\n(A* Step-Up/Drops)"]
    P6 --> P7["P7: Presentation\n(Realized Ecology/Godot)"]
    P7 --> P8["P8: Narrative\n(Ollama Voice Pipeline)"]

    style P1 fill:#2e7d32,color:#fff
    style P2 fill:#2e7d32,color:#fff
    style P3 fill:#2e7d32,color:#fff
    style P4 fill:#2e7d32,color:#fff
    style P5 fill:#2e7d32,color:#fff
    style P6 fill:#2e7d32,color:#fff
    style P7 fill:#f57f17,color:#fff
    style P8 fill:#424242,color:#fff
```

*For milestone deliverables, acceptance criteria, and risk gates, see [wiki/roadmap/waterfall_milestones.md](roadmap/waterfall_milestones.md).*

---

## 5. How to Use & Maintain This Wiki

### For Human Developers:
- **Interactive Browser View:** Double-click [`open_wiki.bat`](../open_wiki.bat) in the root directory (or [`wiki/index.html`](index.html)) to open the living wiki web application in Chrome/Edge/default browser with full search, dark theme, and rendered Mermaid diagrams.
- **In-Editor Markdown Preview:** Press `Ctrl+Shift+V` on this file in the editor to browse with clickable relative links to all source files in `src/`.
- Every page contains verified links to concrete source code in `src/`.

### For AI Agents & Subagents (`chimera-wiki-manager`):
- **Consult Before Coding:** Always read relevant wiki pages before modifying code.
- **Atomic Modification Invariant:** When you add, modify, or delete a class, struct, interface, or invariant in `src/`, you **must** update the corresponding wiki page and [wiki/architecture/application_block_diagram.md](architecture/application_block_diagram.md) in the **same conversational turn**.
- **Run Verification First:** Never commit wiki updates that fail `dotnet test Chimera.sln`.
- For full instructions, refer to [.agents/skills/chimera-wiki-manager/SKILL.md](../.agents/skills/chimera-wiki-manager/SKILL.md), [.agents/skills/chimera-flow/SKILL.md](../.agents/skills/chimera-flow/SKILL.md), and [wiki/meta/wiki_guidelines.md](meta/wiki_guidelines.md).

---

## 6. Current System Health & Verification Status
- **Requirements Watchdog:** `95 / 95 PASS` (`GAPS=0`, `CoreViolations=0`, incl. `REQ-ORB-01..14`, `REQ-PRT-01..09`, `REQ-PRES-07..09`, `REQ-ECO-05`, `REQ-ITEM-03`, `REQ-TURN-06`)
- **Bridge Coverage:** `179` matrix rows dynamically audited in `audit_bridge_coverage.ps1` (`22 / 22` legacy bridge subsystems rendered); [presentation_coverage_matrix.md](presentation/presentation_coverage_matrix.md) tracks `172` `🟢` rendered and `7` `🟡` in-flight rows (`179` total across Sections 2.1–2.6, with all `7` `🟡` rows in Section 2.5); `0` Godot leaks across `686` `Chimera.Core` C# files.
- **Creature Pipeline:** Mandatory **5-Stage Creature Creation Pipeline** ([CREATURE_REFERENCE_CATALOG.md §1A](../docs/CREATURE_REFERENCE_CATALOG.md))
- **Active Dimension & Ported Systems:** Playable `--radial-hollow-earth`, `PROJECT GOD` systems (`SmoothMeshFractureRemesher`, `BiologicalImperativeNeuroEngine`, `GranularCohesionAndCompactionEngine`, `ForgeCreatureRigLoader`, `[F6]` `TestSeedNavigatorOverlay`)
- **Newly Landed Multi-Physics, Transport, Telemetry, Multiplayer & Circadian Systems:**
  - `FrostLineBrineConduitEngine` (`src/Chimera.Core/Physics/FrostLineBrineConduitEngine.cs` → `MainWorld.FrostLineBrineConduits.cs`, `/frostline`)
  - `SingingQuartzResonatorEngine` (`src/Chimera.Core/Physics/SingingQuartzResonatorEngine.cs` → `MainWorld.SingingQuartzResonators.cs`, `/quartz`)
  - `MagmaVentPressureWheelEngine` (`src/Chimera.Core/Physics/MagmaVentPressureWheelEngine.cs` → `MainWorld.MagmaVentPressureWheels.cs`, `/ventwheel`)
  - `FungalSporeWhisperVineEngine` (`src/Chimera.Core/Ecology/FungalSporeWhisperVineEngine.cs` → `MainWorld.SporeWhisperVine.cs`, `/whispervine`)
  - `LodestoneMinecartRailCouplerEngine` (`src/Chimera.Core/Transport/LodestoneMinecartRailCouplerEngine.cs` → `MainWorld.LodestoneMinecartRail.cs`, `/lodestonerail`)
  - `AbyssalSoundingHornCartographyEngine` (`src/Chimera.Core/Navigation/AbyssalSoundingHornCartographyEngine.cs` → `MainWorld.AbyssalSoundingHorn.cs`, `/soundinghorn`)
  - `EarthPulseLoomEngine` (`src/Chimera.Core/Physics/EarthPulseLoomEngine.cs` → `MainWorld.EarthPulseLoom.cs`, `/earthloom`)
  - `SkyMirrorBeaconEngine` (`src/Chimera.Core/Telemetry/SkyMirrorBeaconEngine.cs` → `MainWorld.SkyMirrorBeacon.cs`, `/skymirror`)
  - `PortalMultiplayerSessionEngine`, `AirshipCrewStationEngine`, `PortalCaravanSyncEngine` (`src/Chimera.Core/Multiplayer/` → `MainWorld.MultiplayerPortal.cs`, `MultiplayerPortalModal.cs`, `MainWorld.CoopAirshipAndGateSync.cs`, `/multiplayer`, `/airshipcrew`, `/gatesync`)
  - `WorldDaylightCycle` (`src/Chimera.Core/Ecology/WorldDaylightCycle.cs` + `CavernAtmosphereBlender.EvaluateDayNight` → `MainWorld.Process.Atmosphere.cs`, `MainWorld.EcologyBridge.cs`, `MainWorld.SimulationWorker.cs`)
  - `FrostRuneChillerEngine` (`src/Chimera.Core/Physics/FrostRuneChillerEngine.cs` → `MainWorld.FrostRuneChillers.cs`, `/frostrune`)
  - `BioluminescentSporeLanternEngine` (`src/Chimera.Core/Ecology/BioluminescentSporeLanternEngine.cs` → `MainWorld.BioluminescentSporeLanterns.cs`, `/sporelantern`)
  - `BarometricCavernWhistleEngine` (`src/Chimera.Core/Physics/BarometricCavernWhistleEngine.cs` → `MainWorld.BarometricCavernWhistles.cs`, `/whistle`)
  - `LodestoneBrineSiphonEngine` (`src/Chimera.Core/Physics/LodestoneBrineSiphonEngine.cs` → `MainWorld.LodestoneBrineSiphons.cs`, `/siphon`)
  - `AetherLevitationAnchorEngine` (`src/Chimera.Core/Physics/AetherLevitationAnchorEngine.cs` → `MainWorld.AetherLevitationAnchor.cs`, `/levitate`)
  - `AlchemicalBrineCrystallizerEngine` (`src/Chimera.Core/Physics/AlchemicalBrineCrystallizerEngine.cs` → `MainWorld.AlchemicalBrineCrystallizers.cs`, `/crystallize`)
  - `LodestoneChillWheelEngine` (`src/Chimera.Core/Physics/LodestoneChillWheelEngine.cs` → `MainWorld.LodestoneChillWheels.cs`, `/chillwheel`)
  - `FrictionRuneHarvesterEngine` (`src/Chimera.Core/Physics/FrictionRuneHarvesterEngine.cs` → `MainWorld.FrictionRuneHarvesters.cs`, `/frictionrune`)
  - `ResonantFrostChimeEngine` (`src/Chimera.Core/Physics/ResonantFrostChimeEngine.cs` → `MainWorld.ResonantFrostChimes.cs`, `/frostchime`)
  - `LodestonePillarWardEngine` (`src/Chimera.Core/Physics/LodestonePillarWardEngine.cs` → `MainWorld.LodestonePillarWards.cs`, `/pillarward`)
  - `QuicksilverRuneGasketEngine` (`src/Chimera.Core/Physics/QuicksilverRuneGasketEngine.cs` → `MainWorld.QuicksilverRuneGaskets.cs`, `/gasket`)
  - `EmberBrineRuneCellEngine` (`src/Chimera.Core/Physics/EmberBrineRuneCellEngine.cs` → `MainWorld.EmberBrineRuneCells.cs`, `/embercell`)
  - `CoastalEcologyEngine` (`src/Chimera.Core/Ecology/CoastalEcologyEngine.cs` → `MainWorld.CoastalBeachLife.cs`, `AaaGrassSystem.cs`)
  - `AetherStormSailEngine` (`src/Chimera.Core/Physics/AetherStormSailEngine.cs` → `MainWorld.AetherStormSails.cs`, `/stormsail`)
  - `LodestoneHeatValveEngine` (`src/Chimera.Core/Physics/LodestoneHeatValveEngine.cs` → `MainWorld.LodestoneHeatValves.cs`, `/heatvalve`)
  - `RunicLeylineAccumulatorEngine` (`src/Chimera.Core/Physics/RunicLeylineAccumulatorEngine.cs` → `MainWorld.RunicLeylineAccumulators.cs`, `/leyline`)
  - `AstralTideChronometerEngine` (`src/Chimera.Core/Physics/AstralTideChronometerEngine.cs` → `MainWorld.AstralTideChronometers.cs`, `/tideclock`)
  - `GlacialAetherConduitEngine` (`src/Chimera.Core/Physics/GlacialAetherConduitEngine.cs` → `MainWorld.GlacialAetherConduits.cs`, `/conduit`)
  - `SingingLodestonePumpEngine` (`src/Chimera.Core/Physics/SingingLodestonePumpEngine.cs` → `MainWorld.SingingLodestonePumps.cs`, `/singpump`)
  - `StarlightPrismaticBeaconEngine` (`src/Chimera.Core/Physics/StarlightPrismaticBeaconEngine.cs` → `MainWorld.StarlightPrismaticBeacons.cs`, `/starbeacon`)
  - `WyrmfireBellowsForgeEngine` (`src/Chimera.Core/Physics/WyrmfireBellowsForgeEngine.cs` → `MainWorld.WyrmfireBellowsForges.cs`, `/wyrmfire`)
  - `MithrilAqueductSiphonEngine` (`src/Chimera.Core/Physics/MithrilAqueductSiphonEngine.cs` → `MainWorld.MithrilAqueductSiphons.cs`, `/aqueduct`)
  - `SylvanAmberResonatorEngine` (`src/Chimera.Core/Physics/SylvanAmberResonatorEngine.cs` → `MainWorld.SylvanAmberResonators.cs`, `/amberres`)
  - `ObsidianPrismGateEngine` (`src/Chimera.Core/Physics/ObsidianPrismGateEngine.cs` → `MainWorld.ObsidianPrismGates.cs`, `/prismgate`)
  - `GlacierBrineWaterwheelEngine` (`src/Chimera.Core/Physics/GlacierBrineWaterwheelEngine.cs` → `MainWorld.GlacierBrineWaterwheels.cs`, `/brinewheel`)
  - `BasaltBellowsOrganEngine` (`src/Chimera.Core/Physics/BasaltBellowsOrganEngine.cs` → `MainWorld.BasaltBellowsOrgans.cs`, `/bellowsorgan`)
  - `MoonstoneDewCondenserEngine` (`src/Chimera.Core/Physics/MoonstoneDewCondenserEngine.cs` → `MainWorld.MoonstoneDewCondensers.cs`, `/moonstone`)
  - `CinderCrucibleKilnEngine` (`src/Chimera.Core/Physics/CinderCrucibleKilnEngine.cs` → `MainWorld.CinderCrucibleKilns.cs`, `/cinderkiln`)
  - `StarIronAstrolabeEngine` (`src/Chimera.Core/Physics/StarIronAstrolabeEngine.cs` → `MainWorld.StarIronAstrolabes.cs`, `/astrolabe`)
  - `TreeGrowthAndPhenologyEngine` (`src/Chimera.Core/Ecology/TreeGrowthAndPhenologyEngine.cs` → `MainWorld.RadialHollowEarth.TreePhenology.cs`, `nature_microvoxel_tree.gdshader`)
- **Allostatic Meta-Breakthrough (`M1` — Verified `-Strict` PASS in `a514b0b`):** [`ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md`](../docs/ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md) — `CausalFluxBus`, `AllostaticPriority`, `SomaticLatentPolicy` (`MainWorld.SimulationWorker.Allostatic.cs`).
- **Theory of Everything (`M2` — Verified `-Strict` PASS in `60710f6`):** [`CHIMERA_THEORY_OF_EVERYTHING_BLUEPRINT.md`](../docs/CHIMERA_THEORY_OF_EVERYTHING_BLUEPRINT.md) — `UnifiedPotentialField`, `UnifiedCellState`, `UnifiedSomaticState` across all 5 consolidated clusters ([`THEORY_OF_EVERYTHING_AUDIT.md`](../docs/THEORY_OF_EVERYTHING_AUDIT.md)) and `C1`–`C3` tests.

---
name: chimera-feature-closer
description: >-
  Autonomous Feature Completion, Gap-Closing Relay & Visual Refinement Engine for Project Chimera.
  Triggered whenever the user says "FINISH ALL FEATURES", "FINISH FEATURE <ID>", or requests systematic closure of staged/ghost gaps.
  Iteratively audits gaps, executes multi-pass functional sprints (wiring Core sim, presentation, and gameplay controls), runs visual realism refinement passes, verifies tests, and advances sequentially through the feature manifest until zero gaps remain.
---

# Chimera Autonomous Feature Completion & Gap-Closing Engine ("FINISH ALL FEATURES")

When the user says **"FINISH ALL FEATURES"** (or selects a specific feature like **"FINISH FEATURE G4"**), Antigravity executes an autonomous, closed-loop multi-sprint relay. Instead of leaving features isolated in `src/Staging/` or disconnected as backend-only "ghost features" in `src/Chimera.Core/`, this engine systematically audits what each feature is missing to actually function in the live game, executes iterative sprints to wire it up, refines visual assets until they look high-fidelity, and verifies the game end-to-end.

```mermaid
flowchart TD
    Trigger["User: 'FINISH ALL FEATURES' / 'FINISH FEATURE <ID>'"] --> ReadManifest["1. Load Feature Gap Manifest\n(docs/FEATURE_GAP_MANIFEST.json)"]
    ReadManifest --> PickFeature["2. Select Next Unfinished Feature\n(Priority: Partial/Ghost Gaps -> Staging Modules)"]
    
    subgraph IterativeConvergence["Iterative Gap-Closing Loop"]
        PickFeature --> GapAudit["3. Detailed Gap Analysis\n(Sim link? Presentation link? Player/NPC gameplay link?)"]
        GapAudit --> Sprint["4. Formulate & Execute Surgical Relay Sprint\n- Shift 1: Wire Core Sim to 60Hz loop & VoxelWorld\n- Shift 2: Presentation Nodes & Shaders\n- Shift 3: Player Hotbar / In-World Pickaxe Trigger"]
        Sprint --> VisualCheck{"Is Feature Visual?"}
        VisualCheck -- Yes --> HeadlessCapture["5. Capture Headless Proof Screenshot\n(scripts/capture_scene_proof.ps1)"]
        HeadlessCapture --> VisualAudit["6. Multimodal Inspection (read_file)\n(Evaluate Lighting, Normals, Culling, Winding)"]
        VisualAudit --> VisualDivergence{"Visual Gap Remaining?"}
        VisualDivergence -- Yes --> VisualRefine["7. Visual Refinement Sprint\n(Tune Shaders, Texture Ramps, Splat Scales)"]
        VisualRefine --> HeadlessCapture
        VisualDivergence -- No --> TestVerify["8. Closed-Loop Test Verification\n(dotnet test Chimera.sln + Headless Boot)"]
        VisualCheck -- No --> TestVerify
    end
    
    TestVerify --> Rescan["9. Rescan Repository via scripts/audit_feature_gaps.ps1\n(Update Manifest & Radar HTML)"]
    Rescan --> RemainingCheck{"Are Remaining Gaps > 0?"}
    RemainingCheck -- Yes --> PickFeature
    RemainingCheck -- No --> Complete["10. Report 100% Convergence & Present to User"]
```

---

## 1. The Sovereign User In/Out Gatekeeping Authority

The USER holds absolute authority over what belongs in the game:
- **`INGEST <ID>` / `IN <ID>`:** Explicitly marks a staged or partial feature as APPROVED for immediate completion and integration into `MainWorld*.cs` (see `docs/MAINWORLD_FILE_MAP.md`).
- **`REJECT <ID>` / `OUT <ID>`:** Marks a feature as DEFERRED or REJECTED. It is moved to cold staging, hidden from the active gap list, and will not be ingested.
- **`FINISH ALL FEATURES`:** Instructs Commander to process all approved/un-rejected features sequentially from top to bottom.

---

## 2. The 3 Operational Gap Tiers

Every feature in `docs/FEATURE_GAP_MANIFEST.json` is categorized into one of three operational states:

1. **Partial / Ghost Gaps (`[G1]..[Gk]`):**
   - *Status:* Core C# simulation exists and passes unit tests, but is disconnected from `MainWorld*.cs`.
   - *Requirement:* Hook into the 60Hz worker loop, wire to `VoxelWorld` block edits or avatar state, and bind to player hotbar/controls or NPC hazard steering.
2. **Staging Only — Un-promoted (`[S1]..[Sk]`):**
   - *Status:* Coded in `src/Staging/<Module>/` with isolated tests; never merged into Core by Commander.
   - *Requirement:* Promote unmanaged contracts into `src/Chimera.Core/`, create presentation consumer, and hook into `MainWorld*.cs` (see `docs/MAINWORLD_FILE_MAP.md`).
3. **Live in Mainline:**
   - *Status:* Verified in Core, rendered in Godot, and interactable in authentic world seed `3249654f4f44954`.

---

## 3. The 5-Step Relay Protocol per Feature

When processing Feature $N$:

### Step 1: Gap Delta Identification
Audit what links are missing across the three foundational pillars:
- **Simulation Link:** Is the engine stepped in `MainWorld*.cs` (e.g. `MainWorld.SimulationWorker.cs`) at 60Hz? Does `VoxelWorld` pass block modifications to it?
- **Presentation Link:** Is there a Godot node, mesh instance, or shader reading from `DoubleBufferedSnapshot`?
- **Gameplay Link:** Can the player trigger or observe the effect? (e.g. pickaxe-mining an unstable cliff triggers `GranularAvalanche`; placing seeds on mud silt grows `CavernFlora`; striking with hammer shapes iron on `DwarvenAnvil`).

### Step 2: Surgical Implementation Relay
- Apply minimal, zero-allocation surgical diffs to wire the missing links.
- Respect the **Main-Thread Presentation Mutation Invariant (Incident #063)**: simulation worker threads update unmanaged primitive buffers; scene tree nodes update exclusively in `_Process`.

### Step 3: Visual Realism Convergence (For Visual Features)
For any feature affecting visuals, shaders, blocks, or models:
- Execute `powershell -File scripts/capture_scene_proof.ps1 -Scenario <scenario>`.
- Read the output image directly using `read_file` with multimodal evaluation.
- Scrutinize:
  - Backface culling (`cull_back` on solid terrain).
  - Winding order (Godot CCW / CW consistency).
  - Hue-shifted color ramps and specular sheen.
  - Zero pillow-shading, zero floating/hollow gaps.
- Execute iterative refinement passes until the asset achieves high visual fidelity.

### Step 4: Closed-Loop Verification
- Execute `dotnet test Chimera.sln -m:1 --no-restore` (100% green required).
- Verify 0-byte steady-state GC allocations.
- Verify Godot headless boot exit code 0.

### Step 5: Manifest & Radar Synchronization
- Run `powershell -File scripts/audit_feature_gaps.ps1`.
- Confirm Feature $N$ transition from `PARTIAL_GHOST_GAP` or `STAGING_ONLY` to `LIVE_IN_MAINLINE`.
- Update `wiki/presentation/presentation_coverage_matrix.md` and `docs/dashboard/feature_gap_tracker.html`.
- Advance immediately to Feature $N+1$.

---

## 4. Commander Reply Integration Standard

To keep the gap backlog perpetually visible without flooding conversational context, Commander includes the compact **Active Feature Ingestion & Gap Queue** in its reply footer:

```markdown
📋 **ACTIVE FEATURE INGESTION & GAP QUEUE** (26 Gaps Detected | See Hub: feature_gap_tracker.html)
- 🟡 **Partial / Ghost Gaps (Core Ready, Missing MainWorld Link):**
  [G1] Granular Avalanche (Hook to VoxelWorld mined scree slopes)
  [G2] Dwarf Genetics (Hook DwarfGenome & meiosis to colonist rigs)
  [G3] Dwarven Gear Assemblies (Bind gear torque transmission to hotbar placement)
  [G4] Geothermal Steam Vents (Spawn choked steam vents in cavern worldgen)
  [G5] Cavern Fungal Stages (Hook wild mycelial fruiting cycles to rock floors)
  [G6] Kinetic Sieving (Hook ground shock to boulder surface sorting)
- 🟠 **Staging Only (Awaiting Commander Promotion):**
  [S1] Magma Obsidian Quenching (Flash steam & 4.2nm scalpel vitrification)
  [S2] Fluid Slurry Erosion (Mud/silt viscous hydraulic suspension)
  [S3] Structural Crack Propagation (Stress networks & fault lines)
  [S4] Minecart Rail & Cable Hoist (Junction track switching & shaft hoists)
👉 *Say 'FINISH ALL FEATURES' or select an ID (e.g. 'FINISH G1') to initiate gap-closing relay.*
```

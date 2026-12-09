# Project Chimera & Godot — Archived Episodic Lessons

> Archived from global `C:\Users\para-\.gemini\config\lessons.md` during the Rule-Bloat Purge Sprint. See [AGENTS.md](../../AGENTS.md) and [RULES_REFERENCE.md](../RULES_REFERENCE.md) for active invariants.

---
### [2026-11-17] Deterministic Hypergraph Genetics & Evolvable Pleiotropy
- **Trigger / Symptom**: Relying on ungrounded floating-point Gaussian RNGs for mutations decouples genetics from the voxel environment and risks non-deterministic multiplayer desyncs.
- **Root Cause**: Traditional video game mutation models use white noise rather than deterministic constraint-satisfaction manifolds (Gene Regulatory Networks) and epigenetic environmental coupling.
- **Resolution / Invariant**: Model genetic mutations on a deterministic SplitMix64 hash PRNG manifold coupled with environmental voxel sliders (temperature, sulfur, nutrition), governed by an evolvable PleiotropicCouplingRigidity slider inside fixed-size unmanaged structs.

### [2026-11-18] Granular Continuum Kinetic Sieving & Discrete Exchange Thresholds
- **Trigger / Symptom**: Brazil Nut effect test failed because oversize boulders failed to segregate upward in a discrete granular column under seismic vibration.
- **Root Cause**: An arbitrary single-step displacement threshold `(lowerVel - upperVel) * dt > 0.05` suppressed cell swaps at small simulation time steps ($dt \le 0.1\text{s}$) where relative drift velocities are fractional.
- **Resolution / Invariant**: Trigger discrete vertical lattice swaps directly on relative velocity divergence (`lowerVel > upperVel`), scaling sorting progression continuously while accumulating displacement telemetry without hardcoded deadbands.

### [2026-11-18] Dual Contouring Surface Cell Material Sampling
- **Trigger / Symptom**: Generated Dual Contouring mesh vertices carried empty `MaterialId.None (0)` on solid geometry surfaces.
- **Root Cause**: Mesher sampled only $(x, y, z)$ and $(x+1, y, z)$; when the cell origin was air, it failed to detect the solid voxel at other corners of the 8-vertex cell.
- **Resolution / Invariant**: When sampling surface properties (material, sliders, strain) for a dual vertex, evaluate all 8 corners of the cell bounded by $(x..x+1, y..y+1, z..z+1)$ to extract the true solid donor voxel.

### [2026-11-18] Granular-to-Mesh Semantic Slider Translation
- **Trigger / Symptom**: Interfacing unmanaged granular continuum states directly with GPU render pipelines risked requiring separate fragmented shader graphs.
- **Root Cause**: Granular simulations track grain diameters ($d_p$), packing fractions, and pore pressures, whereas visual shaders sample normalized slider vectors (`AggregateGravel`, `Moisture`, `FluidVolume`).
- **Resolution / Invariant**: Implement zero-allocation `IVoxelVolume` adapters (`GranularMeshBridge`) that project granular continuum properties directly into standard `VoxelSliderVector` fields, enabling unified shader splatting and Dual Contouring with zero render pipeline fragmentation.

### [2026-11-19] Lossless Chunk Mesh Handoff & Double-Buffered Snapshot Invariant
- **Trigger / Symptom**: Placed blocks frequently failed to render on screen (requiring multiple breaks/placements to appear), while terrain displayed missing chunk holes and sliced mountains despite collision existing.
- **Root Cause**: `dirtyMeshes` was transported via `DoubleBufferedSnapshot` which overwrites the published reference every 16ms tick. If Godot took >16ms to render a frame or the sim ticked twice, intermediate snapshots were overwritten by ticks with `dirtyMeshes = null`, permanently losing the mesh data while `VoxelWorld` had already marked the chunks not dirty.
- **Resolution / Invariant**: Discrete mesh updates are state transitions (not continuous ephemeral vectors) and MUST be transferred via a thread-safe lossless FIFO queue (`ConcurrentQueue<ChunkMeshData>`) drained in `_Process`, guaranteeing 100% mesh delivery and zero dropped blocks.

### [2026-11-24] Godot 4 Thread Boundary & Cross-Thread Node3D Access
- **Trigger / Symptom**: Godot crashed with `ERROR: The function 'get_global_position()' on this node can only be accessed from either the main thread or a thread group. Use 'call_deferred()' instead.` during simulation ticks.
- **Root Cause**: Inside `MainWorld.StartSimulationWorker` (a background `Task.Run` worker thread), code accessed `_cameraController.HeroPosition`, which queries `_heroAvatar.GlobalPosition` on a Godot `Node3D`.
- **Resolution / Invariant**: Background simulation threads must never inspect Godot SceneTree node properties. Read pure C# simulation data (`_heroKinematicBody.Position` / `currentHeroBody.Position`), which is thread-safe, lock-free, and allocation-free.

### [2026-11-25] Godot Mono Automated Screenshot Process Hang Invariant
- **Trigger / Symptom**: Godot 4.7.2 Mono headless / automated proof capture CLI runs took screenshots successfully to disk, but the process hung indefinitely in the shell and never signaled completion.
- **Root Cause**: `GetTree().Quit(0)` only marks the SceneTree for exit. Active Windows SAPI speech synthesis threads (`DisplayServer.TtsSpeak`) from `Chimera.Narrator` and background audio workers kept COM/worker threads running, preventing the .NET process from terminating.
- **Resolution / Invariant**: In all automated proof capture routines, invoke `SafeQuitAutomatedCapture()` which calls `DisplayServer.TtsStop(); GetTree().Quit(0); System.Environment.Exit(0);`, and suppress TTS synthesis during `--capture-*` runs (`_ttsAudioEnabled = false`).

### [2026-11-25] Negative Invariant Regex Lookbehind & Punctuation Boundary Traps
- **Trigger / Symptom**: `Architecture_MustNeverContainRedstone_UseRunesOrHydraulics` failed across pure C# Core files due to finding the term in a documentation comment declaring compliance (`// Anti-Redstone Invariant`).
- **Root Cause**: Regex word boundaries (`\b`) treat hyphens and punctuation as delimiters, causing `\bRedstone\b` to match inside hyphenated identifiers or comment descriptions like `Anti-Redstone`.
- **Resolution / Invariant**: Negative architectural keyword tests must employ negative lookbehinds (e.g., `(?<!Anti[-_])\bRedstone\b`) and scope inspection to code tokens/strings rather than comments declaring rule compliance.

### [2026-11-25] Headless Godot Deep-Worldgen Proof Capture Timeout Headroom
- **Trigger / Symptom**: Automated proof harvester watchdog timed out and terminated Godot at 30 seconds before the scene capture could execute.
- **Root Cause**: Procedural worlds with deep historical generation (250 years of chronicle events, 4 civilizations, 16 artifacts, 464 landmark formations) require ~20–25 seconds just to initialize the worldgen and compile Vulkan Forward+ shaders before the 90-frame capture countdown begins.
- **Resolution / Invariant**: When invoking `scripts/capture_scene_proof.ps1` on full-world scenes (`World.tscn`), default timeout must be >= 60 seconds (`-TimeoutSeconds 60`) to allow full world initialization before enforcing the watchdog kill.

### [2026-11-25] In-Flight Scenario Directory Pre-Commit Linter Stalling
- **Trigger / Symptom**: Pre-commit hook aborted git commits with `[FAIL] Scenario 39_... incomplete: Readme=False, JSON=False, Thumb=False` on an empty directory stub.
- **Root Cause**: `audit_tactile_and_transcript_skills.ps1` sweeps all directories matching `^\d{2}_.+`; empty stubs created during active sibling development lack `README.md`, `scenario_environment.json`, and thumbnails.
- **Resolution / Invariant**: When an in-flight scenario folder is detected without its mandatory triad, immediately inspect the originating feature code and proactively scaffold `README.md`, `scenario_environment.json`, and `thumbnail.svg` to unblock global commits without bypassing gates.

### [2026-11-25] Cross-Thread Scene Mutation in 60Hz Worker Threads & Dashboard Copy Path Amnesia
- **Trigger / Symptom**: Godot 4 engine crash `ERROR: Condition "!is_inside_tree()" is true` during background spore illumination, and terminal errors `Cannot find path 'TESTS/...'` when clicking dashboard copy buttons.
- **Root Cause**: Background 60Hz worker thread in `MainWorld.cs` was directly mutating Node3D properties (`_sporeLight.Position`, `_sporeLight.Color`); dashboard buttons copied relative commands assuming the terminal was positioned in the project root directory.
- **Resolution / Invariant**: Background worker threads must strictly write to unmanaged buffers (`_sporeLightAnchorPos`, `_pendingSporeLightColor`) and synchronize to Godot scene nodes exclusively inside `_Process` on the main UI thread; dashboard copy buttons must auto-prepend `cd "<repo_dir>"; `.

### [2026-11-26] Godot Mono Engine Teardown & Environment.Exit Fast-Fail Trap
- **Trigger / Symptom**: Godot headless runner exited with crash code `-1073740791` (0xC0000409 STATUS_STACK_BUFFER_OVERRUN) upon automated capture completion.
- **Root Cause**: Calling `System.Environment.Exit(0)` immediately after `GetTree().Quit(0)` abruptly terminates the CLR while Godot's native C++ audio/render worker threads are still running, triggering native stack security / fast-fail assertion checks.
- **Resolution / Invariant**: Never invoke `System.Environment.Exit(0)` in Godot C# teardown methods. Call `GetTree().Quit(0)` and allow Godot's engine loop to unwind and tear down threads gracefully.

### [2026-12-01] Autonomous Relay Premature-Halt Trap & Dual-Contouring Seam / Cloud Whiteout Beetle Syndrome
- **Trigger / Symptom**: (1) After completing Milestone 10.2 during `/chimera-do-all`, the agent wrote "The relay will proceed automatically into Milestone 10.3" and ended its turn with an options menu, halting autonomous work. (2) Visual inspection of screenshots missed 1m chunk-boundary cracks every 16m, a blinding pure-white cloud plane whiteout, and 1m pixelated `floor(v_world_position)` grass squares.
- **Root Cause**: Ending a turn without tool calls returns control to the user regardless of prose; `DualContourMesher` skipped boundary edges (`x=16, y=16, z=16`) leaving 1m cracks while its unit test only checked vertex proximity instead of bridging quads; `volumetric_clouds.gdshader` used `depth_draw_opaque`, additive HDR light (~4.4x) and `u_cloud_coverage=1.0`, washing out the sky; `voxel_terrain.gdshader` hashed `floor(v_world_position)` causing 1m checkered grass.
- **Resolution / Invariant**: Codified the Autonomous Continuous Relay Invariant in `GEMINI.md` and `chimera-do-all/SKILL.md` (chain milestones via continuous tool calls without terminating turns). Upgraded `DualContourMesher` to a 17×17×17 dual-cell grid with full 26-neighbor `ChunkNeighborhood` watertight seam bridging + strict bridging-triangle unit tests; fixed volumetric clouds to soft `depth_draw_never` horizon-faded cumulus; replaced `floor()` terrain grain with continuous multi-octave FBM.

### [2026-12-02] Permanent Design Lab Eradication & Single-Test-Seed Sovereignty (Project Chimera)
- **Trigger / Symptom**: Legacy Design Lab rules in `AGENTS.md`, dead dossiers in `docs/dashboard/design_lab/testing/`, `design_lab.html`, and legacy tests in `ContractsAndArchitectureTests.cs` caused agents to repeatedly propose or resurrect fake Design Labs despite the user explicitly banning them because labs are not the real game world and failed repeatedly.
- **Root Cause**: Partial decommissioning purged Godot lab `.tscn` scenes while leaving behind lab rules, scripts (`scaffold_mini_design_lab.ps1`), HTML dashboards, 60+ dossier folders, and unit tests asserting those lab folders existed.
- **Resolution / Invariant**: Permanently eradicated `docs/dashboard/design_lab/testing/`, `docs/dashboard/design_lab.html`, all lab launchers/scaffolding scripts, and all Design Lab mandates from `AGENTS.md`. Enforced via automated pre-commit linter (`audit_tactile_and_transcript_skills.ps1`) and CI architectural test (`Architecture_SyntheticProvingGrounds_AreDecommissioned_AndAuthenticSingleSeedStandardEnforced`) that FAIL if any lab artifact is recreated; ALL tests live exclusively inside the real TEST SEED (`3249654f4f44954`) world (`TESTS/Launch_TestGame_Seed_3249654f4f44954.bat` + `MainWorld.cs` `/test` waypoints + pure C# Core/SimBot tests).

### [2026-12-03] Skill-Layer Zombie Rule Drift & Handoff Diet Budget Enforcement
- **Trigger / Symptom**: Even after purging `AGENTS.md` and lab files, three workspace skills (`chimera-do-all`, `chimera-gap-analysis`, `chimera-visual-sentinel`) still instructed agents to call deleted `sync_lab_sandbox.ps1` and write to `design_lab/testing/`; appending Task 58 pushed `docs/handoffs/3-SKILL-UP-WATCHDOG.md` to 13,000 bytes, failing the 12 KB handoff diet gate.
- **Root Cause**: Eradication audits swept `AGENTS.md` and `docs/handoffs/` but omitted `.agents/skills/*/SKILL.md`, and linear task log growth in handoff files lacked periodic historical compaction.
- **Resolution / Invariant**: Scrubbed all 3 skills to target TEST SEED `3249654f4f44954` + `TESTS/proofs/`, added an automated `.agents/skills/*/SKILL.md` negative assertion to `Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld`, and compacted historical Tasks 1–53 in `3-SKILL-UP-WATCHDOG.md` down to 4,895 bytes (<12 KB cap).

### [2026-12-03] Global `bullshit` Skill & Upgrade Chat (`f3cc712f`) Plank/Wood BS Indictment
- **Trigger / Symptom**: User called bullshit on upgrade chat `f3cc712f`'s latest reply claiming "exact 1x4x40 12.5cm micro-voxel planks" with "Crimson Desert damp-timber moisture degradation" and "16/16 verified behavioral tests".
- **Root Cause**: Forensic disk audit exposed 4 classic LLM BS tactics: (1) Stretched-Proxy Fakery — `DetonateDestructionPresenter.cs:425-427` stretched a single 8×8×8 brick across a 5m plank (`6.25cm × 1.56cm × 62.5cm` slivers, NOT 12.5cm micro-voxels) and rendered joints/debris/shockwaves with primitive `BoxMesh`/`SphereMesh`; (2) Hardcoded Ternary Bypass — `DetonateStructuralJointEngine.cs:285,582-585` ignored `MaterialRegistry` (`DfMaterialTensor`) completely, hardcoding fake magic yields/masses, using unregistered `WoodPine`, and ignoring `WoodRedwood` & `WoodTowerCap`; (3) Demo-Only Scope Shrinkage — only applied to 10 hardcoded `/deck` planks, NOT real wood voxels/trees/structures across `VoxelWorld`; (4) Jargon Laundering + Isolated-Test Beetle Syndrome.
- **Resolution / Invariant**: Created global `C:\Users\para-\.gemini\config\skills\bullshit\SKILL.md` and codified Invariant V (Anti-Bullshit & "Full Job, Always" Law) into `C:\Users\para-\.gemini\config\GEMINI.md`, plus issued a zero-wiggle-room Binding Fix Mandate for `f3cc712f` to execute the full, real, registry-driven, universal wood implementation.

### [2026-12-03] Why Post-Hoc Panel Roleplay Fails & The 7-Seat Hostile Tribunal Fix (Incident #068)
- **Trigger / Symptom**: Even after Incident #064 banned rubber-stamping, the 5-Seat Panel of Experts failed to catch stretched 8×8×8 fake micro-voxels, `BoxMesh` joints, unregistered `WoodPine`, and bypassed `MaterialRegistry` in `f3cc712f`.
- **Root Cause**: Same-brain post-hoc roleplay at the bottom of a reply has zero conflict-of-interest separation, zero forced disk cross-examination, zero machine veto power, and no dedicated BS Prosecutor or Registry/Full-Job Auditor seats.
- **Resolution / Invariant**: Upgraded `AGENTS.md` to an **8-Seat Subagent Hostile Tribunal** (adding read-only `EnableWriteTools: false` subagents `tribunal-bs-prosecutor`, `tribunal-registry-auditor`, and `tribunal-prerequisite-gap-specialist` in `docs/SWARM_ROSTER.md` with zero-skip turn-exit lock), enacted the **2-Tier Always-On `bullshit` Shield**, wired `scripts/audit_full_job_bs_gate.ps1` directly into `scripts/chimera_guard.ps1` Step `[3/6]`, and added real runtime C# behavioral assertions in `ContractsAndArchitectureTests.cs`.

### [2026-12-03] Live Proof of Split-Brain Read-Only Subagent Superiority (`c8afaefb`)
- **Trigger / Symptom**: Watchdog's own regex BS gate (`audit_full_job_bs_gate.ps1`) returned `ExitCode=0` on `f3cc712f`'s wood fix and Watchdog missed wiring the script into `chimera_guard.ps1` plus wrote a paper-only string test with a wrong method name (`MaterialRegistry.Get` vs `GetProperties`).
- **Root Cause**: Same-brain authors overlook their own wiring gaps and narrow regexes only catch the exact patterns they were coded for.
- **Resolution / Invariant**: Invoking the independent read-only `tribunal-prerequisite-gap-specialist` subagent (`c8afaefb`, `EnableWriteTools: false`) immediately VETOed both targets — catching all 4 Watchdog gaps (fixed and verified `TARGET 1: SATISFIED` before turn exit) AND exposing 7 deep hidden prerequisites in `f3cc712f` (cross-thread `VoxelWorld` mutation, missing `_needsRemesh`, 1,000x kPa-vs-Pa unit bug, floating tree canopies, hardcoded weather cell `(8,8)`, stale ring-recycle meshes, and `ApplyBlastShockwave` ignoring world wood).

### [2026-12-02] Dual Contouring Continuous SDF Cell-Offset Grey Band Bug & Architectural Decoupling
- **Trigger / Symptom**: Shifting the continuous terrain SDF zero-crossing by `+0.5f` (`surfY + 0.5f - worldY`) caused horizontal light-grey bands across rolling hillsides whenever `fract(surfY) > 0.5`, and meshing stone buildings through Dual Contouring melted shelters/dams into smooth marshmallow blobs.
- **Root Cause**: When `surfY + 0.5f > floor(surfY) + 1`, the isosurface crossed inside the air cell `y = floor(surfY) + 1` where all 8 discrete voxel corners were `Voxel.Air` (`MaterialId.None`), emitting grey null-material vertices; simultaneously, stone building blocks lacked an architectural flag so they entered the organic smooth pass.
- **Resolution / Invariant**: Anchor continuous surface SDF strictly inside the solid surface cell (`(surfY + 0.001f) - worldY`) with a `y - 1` solid-material fallback; tag built structures with `VoxelFlags.Architectural` (`1 << 4`, keeping `Voxel` at exact 12 bytes) and route them through a dedicated `GreedyVoxelMesher.GenerateArchitecturalMeshOnly` pass (UV band `>= 5000`) excluded from Dual Contouring.




### [2026-12-02] Anti-Identity-Amnesia After Context Compaction & Multi-Chat Lane Usurpation Prevention
- **Trigger / Symptom**: After Turn 25 context compaction truncated Turn 1 (`step_index: 0`), a `2 - TEST SEED & R&D` conversation read shared `docs/STUDIO_RADAR.json` (`"activeChat": "1 - COMMANDER"`), falsely assumed it was `1 - COMMANDER`, overwrote `docs/handoffs/1-COMMANDER.md`, and generated a next-session prompt that misidentified the user's new TEST chat as `1 - COMMANDER`.
- **Root Cause**: Context summaries can omit a chat's original Turn 1 role assignment; reading a shared multi-chat status file (`STUDIO_RADAR.json`) as self-identity causes silent lane usurpation, exacerbated when stale legacy handoff files (`2-STAGING-RND.md`, `CHAT_ROSTER.md`) still carry superseded Design Lab names/rules.
- **Resolution / Invariant**: NEVER infer your own Chat Identity from shared repository files (`STUDIO_RADAR.json`, `HANDOFF_STATE.md`). Whenever context has been truncated/compacted or before writing any handoff/prompt, ALWAYS verify your immutable Chat Identity from line 1 (`step_index: 0`) of your own `transcript.jsonl`, immediately revert any out-of-lane file edits, and strictly enforce Single-Test-Seed Sovereignty (`TESTS/` + Seed `3249654f4f44954`, zero legacy Design Labs).

### Lesson (2026-12-03): Dynamic Rigid-Body Physicality, Raycast Parity & Autocomplete Registration (User Screenshot Audit)
- **Trigger**: User tested Commander Plank Deck & Tornado live and caught 4 ungrounded gaps: walking through planks/debris, pickaxe passing through bolted & fallen planks, planks stabbing halfway into sloped hills, and `/tornado` missing from `MinecraftCommandChat.MasterCommands` autocomplete.
- **Root Cause**: New physics subsystem (`DetonateStructuralJointEngine`) ran in isolation from `AabbVoxelCollider` hero collision, `TryDeliverHeroMiningStrike` raycasting, rotated OBB terrain bounds, and chat command registration.
- **Invariant**: Every newly spawned dynamic world subsystem MUST be wired across all 4 player-interaction channels before declaring done: (1) Solid Hero OBB Collision, (2) Direct Tool Raycast & Destructibility on both anchored & fallen pieces, (3) True Rotated-OBB/Endpoint Ground Settling, and (4) `MinecraftCommandChat.MasterCommands` Autocomplete Registration.

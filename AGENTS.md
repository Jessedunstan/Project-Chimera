# Project Chimera — Always-On Agent Rules

> **Unabridged Reference:** For full historical rationale, whitepapers, and extended definitions, see [docs/RULES_REFERENCE.md](docs/RULES_REFERENCE.md).
## 0. CRITICAL CORE & 12 UNBREAKABLE LAWS
- **Law I (Model-View Invariants):**
  - Pure C# Core: ZERO Godot or audio references in `Chimera.Core` (`System.Numerics` only).
  - Discrete 60 Hz ticks (`ulong microTickIndex`); zero variable float `deltaTime`.
  - Zero steady-state heap allocations in inner loops (`Span<T>`, unmanaged structs).
  - Snapshot isolation: Presentation reads simulation state solely via `DoubleBufferedSnapshot<T>`.
- **Law II (Tactile Sandbox Primacy):**
  - Interactive 3D voxel gameplay ALWAYS precedes narrative/voice/dialogue polish (§10.5).
  - Foundational exploration (deep 3D caverns, block placement, fluid visuals) must function first.
- **Law III (Definition of Done & Paired Relays):**
  - No feature is complete until ALL exist: (a) Core contract + unit tests (pure C#, 60 Hz, 0 alloc), (b) Godot presentation consuming via snapshot, (c) player-facing control or visible effect, (d) green `dotnet test Chimera.sln` + headless boot, (e) wiki + handoff sync (§19).
  - Paired relays (Core -> Godot -> verify) required; never stop at backend-only or visual-only.
- **Law IV (Voxel Primacy & Ground Clearance):**
  - Physical structures MUST exist as real discrete voxels in `VoxelWorld` with authentic `MaterialId`.
  - Primitive Godot mesh mockups (`BoxMesh`, `CylinderMesh`) pretending to be architecture are strictly prohibited (§4).
  - Solid Voxel Backface Culling & Winding: `cull_back` mandatory on solid terrain, strict CCW winding, hero camera Z-slice isolation.
  - Procedural spawn resolved within ±500m of origin with solid footing and 2-block open-air headroom.
  - Player positions across game sessions persist via `PlayerSessionPersistence`.
- **Law V (Zero Hardcoding):**
  - Spatial coordinates, elevations, and entity spawns derive procedurally from world seed, continuous noise, or `VoxelWorld.GetSurfaceElevation(x, z)`. Physical behaviors derive from `SliderId` or yield tensors (§14).
  - Allowable constants: hardware input keys, UI layout bounds, math/physics conversion factors (`PI`, `G = 9.81f`, `60Hz`), fixed buffer capacities. Zero magic numbers.
- **Law VI (Evidence-Before-Claims):**
  - Verify repo state this turn with tools (`git status`, file timestamps, `dotnet test`).
  - `git status` uncommitted (`M`/`??`) means uncommitted, NOT that another chat is actively editing.
  - Live activity requires an active lock, recent `LastWriteTime` (< 5m), or user confirmation.
  - Never delete, restore, or overwrite files you did not create without asking the user first.
  - If unverified, state "unverified" (§20).
- **Law VII (Zero Silent Rejection):**
  - Agents and panels never silently drop or omit requested features.
  - Present technical friction + engineering mitigations to the user. The USER holds absolute authority (§9).
- **Law VIII (Universal Avatar Kinematics, Standard Controls & Anti-Fake-Control Mandate):**
  - Standard controls immutable: WASD move, SPACE Jump, Shift sprint, Ctrl crouch, Left-Click tool strike/mine, Right-Click hotbar use/place, 1-9/Wheel select hotbar.
  - Universal Camera Swap Key is [V]: [V] (or [F5]) toggles Hero First-Person and Commander Orbit mode. [Tab] freed for scene switching / menus.
  - Re-mapping buttons to arbitrary debug triggers ([H] batch harvest, [F] flood, [G] speed, [SPACE] blow dam, [M] spawn magma) strictly prohibited.
  - Real gameplay actions occur in-world (pickaxe-mine dam to breach; ignite in-world TNT blocks; select seeds & right-click silt to plant). Simulation pause/unpause toggles with [P].
  - Out-of-game simulation overrides MUST be accessed strictly via Command Chat [T] / [/] or clickable UI overlays, never polluting character locomotion keys. Build real kinematic/inventory system or state: 'Waiting on Mainline to finish <system>'.
- **Law IX (Embodied Agency, Causal Grounding & Anti-Ghost-Action Mandate):**
  - Logical & Physical Grounding: Every interaction must make sense across Code, Sim, and Presentation layers (ask "what, with what, why"). Ghost camera actions prohibited; avatar arms and tools must be physically modeled and visibly rendered with kinematic contact animation.
  - Zero Floating Damage Constants: Excavation/damage derives from striker parameters (mass, velocity, area, sharpness, material) evaluated against yield/fracture tensors via `UniversalKineticStrikerEngine`. Bare hands striking granite reflect flesh mechanics (high deflection, zero fracture, recoil). No magical block deletion.
- **Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate):**
  - Discrete Micro-Voxel Topology: Items/entities sculpted from discrete micro-voxels (no primitive `BoxMesh`/`CylinderMesh` mockups).
  - Pixel Art & Color Theory: Enforce hue-shifted ramps (warm $+H$ highlights, cool $-H$ shadows), 3:1 contrast, zero pillow-shading.
  - Causal Mass Conservation & Sharpening: Tool mass derives from micro-voxel count $\times$ density ($m = \sum V_i \rho_i$). Sharpening grinds tip voxels inward, concentrating contact area $A_{\text{tip}}$ ($45\text{mm}^2 \rightarrow 12\text{mm}^2$) in `UniversalKineticStrikerEngine`.
  - Ergonomic Viewmodel Rigging: 35°–45° canted grip with no-clip depth isolation. Audited by local vision models (`moondream`/`ollama`).
- **Law XI (The DF TEST — Authentic Dwarf Fortress Simulation):**
  - Universal DF Depth: Features and abilities must pass the DF TEST (authentic anatomy, claws, muscle work, lung capacity).
  - Substrate Realism: Animals cannot dig stone; burrowing restricted to `MaterialCategory.Soil`. Excavation requires multi-tick work with debris.
  - Siphon Architecture & Zero-Box Fluid Invariant: Burrows feature inverted U-bend siphon air-traps. Hardcoded exclusion boxes (`IsInsideActiveAirPocket`) prohibited; air pockets stay dry via unvented solid roofs and hydrostatic equilibrium.
- **Law XII (Zero-Blind-Handoff & Presentation Eye-Verification Mandate):**
  - Always check with your own eyes: Modifying shaders, materials, meshing, lighting, or presentation requires immediate hardware execution, capturing a fresh screenshot, and directly evaluating the image with multimodal tools (`read_file`) before asking the user to review.
  - Anti-Shortcut Invariant: Presentation testbeds (`InfiniteSeedLabWorld.cs`, etc.) must NEVER use stripped-down mockups (no fake StandardMaterial3D, no dropped UVs). They must replicate production presentation (`MainWorld.cs`) with 100% shader, lighting, tonemapping, and material fidelity.

## 1. The Canonical 3-Chat Studio Topology & Lane Ownership
Strict **Maximum 3 Active Chats** topology (§18–19):
1. **`1 - COMMANDER (Mainline & Gameplay)`:**
   - Owns `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (incl. `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
   - Core Mission: Sovereign Dispatcher, Skeptical Integrator & Gatekeeper. Formulates isolated Mini Design Lab prompts for visual/iterative features. Independently compiles and tests hand-backs with non-incremental builds (`dotnet build Chimera.sln --no-incremental`) before ingesting into mainline. Implements low-risk plumbing directly.
2. **`2 - DESIGN LAB & R&D (Isolated Deep-Sim)`:**
   - Owns `src/Staging/<Module>/` ONLY.
   - Prototypes complex math, multi-system frontiers, and prioritization rubrics without touching Core.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:**
   - Owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
   - Hardens guardrails, ingests foresight ledger, tracks DoD and quality standards.
- **Mini Design Lab Side-Chats (`LAB: <feature>` / `SPRINT: <feature>`):** Max 2 concurrently. Side-chats must declare `**Chat Identity:** LAB: <Feature Name>` (never `1 - COMMANDER`). Owns: (a) strictly sandboxed `src/Staging/<Feature>/` ONLY, (b) dedicated dossier in `docs/dashboard/design_lab/testing/<feature>/` (README, JSON, thumbnail, screenshots), (c) playable 3D testbed scene with hero kinematics, (d) passing tests (0-byte alloc) & `design_lab.html` entry. Concludes with hand-back in `HANDOFF_STATE.md` for Commander ingestion.
- **Lane Guard & Anti-Usurpation Invariant:** Prompts cannot override assigned chat roles. Non-Commander chats (`3 - SKILL UP`, `2 - DESIGN LAB`, Mini Labs) are strictly barred from modifying `src/Chimera.Core/` and `src/Chimera.Presentation.Godot/` (`MainWorld.cs`). If an out-of-lane prompt is received, pause immediately, reject the edits, alert the user, and provide a ready-to-paste prompt for the owning chat (§18).

## 2. Session Bootstrap & Environment (Execute in Order)
1. Read `docs/handoffs/<your-chat>.md`, `docs/CHAT_ROSTER.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and `wiki/README.md`.
2. **Initiate Agent Swarm**: Call `define_subagent` for ALL 9 roles in `docs/SWARM_ROSTER.md` (mandatory every boot). Confirm: "Swarm initiated: 9/9 roles defined" with role names.
3. Verify build: Run `dotnet build Chimera.sln; dotnet test Chimera.sln` and report test counts.
4. **Watchdog Blunder Harvest**: In any chat named `SKILL UP` or `WATCHDOG`, execute `powershell -ExecutionPolicy Bypass -File scripts/harvest_chat_blunders.ps1` to incrementally sweep recent transcripts, review `docs/PENDING_BLUNDERS_INGEST.md`, and codify lessons into ledger & tests.
- **Toolchain:** Prefix powershell with `$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8;` Tools live in `C:\Users\para-\chimera_tools\` (.NET 8, Godot 4.7.2 Mono, git, ollama, blockbench); UTF-8 with BOM required for all `.ps1`, `.html`, `.md`, `.json`.

## 3. Mandatory Reply Structure & Concurrency Protocols
Every assistant response across ALL chats MUST follow this exact structure (§7):
1. **Header (Lines 1–4):**
   - **Line 1 (Prompt Counter):** `🔢 **PROMPT COUNTER: [Prompt <Turn> / 30]** — <30 - Turn> prompts remaining (<HealthStatus>)` (At Turn >= 25: `⚠️ 🔢 ... — HANDOFF IMMINENT`).
   - **Line 2 (Pipeline Banner):** `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready/Escalated> | Next Stage: <Role> | Complexity: <Low/Med/High>`
   - **Lines 3–4 (Identity):** `**Chat Identity:** <Canonical Chat Name>` and `**Core Mission:** <1-line summary>`.
2. **Zero Numbered-List Collision Rule & Deduplication:** Bullets (`-`/`•`) for critiques; numbers (`[1]`, `[2]`) EXCLUSIVELY for selectable user options (§7.2). Pre-Suggestion Deduplication: Audit existing scripts, tools, and docs before offering options to prevent menu-padding busywork (Incident #053).
3. **Concluding Blocks:** Continuous Safety Assessment, Panel of Experts Review (5 seats), Summary of Actions, Next Steps, and mandatory `👉 WHAT I EXPECT FROM YOU NEXT` (in `1 - COMMANDER`, end with standing option `[R]` to sweep & ingest `HANDOFF_STATE.md`, and summarize Active Feature Gap Queue from `docs/FEATURE_GAP_MANIFEST.json` for user IN/OUT gatekeeping via `chimera-feature-closer`).
4. **Retirement & Local Commit Mandate:** Specialized chats auto-commit verified green work upon sprint completion without prompting. ONLY `1 - COMMANDER` prompts for mainline integration commits (§13). All chats pulse `docs/STUDIO_RADAR.json` (<50 tokens).

## 4. Learning Ledger & Permanent Codification Mandate (Unbreakable Invariants §4, §17, §20)
- **Solid Voxel Backface Culling & Winding Invariant:** `cull_back` mandatory on solid terrain, strict Godot CW front-facing winding, hero camera Z-slice isolation (§4).
- **Voxel Slicing Solid Cap Invariant:** GPU discard slicing (`u_slice_y`) exposes hollow holes unless top cap faces are generated. When `u_slice_y < 200`, `VoxelSliceCapRenderer` generates solid top cap quads for cut solid blocks with solid blocks above (`current.IsSolid && above.IsSolid`), using authentic material vertex colors with DF cutaway cap darkening (`0.38f`) and CW winding (§4).
- **Emergent Real-Physics Testing Over Hardcoded Scripting Invariant:** Proving grounds, scenario testbeds, and simulation tests must NEVER fake emergent phenomena via hardcoded bounding-box fill loops, coordinate clamping, or artificial teleports. Disasters must emerge via continuous simulation (pressurized hydrology, yield tensors) (§4, §14, §17).
- **Reference Project Excavation Mandate:** When the user references 'Game Mash' or past code, agents must inspect actual source files on disk (`C:\Users\para-\Downloads\Game Mash\src\`) rather than improvising naive workarounds (§20).
- **Staging Proving Grounds & Hub Testing Invariant:** Every R&D feature MUST provide a pre-built 3D test scenario and dedicated folder under `docs/dashboard/design_lab/testing/<feature>/` with brief, scenario spec, and thumbnail (§17).
- **Visual Verification Feed & Real-Seed Invariant:** Staging scenarios must capture before/after screenshots to their testing folder, maintain chronological audit feed in `design_lab.html`, and provide direct zero-menu launch into real-seed voxel terrain with hero avatar kinematics (§4, §17).
- **Natural Hazard Sensing & Anti-Den Mandate:** Constant cyclic rain clocks and creature hibernation dens are strictly excluded. The world experiences emergent natural disasters (flash floods, tremors). Creatures dynamically sense environmental hazard gradients (flooding triggers fleeing upward; tremors trigger evacuating unstable overhangs) (§14, §17).
- **"Best Way" Research & Synthesis Mandate:** Triggered on "BEST WAY", "how other games do it", or optimal design requests: (1) live web search of state-of-the-art reference implementations, (2) cross-referencing repository research and past transcripts, (3) 5-seat Panel of Experts deliberation, and (4) delivering sleek, evidence-backed implementation (§17).
- **Tri-Council Alignment & Anti-Shortcut Review Mandate:** Proposed architectural shifts, physical rules, or mechanical implementations MUST be explained to the 3 Chat Leaders and evaluated by the 5-Seat Panel of Experts. Prove: zero hardcoding, zero magic numbers, zero artificial shortcuts, and 100% algorithmic derivation (§1, §9, §17).
- **Adversarial Panel of Experts Mandate & Anti-Rubber-Stamping Invariant (Law V, VII, IX & Incident #064):** The 5-Seat Panel of Experts (Physics, Geology, Gameplay, Performance, Sentinel) MUST NOT rubber-stamp designs. Each expert must aggressively scrutinize, dissent, catch conservation-of-mass/geology/keymap/allocation flaws, and mandate superior physical/architectural alternatives.
- **Mandatory Root-Cause Forensic Protocol ("How Did This Happen?"):** Whenever asked "how did this happen?" or when an error occurs, provide: (1) Exact Forensic Narrative (chronology, false assumptions, drift); (2) Key Lessons Learned; (3) Permanent Prevention System enacted in repo.
- **Asynchronous Sprint Hand-Back & Commander Multi-Sprint Ingest Mandate:** Side-chats write hand-backs to `HANDOFF_STATE.md` tagged `READY FOR COMMANDER ARCHIVE` with a 1-line command. Commander sweeps `HANDOFF_STATE.md` on `refresh`/`[R]`, ingesting completed slices, updating `docs/MASTER_PLAN_SYNC.json`, running tests, and archiving hand-backs (§1, §17).
- **Proactive Better-Way Scanning & Friction Elimination Mandate:** Continuously scan workflows, tooling, and ergonomics for friction points. Proactively identify superior alternatives (file-backed buses over copy-paste, 1-key triggers) and surface prioritized workflow upgrades on review (§17).
- **Pre-Suggestion Deduplication Mandate:** Before offering options in `👉 WHAT I EXPECT FROM YOU NEXT`, agents MUST audit existing scripts, tools, dashboards, and past milestones. Prohibits offering options for features that already exist, and prohibits inventing administrative busywork to pad a menu template (§17, Incident #053).
- **Mini Design Lab Proving Ground Sprints Mandate:** Major features must be proven in an isolated Mini Design Lab before mainline merge: (1) isolated staging + 100% green tests, (2) interactive 3D testbed, (3) automated screenshot captures in `docs/dashboard/design_lab/testing/<feature>/`, (4) updated `design_lab.html`, and (5) file-backed hand-back in `HANDOFF_STATE.md`.
- **Multi-Benefit Feature Synergy & Mini-Lab Dispatch:** Features must never be pure visual veneers (e.g. Fog of War providing visual fidelity, anti-cheat Z-slice occlusion, and memory culling). Features requiring visual/physical tuning must be dispatched to Mini Design Labs (`src/Staging/<Feature>/`); Commander focuses on dispatch and verified ingestion (§1, §4, §17).
- **Dwarf Subterranean Acclimation Invariant:** Subterranean claustrophobia does NOT apply to dwarfs in vaulted stone caverns (only in < 3x3 quarters or crawlways). Humans and elves suffer claustrophobia underground without sky visibility or under low ceilings (<= 2 voxels) (§4, §14).
- **Continuous Frame-Budget Regression Mandate:** Code additions must include performance tests verifying: (a) zero steady-state heap allocations, (b) execution within 60Hz discrete frame budget (<16.66ms total, <2.0ms per sub-sim), and (c) absence of catastrophic framerate degradation under load (§4, §15).
- **Universal Kinematic Embodiment Mandate:** Visual entities and active geometry require mutual swept collision. Every actor must possess authoritative `KinematicBodyState` and evaluate locomotion via `AabbVoxelCollider.Step` (no naive translation). Airborne bodies experience gravitational acceleration ($g \ge 9.81\text{ m/s}^2$) and friction damping (§4, §15).
- **Autonomous Presentation-Simulation Parity Audit Mandate:** Every Design Lab and sprint must audit whether Presentation (shaders, meshes, cues, viewmodel, HUD) accurately represents ALL simulation aspects. Maintain Presentation Coverage Matrix, embed automated tests, and display visual proof in testbeds (§4, §17).
- **Mandatory Real-Seed Whole-World Testbed Invariant & Synthetic Box Ban (Law IV & Law V §4, §17, Incident #054):** Synthetic boxes/boundary walls (`Math.Abs(x) == 16`) are permanently banned across all labs. All proving grounds must run in infinite streaming procedural terrain (`VoxelChunkStreamer` + `VoxelWorld` Seed `1337UL`) where fluids flow down natural spillways to authentic sinks.
- **Dual-Registry Bidirectional Parity Invariant (Law I, Law III & Law IX §4, §17):** 100% bidirectional parity between Core and Godot. Every `SimItemArchetypeId` in Core must possess discrete micro-voxel topology in `MicroVoxelItemCatalog`, and every visual item maps to an unmanaged `SimItemInstanceRecord` tracking 64-bit `InstanceId`, ownership (`OwnerEntityId`/`HolderEntityId`), and mass wear. Enforced by `Architecture_ItemSimAndPresentation_MustHaveExactBidirectionalParity` on CI.
- **Multi-Chat Blunder Harvester Invariant:** Chats named `SKILL UP` or `WATCHDOG` sweep conversation transcripts on disk incrementally via watermark tracking, ingesting corrections into ledger & tests (§1, §17).
- **Strict Anti-Redstone Invariant:** Redstone is permanently banned. Automation operates strictly via Dwarven Runes or mechanical hydraulics (§4, §20). When corrected or finding an error, immediately codify into `AGENTS.md`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, and add automated tests in `ContractsAndArchitectureTests.cs`.

## 5. Progressive Disclosure Skill Directory
Specialized runbooks live in `.agents/skills/<skill>/SKILL.md`:
- **Architecture & Gates:** `chimera-invariants`, `chimera-bridge-sentinel`, `chimera-benchmark-guard`, `chimera-spatial-profiler`, `chimera-structural-guard`, `chimera-chaos-fuzzer`, `chimera-prioritizer`, `chimera-visual-sentinel`, `chimera-voxel-artistry`.
- **Lifecycle & Routing:** `chimera-flow`, `chimera-do-all`, `chimera-feature-closer`, `chimera-prompt-router`, `chimera-traffic-controller`, `chimera-relay-slice`, `chimera-swarm-protocol`, `chimera-checkpoint-handoff`, `chimera-wiki-manager`, `chimera-best-way`, `chimera-assessor`, `chimera-ideator`, `chimera-researcher`, `chimera-core-integrator`, `chimera-tactile-parity`, `chimera-sentinel`, `chimera-toolchain`, `chimera-gap-analysis`, `chimera-voice-narrator`.
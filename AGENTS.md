# Project Chimera — Always-On Agent Rules

> **Unabridged Reference:** For full historical rationale, whitepapers, and extended definitions, see [docs/RULES_REFERENCE.md](docs/RULES_REFERENCE.md).

## 0. CRITICAL CORE & 10 UNBREAKABLE LAWS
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
  - Standard controls are immutable: WASD move, SPACE is strictly Jump, Shift sprint, Ctrl crouch, Left-Click tool strike/mine, Right-Click hotbar item use/place/plant, 1-9/Wheel selects hotbar slots.
  - Universal Camera Swap Key is [V]: Pressing [V] (or [F5]) toggles between Hero First-Person and Commander Orbit mode. [Tab] is strictly freed for scene switching / menus.
  - Re-mapping buttons to arbitrary debug triggers ([H] batch harvest, [F] flood, [G] speed, [SPACE] blow dam, [M] spawn magma out of thin air) is strictly prohibited.
  - Real gameplay actions occur in-world (walk up & pickaxe-mine a dam to breach it, or ignite in-world TNT blocks with 3-second fuse timers; select seeds & right-click silt to plant). Simulation pause/unpause toggles with [P].
  - Out-of-game simulation overrides MUST be accessed strictly via Minecraft-style Command Chat [T] / [/] or clickable UI overlays, never polluting character locomotion keys. If an avatar capability is missing, chats must build the real kinematic/inventory system or state: 'Waiting on Mainline to finish <system>', never fake it in for a test.
- **Law IX (Embodied Agency, Causal Grounding & Anti-Ghost-Action Mandate):**
  - Logical & Physical Grounding: Every interaction must make sense across Code, Sim, and Presentation.
  - Visible Avatar Hands & Tools: Ghost camera actions prohibited. Player/actor arms and equipped tools must be physically modeled and visibly rendered with kinematic swing/contact animation.
  - Zero Floating Damage Constants: Excavation/damage derives from physical striker parameters (mass, velocity, area, sharpness, tool material) evaluated against yield/fracture tensors via `UniversalKineticStrikerEngine`. Bare hands striking granite reflect flesh impact mechanics (high deflection, zero fracture, recoil). No magical block deletion.
- **Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate):**
  - Discrete Micro-Voxel Topology: Items/tools/entities must be sculpted from authentic discrete micro-voxels (never primitive Godot `BoxMesh`/`CylinderMesh` mockups).
  - Pixel Art & Color Theory Discipline: Strictly enforce hue-shifted ramps (warm $+H$ highlights, cool $-H$ ambient shadows), 3:1 edge-to-plane contrast, and zero pillow-shading.
  - Causal Mass Conservation & Sharpening: Physical tool mass derives from micro-voxel count $\times$ material density ($m = \sum V_i \rho_i$). Sharpening grinds tip voxels inward, decreasing mass while concentrating contact area $A_{\text{tip}}$ ($45\text{mm}^2 \rightarrow 12\text{mm}^2$) in `UniversalKineticStrikerEngine`.
  - Ergonomic Viewmodel Rigging: Natural 35°–45° canted grip perspective with no-clip depth isolation. Audited by local multimodal vision models (`moondream`/`ollama`).

## 1. The Canonical 3-Chat Studio Topology & Lane Ownership
Strict **Maximum 3 Active Chats** topology (§18–19):
1. **`1 - COMMANDER (Mainline & Gameplay)`:**
   - Owns `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (incl. `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
   - Core Mission: Sovereign Dispatcher, Skeptical Integrator & Gatekeeper ("Trusts No One & Tests Everything Independently"). Formulates isolated Mini Design Lab prompts for features needing visual/iterative proof. Never trusts side-chat claims of green tests; independently compiles and tests hand-backs with non-incremental builds (`dotnet build Chimera.sln --no-incremental`) before ingesting into mainline. Implements low-risk plumbing directly.
2. **`2 - DESIGN LAB & R&D (Isolated Deep-Sim)`:**
   - Owns `src/Staging/<Module>/` ONLY.
   - Prototypes complex math, multi-system frontiers, and prioritization rubrics without touching Core.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:**
   - Owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, `scripts/`.
   - Hardens guardrails, ingests foresight ledger, tracks DoD and quality standards.
- **Mini Design Lab Side-Chats (`LAB: <feature>` / `SPRINT: <feature>`):** Max 2 open concurrently. Dispatched by Commander or Design Lab. Each operates as an isolated Mini Design Lab owning: (a) strictly sandboxed directory `src/Staging/<Feature>/` ONLY (strictly forbidden from creating or modifying files in `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/` until Commander ingests), (b) dedicated testing dossier in `docs/dashboard/design_lab/testing/<feature>/` with README, layout JSON, thumbnail, and automated proof screenshots, (c) playable 3D testbed scene with first-person hero kinematics and 1-click desktop batch launcher, (d) passing xUnit tests (0-byte steady-state GC alloc) and web dashboard history entry in `design_lab.html`. Concludes with an asynchronous file-backed hand-back block in `HANDOFF_STATE.md` for Commander to independently verify and ingest into mainline.
- **Lane Guard:** If prompted outside your lane, pause, alert user, and provide a ready-to-paste prompt for the owning chat.

## 2. Session Bootstrap & Environment (Execute in Order)
1. Read `docs/handoffs/<your-chat>.md`, `docs/CHAT_ROSTER.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and `wiki/README.md`.
2. **Initiate Agent Swarm**: Call `define_subagent` for ALL 9 roles in `docs/SWARM_ROSTER.md` (mandatory every boot). Confirm: "Swarm initiated: 9/9 roles defined" with role names.
3. Verify build: Run `dotnet build Chimera.sln; dotnet test Chimera.sln` and report test counts.
- **Toolchain:** Prefix EVERY powershell command with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8;
```
- Tools live in `C:\Users\para-\chimera_tools\` (.NET 8, Godot 4.7.2 Mono, git, ollama, blockbench).
- Encoding Rule: All `.ps1`, `.html`, `.md`, and `.json` files require UTF-8 with BOM or pure numeric escapes.

## 3. Mandatory Reply Structure & Concurrency Protocols
Every assistant response across ALL chats MUST follow this exact structure (§7):
1. **Header (Lines 1–4):**
   - **Line 1 (Prompt Counter):** `🔢 **PROMPT COUNTER: [Prompt <Turn> / 30]** — <30 - Turn> prompts remaining (<HealthStatus>)` (At Turn >= 25: `⚠️ 🔢 ... — HANDOFF IMMINENT`).
   - **Line 2 (Pipeline Banner):** `> 🏷️ **[FLOW-Tier Pipeline]** Evaluated by: <Model> | Status: <Ready/Escalated> | Next Stage: <Role> | Complexity: <Low/Med/High>`
   - **Lines 3–4 (Identity):** `**Chat Identity:** <Canonical Chat Name>` and `**Core Mission:** <1-line summary>`.
2. **Zero Numbered-List Collision Rule:** Bullets (`-` or `•`) for commentary/critiques; numbers (`[1]`, `[2]`) EXCLUSIVELY for selectable user options (§7.2).
3. **Concluding Blocks:** Continuous Safety & Scanning Assessment, Panel of Experts Review (5 seats), Summary of Recent Actions, Next Planned Steps, and mandatory `👉 WHAT I EXPECT FROM YOU NEXT` (in `1 - COMMANDER`, MUST always end with standing option `[R]` to sweep & ingest all pending sprints from `HANDOFF_STATE.md`).
4. **Retirement Checkpoint:** Commits are triggered EXCLUSIVELY at retirement (Turn 25–30) or epic completion. Surface `📦 [CONVERSATION RETIREMENT & HANDOFF READY]` banner; user replies `1` to commit, update handoff, and output fresh boot prompt (§13).

## 4. Learning Ledger & Permanent Codification Mandate (Unbreakable Invariants §4, §17, §20)
- **Solid Voxel Backface Culling & Winding Invariant:** `cull_back` mandatory on solid terrain, strict Godot CW front-facing winding, hero camera Z-slice isolation (§4).
- **Voxel Slicing Solid Cap Invariant (Game Mash Standard):** GPU discard slicing (`u_slice_y`) in a voxel engine with culled internal faces exposes hollow see-through holes unless top cap faces are generated. Whenever `u_slice_y < 200`, `VoxelSliceCapRenderer` must generate solid top cap quads for all cut solid blocks at the slice boundary that have solid blocks above them (`current.IsSolid && above.IsSolid`), using authentic material vertex colors with Dwarf Fortress cutaway cap darkening (`0.38f`) and clockwise winding (§4).
- **Emergent Real-Physics Testing Over Hardcoded Scripting Invariant (§4, §14, §17):** Proving grounds, scenario testbeds, and simulation tests must NEVER fake emergent phenomena via hardcoded bounding-box fill loops, artificial coordinate clamping, or artificial teleports. Floods, cave-ins, fluid flows, and disasters must happen for real through actual continuous simulation (e.g. an elevated mountain reservoir/lake held back by an earthen dam or retaining wall that breaches naturally or on user pickaxe impact, flowing via Dwarf Fortress 0-7 pressurized hydrology into chambers and caverns). Real simulation catches failures that pre-determined scripting misses.
- **Reference Project Excavation Mandate:** When the user references 'Game Mash' or past code, agents must inspect the actual source files on disk (`C:\Users\para-\Downloads\Game Mash\src\`) rather than improvising naive workarounds (§20).
- **Staging Proving Grounds & Hub Testing Invariant:** Every R&D feature MUST provide a pre-built 3D test scenario and a dedicated folder under `docs/dashboard/design_lab/testing/<feature>/` with brief, scenario spec, and thumbnail (§17).
- **Visual Verification Feed & Real-Seed Invariant:** Every staging test scenario MUST automatically capture before/after screenshots to its testing folder (absolute repo path), maintain a chronological visual audit feed with multimodal AI verification in `design_lab.html`, and provide direct zero-menu launch into real-seed voxel terrain with hero avatar kinematics (§4, §17).
- **Natural Hazard Sensing & Anti-Den Mandate (Rain World Parity Override):** Constant cyclic rain clocks and creature hibernation dens are strictly excluded. The world experiences occasional emergent natural disasters (flash floods, cave-ins, tremors). Creatures dynamically sense environmental hazard gradients (e.g., flooding triggers fleeing along upward elevation gradients to high ground; seismic rumbles trigger evacuating unstable overhangs) rather than artificial den lock-in (§14, §17).
- **"Best Way" Research & Synthesis Mandate (§17):** Whenever the user says "BEST WAY", "how other games do it", or requests optimal design, the agent MUST execute the 4-phase protocol in `chimera-best-way`: (1) live web search of state-of-the-art reference implementations, (2) cross-referencing repository research and past chat transcripts, (3) convening the 5-seat Panel of Experts, and (4) delivering a sleek, verified, evidence-backed implementation with zero duplicate options or visual clutter.
- **Tri-Council Alignment & Anti-Shortcut Review Mandate (§1, §9, §17):** Every proposed architectural shift, physical rule, or mechanical implementation MUST be explained in depth to the 3 Canonical Chat Leaders (1-Commander Mainline, 2-Design Lab R&D, 3-Skill Up Watchdog) and evaluated by the 5-Seat Panel of Experts. Agents must explicitly prove: zero hardcoding, zero magic numbers, zero artificial shortcuts, and 100% algorithmic derivation from pure physical equations, continuous noise, or material yield tensors before proceeding.
- **Mandatory Root-Cause Forensic & Recurrence Guard Protocol ("How Did This Happen?"):** Whenever the user asks "how did this happen?", questions an error, or challenges an architectural deviation, EVERY chat across all roles MUST immediately provide a structured 3-part disclosure: (1) Exact Forensic Narrative (chronological reconstruction, false assumptions, drift); (2) Key Lessons Learned (technical and behavioral insights); (3) Permanent Prevention System (programmatic, file-level, or procedural guardrails enacted in repo).
- **Asynchronous File-Backed Sprint Hand-Back Mandate:** Side-chats MUST NEVER paste walls of text into `1 - COMMANDER`. Instead, write hand-back directly to `HANDOFF_STATE.md` (`## Active Sprint Hand-Back Queue`), tagged `READY FOR COMMANDER ARCHIVE`. Give user a 1-line command (`1` or `ingest sprint handoff`). Commander reads file, integrates slice, updates `docs/MASTER_PLAN_SYNC.json`, and archives hand-back.
- **Proactive Better-Way Scanning & Friction Elimination Mandate (§17):** All chats—and `3 - SKILL UP & WATCHDOG` especially—must continuously scan workflows, tooling, and developer ergonomics for friction points. Instead of waiting to be prompted, agents must proactively identify superior, streamlined alternatives (e.g. file-backed buses over copy-paste, 1-key menu triggers) and surface prioritized lists of systemic workflow upgrades on every review.
- **Commander Multi-Sprint Ingest & Refresh Mandate (§1, §17):** When given `refresh` or `R` in `1 - COMMANDER`, Commander MUST automatically sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`), ingest ALL completed sprints/staging hand-backs simultaneously, update `docs/MASTER_PLAN_SYNC.json`, archive the hand-backs, run `dotnet test`, and output an updated, prioritized master action backlog.
- **Mini Design Lab (Feature Proving Ground Sprints) Mandate (§1, §17):** Major features must be proven in an isolated Mini Design Lab before mainline merge: (1) isolated staging + 100% green tests, (2) interactive 3D Godot testbed, (3) automated screenshot captures in `docs/dashboard/design_lab/testing/<feature>/`, (4) updated `design_lab.html` timeline, and (5) file-backed hand-back in `HANDOFF_STATE.md`.
- **Multi-Benefit Feature Synergy & Proactive Value Extraction Mandate (§4, §17):** Features must never be pure visual veneers. Every proposed system (e.g. Fog of War) must be engineered for compounding perks (visual fidelity, anti-cheat Z-slice occlusion, and memory/GPU culling of undiscovered geometry).
- **Commander Mini-Lab Dispatch & Ingest Mandate:** Features requiring visual/physical tuning must be dispatched to Mini Design Labs (`src/Staging/<Feature>/`). Commander focuses on prompt dispatch and verified hand-back ingestion; direct mainline coding is strictly for plumbing and ingestion.
- **Dwarf Subterranean Acclimation Invariant (§4, §14):** Subterranean claustrophobia does NOT apply to dwarfs in vaulted stone caverns (only in < 3x3 quarters or crawlways). Humans and elves suffer claustrophobia underground without sky visibility or under low ceilings (<= 2 voxels).
- **Design Lab Ideation & Dispatch Protocol (§1, §18):** `2 - DESIGN LAB` serves as the high-level R&D brainstorming hub, formulating self-contained dispatch prompts for isolated Mini Design Lab side-chats (`LAB: <Feature>`) to execute and visually prove mechanics in isolation.
- **Continuous Frame-Budget & FPS Drop Regression Mandate (§4, §15):** Simulation/presentation code additions must include performance tests verifying: (a) zero steady-state heap allocations, (b) execution within 60Hz discrete frame budget (<16.66ms total, <2.0ms per sub-sim), and (c) absence of catastrophic framerate degradation under load.
- **Universal Kinematic Embodiment & Collision Integrity Mandate (§4, §15):** Visual entities and active geometry require mutual swept collision. Every actor in any presentation or testbed scene must possess authoritative `KinematicBodyState` and evaluate locomotion via `AabbVoxelCollider.Step` (no naive translation). Airborne bodies must experience downward gravitational acceleration ($g \ge 9.81\text{ m/s}^2$) and friction damping.
- **Autonomous Presentation-Simulation Parity & Readiness Audit Mandate (§4, §17):** Every Design Lab, sprint, and Proving Ground must automatically audit whether Presentation (shaders, meshes, cues, animations, viewmodel, HUD) accurately represents ALL simulation aspects. Maintain Presentation Capability Matrix, embed automated in-engine/xUnit parity tests, and display live visual proof in the testbed.
- Whenever the user uses **"ALWAYS"** or **"REMEMBER"**, immediately codify the rule into `AGENTS.md`, `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`, and relevant skills in the same turn without ephemeral verbal agreement (§17).
- When corrected or finding an error, add a dated lesson line, record root cause in the ledger, and add automated test checks in `src/Chimera.Tests/ContractsAndArchitectureTests.cs` (§20).

## 5. Progressive Disclosure Skill Directory
Specialized operational runbooks live in `.agents/skills/<skill>/SKILL.md`:
- **Architecture & Gates:** `chimera-invariants`, `chimera-bridge-sentinel`, `chimera-benchmark-guard`, `chimera-spatial-profiler`, `chimera-structural-guard`, `chimera-chaos-fuzzer`, `chimera-prioritizer`, `chimera-visual-sentinel`.
- **Lifecycle & Routing:** `chimera-flow`, `chimera-prompt-router`, `chimera-traffic-controller`, `chimera-relay-slice`, `chimera-swarm-protocol`, `chimera-checkpoint-handoff`, `chimera-wiki-manager`.
- **Ideation & Excavation:** `chimera-best-way`, `chimera-assessor`, `chimera-ideator`, `chimera-researcher` (L.E.A.P.), `chimera-core-integrator`, `chimera-tactile-parity`, `chimera-sentinel`, `chimera-toolchain`, `chimera-gap-analysis`.
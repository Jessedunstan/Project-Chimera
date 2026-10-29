# Project Chimera — Studio Master Engineering Plan & Technical Dependency Architecture

**Document Version:** 4.2.0-STUDIO  
**Classification:** Executive Roadmap & Visualizer Backend (Powers `docs/dashboard/index.html` & `open_plan.bat`)  
**Engine Baseline:** Pure C# (.NET 8.0) Core + Godot 4.7.2 Mono (Presentation)  
**Verification Baseline:** 270/270 Tests Passing (100% Green), Zero Heap Allocations in Hot Loops, Discrete 60Hz micro-ticks  

> [!NOTE]
> **ACCESS RESTRICTION (Option A):** This document is reserved strictly for human producers/designers via the interactive dashboard (`open_plan.bat`), PRINCIPLE SKINNER, and Archemedies. Specialized worker chats (DF Sim, RimWorld, Rain World) are forbidden from loading this file to eliminate context token bloat and role drift.

---

## 1. Executive Studio Vision & The 4-Pillar Synthesis

Project Chimera is a 3D Voxel Sandbox Simulation Engine that unifies four legendary game engineering paradigms into a singular, deterministic mathematical continuum:

```mermaid
flowchart TD
    subgraph CoreEngine ["PROJECT CHIMERA SIMULATION ENGINE"]
        MC["1. MINECRAFT VOXEL SANDBOX\n(Sparse Chunks, Greedy Meshing, Fast DDA Raycast, Swept AABB)"]
        DF["2. DWARF FORTRESS MACRO-PHYSICS\n(6-Tensor Stress/Fracture, Hydrodynamics, Fourier Heat, Tissue Anatomy)"]
        RW["3. RIMWORLD MICRO-PSYCHOLOGY\n(Continuous Mood ODEs, Poisson Break FSM, Social Webs, High-Fantasy Grafts)"]
        RN["4. RAIN WORLD AUTONOMOUS ECOLOGY\n(3D Verlet Ragdolls, Sensory Cones, Memory Tensors, Food Web Cascades)"]
    end

    MC --- DF
    DF --- RW
    RW --- RN
    RN --- MC
```

### The 4 Unbreakable Engineering Invariants
1. **Model-View Decoupling:** `Chimera.Core` contains **ZERO** references to `Godot`, `GodotSharp`, OpenGL/Vulkan, or audio backends. Spatial math uses pure `System.Numerics.Vector3`.
2. **Discrete 60Hz Micro-Tick Determinism:** All kinematics, physics, fluid steps, and behaviors advance strictly via `ulong microTickIndex` at 60 Hz ($dt = 1/60\text{ s}$). Variable floating-point `deltaTime` is strictly forbidden in Core loops.
3. **Zero-Allocation Data-Oriented Design (DoD):** Inner simulation loops must operate over unmanaged blittable structs (`[StructLayout(LayoutKind.Sequential)]`), contiguous memory blocks (`Span<T>`, native memory), and pre-allocated pools. Steady-state heap allocations ($0\text{ B GC}$) are enforced.
4. **Lock-Free Double-Buffered Snapshot Bridge:** Presentation threads read simulation state exclusively via `DoubleBufferedSnapshot<T>` using `Interlocked.Exchange` and `Volatile.Read`, guaranteeing zero lock contention and zero torn frames.

---

## 2. The Studio Brain Trust: Department Perspectives & Ownership

To build an engineering masterpiece of this scale, the project is structured across seven specialized studio disciplines. Each discipline enforces strict architectural standards:

```mermaid
flowchart LR
    Arch["🏗️ Systems Architecture\n(Contracts, DoD, Snapshots)"] --> Sim["🌋 Physics & Geology\n(Tensors, Aquifers, Heat)"]
    Arch --> AI["🦎 AI & Ecology\n(Verlet Ragdolls, Food Web)"]
    Arch --> Drama["🧠 Psychology & Story\n(Mood ODEs, Social Web)"]
    Arch --> Voxel["🧊 Voxel & Presentation\n(Greedy Mesher, Shaders)"]
    Arch --> Audio["🎧 Audio & Immersion\n(Procedural Sound, STT/TTS)"]
    Arch --> Prod["📋 Production & Dependencies\n(Critical Path, LLM Queue)"]
```

### 1. 🏗️ Systems Architecture & Core Infrastructure
- **Lead Role:** `qa-peer-auditor` & `chimera-core-integrator` (PRINCIPLE SKINNER)
- **Mandate:** Enforce the 4 invariants, manage C4 container/component contracts (`ISimulationTickable`, `IVoxelVolume`, `ISliderModifiable`), maintain lock-free concurrency, and audit memory layouts for SIMD vectorization.

### 2. 🌋 Simulation Engineering (Dwarf Fortress Physics)
- **Lead Role:** `df-simulation` & `slider-math-engine`
- **Mandate:** Multi-tier stratigraphy, 6-tensor mechanical deformation, Darcy aquifer permeability, Fourier thermal conduction, flashpoint combustion, hydrothermal obsidianization, concentric tissue damage, and rotational mechanical power grids.

### 3. 🦎 Autonomous Ecology & Emergent AI (Rain World Systems)
- **Lead Role:** `rainworld-ecosystem`
- **Mandate:** 3D multi-segment Verlet ragdolls, distance spring joints, procedural IK wall-climbing adherence, 3D DDA visual cones, acoustic vibration dampening, unmanaged memory tensors, and 5-tier Lindeman trophic cascades.

### 4. 🧠 Psychology, Social & Narrative Direction (RimWorld Dynamics)
- **Lead Role:** `rimworld-psychology` & `narrator-voice-director`
- **Mandate:** Continuous mood equilibrium differential equations, Poisson hazard break accumulators, Big Five trait reaction inversions, pairwise unmanaged social matrices, high-fantasy runic/alchemical adaptations, and dynamic storyteller tension pacing.

### 5. 🧊 Voxel Engine & Presentation Pipeline (Minecraft Java & Godot 4)
- **Lead Role:** `reference-coordinator` & `df-simulation`
- **Mandate:** 16x16x16 chunk voxel managers, Greedy meshing polygon compression ($85\%$ reduction), swept AABB kinematic collision with 1-block auto step-up, Fast 3D DDA raycasting, and multi-spectrum GLSL terrain shaders.

### 6. 🎧 Audio & Sensory Immersion
- **Lead Role:** `narrator-voice-director`
- **Mandate:** Procedural real-time seismic rumble synthesis (`AudioStreamGenerator`), diluvian kinetic crush acoustics, directional sound propagation through solid voxels, and low-latency speech pipelines.

### 7. 📋 Production & Dependency Management
- **Lead Role:** `chimera-flow` & `chimera-assessor`
- **Mandate:** Map strict system dependency chains, unblock sequential bottlenecks, and package multi-step execution queues for autonomous LLM runs.

---

## 3. The Master System Dependency Graph & Critical Path

In a complex simulation engine, **no system can be built in isolation**. Attempting to implement advanced behaviors before foundational physics exist results in architectural rework and ghost dependencies. The critical path below governs the exact sequencing:

```mermaid
flowchart TD
    classDef foundation fill:#1e3a5f,stroke:#38bdf8,stroke-width:2px,color:#fff;
    classDef physics fill:#1e4620,stroke:#4ade80,stroke-width:2px,color:#fff;
    classDef navigation fill:#4a3210,stroke:#fbbf24,stroke-width:2px,color:#fff;
    classDef ai fill:#3b1e54,stroke:#c084fc,stroke-width:2px,color:#fff;
    classDef presentation fill:#4c1d24,stroke:#f87171,stroke-width:2px,color:#fff;

    %% Level 1: Foundations
    S1["1.1 SliderId & ContinuousCurves\n(Mathematical Continuum)"]:::foundation
    V1["1.2 VoxelWorld & Chunk Memory\n(16x16x16 Raw Voxels)"]:::foundation
    M1["1.3 DfMaterialTensor & Manifest\n(Physical Constants & SI Units)"]:::foundation

    %% Level 2: Spatial & Physical Mechanics
    V1 --> V2["2.1 Fast 3D DDA Raycaster\n(Amanatides-Woo Line of Sight)"]:::physics
    V1 --> V3["2.2 Swept AABB Collider\n(Anti-Tunneling & 1-Block Step)"]:::physics
    M1 --> D1["2.3 6-Tensor Stress/Fracture\n(Combat Cut & Blunt Impact)"]:::physics
    M1 --> D2["2.4 Darcy Hydrology & Thermal Grid\n(Aquifers, Fourier Heat, Obsidian)"]:::physics
    M1 --> D3["2.5 Concentric Tissue Anatomy\n(Skin/Fat/Muscle/Bone Layers)"]:::physics

    %% Level 3: Navigation & Perception
    V1 & V3 --> N1["3.1 3D A* Voxel Pathfinder\n(Step-Up & Gravity Drops)"]:::navigation
    N1 --> N2["3.2 ZeroAlloc Pathfinder Steering\n(60Hz Waypoint Follower)"]:::navigation
    V2 --> P1["3.3 Voxel Sensory Perception Engine\n(3D Cones & Acoustic Damping)"]:::physics

    %% Level 4: Micro & Macro Behavior
    S1 & D3 --> B1["4.1 Pawn Health & Capacity Engine\n(Motor, Sight, Consciousness)"]:::ai
    S1 --> B2["4.2 Continuous Mood ODE & Breaks\n(Poisson MTBDays Hazard)"]:::ai
    S1 --> B3["4.3 Unmanaged Creature Memory\n(Fear/Aggression LRU Tensors)"]:::ai
    B3 --> B4["4.4 Territory 3D Scent Grid\n(Pheromone Marking & Dominance)"]:::ai
    D2 --> H1["4.5 Diluvian Rain & Flood Cycle\n(Crush Force & Bunker Sealing)"]:::physics

    %% Level 5: Unified Kinematics & Agent AI
    V3 & P1 & B3 --> K1["5.1 3D Verlet Body-Chunk Ragdoll\n(Spring Damper & Wall Grip)"]:::ai
    K1 & N2 & B3 --> A1["5.2 Slider-Driven Dynamic AI\n(State Machine, Hunt, Flee, Lair)"]:::ai
    A1 & H1 --> R1["5.3 Ecology Realization & Shelter Evac\n(Active Spawn & Den Lockdown)"]:::ai

    %% Level 6: Presentation & Immersion
    V1 --> G1["6.1 Greedy Chunk Mesher\n(85% Polygon Merging)"]:::presentation
    G1 & R1 & K1 --> G2["6.2 Godot Presentation Engine\n(CameraController, Multi-Shader)"]:::presentation
    H1 --> A2["6.3 Procedural Audio Synthesis\n(Brownian Seismic Rumble)"]:::presentation
    B2 & R1 --> O1["6.4 Ollama Narrative Director\n(Local LLM Tension & Audio)"]:::presentation
```

### Critical Path Dependency Breakdown:
1. **The Voxel $\rightarrow$ Physics $\rightarrow$ Pathfinding $\rightarrow$ Steering $\rightarrow$ Agent Pipeline:**
   - *Why?* A creature cannot follow an A* path until the pathfinder knows which voxels are solid (`IVoxelVolume`). The pathfinder cannot produce navigable paths without testing 1-block step-up ascent and jump drop clearances (`AabbVoxelCollider`). Once paths exist, the agent needs a zero-allocation steering follower (`ZeroAllocPathfinderSteering`) to translate discrete block nodes into smooth 60Hz velocity vectors.
2. **The Materials $\rightarrow$ Tissue Anatomy $\rightarrow$ Pawn Capacities Pipeline:**
   - *Why?* A pawn's motor efficiency, manipulation, and consciousness depend on body part health (`PawnHealthSet`). Body parts cannot take realistic damage without concentric tissue layers (`DfTissueLayer` Skin $\rightarrow$ Fat $\rightarrow$ Muscle $\rightarrow$ Bone). Tissue layers cannot absorb kinetic energy without physical deformation tensors (`DfMaterialTensor`).
3. **The Memory $\rightarrow$ Perception $\rightarrow$ Kinematics $\rightarrow$ Emergent AI Pipeline:**
   - *Why?* An entity cannot dynamically decide to hunt, flee, or contest territory without knowing who is nearby (`VoxelSensoryPerceptionEngine`), remembering past interactions (`UnmanagedCreatureMemory`), and knowing whose territory it is standing on (`TerritoryGrid`). Physical strikes require Verlet ragdoll chunks to reach contact distance.

---

## 4. Architectural Decision Records (ADRs) & Tradeoffs

| ADR ID | Decision Title | Approved Choice | Alternatives Considered | Core Tradeoff / Rationale |
|---|---|---|---|---|
| **ADR-01** | **Simulation Concurrency Model** | Lock-free `DoubleBufferedSnapshot<T>` via atomic pointers | Mutex locking, Actor messages, single-threaded lockstep | Eliminates frame stutter in Godot; simulation worker runs at unwavering 60Hz micro-ticks without being delayed by GPU render bottlenecks. |
| **ADR-02** | **Memory Representation in Inner Loops** | Unmanaged blittable structs + `Span<T>` | Managed classes, inheritance hierarchies | Eliminates garbage collection churn ($0\text{ B GC}$). Unmanaged sequential structs can be laid out linearly in memory for cache locality and SIMD processing. |
| **ADR-03** | **Temporal Integration** | Fixed discrete ticks (`ulong microTickIndex`) @ 60Hz | Floating-point variable `deltaTime` | Guarantees 100% bit-identical simulation determinism across all machines, platforms, and save replays. Numerical integration errors do not accumulate. |
| **ADR-04** | **Parameter Specification** | Continuous Universal Sliders (`SliderId : ushort`) | Discrete enum states, hardcoded conditional branches | Enables seamless scaling, procedural variation, mutation, and environmental adaptation without asset explosion or conditional branch bloat. |
| **ADR-05** | **Voxel Collision Strategy** | Swept AABB with Minkowski expansion against local voxel cells | Bullet/Jolt physics engine, naive discrete raycast | Avoids heavy physics engine overhead, prevents high-speed tunneling through thin 1-block walls, and guarantees bit-identical cross-platform collisions. |
| **ADR-06** | **Narrative Director Integration** | Structured JSON Intent Streaming from Local Ollama LLM | Hardcoded script trees, freeform unstructured text | Separates deterministic simulation rules from narrative creativity; structured JSON ensures the engine can parse and validate storyteller interventions safely. |

---

## 5. Fine-Grained Autonomous Execution Queue (Phase-by-Phase)

To enable the LLM in the main chat to execute **many, many steps autonomously in a single session without stalling or drifting**, the roadmap is broken down into fine-grained, self-contained atomic steps with explicit preconditions, file ownership, and verification tests.

```mermaid
flowchart LR
    subgraph ExecutionQueue ["AUTONOMOUS STEP PIPELINE"]
        direction TB
        B1["Batch A: Phase 7 Presentation Polish\n(Procedural Skinned Limbs & Emissive Shaders)"]
        B2["Batch B: Phase 8 Ollama & Speech Pipeline\n(Local LLM Director, Whisper STT, Piper TTS)"]
        B3["Batch C: Phase 9 Adventure Hero Mode\n(Inventory, Tool Mining DDA, Runic Grafting)"]
        B4["Batch D: Phase 10 Fortress Mode RTS\n(Pawn Work Priorities, Room Roles, Blueprints)"]
    end

    B1 --> B2 --> B3 --> B4
```

### Batch A: Phase 7 Presentation & Kinematic Polish (Steps 7.5 to 7.8)
- [x] **Step 7.1:** Integrate `ZeroAllocPathfinderSteering` into `Chimera.Core/Navigation/`. *(Verified)*
- [x] **Step 7.2:** Wire `EcologyRealizer` with 3D pathfinding and bunker evacuation logic. *(Verified)*
- [x] **Step 7.3:** Wire `MainWorld.cs` with dynamic shelter den doors, seismic tremor audio, and emergency alert HUD. *(Verified)*
- [x] **Step 7.4:** Implement Hero Camera swept AABB kinematics in `CameraController.cs` with 1-block auto step-up. *(Verified)*
- [ ] **Step 7.5: 3D Procedural Segmented Entity Nodes in Godot:**
  - *Files Owned:* `src/Chimera.Presentation.Godot/Scripts/Voxel/ProceduralCreatureNode.cs`
  - *Task:* Create Godot node rendering multi-chunk compound voxels for Lizards/Slugcats, updating chunk positions and yaw/pitch orientations directly from `CreatureRenderProjector` snapshots.
  - *Verification:* Headless Godot boot exit code 0; visual test verifies segments bend organically.
- [ ] **Step 7.6: Terrain Shader Wetness & Flood Specularity:**
  - *Files Owned:* `src/Chimera.Presentation.Godot/Shaders/voxel_terrain.gdshader`
  - *Task:* Connect `FloodDepth` uniform to specular reflection, roughness reduction, and surface darkening when Rain Hazard reaches accumulation phase.
  - *Verification:* Shader compiles with zero errors; visual test confirms wet stone appearance during rain.
- [ ] **Step 7.7: Procedural 3D Limb IK Foot Contacts:**
  - *Files Owned:* `src/Chimera.Core/Ecology/Kinematics/Procedural3DLocomotionEngine.cs`, `src/Chimera.Presentation.Godot/Scripts/Voxel/ProceduralCreatureNode.cs`
  - *Task:* Calculate two-bone analytical trigonometric IK for 4 lizard limbs; pin feet to solid voxel surfaces and lift via parabolic curves when stride distance is exceeded.
  - *Verification:* Unit test asserts foot pins to ground; zero heap allocations during IK solve.

### Batch B: Phase 8 Ollama Narrative Director & Voice Pipeline (Steps 8.1 to 8.5)
- [ ] **Step 8.1: Unmanaged Narrative Snapshot Extraction:**
  - *Files Owned:* `src/Chimera.Core/Narrative/NarrativeSnapshotExtractor.cs`, `src/Chimera.Core/Narrative/NarrativeSnapshot.cs`
  - *Task:* Extract colony mood tension, food web biomass depletion, rain cycle phase, and historical casualties into a compact blittable struct for director ingestion.
  - *Verification:* Zero heap allocations; unit test verifies snapshot matches live world state.
- [ ] **Step 8.2: Ollama JSON Intent Streaming Bridge:**
  - *Files Owned:* `src/Chimera.Core/Narrative/OllamaDirectorClient.cs`, `src/Chimera.Core/Narrative/DirectorIncidentDirective.cs`
  - *Task:* Construct HTTP client communicating with local `http://localhost:11434/api/generate` using structured JSON schema (`IncidentType`, `ThreatSeverity`, `TargetLocation`, `DialogueCue`).
  - *Verification:* Unit test validates mock JSON parsing; handles timeout gracefully with fallback story events.
- [ ] **Step 8.3: Dynamic Tension Curve & Incident Pacing:**
  - *Files Owned:* `src/Chimera.Core/Micro/Storyteller/StorytellerTensionEngine.cs`
  - *Task:* Implement Cassandra/Randy pacing algorithms balancing tension rise and relief cycles; scales threat points based on colony wealth and pawn health.
  - *Verification:* Unit tests verify tension decays after major incidents; incident cooldown timers enforced.
- [ ] **Step 8.4: Piper TTS Zero-Latency Dynamic Voice Narration:**
  - *Files Owned:* `src/Chimera.Presentation.Godot/Scripts/Audio/PiperVoiceStreamer.cs`
  - *Task:* Stream synthesized phoneme PCM audio buffers directly into Godot `AudioStreamGeneratorPlayback` for real-time dramatic narration.
  - *Verification:* Headless Godot boot exit code 0; audio stream initializes without blocking render thread.
- [ ] **Step 8.5: Whisper STT Voice Command Recognition:**
  - *Files Owned:* `src/Chimera.Presentation.Godot/Scripts/Audio/WhisperCommandRecognizer.cs`
  - *Task:* Capture microphone audio input buffers, transcribe player voice commands ("Evacuate to bunker!", "Mine this vein!"), and route to tactical order dispatcher.
  - *Verification:* Unit test validates command token matching against recognized text.

### Batch C: Phase 9 Adventure Hero Mode & Runic Crafting (Steps 9.1 to 9.5)
- [ ] **Step 9.1: Unmanaged Hero Inventory & Tool Hotbar:**
  - *Files Owned:* `src/Chimera.Core/Inventory/HeroInventory.cs`, `src/Chimera.Core/Inventory/ItemSlot.cs`
  - *Task:* Implement 36-slot unmanaged struct inventory with stack limits, weight, durability, and tool tier tensors.
  - *Verification:* Unit test verifies zero-allocation item swapping, stacking, and tool degradation.
- [ ] **Step 9.2: DDA Mining Hardness & Tool Yield Evaluation:**
  - *Files Owned:* `src/Chimera.Core/Voxels/VoxelMiningEvaluator.cs`
  - *Task:* Evaluate tool material tensor shear strength vs rock yield tensor to compute discrete mining break ticks.
  - *Verification:* Diamond pick breaks granite faster than iron; wood pick deflects against obsidian.
- [ ] **Step 9.3: Runic Prosthetic Golem Grafting Interface:**
  - *Files Owned:* `src/Chimera.Core/Micro/Anatomy/RunicGraftingController.cs`
  - *Task:* Allow medical installation of Dwarven Clockwork Arms or Mythril Runic Spines to replace amputated or paralyzed body parts.
  - *Verification:* Unit test confirms motor efficiency recovers from 0% to 115% after mythril spine installation.
- [ ] **Step 9.4: High-Fantasy Alchemical Consumption Kinetics:**
  - *Files Owned:* `src/Chimera.Core/Micro/Needs/AlchemicalConsumptionEngine.cs`
  - *Task:* Process ingestion of Berserker Draught and Cinder Tincture; apply immediate pain numbness and exponential decay kinetics.
  - *Verification:* Unit test validates combat dodge increase and addiction buildup on repeated dosage.
- [ ] **Step 9.5: Third-Person / First-Person Camera Toggle & Voxel Reticle:**
  - *Files Owned:* `src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs`
  - *Task:* Add smooth third-person spring-arm camera mode with mouse-wheel distance adjustment and 3D wireframe voxel selection reticle.
  - *Verification:* Tab key cycles RTS $\rightarrow$ First-Person $\rightarrow$ Third-Person without camera snapping.

### Batch D: Phase 10 Dwarf Fortress RTS Mode & Room Blueprints (Steps 10.1 to 10.5)
- [ ] **Step 10.1: Unmanaged Work Priority Matrix:**
  - *Files Owned:* `src/Chimera.Core/Work/PawnWorkPriorityMatrix.cs`, `src/Chimera.Core/Work/WorkType.cs`
  - *Task:* Implement RimWorld-style 1-4 numerical work priorities (Doctor, Firefight, Mine, Build, Haul) in contiguous unmanaged memory.
  - *Verification:* High-priority emergency tasks preempt standard mining jobs; zero heap allocations.
- [ ] **Step 10.2: 3D Multi-Cell Mining & Construction Blueprints:**
  - *Files Owned:* `src/Chimera.Core/Construction/BlueprintManager.cs`, `src/Chimera.Core/Construction/DesignationCell.cs`
  - *Task:* Allow drag-box selection of 3D voxel regions for designated mining, wall construction, or channel digging.
  - *Verification:* Designated voxels queue jobs; assigned pawns navigate and execute work in order.
- [ ] **Step 10.3: Room Role & Subterranean Bedroom Evaluation:**
  - *Files Owned:* `src/Chimera.Core/Colony/RoomRoleEvaluator.cs`, `src/Chimera.Core/Colony/RoomMetrics.cs`
  - *Task:* Flood-fill 3D enclosed spaces to calculate room volume, beauty, cleanliness, and detect furniture (bed, table, chair) to designate bedrooms and dining halls.
  - *Verification:* Enclosed room yields $+5$ "Decent Bedroom" thought; cramped space yields $-4$ penalty.
- [ ] **Step 10.4: Subterranean Farming & Mud Deposition:**
  - *Files Owned:* `src/Chimera.Core/Macro/Hydrology/SubterraneanFarmingEngine.cs`
  - *Task:* Enable planting subterranean Plump Helmet mushroom crops on mud silt voxels deposited by receding water.
  - *Verification:* Crops only grow on mud voxels in dark subterranean caverns; wither in sunlight.
- [ ] **Step 10.5: Macro Historical Chronicle Export & Timeline Viewer:**
  - *Files Owned:* `src/Chimera.Core/Macro/History/ChronicleExporter.cs`, `src/Chimera.Presentation.Godot/Scripts/UI/ChronicleTimelineUI.cs`
  - *Task:* Export `HistoricalLedger` unmanaged native memory records to JSON and render interactive scrollable historical timeline in Godot.
  - *Verification:* Displays major colony events (beast attacks, artifact craftings, deaths) chronologically.

---

## 6. Risk Register & Failure Mode Mitigations

| Risk ID | Failure Mode | Severity | Impact | Mitigation Strategy |
|---|---|---|---|---|
| **R-01** | **GC Churn in 60Hz DoD Loops** | High | Micro-stutters and frame drops in Godot presentation | Strict compiler check: forbidden managed allocations (`new class`, string concatenation, boxed enums) inside tick loops. Verified by unit tests checking memory allocation deltas. |
| **R-02** | **AABB Tunneling at High Velocity** | High | Player or creature falls through world terrain during lag spikes or explosive leaps | Swept AABB Minkowski expansion divides movement into sub-step collision checks whenever velocity exceeds $0.5\times$ bounding box width. |
| **R-03** | **Thread Contention on Snapshots** | Medium | Race conditions, deadlocks, or torn render frames | Lock-free pointer swapping via `DoubleBufferedSnapshot<T>` using `Interlocked.Exchange`. Presentation thread only reads volatile completed buffers. |
| **R-04** | **3D Pathfinding Stalls on Complex Voids** | Medium | Simulation thread frame budget overrun on large 3D caverns | Euclidean heuristic search with pre-allocated node pools ($N=4096$) capped at $500$ node expansions per micro-tick. Returns partial path toward target if budget expires. |
| **R-05** | **Ollama Local LLM Latency Spike** | Low | Game stalls waiting for story incident generation | Asynchronous decoupled director client; simulation never waits on HTTP response. If inference exceeds timeout, engine selects fallback deterministic incident. |

---

## 7. Verification Gates & Release Readiness Criteria

A milestone is only marked **COMPLETED** when all five verification gates pass:
1. **Unit Test Gate:** 100% of tests in `dotnet test Chimera.sln` pass with zero failures and zero compiler warnings.
2. **Headless Engine Gate:** Godot boots and runs headless scene traversal (`godot --headless --quit --verbose`) with **Exit Code 0**.
3. **Memory Purity Gate:** Zero steady-state heap allocations in hot loops; verified by memory profiler or allocation-free benchmark assertions.
4. **Living Wiki Gate:** All newly added or modified classes, structs, methods, and invariants are atomically documented in `wiki/` and compiled into `wiki/index.html`.
5. **Multi-Stream Handoff Gate:** `HANDOFF_STATE.md` is updated with exact delta, test count, and next immediate roadmap run.

---

## 8. Cross-Conversation Hub-and-Spoke Governance & Autonomous Execution Protocol

To enable extended autonomous execution runs without frequent user interruptions, Project Chimera operates under a **Strict Hub-and-Spoke Architecture**:

```mermaid
flowchart TD
    Hub["🏛️ MASTER PLANNING ORCHESTRATION HUB\n(docs/STUDIO_MASTER_PLAN.md & docs/MASTER_PLAN_SYNC.json)"]
    S1["Stream 1: Mainline Core & Presentation"]
    S2["Stream 2: Dwarf Fortress Deep-Sim"]
    S3["Stream 3: Rain World Autonomous Ecology"]
    S4["Stream 4: RimWorld Micro-Psychology"]
    S5["Stream 5: Living Wiki & Operations"]

    Hub -->|Assigned 5-10 Step Sprints| S1
    Hub -->|Assigned 5-10 Step Sprints| S2
    Hub -->|Assigned 5-10 Step Sprints| S3
    Hub -->|Assigned 5-10 Step Sprints| S4
    Hub -->|Assigned 5-10 Step Sprints| S5

    S1 -->|Turn Delta & Test Gates (Atomic Sync)| Hub
    S2 -->|Turn Delta & Test Gates (Atomic Sync)| Hub
    S3 -->|Turn Delta & Test Gates (Atomic Sync)| Hub
    S4 -->|Turn Delta & Test Gates (Atomic Sync)| Hub
    S5 -->|Turn Delta & Test Gates (Atomic Sync)| Hub
```

### 1. Mandatory Hub Synchronization
- **Reading from the Hub:** Every specialized chat reads `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams` and `docs/STUDIO_MASTER_PLAN.md` on session boot to acquire active milestones, dependency levels (1–6), and assigned tasks.
- **Updating to the Hub:** Every chat updates its section in `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md` at the end of each turn, logging completed deliverables and proposing next runs.
- **Proposal Clearinghouse:** Architectural changes or new `SliderId` blocks must be registered as a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json`. The Master Planning Chat evaluates proposals with the 5-seat Panel of Experts.

### 2. Deep Autonomous Sprint Execution ("Work Longer Before Coming Back")
- **Elimination of Micro-Pacing:** Agents are explicitly forbidden from stopping after single trivial tasks or asking the user for micro-approvals.
- **5–10 Step Sprint Queues:** Every chat formulates an explicit 5–10 step sprint queue with concrete file targets and test assertions.
- **Autonomous Multi-Step Execution:** Agents execute all steps in sequence, diagnosing compile errors and running local test gates autonomously before returning substantive completed milestones to the user.

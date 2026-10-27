---
title: "Project Chimera — Waterfall Milestones & Roadmap"
category: "roadmap"
status: "stable"
last_updated: "2026-10-27"
owner_role: "reference-coordinator"
source_files:
  - "HANDOFF_STATE.md"
  - "docs/PRD_MASTER.md"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
---

# Project Chimera — Waterfall Milestones & Roadmap

[Wiki Home](../README.md) > Roadmap > Waterfall Milestones

---

## 1. Waterfall Lifecycle & Phase Dependency Chart

Project Chimera follows a disciplined, staged waterfall execution path: **Simulation Foundation First, Presentation View Second, Advanced Synthesis Third**.

```mermaid
flowchart TD
    subgraph StagedWaterfallLifecycle["Project Chimera Master Waterfall Roadmap"]
        P1["Phase 1: Macro-Simulation Foundation\n(Geology, Raw Material Tensors, Historical Ledger)\n[STATUS: COMPLETED & AUDITED]"]
        P2["Phase 2: Micro-Psychology & Social Systems\n(Continuous Mood Curves, Mental Breaks, Thought Pools)\n[STATUS: COMPLETED & AUDITED]"]
        P3["Phase 3: Autonomous Ecology & Food Webs\n(Rain World Biomass Nodes, Fear/Aggression, Rain Hazard Cycle)\n[STATUS: COMPLETED & AUDITED]"]
        P4["Phase 4: Universal Slider Math Engine\n(Reaction Matrices, Thermodynamics, Allometric Scaling)\n[STATUS: COMPLETED & AUDITED]"]
        P5["Phase 5: Voxel Sandbox Core & Kinematics\n(Sparse Chunks, Greedy Mesher, Swept AABB Physics, 3D Raycasting)\n[STATUS: COMPLETED & AUDITED]"]
        P6["Phase 6: 3D Grid Pathfinder & Navigation\n(A* Euclidean Search, 1-Block Step-Up, Gravity Drops)\n[STATUS: COMPLETED & AUDITED]"]
        P7["Phase 7: Realized Ecology Presentation & Shelter Dens\n(Godot Presentation of Apex/Prey, Shelter Bunkers, Floods)\n[STATUS: IN PROGRESS - 99/99 Tests]"]
        P8["Phase 8: Ollama Narrative Director & Voice Pipeline\n(Local LLM Pacing, Whisper STT, Piper Voice Pipeline)\n[STATUS: QUEUED]"]
    end

    %% Waterfall Sequential Dependencies
    P1 -->|Material Tensors & Geological Noise| P5
    P2 -->|Pawn Mood & Social Webs| P7
    P3 -->|Trophic Food Web & Rain Cycle| P7
    P4 -->|Thermodynamics & Physical Math| P5
    P5 -->|Voxel Cell Navigation Geometry| P6
    P6 -->|Kinematic Waypoint Follower| P7
    P7 -->|Ecology & World State Events| P8
```

---

## 2. Waterfall Phase Breakdown & Status Matrix

| Phase | Subsystem | Key Deliverables | Verification Gates | Status |
|---|---|---|---|---|
| **Phase 1** | **Macro-Sim (DF)** | `GeologicalStratigraphyGenerator`, `RawMaterialProperties`, `HistoricalLedger` | 100% Determinism, Zero GC Allocation | **PASSED** |
| **Phase 2** | **Micro-Psychology** | `ContinuousMoodModel`, `MentalBreakStateMachine`, `ThoughtMemoryPool` | FSM State Guarantees, Pool Reuse | **PASSED** |
| **Phase 3** | **Autonomous Ecology** | `FoodWebEcosystem`, `EnvironmentalHazardCycle`, `DynamicRelationshipMatrix` | Mass Conservation, Cycle Triggers | **PASSED** |
| **Phase 4** | **Slider Math Engine** | `ReactionMatrix`, `SpellPhysicsMath`, `SocialMath` | Planckian Curves, SI Unit Bounds | **PASSED** |
| **Phase 5** | **Voxel Sandbox Core** | `VoxelWorld`, `GreedyVoxelMesher`, `AabbVoxelCollider`, `VoxelRaycast` | Swept Kinematics, Anti-Tunneling | **PASSED** |
| **Phase 6** | **3D Pathfinding** | `VoxelPathfinder`, `PathResult`, Pre-allocated Node Pools | 3D A* Waypoints, Step-Up Clearance | **PASSED** |
| **Phase 7** | **Realized Presentation** | `EcologyRealizer`, `ShelterEvacuationController`, `MainWorld.cs` | Visual Bunker Sealing, 99/99 Tests | **IN PROGRESS** |
| **Phase 8** | **Narrative Director** | Ollama JSON Intent Streaming, Whisper STT, Piper TTS Pipeline | Local Inference Latency, Audio Sync | **QUEUED** |

---

## 3. Phase 7: Realized Ecology Waterfall Stage Breakdown

Phase 7 connects the off-screen ecology simulation with live 3D visual presentation in Godot:

```mermaid
flowchart LR
    P7A["P7.1: Core Behavioral Evaluation\n(EcologyRealizer & ShelterEvac)\n[COMPLETE]"] --> P7B["P7.2: Presentation Integration\n(MainWorld spawns Predators/Prey)\n[COMPLETE]"]
    P7B --> P7C["P7.3: Visual Shelter Bunker\n(Den entrance block & sealed door)\n[COMPLETE]"]
    P7C --> P7D["P7.4: Pathfinder AI Link\n(Creatures traverse 3D terrain via VoxelPathfinder)\n[NEXT ACTION]"]
```

### Risk Gates & Acceptance Criteria for Phase 7 Completion:
1. **Zero-Allocation 60 Hz Loop:** Realized predator/prey behavior calculations must not allocate managed memory during steady-state ticks.
2. **Deterministic Shelter Sealing:** Den doors visibly seal shut when the rain hazard reaches `SheltersLocked` phase; unevacuated creatures outside sustain lethal pressure damage.
3. **Multi-Point 3D Navigation:** Realized creatures navigate around obstacles and climb 1-block cliffs using `VoxelPathfinder` waypoints rather than blind line-of-sight velocity steering.
4. **Pass All 99+ Unit Tests:** Maintain 100% test pass rate with zero compiler warnings.

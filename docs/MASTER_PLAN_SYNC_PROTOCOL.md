# Project Chimera — Master Plan Cross-Chat Synchronization & Proposal Protocol

**Document Version:** 1.0.0  
**Classification:** Operational Runbook & Multi-Session Governance Standard  
**Single Source of Truth:** `docs/PRD_MASTER.md` & `docs/MASTER_PLAN_SYNC.json`  
**Governing Authority:** Master Plan Executive Chat & Panel of Experts  

---

## 1. Executive Concept: The Master Plan as Single Source of Truth (SSOT)

In Project Chimera, the relationship between conversations and the Master Plan directly mirrors our runtime architecture:
> **Just as `Chimera.Core` is the absolute source of truth at runtime that presentation renderers must synchronize to, the `Master Plan` (`docs/PRD_MASTER.md` + `docs/MASTER_PLAN_SYNC.json` + `HANDOFF_STATE.md`) is the absolute Single Source of Truth for project direction that all chat sessions must synchronize to.**

Individual chat sessions (Mainline Integration, DF Physics Staging, Rain World Ecology, RimWorld Psychology, etc.) do not unilaterally alter project milestones, invariants, or architectural contracts. Instead:
1. Every conversation continuously reports its current status and **Immediate Next Steps** into `docs/MASTER_PLAN_SYNC.json`.
2. When a conversation or the user proposes an alteration, architectural deviation, or milestone adjustment, it submits a formal **Change Proposal** into the registry.
3. The dedicated **Master Plan Executive Chat** ingests the proposal, simulates and predicts **downstream dependency impacts**, and convenes the **Panel of Experts** to authorize, reject, or request refinement.
4. If a change is **User-Initiated**, it is given immediate priority authorization once verified safe against invariants and test suites.

```mermaid
flowchart TD
    subgraph Conversations ["Specialized Chat Sessions"]
        C1["Mainline Integration Chat\n(Core & Godot Presentation)"]
        C2["Dwarf Fortress Staging Chat\n(Macro Geology & Physics)"]
        C3["Rain World Staging Chat\n(Autonomous Ecology & Kinematics)"]
        C4["RimWorld Staging Chat\n(Micro-Psychology & Social Web)"]
    end

    subgraph SyncBus ["Cross-Chat Synchronization Bus (docs/MASTER_PLAN_SYNC.json)"]
        Registry["Live Workstream Registry\n(Active Focus & Immediate Next Steps)"]
        Proposals["Proposal Queue\n(ID, Scope, Downstream Impact Hypothesis, User-Flag)"]
    end

    subgraph MasterPlanChat ["Master Plan Executive Chat (Clearinghouse)"]
        Impact["1. Predictive Downstream Impact Engine\n(Evaluates 6 Dependency Tiers & Critical Path)"]
        Panel["2. Panel of Experts Clearance\n(Safety, Velocity, Cognitive Budget, Architecture, Risk)"]
        UserAuth{"3. User-Initiated?"}
        Update["4. Master Plan & Dashboard Sync\n(Updates docs/PRD_MASTER.md, sync JSON & visualizer)"]
    end

    C1 & C2 & C3 & C4 -->|Updates Next Steps on Every Reply| Registry
    C1 & C2 & C3 & C4 -->|Submits Change Proposal| Proposals

    Proposals --> Impact
    Impact --> Panel
    Panel --> UserAuth
    UserAuth -->|Yes: Immediate Safe Clearance| Update
    UserAuth -->|No: Standard 5-Panel Consensus| Update
    Update -->|Broadcasts Approved Plan| SyncBus
```

---

## 2. The Mandatory Chat Lifecycle Protocol (Every Reply & Turn)

Every conversation operating in the Project Chimera workspace must adhere to this 4-step synchronization lifecycle:

### Step 1: Read on Bootstrap
When a new conversation starts, it reads:
1. `HANDOFF_STATE.md`
2. `docs/MASTER_PLAN_SYNC.json`
3. `docs/PRD_MASTER.md`
4. `AGENTS.md`

### Step 2: Continuous Workstream Synchronization (End of Every Reply)
At the conclusion of **every assistant response**, the conversation must update its entry in `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams`:
- `lastActiveTurn`: Current milestone or operation completed.
- `currentFocus`: Current module or phase being addressed.
- `immediateNextSteps`: 3 to 5 concrete, fine-grained tasks to be executed next.
- *If the user modifies or alters the next steps during the conversation, the assistant immediately updates `immediateNextSteps` to reflect the user's direction.*

### Step 3: Submitting a Change Proposal
If a conversation or user wishes to:
- Change phase order or deliverables.
- Modify an architectural contract (`ISimulationTickable`, `IVoxelVolume`, `DoubleBufferedSnapshot`).
- Add a new subsystem or modify invariant rules.
- Change math models (e.g. allometric scaling formula, mood seeker decay rates).

The conversation generates a new proposal record in `docs/MASTER_PLAN_SYNC.json` under `proposals`:
```json
{
  "id": "PROP-XXX",
  "originatingWorkstream": "Stream-Name",
  "submittedBy": "User / Agent Role",
  "isUserInitiated": true,
  "title": "Clear 1-Sentence Proposal Title",
  "description": "Detailed technical rationale and proposed modification.",
  "affectedPhases": [7, 8],
  "predictedDownstreamImpact": "Hypothesis of how this affects downstream systems (e.g. swept AABB changes affecting 3D A* navigation).",
  "status": "PENDING_REVIEW"
}
```

### Step 4: Master Plan Processing & Verdict
The Master Plan Executive Chat processes `PENDING_REVIEW` proposals:
1. **Predictive Impact Analysis:** Traces the critical path across the 6 dependency levels:
   - Level 1: Foundations (`SliderId`, `VoxelWorld`, `DfMaterialTensor`)
   - Level 2: Spatial Physics (`3D DDA`, `Swept AABB`, `6-Tensors`, `Darcy Hydrology`, `Tissue Layers`)
   - Level 3: Navigation & Perception (`3D A*`, `ZeroAlloc Steering`, `Sensory Cones`)
   - Level 4: Micro & Macro Behaviors (`Pawn Capacities`, `Mood ODE`, `Unmanaged Memory`, `Territory Grid`, `Rain Cycle`)
   - Level 5: Kinematics & Agent AI (`3D Verlet Ragdoll`, `Slider AI`, `Realized Ecology`)
   - Level 6: Presentation & Immersion (`Greedy Mesher`, `Shaders`, `Audio Rumble`, `Ollama Director`)
2. **Panel of Experts Review:** Evaluates against the 5 Panel seats (Safety-First, Agent Velocity, Cognitive Budget, Architectural Alignment, Risk vs. Reward).
3. **Verdict Generation:**
   - `APPROVED`: Authorized. COMMANDER updates `docs/PRD_MASTER.md` (if a contract changed) and the sync JSON; `3 - SKILL UP & WATCHDOG` regenerates `docs/dashboard/index.html`.
   - `REFINEMENT_REQUIRED`: Feedback returned to originating workstream detailing missing invariants or test risks.
   - `REJECTED`: Denied with architectural reasoning.

---

## 3. User-Initiated Changes: Priority Fast-Track Authorization

When a change is requested by the **User**:
- `isUserInitiated: true`
- The Master Plan Chat treats user requests with highest priority.
- Rather than debating the user's intent, the Panel of Experts evaluates:
  1. *How do we implement the user's desire while preserving all 4 unbreakable invariants?*
  2. *What regression tests must be written to ensure zero broken builds?*
  3. *What downstream systems must be adapted to align with the user's vision?*
- Once safety tests and invariant checks pass, the proposal is authorized immediately (`STATUS: APPROVED`).

---

## 4. The Interactive Visualizer Integration

The live cross-chat bus is rendered directly in [`docs/dashboard/index.html`](dashboard/index.html) under the **`🧭 Studio Master Plan & Lenses`** tab:
- Displays all active chat workstreams and their real-time next steps.
- Displays all change proposals, downstream impact predictions, and Panel of Experts authorization verdicts.
- Accessible via one-click launcher [`open_plan.bat`](../open_plan.bat).

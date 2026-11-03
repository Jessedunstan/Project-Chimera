# Project Chimera — Conversation Lifecycle & Handoff Protocol

## 1. Purpose & Core Principle
Conversations with LLM assistants have an optimal context window. As conversations stretch past ~30-40 turns or accumulate extensive code and logs, context degradation ("drift") can cause hallucinations, forgotten invariants, or regression of previously verified code.

To prevent this, Project Chimera operates under a **Strict Continuous Handoff Protocol**:
1. When approaching context boundaries or finishing a key phase milestone, the AI initiates an immediate Handoff State Snapshot.
2. The user is prompted to archive the current conversation and open a fresh session.
3. The new conversation boots with the state snapshot and resumes development without context loss.

---

## 2. Conversation "Best-By" Trigger Indicators
A conversation reaches its Best-By date when any of the following occur:
- **Milestone Completion:** A distinct phase module (e.g., Phase 1 Macro-Sim Foundation) is fully implemented and passes all unit tests.
- **Turn Density:** 25–35 conversational turns have elapsed with multi-file modifications.
- **Context Compaction Signal:** When tool execution history or debug logs begin dominating context memory.

---

## 3. The 3-Step Handoff Execution Sequence

### Step 1: Snapshot Generation
The active AI generates/updates `HANDOFF_STATE.md` at the root of the workspace. This file must contain:
* Active Project Phase & Objective
* Completed Architectural Components
* In-Flight Tasks & Next Immediate Actions
* System Invariants & Unbreakable Rules (e.g. Model-View separation, zero Godot dependencies in `Chimera.Core`)
* Testing Status & Verification Commands
* Ready-to-use Prompt for the Next Session

### Step 2: Retirement Notification & The "Press 1 to Commit & Handoff" Option
When a conversation reaches its retirement limit (Turn 25–30) or completes a major milestone intended to close out the session, the AI notifies the user with the retirement prompt:
> 📦 **[CONVERSATION RETIREMENT & HANDOFF READY]**
> This conversation has reached its retirement boundary (Turn [X / 30]). All tests are verified (100% green).
> Reply with `1` to commit and close out:
> `[1] Run tests, update HANDOFF_STATE.md, commit all changes to Git, and generate the handoff package now.`

Upon receiving `1`, the agent commits the work, updates `HANDOFF_STATE.md`, and **immediately outputs the complete handoff package and fresh-boot prompt** so the user can transition to the new chat effortlessly.


### Step 3: Fast-Booting the Next Chat
In the new conversation, the user pastes the handoff prompt. The new AI reads `HANDOFF_STATE.md`, `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, and the living wiki index `wiki/README.md` (and relevant domain sub-wikis), **initiates the 8-role agent swarm from `docs/SWARM_ROSTER.md`** (subagent definitions do not persist between chats), runs the test verification command, and begins execution with zero friction and complete architectural alignment.

> [!IMPORTANT]
> The root `AGENTS.md` is an always-on rule file that enforces this bootstrap automatically, even if the pasted prompt omits it. Reading the living wiki (`wiki/README.md`) before processing the user's prompt ensures that as the codebase scales, no LLM loses track of architectural invariants, data models, or subsystem contracts. Every handoff prompt must still explicitly include the swarm initiation and wiki reading steps.

---

## 4. Multi-Conversation Workstream Architecture & Central Hub-and-Spoke Protocol

All parallel and specialized conversations (Mainline Integration, DF Staging, RimWorld Psychology, Rain World Ecology, Living Wiki) operate under a **Strict Hub-and-Spoke Orchestration Model** governed by the Master Planning & Orchestration Architect:

```mermaid
flowchart TD
    Hub["🏛️ MASTER PLANNING ORCHESTRATION HUB\n(docs/PRD_MASTER.md & docs/MASTER_PLAN_SYNC.json)"]
    S1["Stream 1: Mainline Core & Presentation"]
    S2["Stream 2: Dwarf Fortress Deep-Sim Staging"]
    S3["Stream 3: RimWorld Micro-Psychology Staging"]
    S4["Stream 4: Rain World Autonomous Ecology Staging"]
    S5["Stream 5: Living Wiki & Architecture Documentation"]

    Hub -->|1. Reads Multi-Step Sprint Assignments| S1
    Hub -->|1. Reads Multi-Step Sprint Assignments| S2
    Hub -->|1. Reads Multi-Step Sprint Assignments| S3
    Hub -->|1. Reads Multi-Step Sprint Assignments| S4
    Hub -->|1. Reads Multi-Step Sprint Assignments| S5

    S1 -->|2. Updates Deliverables & Test Gates| Hub
    S2 -->|2. Updates Deliverables & Test Gates| Hub
    S3 -->|2. Updates Deliverables & Test Gates| Hub
    S4 -->|2. Updates Deliverables & Test Gates| Hub
    S5 -->|2. Updates Deliverables & Test Gates| Hub
```

1. **Reading from the Hub at Boot:**
   - On every new turn or fresh session, every conversation reads `docs/MASTER_PLAN_SYNC.json` under `activeWorkstreams` and `HANDOFF_STATE.md` to identify its current phase, critical path dependencies, and assigned next steps.
2. **Deep Autonomous Sprint Execution ("Work Longer Before Coming Back"):**
   - The user mandates that agents must formulate larger, more detailed plans and work autonomously for extended durations without pausing to ask micro-permission.
   - **Mandatory 5–10 Step Sprint Queues:** Before execution, each chat formulates a concrete 5–10 step sprint queue (covering contract interfaces, unmanaged DoD algorithms, test suites, and living wiki updates).
   - **Autonomous Non-Stop Execution:** The agent executes all steps in the sprint in sequence, diagnosing and resolving compiler errors or test failures on its own before presenting the completed milestone to the user.
3. **Updating to the Hub on Every Reply:**
   - At the conclusion of each turn, every chat updates its dedicated section in `docs/MASTER_PLAN_SYNC.json` and `HANDOFF_STATE.md` with completed steps, active tests, and newly proposed actions.
4. **Proposal Clearinghouse:**
   - Cross-cutting architectural changes, new `SliderId` blocks, or modified component contracts must be registered as a `ChangeProposal` in `docs/MASTER_PLAN_SYNC.json`. The Master Planning Chat evaluates proposals through the 5-seat Panel of Experts before integration.
5. **Universal Invariants Preservation:**
   - No specialized conversation may alter or weaken the 4 unbreakable invariants: Pure C# Model-View Isolation, discrete 60Hz ticks, zero steady-state heap allocations, and lock-free DoubleBufferedSnapshot.

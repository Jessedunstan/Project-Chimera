---
name: chimera-checkpoint-handoff
description: >-
  Standard operating procedure for creating verified development checkpoints, closing out active
  conversations, generating structured handoff reports, and packaging state for orchestrating agents
  or successor sessions without context drift.
---

# Chimera Checkpoint & Handoff Protocol

This skill provides the standard workflow for checkpointing progress, closing out sessions, auditing invariants, and synthesizing machine-readable summary reports ready for ingestion by an orchestrating agent or fresh conversation context.

---

## 1. When to Trigger a Checkpoint / Close-Out

A checkpoint and close-out sequence must be initiated when:
1. **Milestone Completion:** A phase or functional subsystem (e.g. Phase 7 Realized Ecology) is implemented and verified.
2. **Context Window Saturation:** 25–35 conversational turns have elapsed with multi-file edits.
3. **Orchestrator Handoff:** An orchestrating agent or parent workflow requests a status payload to assign the next work package.

---

## 2. The 5-Step Checkpoint Execution Sequence

```mermaid
flowchart TD
    A["1. Verification Suite (dotnet test)"] --> B["2. Invariant & Purity Audit"]
    B --> C["3. Living Wiki Sync (wiki/)"]
    C --> D["4. Compile HANDOFF_STATE.md"]
    D --> E["5. Synthesize Orchestrator Payload"]
```

### Step 1: Verification Suite Run
Ensure zero compiler warnings and 100% test passing:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
dotnet test Chimera.sln
```

### Step 2: Invariant & Purity Audit (`chimera-invariants`)
Verify the 4 unbreakable rules:
1. **Model-View Purity:** Run `rg "using Godot" src/Chimera.Core/` — must return 0 results.
2. **Deterministic Ticks:** Confirm discrete tick indexing (`ulong microTickIndex`), no variable float delta times.
3. **Zero Allocation:** Confirm inner simulation loops and buffers use `Span<T>`, unmanaged structs, and zero steady-state heap allocations.
4. **Lock-Free Presentation:** Confirm presentation reads state exclusively via `DoubleBufferedSnapshot<T>`.

### Step 3: Living Wiki Sync (`chimera-wiki-manager`)
Ensure all modified or created classes, structs, and interfaces are reflected in:
- `wiki/architecture/application_block_diagram.md`
- Subsystem documentation in `wiki/simulation/` or `wiki/presentation/`
- Milestone roadmap in `wiki/roadmap/waterfall_milestones.md`

### Step 4: Update `HANDOFF_STATE.md`
Overhaul `HANDOFF_STATE.md` at repository root with:
- Current date and active phase.
- Verified test count and pass rate.
- Explicit list of modified, added, and audited files.
- Completed architectural components and immediate next roadmap steps.
- Fresh conversation bootstrap prompt (including the 8-role swarm initiation reminder).

### Step 5: Synthesize Orchestrator Summary Report
Generate a standardized summary block for the orchestrator or user containing:
- **Phase & Milestone Status:** Completed vs In-Flight.
- **Verification Proof:** Test output summary and test count.
- **Artifacts & Wiki Links:** Direct links to updated wiki pages.
- **Next Executable Prompt:** Pre-packaged prompt to start the next session immediately.

---

## 3. Standard Orchestrator Output Template

When closing out, output the following structured format:

```markdown
### 🏁 Project Chimera — Session Checkpoint & Close-Out Report

**Active Phase:** Phase [X] — [Title]  
**Test Status:** [N]/[N] Tests Passing (100%)  
**Wiki Sync Status:** Verified & Synchronized (`wiki/`)  
**Swarm Status:** 8/8 Swarm Roles Audited  

#### Key Deliverables in This Session
1. `src/Path/FileA.cs`: Implemented ...
2. `wiki/subsystem/PageB.md`: Documented ...

#### Invariant Verification
- [x] Zero Godot references in `Chimera.Core`
- [x] Discrete 60Hz micro-tick determinism
- [x] Zero steady-state heap allocation in simulation loops
- [x] Lock-free DoubleBufferedSnapshot isolation

#### Ready-to-Use Next Session Prompt
```
I am continuing development on Project Chimera. Please read AGENTS.md, HANDOFF_STATE.md, HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, and the living wiki index wiki/README.md (plus relevant domain sub-wikis in wiki/ matching your workstream) to sync your architectural context BEFORE processing prompt instructions. FIRST initiate the agent swarm by defining all 8 roles from docs/SWARM_ROSTER.md and confirm "Swarm initiated: 8/8". Then verify the build with `dotnet test Chimera.sln` and continue the roadmap in HANDOFF_STATE.md §4.
```

---

## 4. The One-Key Checkpoint Protocol ("Press 1 to Commit")
**Anti-Spam Policy:** This banner is triggered ONLY at significant milestone boundaries (end of a 5–10 step sprint, major phase completion, or 25+ turn handoff). NEVER trigger it on routine conversational turns or single-file edits.

When a genuine milestone is reached:
```text
📦 **[MILESTONE CHECKPOINT READY]**
- Status: All tests passing (100% green).
- Milestone: [Summary of completed sprint deliverables].
- Action: Reply with `1` to execute the Git checkpoint immediately:
  [1] Run tests, update HANDOFF_STATE.md, and commit all changes to Git now.
```

When the user inputs `1`, the agent automatically runs test gates, stages changes (`git add .`), commits with a descriptive milestone message, and verifies a clean working tree.

```

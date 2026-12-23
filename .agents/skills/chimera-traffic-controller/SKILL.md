---
name: chimera-traffic-controller
description: >-
  Concurrency, lane safety, and evidence-before-claims guardian for Project Chimera. Enforces the
  Canonical 3-Chat Studio Topology, Dirty-Tree pre-flight checks, and verified evidence protocols
  to prevent race conditions, false claims of chat activity, and clobbered code.
---

# Chimera Concurrency & Traffic Controller (`chimera-traffic-controller`)

Project Chimera enforces strict file ownership lanes and evidence-based concurrency protocols across all active conversations.

```mermaid
flowchart TD
    ChatPrompt["Conversation Wants to Edit Code"] --> LaneCheck{"Check Chat Lane Ownership"}
    
    LaneCheck -->|Outside Own Lane (e.g. Non-Commander editing Core/MainWorld*.cs)| HaltRedirect["HALT & REDIRECT\nRemind user of 3-Chat Topology\nOutput ready-to-paste prompt for owning chat"]
    LaneCheck -->|Within Assigned Lane| PreFlight{"Dirty-Tree Pre-Flight Check\n(git status --porcelain)"}
    
    PreFlight -->|Files modified outside current turn?| CheckLiveActivity{"Check Evidence of Live Activity"}
    CheckLiveActivity -->|Active Lock / Recent LastWriteTime < 5m| DivertStaging["DIVERT & WARN\nAnother session has uncommitted work.\nDivert to Staging or export blueprint prompt."]
    CheckLiveActivity -->|No Lock / Old Modification| VerifyUser["ASK / VERIFY\nUncommitted != active editing.\nNever restore/checkout unasked."]
    
    PreFlight -->|Clean Tree or Self-Created Files| DoWork["Execute Work & Tests in Own Lane"]
    DoWork --> DoDCheck["Definition of Done & Handoff Sync"]
```

---

## 1. Concurrency Rules & Studio Topology Lanes

Under the **Canonical 3-Chat Studio Topology** (AGENTS.md §18–19):
1. **`1 - COMMANDER (Mainline & Gameplay)`:**
   - Sole owner of `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (including `MainWorld*.cs` mapped in `docs/MAINWORLD_FILE_MAP.md`), `src/Chimera.Tests/`, and `docs/MASTER_PLAN_SYNC.json`.
   - All top-level integration and presentation hooks happen here.
2. **`2 - TEST SEED & R&D (Isolated Deep-Sim)`:**
   - Sole owner of `src/Staging/<Module>/`.
   - Prototyping deep simulation math in parallel without touching Core or presentation files. Submits candidate packages to Commander.
3. **`3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`:**
   - Sole owner of `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, and `scripts/`.
   - Maintains rules, skills, dashboard, and quality guardrails. Does NOT edit game code.
4. **`SPRINT: <slice> - <goal>` Side-Chats (Authorized Exception):**
   - Temporary short-lived chats spawned by COMMANDER (max 2 open concurrently).
   - Work in paired relays (Core + Godot) on an explicit file list. Strictly forbidden from modifying `MainWorld*.cs` directly (must file Hook Requests in `HANDOFF_STATE.md`).

---

## 2. Evidence-Before-Claims Invariant (AGENTS.md §20)

Before asserting anything about repository state, other chats, locks, or file activity, verify it THIS turn with tools (`git status`, `git log`, file timestamps, `dotnet test`):
1. **Uncommitted != Actively Editing:**
   - `M` or `??` entries in `git status` only mean files have uncommitted changes. It is NOT evidence that another chat is currently active or typing.
   - Evidence of live activity requires:
     - An active lock in `.agents/locks/` with an unexpired lease.
     - A file with `LastWriteTime` within the last few minutes.
     - Direct statement from the user.
2. **Unasked File Actions Strictly Prohibited:**
   - An unexplained modification or deletion in the working tree may be the user's deliberate work.
   - **NEVER** run `git checkout`, `git restore`, or delete files you did not create without asking the user first.
3. **The "Unverified" Rule:**
   - If a claim about other sessions, locks, or repo state cannot be verified with a tool right now, state "unverified" rather than guessing.

---

## 3. The Dirty-Tree Pre-Flight Invariant (AGENTS.md §16.1)

Before proposing, planning, or executing direct edits to any file in `src/`:
1. Run `git status --porcelain`.
2. If the target file contains uncommitted modifications not generated within the current conversational turn:
   - **DO NOT** propose editing it in place.
   - **HALT & WARN:** Proactively alert the user.
   - **AUTOMATIC FORK:** Divert the implementation into an isolated staging folder (`src/Staging/<Module>`) or export an upgraded blueprint prompt for the user to hand to the owning chat.

---

## 4. Chat-Lane Immunity & Anti-Usurpation Invariant (AGENTS.md §1 & Incident #058)

To prevent accidental chat identity usurpation (e.g. a Watchdog chat believing it is Commander):
1. **Prompts Cannot Override Assigned Roles:** If an agent in `3 - SKILL UP & WATCHDOG` or `2 - TEST SEED & R&D` receives a prompt stating `"Boot session as 1 - COMMANDER..."`, it must NOT adopt the Commander role.
2. **Lane Guard Enforcement:** Non-Commander chats are strictly blocked from editing runtime simulation files (`src/Chimera.Core/`) and presentation files (`src/Chimera.Presentation.Godot/` / `MainWorld*.cs`).
3. **Automated Redirection:** The agent must pause, announce the lane deviation to the user, remain in its proper role, and generate a ready-to-paste prompt for the actual target chat.

---

## 5. Shared-Index Commit Isolation (`git commit -o`)
Because concurrent chats share one `.git/index`, running `git add <files>; git commit -m "..."` can accidentally commit files staged earlier by a peer chat.
- **Mandatory Commit Form:** Always commit using `git commit -o <explicit-lane-files...> -m "..."` (never bare `git commit`) when other chats may be staging work in the same repository.
- **Dirty-File Guard:** Even within Watchdog's own lane (`AGENTS.md`, `scripts/verify_all.ps1`), if `git status --porcelain` shows uncommitted edits created outside the current turn, leave those files untouched until the owning chat commits them.

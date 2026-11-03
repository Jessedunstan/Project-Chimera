---
name: chimera-traffic-controller
description: >-
  Concurrency and file collision safety guardian for Project Chimera. Manages cross-conversation file
  locks in .agents/locks/, preventing race conditions, broken builds, and clobbered code when multiple
  specialized chat sessions run simultaneously.
---

# Chimera Concurrency Traffic Controller (`chimera-traffic-controller`)

When multiple conversations operate in parallel across Project Chimera (e.g. Dwarf Fortress Staging, Rain World Ecology, RimWorld Psychology, and PRINCIPLE SKINNER), **uncoordinated concurrent writes to shared directories (`src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`, `Chimera.sln`) risk catastrophic race conditions, compilation failures, and overwritten progress.**

The **Traffic Controller** provides atomic file locking, lease timeouts, and concurrency status checks to guarantee that only one conversation edits shared core code at any time, while allowing staging chats to innovate safely in parallel within their isolated folders.

```mermaid
flowchart TD
    ChatPrompt["Conversation Wants to Edit Code"] --> CheckTarget{"Target Directory?"}
    
    CheckTarget -->|Isolated src/Staging/<Module>/| StagingAllow["ALLOW (Parallel Safe)\nNo lock required for isolated staging"]
    CheckTarget -->|Shared src/Chimera.Core/ or Presentation/| LockCheck{"Check .agents/locks/core.lock"}
    
    LockCheck -->|Lock Free or Expired| AcquireLock["Acquire Lock via scripts/manage_locks.ps1\nRecord Conversation ID, Timestamp & Intent"]
    LockCheck -->|Lock Held by Another Chat| BlockWarn["BLOCK & WARN\nNotify User: Another chat is actively editing Core.\nWait or work in Staging."]
    
    AcquireLock --> DoWork["Execute Core Implementation & Tests"]
    DoWork --> ReleaseLock["Release Lock on Completion via FLOW-Watchdog"]
```

---

## 1. Concurrency Rules & Boundaries

1. **Staging is Always Parallel-Safe:**
   - Conversations operating inside `src/Staging/<Subsystem>/` (e.g. `src/Staging/DwarfFortress/`, `src/Staging/RainWorldEcology/`) do not need exclusive core locks. They can run concurrently without risk.
2. **Shared Core Requires Exclusive Lock:**
   - Any operation modifying `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`, or root `.sln` / `.csproj` files MUST acquire the `core.lock`.
3. **Automated Stale Lock Release (Lease Timeout):**
   - Locks carry a default lease timeout of 15 minutes. If a conversation terminates, crashes, or stalls, the lock expires automatically to prevent deadlocks.
4. **The Dirty-Tree Pre-Flight Concurrency Invariant (AGENTS.md §16):**
   - Before proposing, planning, or executing direct edits to any file in `src/`, an agent MUST verify `git status`.
   - If target files show uncommitted or unstaged modifications from outside the current turn, the agent MUST NOT propose editing them in place. The agent must proactively warn the user and divert the work into an isolated staging folder (`src/Staging/<Module>`) or export an upgraded blueprint prompt for the owning chat.

---

## 2. Lock Management Commands

The controller operates via `scripts/manage_locks.ps1`:

### Acquire Lock:
```powershell
.\scripts\manage_locks.ps1 -Action Acquire -Resource "core" -Owner "Chat-Principle-Skinner" -Intent "Graduating DF Minecarts into Core"
```

### Check Lock Status:
```powershell
.\scripts\manage_locks.ps1 -Action Status -Resource "core"
```

### Release Lock:
```powershell
.\scripts\manage_locks.ps1 -Action Release -Resource "core" -Owner "Chat-Principle-Skinner"
```

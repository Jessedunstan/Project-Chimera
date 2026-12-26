---
name: chimera-prompt-router
description: Temporal Drift Pre-Flight Auditor, Chat-Lane Router, and Explicit User Expectation Contract mined from past transcripts. Checks if an incoming prompt or prior upgrade was already completed in another chat, flags chat-lane deviations, tags every Upgraded Prompt with the exact target chat name, and states exactly what action is expected from the user (Reply 1/2, Paste to Chat X, or Archive Chat).
---

# Project Chimera — Temporal Drift, Chat Router & User Expectation Skill (`chimera-prompt-router`)

## 1. Origin (Mined from Past Transcripts)
Synthesized directly from recurring user corrections across transcripts `08fa0b5b`, `1919112d`, `328156c7`, `14118e68`, and `2ad725df`:
- *"Double check that these 2 upgrades are still needed or need to be altered since the time that they were written. Please always check this when you receive a prompt."*
- *"Cool I'll always need you to tell me what chat to paste the upgraded prompts to."*
- *"Do I ask you to do them here or do I give them to my commander? There may be too many chats. Remind me if we deviate."*
- *"Do you need a handoff to a replacement chat? Or do I just archive you? Could you ALWAYS state what you expect from me. These chats have forgotten that a few times."*
- *"I can't tell what 1 2 3 4 options are... REMEMBER to ALWAYS format it like this."*

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Automatically at the **start of every incoming prompt** (Pre-Flight) AND at the **end of every reply** (Output Formatting).
- **User Trigger Keywords:** `"double check"`, `"still needed"`, `"which chat"`, `"who do I give this to"`, `"archive or handoff"`, `"what do you expect from me"`, `"too many chats"`, `"how did this happen"`, `"what happened exactly"`.

## 2.1 Mandatory Root-Cause Forensic Protocol ("How Did This Happen?")
Whenever the user asks `"how did this happen?"`, questions an error, or flags an identity/architectural deviation, the agent MUST immediately output a 3-part disclosure:
1. **Exact Forensic Narrative:** Step-by-step chronological reconstruction of what occurred, false assumptions, and drift.
2. **Key Lessons Learned:** Deep technical and behavioral insights derived from the failure.
3. **Permanent Prevention System:** Exact programmatic, file-level, or procedural guardrails enacted in the repository in that turn to prevent recurrence.

## 2.2 Asynchronous File-Backed Sprint Hand-Backs
Sprint chats write formal hand-backs directly to `HANDOFF_STATE.md` under `## Active Sprint Hand-Back Queue`. Instead of forcing the user to copy-paste walls of text, provide a 1-line command for the Commander chat (e.g. `ingest sprint handoff and archive`). Commander reads the file directly, updates `docs/MASTER_PLAN_SYNC.json`, and archives the hand-back.

## 3. Mandatory Pre-Flight Protocol (On Every Incoming Prompt)
1. **Temporal Codebase Drift Check (`AGENTS.md` §16.5):**
   - Compare the incoming prompt (and any prior Upgraded Prompt Candidates) against the live `HANDOFF_STATE.md`, `docs/MASTER_PLAN_SYNC.json`, and `src/` files.
   - Report explicitly:
     - **(a) Already Completed:** What landed in parallel sessions since the prompt was written.
     - **(b) Remaining Delta:** What still needs to be built or fixed.
     - **(c) Prompt Adjustment:** How the task was updated to fit the current baseline.
2. **Chat-Lane & Dirty-Tree Guard (`AGENTS.md` §16.1 & §18) + Workspace/Hub Disambiguation (`7d53368b` Step 232):**
   - Check `git status --porcelain` and `.agents/locks/`.
   - When directing the user to a local dashboard/hub or launcher, ALWAYS state the exact workspace/repo name and port, and verify the target scenario has a 1-click launch entrypoint (never tell the user to paste `/command` into `cmd.exe`).
   - If the prompt asks a non-owner chat to edit files owned by another active chat (e.g., editing `src/Chimera.Core/` or `MainWorld*.cs` from `3 - SKILL UP & WATCHDOG`), **HALT** before editing, remind the user of the canonical chat topology, and output a ready-to-paste prompt for the owning chat.

## 4. Mandatory End-of-Reply Protocol (On Every Assistant Response)
1. **Target Chat Stamp on Every Upgraded Prompt Candidate:**
   - Every copyable prompt block MUST begin with a bold target header:
     `🎯 **PASTE THIS PROMPT INTO CHAT:** [1 - COMMANDER / 2 - TEST SEED & R&D / 3 - SKILL UP & WATCHDOG / THIS CHAT]`
2. **Zero Numbered-List Collision (`AGENTS.md` §7.2):**
   - Expert Panel critiques MUST use bullet points (`•` or `-`).
   - Numbers (`[1]`, `[2]`, `[3]`) are reserved **exclusively** for the user's actionable choices.
3. **Explicit User Expectation Footer (`👉 WHAT I EXPECT FROM YOU NEXT`):**
   - Every standard interactive reply must end with an unmistakable instruction (omitted mid-relay during active `/chimera-do-all` autonomous execution per Anti-Premature-Halt Law) telling the user:
     - Whether to **Reply `1` / `2` / `3` right here in this chat**,
     - Whether to **Copy & Paste a prompt into another specific chat**, and
     - Whether this chat is **Active (keep open)**, **Ready for Checkpoint (`Reply 1`)**, or **Safe to Archive Immediately (no replacement needed)**.

4. **Pre-Suggestion Deduplication Audit (Incident #053):**
   - Before presenting options under `👉 WHAT I EXPECT FROM YOU NEXT`, the agent MUST audit existing scripts, tools, dashboards, and past milestones.
   - Prohibits offering options for features that already exist, and prohibits inventing administrative busywork to pad a menu template. If only 1 or 2 real tasks exist, present only those.

---

## 5. The Explicit Expectation Principle (Cross-Cutting Engineering Discipline)
Why this lesson extends across the entire architecture:
1. **Agent-User Interface:** Eliminates cognitive load and guessing for the human commander. The user always knows whether the agent is waiting, executing, expecting a decision, or recommending an archive/handoff.
2. **Subagent Delegation:** When delegating tasks to swarm roles, never issue vague instructions. Specify exact file ownership, output contracts, and exit criteria.
3. **Data-Oriented Simulation Contracts:** Model-View separation (`DoubleBufferedSnapshot<T>`) requires explicit, typed, unmanaged contracts. No system should ever assume or implicitly guess state from another layer.
4. **Zero-Hardcoding & Zero Silent Drops:** Explicit parameters and explicit user escalations prevent hidden bugs, forgotten steps, and invisible assumptions.

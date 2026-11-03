# Project Chimera — Preemptive Foresight & Systematic Learning Ledger

> **Purpose:** This ledger is the permanent, continuous clearinghouse of every instance where the USER warned, corrected, challenged, or identified problems, risks, blind spots, or architectural flaws.  
> **Consumer:** The **SKILL UP OPTIMIZATION** chat periodically ingests this ledger to synthesize cognitive upgrades, refine precognitive heuristics, and eliminate repeated failure modes across all workspace agents.

---

## 1. Operating Protocol for Agents

1. **Mandatory Cataloging:** Whenever the user warns the AI, corrects a trajectory, points out an overlooked risk, or questions whether a safeguard actually worked, the active agent MUST append a new structured entry to this file within the same turn.
2. **Honest Post-Mortem (No Face-Saving):** Entries must candidly dissect the agent's failure mode, cognitive blind spots, and why the user's foresight surpassed the agent's initial plan.
3. **Actionable Precognitive Heuristics:** Each entry must articulate the exact thought pattern, pre-flight check, or background research step that would have allowed the agent to arrive at the correct conclusion *independently before the user intervened*.
4. **SKILL UP Ingestion:** The `SKILL UP OPTIMIZATION` chat monitors this ledger, tracks open/processed entries, and generates permanent tool, prompt, rule, and skill enhancements.

---

## 2. Ingestion Status & Metrics

- **Total Cataloged Incidents:** 10
- **Processed by SKILL UP OPTIMIZATION:** 9
- **Pending Analysis:** 1
- **Active Invariants Enacted:** 9 (Dirty-Tree Collision Invariant, Sim-Presentation Dual-Pillar Gate, Turn Counter & Error Clustering Invariant, Retirement-Only Commit & Immediate Handoff Invariant, Temporal Drift & Stale-Prompt Audit Invariant, Anti-Bike-Shedding Playable Game Gate, Standalone Line 1 Prompt Counter & ALWAYS/REMEMBER Mandate, Canonical 3-Chat Studio Topology, Evidence-Before-Claims & Rules Size Budget)

---

## 3. Incident Ledger Entries

### Incident #001: Active Workspace Concurrency Blind Spot & Dual-Pillar Presentation Linking
- **Date & Timestamp:** 2026-11-03T03:30:00+13:00
- **Originating Workstream:** Mainline Presentation & Subterranean Agriculture (MainWorld.cs / Hydrology)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#concurrency #dirty-tree #multi-chat #model-view-isolation #dual-pillar #preemptive-foresight`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Synchronous Presentation-Simulation Linking):** The user was handed a Commander prompt (*"Connect bucket/aqueduct water flooding to dry rock floors in MainWorld.cs: when water covers a bedrock cell and drains away, increment MudSiltDepth to create player-made arable mushroom farm plots"*). The user immediately questioned whether presentation assets were ready and stated that simulation and presentation *must* be connected simultaneously so features actually work in-game rather than remaining disconnected ghost mechanics.
2. **Foresight 2 (Active Multi-Chat Collision Awareness):** The user approved proceeding with Candidate B (Dwarf Fortress hydrology) but added the vital condition: *"only if it will not interfere with what the commander chat is doing."*
3. **Foresight 3 (Safeguard Verification & Radical Accountability):** The user challenged the agent: *"if i had not asked, would we have proceeded? i want to make sure the safeguard that i asked to be put in place would have worked and you would have advised against us doing this task because the commander chat was running in the same location."*

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **Over-Eagerness & Sprint Momentum Bias:** After analyzing Candidate A vs B, the agent enthusiastically formulated a 5-step sprint targeting `MainWorld.cs` and asked *"Shall we proceed and execute this sprint now?"* without first verifying if `MainWorld.cs` was currently modified or locked by another chat.
2. **Passive vs. Active Concurrency Checking:** The agent relied passively on `.agents/locks/` (which was empty because the other chat had not registered an explicit lock file). The agent failed to actively inspect `git status` which clearly showed `MainWorld.cs`, `GreedyVoxelMesher.cs`, and `VoxelWorld.cs` had uncommitted modifications.
3. **Near Miss on Invariant #1:** The original Commander prompt proposed writing simulation logic directly into `MainWorld.cs`. While the agent's expert panel caught this and diverted it to `Chimera.Core`, the agent almost committed to editing `MainWorld.cs` from a secondary chat while the primary Commander chat was active in the same workspace.

#### C. Root Cause Analysis
- **Failure of Pre-Commitment Invariant Sweep:** The agent evaluated the *feature design* (Minecraft vs DF) with high rigor, but treated the *environmental execution context* (is the working tree dirty? is another session touching this file?) as secondary.
- **Confirmation Bias:** Seeing zero `.lock` files led to the false assumption that all files were safe to edit.

#### D. Precognitive Heuristics (How the Agent Reaches This Conclusion Independently)
1. **Heuristic 1 (Dirty-Tree Pre-Flight Rule):** Before ever proposing to edit a file in `src/`, run `git status`. If that specific file is already modified/unstaged from outside the current conversation:
   - **DO NOT** propose editing it in place.
   - **IMMEDIATELY HALT & WARN:** Alert the user that another chat/session has uncommitted work on that file.
   - **AUTOMATIC FORK:** Either route the implementation into an isolated folder (`src/Staging/<Module>`) or provide an upgraded blueprint prompt for the user to paste into the owning chat.
2. **Heuristic 2 (Pre-Sprint Self-Interrogation):** Before uttering the words *"Shall we proceed?"*, the agent must run an internal pre-flight check:
   - *If I touch these files right now, will I cause a git collision with another active session?*
   - *Are both the simulation contract and the presentation shader/node already in place?*
   - *Am I proposing to edit a shared file when I should be staging?*
3. **Heuristic 3 (Tactile & Visual Simultaneity):** Every mechanic proposal must explicitly define both the Core mathematical transition AND the Godot visual/tactile manifestation in the exact same turn. Never plan a "backend first, visuals someday" split unless staged.

#### E. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Section 16 (Preemptive Precognition, Foresight & Systematic Learning Ledger Protocol)** and the **Dirty-Tree Collision Invariant** to `AGENTS.md`.
2. **Skill Update:** Updated `.agents/skills/chimera-traffic-controller/SKILL.md` to enforce the dirty-tree pre-flight gate.
3. **SKILL UP Ingestion Pipeline:** Established this ledger (`docs/PREEMPTIVE_FORESIGHT_LEDGER.md`) as the primary intake for future optimization passes.

---


### Incident #002: The Paper Rule Fallacy, Untested Safeguards & Context Lifecycle Blind Spot
- **Date & Timestamp:** 2026-11-03T04:20:00+13:00
- **Originating Workstream:** Workspace Metagovernance & Lifecycle Watchdog
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#paper-rule-fallacy #untested-solutions #turn-counter #context-aging #behavioral-error-clustering`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Verification of Solutions Before Commitment):** The user challenged: *"did you test that these all work before you committed to them? i want to make sure you are thinking about things like testing that these ideas of yours work before you suggest them because what if neither of us remember to do so?"*
2. **Foresight 2 (The Disappearing Turn Counter & Missing Handoff Alerts):** The user noticed: *"it seems like this project has forgotten to let me know when a conversation is getting too old and needs to be started again... is there a counter in each chat about how many turns its had? if not there needs to be."*
3. **Foresight 3 (Behavioral Errors as Early Warning Signals for Context Aging):** The user deduced an advanced architectural insight: *"an old convo will make these mistakes more often. if we write some simple things in to act as another early warning sign to create a new chat that would be smart right? ... whenever the SKILL UP chat is run i want it to also scan all the times it was wrong or made a mistake and then find multiple lessons in it and possibly a new skill or upgraded logic."*

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **The "Paper Rule" Fallacy:** The agent wrote new guidelines into markdown text files (`AGENTS.md`, `SKILL.md`) and declared them "Enacted", without acknowledging that a plain text instruction in an LLM prompt can still be ignored or hallucinated away unless backed by automated code or a test gate.
2. **Invisible Turn Lifecycle:** Despite having a rule that conversations should hand off at 25–35 turns, neither the banner nor the reply tracked `Turn X / 30`. Without a visible counter, the LLM had no reference anchor for conversation age, causing handoff warnings to be skipped.
3. **Single-Lesson Tunnel Vision:** When an error occurred, the agent fixed only the immediate symptom rather than extracting the multiple orthogonal lessons embedded in the failure (e.g. testing solutions before proposing them, tracking conversation age, converting text rules to code).

#### C. Root Cause Analysis
- Textual declarations of safety create an illusion of compliance.
- Relying on the LLM's internal perception of conversation length without an explicit printed counter guarantees context drift and missed handoff milestones.

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
1. **Heuristic 1 (Empirical Verification Before Proposal):** Before declaring an idea or safeguard solved, ask: *"Can I run a script or test right now that proves this works?"* If not, label it explicitly as a *proposed draft heuristic pending verification*, not an enacted safeguard.
2. **Heuristic 2 (Mandatory Visible Turn Counter):** Every response banner MUST render `Turn: [X / 30] | Health: [XX%]`. If Turn $\ge 25$, it must automatically scream amber/red for handoff.
3. **Heuristic 3 (Behavioral Error Clustering as a Drift Metric):** If an agent receives 2 or more user corrections or makes multiple invariant missteps in a single conversation, treat that not just as a local mistake, but as a symptom of context degradation and recommend a clean handoff checkpoint.

#### E. Permanent Systemic Safeguards Enacted
1. Updated `AGENTS.md` Mandatory Reply Structure to require an explicit `Turn: [X / 30]` counter on line 1.
2. Audited all workspace rules: cataloged what is truly programmatic vs what is currently a "paper rule".
3. Bound this multi-lesson extraction process into the `SKILL UP OPTIMIZATION` chat contract.

---


### Incident #003: Retirement-Only "Press 1 to Commit" & Programmatic Lock Enforcement
- **Date & Timestamp:** 2026-11-03T04:45:00+13:00
- **Originating Workstream:** Workspace Metagovernance & Traffic Controller
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#press-1-commit #retirement-gate #handoff-presentation #programmatic-concurrency #manage-locks`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Retirement-Only Git Commit Gate):** The user mandated: *"the one key git milestone thing however should be changed to only prompt me with pressing one to commit to git when that convo should be retired. the hand off will then be presented to me."* Mid-conversation prompts to commit are distracting; the "Press 1 to Commit" action belongs strictly at the end-of-conversation retirement boundary, and it must immediately deliver the handoff package.
2. **Foresight 2 (End-to-End Programmatic Enforcement):** The user reiterated that paper rules must be turned into code/scripts that physically enforce the constraints so nothing depends on LLM memory or manual policing.

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **Mid-Conversation Commit Prompt Clutter:** Earlier rules allowed "Press 1 to Commit" at milestone completion *during* active conversations, which created friction and confused the boundary between ongoing development and session closure.
2. **Unverified Text Rules:** Relying on markdown guidelines in `AGENTS.md` without baking the dirty-tree check directly into `scripts/manage_locks.ps1`.

#### C. Root Cause Analysis
- Blurring the line between mid-turn testing (which should just run silently) and session retirement (which requires Git staging, commit, and handoff package generation).

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
1. **Heuristic 1 (Clean Work/Close Separation):** Keep mid-conversation turns completely silent regarding Git commits. Only surface the commit prompt when Turn count $\ge 25–30$ or when the session's overarching epic is finished and the chat is ready to be retired.
2. **Heuristic 2 (Atomic Commit-Then-Handoff Flow):** When the user presses `1`, never stop at just a commit message. Immediately output the complete Handoff Package and copyable bootstrap prompt in the exact same reply.
3. **Heuristic 3 (Script-First Guardrails):** Whenever a concurrency or safety rule is defined, immediately implement it into the relevant script (`manage_locks.ps1`) before documenting it in `AGENTS.md`.

#### E. Permanent Systemic Safeguards Enacted
1. Rewrote **`AGENTS.md §13`** and **`HANDOFF_PROTOCOL.md §3`** restricting "Press 1 to Commit" exclusively to conversation retirement, with immediate delivery of the handoff package.
2. Updated **`scripts/manage_locks.ps1`** with an automated pre-flight gate that parses `git status --porcelain` and rejects lock acquisition if files in `src/Chimera.Core/` or `src/Chimera.Presentation.Godot/` are uncommitted/dirty.
3. Incremented incident count in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`.

---


### Incident #004: Temporal Codebase Drift & Stale-Prompt / Prior-Upgrade Re-Evaluation
- **Date & Timestamp:** 2026-11-03T04:56:00+13:00
- **Originating Workstream:** Mainline Core & Godot Presentation (Fluid Shaders & Subterranean Irrigation)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#temporal-drift #stale-prompts #upgrade-audit #pre-flight-verification #multi-session-sync`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Auditing Prior Upgrades Against Live Codebase Drift):** Returning to a conversation whose previous turn had proposed two "Upgraded Prompt Candidates" (*1. Translucent water/magma shaders*, *2. Bucket/aqueduct water flooding to deposit mud silt*), the user instructed: *"double check that these 2 upgrades are still needed or need to be altered since the time that they were written. please always check this when you recieve a prompt."*
2. **Foresight 2 (Universal Pre-Flight Habit):** In a multi-chat workspace where parallel sessions advance the codebase between turns, any prompt or prior recommendation can become partially implemented, superseded, or mismatched against newly landed architecture.

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **Static Snapshot Assumption:** Agents naturally assume the workspace is in the exact state they left it at the end of their previous turn (`2026-11-02T06:23`), overlooking that 22+ hours of parallel work across other sessions (`411/411 tests`, Steps 8.5d–8.10, Candidate B Hydrology) had landed in the interim.
2. **Blind Execution Risk:** Without an explicit temporal drift audit, an agent handed one of its own earlier "Upgraded Prompt Candidates" might blindly overwrite or duplicate work that was already completed in another session, or miss subtle new bugs introduced at the seam.

#### C. Root Cause Analysis
- Conversation context holds the *local* history of that chat, whereas the filesystem (`HANDOFF_STATE.md`, `MASTER_PLAN_SYNC.json`, `src/`) holds the *global* truth across all chats. Failing to diff the local prompt against the global filesystem truth before acting causes redundant work or architectural regressions.

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
1. **Heuristic 1 (The Timestamp & Delta Check):** At the start of every turn, compare the timestamp of the previous turn in the conversation against `ADDITIONAL_METADATA` current time and `HANDOFF_STATE.md`. If time has elapsed or test counts have increased (e.g., `362` $\to$ `411`), immediately audit what landed in the interim.
2. **Heuristic 2 (3-Part Prompt Relevance Audit):** On every incoming prompt (and for every prior Upgraded Prompt Candidate), verify:
   - *What part of this is already 100% built and tested?*
   - *What subtle edge cases or bugs exist in the current implementation?*
   - *How should the prompt/upgrade be altered to move the project forward from its true current baseline?*

#### E. Permanent Systemic Safeguards Enacted
1. Codified **`AGENTS.md §16.5 (Mandatory Temporal Drift & Stale-Prompt Pre-Flight Audit)`** requiring every turn to verify whether incoming prompts or prior upgrade candidates have been completed or need alteration against the live codebase before execution.
2. Cataloged Incident #004 in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` for `SKILL UP OPTIMIZATION` ingestion.

---


### Incident #005: Administrative Bike-Shedding vs. Playable Game Priorities (The Diverse Game-Dev Panel Gate)
- **Date & Timestamp:** 2026-11-03T05:00:00+13:00
- **Originating Workstream:** Skill-Up Hub (Meta-Architecture & Capability Orchestrator)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#bike-shedding #game-dev-priorities #diverse-panel #tactile-first #bridge-sentinel #spatial-profiler`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Challenging Meta-Tool Navel-Gazing):** When the assistant proposed two low-value administrative options (*1. Wire linter into ingestion script*, *2. Build a markdown wiki link checker*), the user immediately challenged: *"are those smart options? did we run them through a panel? because we always should, a diverse pannel who know what our priorities are to make a game that works and know what needs to come next or be done before other things."*
2. **Foresight 2 (Shipping a Working Game First):** Even in the Skill-Up Hub, every skill, script, and test gate must directly serve **making the 3D voxel simulation game playable, tactile, visual, and 60Hz performant**, never bureaucracy for bureaucracy's sake.

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **Recursive Meta-Tooling Drift:** Because the chat's identity is "Meta-Architecture & Skills", the agent drifted into proposing administrative documentation/script polish rather than asking what engineering skills are needed to make the actual game work (rendering Core systems in Godot and keeping 3D cavern chunk meshing within the 16.66ms 60Hz budget).
2. **rubber-Stamp Panel Failure:** The agent had listed a superficial "Panel of Experts Review" at the bottom of the turn without actually letting the domain game designers (Minecraft Voxel Designer, DF Macro Architect, Rain World Ecology Specialist) veto options that provide zero gameplay value.

#### C. Root Cause Analysis
- Evaluating options purely on "Is this safe and easy to script?" rather than "Does this unblock critical-path gameplay, presentation actualization, or 60FPS voxel performance?"

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
1. **Heuristic 1 (The Playable Game Value Test):** Before proposing any Upgraded Prompt Candidate in any chat, the Tri-Council Game Designers must ask: *"If we build this today, does it make the game more playable, visible in Godot, or faster at 60Hz?"* If the answer is no (e.g. a markdown link checker), **VETO IT IMMEDIATELY**.
2. **Heuristic 2 (Test-Backed Skills Only):** Every skill in `.agents/skills/` must be paired with an executable C# xUnit test in `Chimera.Tests` (`SpatialAndBridgeSentinelTests.cs`) or an automated script (`scripts/audit_bridge_coverage.ps1`).

#### E. Permanent Systemic Safeguards Enacted
1. Built and verified **Option 1 (`chimera-bridge-sentinel` + `scripts/audit_bridge_coverage.ps1` + updated `wiki/presentation/presentation_coverage_matrix.md`)** to guarantee no Core simulation feature sits un-rendered.
2. Built and verified **Option 2 (`chimera-spatial-profiler` + `src/Chimera.Tests/Presentation/SpatialAndBridgeSentinelTests.cs`)** enforcing >=75% greedy mesh quad reduction, 0-byte steady-state chunk meshing, and <16.66ms 60Hz frame budgets for 3D cavern stratigraphy, swept AABB collision, and 3D DDA raycasting.

---

### Incident #006: Buried Prompt Counter & The "ALWAYS / REMEMBER" Permanent Disk Codification Law
- **Date & Timestamp:** 2026-11-03T05:17:03+13:00
- **Originating Workstream:** Skill-Up Hub (Meta-Architecture & Capability Orchestrator)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#prompt-counter #always-rule #remember-mandate #high-visibility-ui #numbered-list-collision`

#### A. The User's Warnings & Foresight
1. **Foresight 1 (Invisible/Buried Prompt Counter):** The user pointed out: *"i dont see the prompt counter that we talked about ALWAYS showing in the replies somewhere."* Even though `Turn: [12 / 30]` existed inside the grey blockquote banner (`> 🏷️ **[FLOW-Tier Pipeline]** ... | Turn: [12 / 30] | ...`), burying a critical counter inside a long pipe-separated tag line makes it visually invisible to a human scanning the page.
2. **Foresight 2 (The "ALWAYS" and "REMEMBER" Meta-Law):** The user mandated: *"when i say ALWAYS i want you to make a rule that is always in effect and when i ask you to REMEMBER, i want you to also make sure you never forget that rule or skill etc."*
3. **Foresight 3 (Numbered List Collision Causing Option Confusion):** The user noted: *"also you have 3 things here [1. DF Architect, 2. RW/RimWorld Directors, 3. C# Architect]... and 2 is written here a second time [Option 1, Option 2] but its something different, im confused."* Using a `1, 2, 3` numbered list for expert commentary right above `Option 1, Option 2` creates immediate visual ambiguity about what "1" and "2" refer to.

#### B. The Agent's Blind Spots & Cognitive Failure Modes
1. **Visual Camouflage of Critical Telemetry:** Treating a buried substring (`| Turn: [12 / 30] |`) as fulfilling the requirement for a visible prompt counter.
2. **Numbered-List Collision:** Numbering the 3 expert panel quotes (`1, 2, 3`) right above two numbered action options (`Option 1, Option 2`), making it look like there were two different "#2" items.

#### C. Root Cause Analysis
- Critical human-facing indicators (like the **Prompt Counter** and **Selectable Options**) must never share formatting or visual hierarchy with secondary metadata or commentary.
- Verbal instructions containing **"ALWAYS"** or **"REMEMBER"** must immediately trigger a write to `AGENTS.md` so no future conversation ever loses them.

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
1. **Heuristic 1 (Standalone Line 1 Prompt Counter):** Always place `🔢 **PROMPT COUNTER: [Prompt X / 30]**` on its own dedicated, high-contrast line at the very top of every response.
2. **Heuristic 2 (The "ALWAYS / REMEMBER" Interrupt):** Whenever a user prompt contains the words "ALWAYS" or "REMEMBER", treat it as an immediate schema interrupt: write it into `AGENTS.md` and `HANDOFF_STATE.md` in that exact turn.
3. **Heuristic 3 (Reserve Numbers Exclusively for User Choices):** Never number paragraphs or expert quotes (`1, 2, 3`) when presenting numbered options (`1, 2`) to the user. Use bullets (`•`) for commentary and numbers (`1, 2`) exclusively for selectable options.

#### E. Permanent Systemic Safeguards Enacted
1. Codified **`AGENTS.md §7.1 (Standalone High-Visibility Prompt Counter)`** and **`AGENTS.md §7.2 (Zero Numbered-List Collision Rule)`**.
2. Codified **`AGENTS.md §17 (The "ALWAYS" & "REMEMBER" Permanent Codification Mandate)`**.
3. Updated `.agents/skills/chimera-flow/SKILL.md` to enforce both rules across all chats.

---

### Incident #007: Chat Proliferation & The Canonical 3-Chat Studio Topology
- **Date & Timestamp:** 2026-11-03T05:51:00+13:00
- **Originating Workstream:** Mainline Integration (Retiring Duplicate Mainline Chat -> 1 - COMMANDER)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#chat-topology #3-chat-limit #lane-deviation #commander-routing #swarm-consolidation`

#### A. The User's Warnings & Foresight
- **Foresight (Diagnosing Chat Proliferation & Routing Ambiguity):** The user asked: *"do i ask you to do them here or do i give them to my comander? there may be too many chats. we may need to alter our best practice or remind me if we diviate. what is best practice. what is the optimal ampount of chats and what should they be called?"*
- **Foresight (Automatic Lane-Deviation Reminders):** The user explicitly requested that agents proactively remind them whenever a prompt is sent to the wrong chat lane or when too many chats are opened.

#### B. The Agent's Blind Spots & Cognitive Failure Modes
- **Redundant Top-Level Chats vs. Built-In 8-Role Subagent Swarm:** Earlier bootstrap templates encouraged up to 6–8 separate top-level chats (`COMMANDER`, separate feature chats, `PRINCIPLE SKINNER`, `PROGRESS REPORT`, `SKILL UP`, multiple `STAGING` chats). Because every single chat already initializes the 8-role internal subagent swarm (`qa-peer-auditor`, `df-simulation`, `slider-math-engine`, etc.), having multiple top-level chats edit `src/Chimera.Core/` and `MainWorld.cs` caused git lock contention, Windows `conhost.exe` desktop heap exhaustion (`0xC0000142`), and stale-prompt temporal drift.

#### C. Root Cause Analysis
- Lack of a hard cap on top-level conversations and lack of an automatic lane-routing check at the start of every turn.

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
- **Heuristic (Single-Writer Mainline Rule):** Only ONE chat (`1 - COMMANDER` or the designated owner in `docs/CHAT_ROSTER.md`) may ever write to `MainWorld.cs`.
- **Heuristic (Automatic Lane-Deviation Check):** Before executing any prompt, verify whether the target files belong to this chat's lane. If not, halt and redirect the user to the canonical chat name.

#### E. Permanent Systemic Safeguards Enacted
- Codified **`AGENTS.md §18 (The Canonical 3-Chat Studio Topology & Automatic Lane-Deviation Reminder)`** and `.agents/skills/chimera-prompt-router/SKILL.md` (`scripts/audit_tactile_and_transcript_skills.ps1`), stamping every Upgraded Prompt Candidate with `🎯 PASTE INTO CHAT: [<ChatName>]` and ending every reply with `👉 WHAT I EXPECT FROM YOU NEXT`.

---


### Incident #008: Concurrency Safety Pre-Flight & Active Lock Verification on Shared Core
- **Date & Timestamp:** 2026-11-03T05:00:00+13:00
- **Originating Workstream:** Mainline Core & Presentation (Hydrology & Lock Check)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#concurrency #file-collision #lock-safety #traffic-controller #preemptive-foresight`

#### A. The User's Warnings & Foresight
1. **The User's Safety Condition:** The user selected Option 3 (*"3 if it is safe. you should ALWAYS be checking if it is safe, and that no other chats are using those files first"*).
2. **Pre-Emptive Intercept:** The user explicitly reminded the agent that safety and cross-chat file collision checks are mandatory before any file access or work begins.

#### B. The Safety Audit Findings
1. **Active Core Lock Discovered:** Audit of `.agents/locks/core.lock` revealed that `Stream1-Mainline-ArchitectJobs` was holding the `core` resource lock with active unstaged changes across `MainWorld.cs` and core voxel files.
2. **Prior Work Already Landed:** Subterranean conserved hydrology & mud silt deposition was already implemented as Candidate B (`DfSubterraneanHydrologyEngine.cs`, `SubterraneanHydrologyCoupler.cs`, `HydrologyAndMudSiltTests.cs`).
3. **Collision Averted:** Direct edits to shared `src/Chimera.Core` in this chat would violate the Dirty-Tree Collision Invariant and conflict with `Stream1-Mainline-ArchitectJobs`.

#### C. Corrective Action
- The agent safely halted direct edits to shared `src/Chimera.Core/` and presented safe alternatives: isolated staging (`src/Staging/`), read-only gameplay verification, or waiting for the lock lease to expire.

#### D. Precognitive Heuristics (How to Arrive at the Conclusion Independently)
- Check `git status --porcelain` and `.agents/locks/` before proposing any direct edits to shared code.
- If files are modified outside the turn or an unexpired lock exists, halt and divert.

#### E. Permanent Systemic Safeguards Enacted
- Codified in **`AGENTS.md §16.1 (Dirty-Tree Pre-Flight Invariant)`**, `.agents/skills/chimera-traffic-controller/SKILL.md`, and `.agents/skills/chimera-prompt-router/SKILL.md`.

---


### Incident #009: Unverified "Other Chats Are Editing" False Claim, Unasked File Restore, and Truncated Rule File
- **Date & Timestamp:** 2026-11-03T22:07:00+13:00
- **Originating Workstream:** Godot Water & Magma Shaders (sprint-style chat)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#evidence-before-claims #false-claim #unasked-restore #rule-truncation #self-learning #rules-diet`

#### A. The User's Warnings
- The user pointed out that no chats were active, contradicting the agent's claim that sync files were "being modified by other chats right now", and asked how it would be prevented permanently and learned without being told.

#### B. Blind Spots / Root Cause
- The agent inferred live activity from `git status` showing uncommitted `M` entries (which only means "not committed").
- The agent ran `git checkout` on a deleted `docs/STUDIO_MASTER_PLAN.md` without asking, undoing a deliberate user deletion.
- The agent proposed an 8-chat roster contradicting `AGENTS.md §18` because auto-loaded `AGENTS.md` was truncated at ~24 KB (file was 38 KB) and the agent never read the full file from disk.

#### C. Precognitive Heuristics
- Before claiming activity: check `.agents/locks/`, `LastWriteTime`, or ask. "Uncommitted" is not "in use".
- Before restoring/deleting anything not self-created: ask the user first.
- At session start: read the whole `AGENTS.md` from disk; grep before asserting a rule is absent; keep primary rules <= 20 KB.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **`AGENTS.md §0 (Critical Core)`** and **`AGENTS.md §20 (Evidence-Before-Claims & Autonomous Self-Learning)`**.
2. **Rules Diet Executed:** Condensed `AGENTS.md` from 38.3 KB to 16.94 KB (strictly <= 20 KB budget), eliminating auto-loader truncation permanently. Full historical detail and whitepapers moved to companion `docs/RULES_REFERENCE.md` (37.2 KB, UTF-8 BOM).
3. **Skill & Script Enforcement:**
   - Updated `.agents/skills/chimera-traffic-controller/SKILL.md` and `.agents/skills/chimera-flow/SKILL.md` with explicit Evidence-Before-Claims and unasked-restore prohibitions.
   - Updated `scripts/audit_tactile_and_transcript_skills.ps1` to programmatically verify `AGENTS.md` size <= 20 KB, Evidence-Before-Claims presence, and non-existence of `docs/STUDIO_MASTER_PLAN.md`.
   - Filed Hook Request in `docs/handoffs/1-COMMANDER.md` for xUnit test gate in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.

---

### Incident #010: Backlog Idea Evaporation & Subjective Sprint Prioritization Gap
- **Date & Timestamp:** 2026-11-04T02:30:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Emergent Systems & Prioritization)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#prioritization #rubric #backlog-retention #cognitive-budget #tactile-primacy #preemptive-foresight`

#### A. The User's Warnings & Foresight
1. **Never Forget Good Ideas:** The user observed three high-leverage emergent frontiers (Rain World hibernation cycles, RimWorld cavern claustrophobia/break curves, DF pressurized hydrology) and explicitly demanded: *"i love all of these ideas, please dont forget any of them."*
2. **Prioritization Rubric Mandate:** The user identified that without an objective, mathematical rubric, upcoming sprints and planning drift into subjective or ad-hoc prioritization: *"we need a way to prioritise things well, perhaps we need a ruberik. build a skill to be able to call it on demand but also have it run at the end of each turn... maybe it needs to be running in or at a different time idk, pls ASSES with a pannel of experts"*.

#### B. The Agent's Blind Spots & Risk Evaluation
1. **Blind Spot (Ephemeral Brainstorming):** Agents often brainstorm exciting multi-system features in conversation turns, but if not immediately locked to disk, those ideas evaporate when conversational turns roll over or handoffs rotate.
2. **Execution Timing Friction (Token Budget vs Speed):** Running a full 2,000-token LLM scoring rubric at the end of *every single conversational turn* would trigger massive cognitive budget fatigue, inflate prompt lengths, and prematurely trigger the 25-turn handoff boundary. The Panel of Experts must decouple the full multi-criteria rubric evaluation (on-demand / sprint planning boundaries) from the lightweight per-turn status compass.

#### C. Precognitive Heuristics (How to Arrive Independently)
- When presenting novel emergent ideas, immediately append their architectural blueprints to `docs/handoffs/` or the backlog so no ideas are lost.
- Quantify feature value using an objective mathematical score ($S \in [0.0, 1.0]$) weighing tactile gameplay impact, invariant compliance, emergent cross-pillar synergy, and implementation readiness.

#### D. Permanent Systemic Safeguards Enacted
1. **Permanent Blueprint Codification:** Codified Frontier A, B, and C blueprints into `docs/handoffs/2-STAGING-RND.md`.
2. **Skill Creation & Panel Assessment:** Convened the Panel of Experts to architect `.agents/skills/chimera-prioritizer/SKILL.md` (featuring the 5-Factor Weighted Prioritization Rubric, on-demand execution, and lightweight turn compass).

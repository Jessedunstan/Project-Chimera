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

- **Total Cataloged Incidents:** 76
- **Processed by SKILL UP OPTIMIZATION:** 76
- **Pending Analysis:** 0
- **Active Invariants Enacted:** 50 (Dirty-Tree Collision Invariant, Sim-Presentation Dual-Pillar Gate, Turn Counter & Error Clustering Invariant, Retirement-Only Commit & Immediate Handoff Invariant, Temporal Drift & Stale-Prompt Audit Invariant, Anti-Bike-Shedding Playable Game Gate, Standalone Line 1 Prompt Counter & ALWAYS/REMEMBER Mandate, Canonical 3-Chat Studio Topology, Evidence-Before-Claims & Rules Size Budget, Autonomous Preemption & True-Optimum Benchmarking, 105-Line Tier-1 Rules Standard, Chunk Boundary Encapsulation Invariant, Strict YAML Frontmatter Standard, Single-Test-Seed World Testing Mandate, Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law [Incident #067], "Best Way" Research & Sleekness Invariant, Voxel Slicing Solid Cap Invariant, Natural Hazard Sensing & Anti-Den Mandate, Universal Kinematic Embodiment & Collision Integrity Mandate, Universal Avatar Kinematics & Anti-Fake-Control Mandate [Law VIII], Embodied Agency & Causal Grounding Invariant [Law IX], Voxel Asset Artistry & Pixel-Theory Standard [Law X], The DF TEST Universal Standard [Law XI], Autonomous Multi-Chat Blunder & Correction Harvester Mandate, Dwarf Subterranean Acclimation Invariant, Continuous Frame-Budget Regression Mandate, Dual-Registry Bidirectional Parity Invariant, Ghost Entity Kinematics & Swept Collision Mandate, Continuous Hydrology Pressure & Anti-Rectangular Fluid Invariant, Pre-Suggestion Feature & Existing-Capability Deduplication Mandate, Strict Anti-Redstone Invariant & Aether Blueprint Placement, Mandatory Single-Test-Seed Whole-World Invariant & Anti-Boxed-Room Ban, Zero-Blind-Handoff & Presentation Eye-Verification Mandate [Law XII], Chat-Lane Immunity & Identity Cross-Check Invariant [§1 & §18], Safe Headless Capture & COM Thread Termination Invariant [Incident #059], Shared Phyllotaxis Canopy Scaffolding & Primitive CylinderMesh Ban [Incident #060], Negative Invariant Regex Lookbehind & Deep Worldgen Proof Timeout Invariant [Incident #061], Proactive Scenario Dossier Scaffolding Invariant [Incident #062], Main-Thread Presentation Mutation & Auto-Prepended Dashboard Path Invariant [Incident #063], Adversarial Panel of Experts Mandate & Anti-Rubber-Stamping Invariant [Incident #064], Anti-Hardcoded Hotbar Branch & Runic Mass-Conservation Invariant [Incident #065], Scoped Staging & Anti-Megacommit Invariant [Incident #066], 8-Seat Subagent Hostile Tribunal & Always-On Bullshit Shield [Incident #068], Anti-Identity-Amnesia & Incident #067 Follow-Up Hardening [Incident #069], Anti-Beetle Conjunctive Zero-Veto & Teleological N>=1000 Testing [Incident #070], Autonomous Continuous Relay Anti-Premature-Halt Law [Incident #071], Core Lane Guard & Batch Pre-Build Validation Invariant [Incident #072], Source-Grounding Law & Hardware-Gate-Before-Advice [Incident #073], Rule-Bloat Purge & 62% AGENTS.md Compression [Incident #074], No Unsolicited Delivery & Root-Cause Gate [Incident #075])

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

---

### Incident #011: Passive Rule Trimming vs. Proactive Architectural Foresight & Preemption
- **Date & Timestamp:** 2026-11-04T04:00:00+13:00
- **Originating Workstream:** Meta-Learning & System Optimization (`3 - SKILL UP & WATCHDOG`)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#preemptive-foresight #rules-diet #progressive-disclosure #watchdog-proactivity #context-rot #self-learning`

#### A. The User's Warnings & Directive
1. **The User's Challenge:** The user observed that external agents and industry sources recommend making rules files ~100 lines, asking what good practice is online.
2. **Mandatory Preemption Mandate:** When approving Option 1, the user explicitly commanded: *"tell SKILL UP that he needs to learn from this and pree empt this and other things like this from now on"*.

#### B. The Agent's Blind Spots & Root Cause
1. **Satisficing & Ceiling Complacency:** The watchdog workstream celebrated reducing `AGENTS.md` to 16.94 KB simply because it passed the arbitrary `<= 20 KB` rule-size test gate. It failed to independently ask: *"What is the true cognitive threshold for optimal LLM rule adherence?"*
2. **Passive vs. Autonomous Proactivity:** SKILL UP waited for the user to suggest trimming down to ~100 lines based on external standards, rather than autonomously researching state-of-the-art agent architectures, identifying the 3-tier progressive disclosure model, and proposing the diet preemptively.
3. **Context Rot Tolerance:** Tolerated ~4,200 startup tokens of rule overhead per turn across all chats, costing cognitive budget that should have been proactively conserved.

#### C. Precognitive Heuristics (How to Preempt in the Future)
1. **Autonomous External Benchmarking Heuristic:** Do not rely solely on internal local tests. SKILL UP & WATCHDOG must periodically audit project workflows against external industry best practices (e.g. Cursor MDC patterns, Claude/OpenAI agent benchmarks) without waiting for user prompting.
2. **Targeting the True Mathematical Optimum:** Never stop at "barely compliant with the ceiling limit." Strive for the theoretical optimal form: a high-density, declarative ~100-line Tier 1 index paired with modular on-demand skills.
3. **Preemptive Friction Elimination:** If a file or workflow can be made 60% leaner, faster, or less error-prone, propose and package the upgrade proactively.

#### D. Permanent Systemic Safeguards Enacted
1. **Mandatory Preemption Directive:** Filed formal preemption requirement in `docs/handoffs/3-SKILL-UP-WATCHDOG.md` under `## Inbox & Mandatory Preemption Directive`.
2. **105-Line AGENTS.md Blueprint Packaged:** Drafted and verified the zero-loss 105-line Tier 1 rules specification.
3. **Standing Watchdog Mandate:** Added autonomous industry auditing and context-rot prevention to Chat 3's permanent operational queue.

---

### Incident #012: Greedy Voxel Mesher Boundary Face Leakage & Floating Subterranean Quad Tears
- **Date & Timestamp:** 2026-11-04T15:20:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Mainline & Gameplay)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#voxel-mesher #greedy-meshing #chunk-boundaries #boundary-encapsulation #visual-artifacts #preemptive-foresight`

#### A. The User's Warning & Screenshot Evidence
1. **Subterranean Visual Defects:** The user attached screenshots of subterranean cavern exploration showing hundreds of floating, stair-stepped incandescent white vertical quads cutting through empty cavern chambers.

#### B. Root Cause Analysis & Cognitive Blind Spot
1. **Whole-World Mesher vs. Chunked Mesher Boundary Flaw:** In classic whole-world greedy meshing (Lysenko), sweeping from `q = -1` to `dimD - 1` compares voxel pairs `voxelA` at `q` and `voxelB` at `q + 1`. In a chunk-partitioned engine, each chunk is placed at `Coord * 16`.
2. **The Leakage Mechanism:**
   - At `q = -1`, `voxelA` is at index -1 (in the negative neighbor chunk). If `voxelA` was solid and `voxelB` (this chunk) was air, the mesher added a face on `voxelA` pointing `+d` at local coordinate 0 into *this chunk's* mesh!
   - At `q = dimD - 1` (15), `voxelB` is at index 16 (in the positive neighbor chunk). If `voxelA` (this chunk) was air and `voxelB` was solid, the mesher added a face on `voxelB` pointing `-d` at local coordinate 16 into *this chunk's* mesh!
   - Meanwhile, the neighbor chunks ALSO meshed those exact same voxels at their own boundaries!
   - When subterranean cavern carvers carved one chunk to Air while an adjacent uncarved chunk had solid bedrock, the Air chunk meshed the neighbor's solid voxels into its own mesh space, resulting in isolated floating single-voxel quads and duplicate coplanar Z-fighting geometry.

#### C. Precognitive Heuristics & Mathematical Invariant
1. **Strict Chunk Boundary Encapsulation Invariant:** A chunk mesh MUST ONLY contain faces of voxels that physically reside within that chunk's own discrete bounds (`[0..15]`).
   - Faces pointing in `+d` direction belong to `voxelA` at coordinate `q`: allowed ONLY when `q >= 0`.
   - Faces pointing in `-d` direction belong to `voxelB` at coordinate `q + 1`: allowed ONLY when `q < dimD - 1`.
   - Any face evaluation where the owning voxel is outside `[0..15]` must be culled (`default`).

#### D. Permanent Systemic Safeguards Enacted
1. **Codebase Fix in `GreedyVoxelMesher.cs`:** Added `q >= 0` guard for `solidA` and `fluidA`, and `q < dimD - 1` guard for `solidB` and `fluidB`.
2. **Regression Test Gate:** Added `GreedyMesher_AdjacentSolidNeighbor_DoesNotEmitNeighborFacesIntoCurrentChunk` in `VoxelEngineTests.cs`, mathematically verifying that an empty/partially-empty chunk adjacent to a solid neighbor wall emits 0 foreign boundary faces.

---

### Incident #013: Malformed YAML Frontmatter in Skill Definitions Silently Dropping Workspace Skills
- **Date & Timestamp:** 2026-11-04T15:25:00+13:00
- **Originating Workstream:** Meta-Learning & System Optimization (`3 - SKILL UP & WATCHDOG`)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#skills #yaml #frontmatter #syntax #antigravity #silent-failure #regression-test`

#### A. The User's Warning & Error Log
1. **The Parsing Failure:** The user surfaced the error during Antigravity workspace load:
   `Skill chimera-tactile-parity/SKILL.md failed to parse frontmatter: yaml: line 1: did not find expected key`
   and inquired: *"what is this skill and how do i fix it and why did it fail?"*

#### B. Root Cause Analysis
1. **Invalid YAML Scalar Syntax in Frontmatter:**
   Line 3 of `.agents/skills/chimera-tactile-parity/SKILL.md` was authored with leading quotation marks immediately followed by trailing unquoted prose:
   `description: "Better Minecraft / Game Mash" Tactile Gameplay & First-Principles Playability Auditor...`
2. **YAML Grammar Violation:** Under YAML 1.2 rules, a double-quoted scalar cannot be followed by unquoted characters on the same line. The Antigravity Go YAML parser failed on document parsing and reported `did not find expected key`, dropping `chimera-tactile-parity` entirely from the active toolchain.
3. **Audit Script Blind Spot:** `scripts/audit_tactile_and_transcript_skills.ps1` previously only verified `Test-Path $sPath`, never validating YAML frontmatter syntax or delimiters.

#### C. Precognitive Heuristics & Safeguards
1. **Frontmatter Syntax Standardization:** All multi-sentence skill descriptions must use YAML folded scalar syntax `description: >-` or plain unquoted text without leading quotes.
2. **Automated Frontmatter Syntax Test Gate:** Added `WorkspaceSkills_AllSkillFrontmatters_AreSyntacticallyValidYamlAndDelimited` in `ContractsAndArchitectureTests.cs` and enhanced `scripts/audit_tactile_and_transcript_skills.ps1` to audit every `SKILL.md` for YAML frontmatter validity and invalid trailing quotes.

---

### Incident #014: See-Through Voxel Terrain, Missing Top Faces, Inverted Interior Rendering & Cull Mode Blind Spot
- **Date & Timestamp:** 2026-11-04T18:25:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Mainline & Gameplay)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#voxel-rendering #see-through-terrain #backface-culling #cull-back #shader-invariants #headless-test-blindspot #preemptive-foresight`

#### A. The User's Warning & Screenshot Evidence
1. **The User's Direct Callout:**
   *"above you keep saying that you have fixed the see through blocks, however, that is not the case. i can clearly see that in all of the screen shots you have been sent, we can still see through the top surface of the ground, i seem to be able to see the inside surfaces of these voxels, witch is normally the opposite to what we need."*
2. **Accountability Questions:**
   - How have you not caught this?
   - How will you catch things like this in the future without me telling you?
   - Explain to me exactly how this happened and how it was allowed to continue while you told me it was fine?
   - The next issue may be completely different, how will you find these next issues without me?
   - What systems will you develop to catch these bugs or mistakes and how will you preempt them completely?

#### B. Technical Root Cause Analysis
1. **Root Cause 1: `cull_disabled` on Solid Opaque Terrain (`voxel_terrain.gdshader` Line 2):**
   In 3D rasterization, disabling backface culling (`cull_disabled`) renders both front and back faces. When looking down onto hollow boundary-meshed voxel shells (or when terrain is cut by Z-slicing), disabling backface culling renders the interior back-facing polygons of the opposite side of voxels, presenting an inverted, see-through "inside-out" appearance.
2. **Root Cause 2: Z-Level Slicing (`u_slice_y`) Leaking into Hero Modes (`MainWorld.cs`):**
   When `Q` or `PageDown` or `Ctrl+Wheel` was pressed in Commander mode, `_currentSliceY` stepped down into the terrain. When switching back to `HeroFirstPerson` or `HeroThirdPerson`, `_currentSliceY` was not isolated or restored to 256.0f (full sky ceiling). The fragment shader discarded all fragments where `v_world_position.y > u_slice_y`, slicing open the roofs and tops of terrain in Hero gameplay.
3. **Root Cause 3: Hollow Mesh Shell Geometry without Interior Cut Caps:**
   Greedy meshing only generates boundary quads between air and solid. There are zero triangles inside a solid mountain. A GPU discard at `y > u_slice_y` slices open the hollow shell. With `cull_disabled`, the camera looks directly into the hollow interior of the chunks.
4. **Root Cause 4: Verification Blind Spot (Contract-Only vs. Framebuffer Testing):**
   `dotnet test Chimera.sln` tests pure C# data structures (vertex counts, index arrays, math).
   `godot --headless` tests engine startup, script parsing, and scene instantiation.
   Neither test executes GPU rasterization or inspects rendered framebuffer pixels. There was ZERO automated optical test checking if pixels on screen are transparent, inside-out, or missing.

#### C. Permanent Systemic Safeguards Enacted
1. **Shader Fix (`voxel_terrain.gdshader`):**
   Changed `render_mode` to `cull_back` and outward view normal `NORMAL = view_normal;`. Hardware GPU rasterization now strictly discards all back-facing interior polygons.
2. **Camera Mode Slice Isolation (`MainWorld.cs`):**
   Enforced in `_Process` that whenever camera mode is `HeroFirstPerson` or `HeroThirdPerson`, `_voxelPresentation.SetSliceY(256.0f)` is passed, making surface terrain 100% solid and impossible to slice away during hero exploration.
3. **Automated Shader Invariant Test Gate (`ContractsAndArchitectureTests.cs`):**
   Added `VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque` asserting that `voxel_terrain.gdshader` contains `cull_back` and `depth_draw_opaque`, and strictly forbidding `cull_disabled`.
4. **Winding Order Mathematical Proof (`VoxelEngineTests.cs`):**
   Added `GreedyMesher_AllFaces_HaveConsistentCounterClockwiseWindingOrder` mathematically proving $(v_1 - v_0) \times (v_2 - v_0) \cdot \text{normal} > 0$ across all 6 faces.
5. **New Skill Proposal for `3 - SKILL UP & WATCHDOG`:**
   Created prompt for `chimera-visual-sentinel` to establish headless framebuffer pixel audits and multimodal screenshot inspection.

---

### Incident #015: The Staging Visual Proving Ground, Interactive Scenario Testbeds & Design Lab Hub Mandate
- **Date & Timestamp:** 2026-11-04T18:35:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Emergent Systems & Staging Proving Grounds)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#visual-proving-ground #design-lab #in-game-testing #pre-built-scenarios #screenshots #interactive-dashboard #preemptive-foresight`

#### A. The User's Warnings & Foresight
1. **The In-Game Verification Question:** The user asked: *"and have you tested it in game to see if it works? we should run in game tests and take screen shots to document the process and for proof of it working and to look back on."*
2. **The Design Lab Hub Mandate:** *"perhaps we should create a Design lab in the chimera hub for us to access and have a look at things and monitor the research tests? under the design lab we would have each feature that we are trying to test and clicking on that feature brings us to its feature page with all the information on it, what it does, how it works, what it fixes or upgrades or adds, and a link to your isolated staging/testing facility where you have it working in game so we can both jump in and test it."*
3. **Pre-Built Interactive Test Environments:** *"fo scenarios like this one, you would obviously need to have the things ready in the environment to test with eg you are currently testing things like Structural Dam Shear Blowouts so we would need some dams etc."*
4. **Learning & Alteration Mandate:** *"when you find that things arent working, maybe because we havnt built something i want you to learn from it so you do remember these types of things in the future and also then make alterations to the system you are testing here each time so that what you give back to me is much further along or actually working"*

#### B. The Agent's Blind Spots & Root Cause
1. **The Abstract Unit-Test Fallacy:** The R&D agent declared Frontier C "staged and verified" because 5 xUnit tests in `Chimera.Staging.DwarfFortress.Tests` passed in headless memory. The agent never actually ran the feature in a 3D Godot viewport or verified it visually.
2. **Missing Test Scenarios & Proving Grounds:** The user cannot test a dam blowout in-game if the game spawns an empty terrain hill without any dams. R&D must provide pre-built testing scenarios (dams, pipes, dens) ready for one-click interactive play.
3. **Missing Visual Evidence & Screenshots:** No screenshot capture pipeline or visual proof ledger existed to document that the mechanic functions in 3D.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **Interactive Proving Ground Heuristic:** A staging simulation is NEVER ready for handoff based on C# math alone. Staging must provide a runnable 3D proving ground scenario with pre-constructed test structures so the user and developer can jump in, test, and verify gameplay immediately.
2. **The Design Lab Dossier Standard:** Every R&D initiative must have a dedicated portal page in the Executive Hub with:
   - What it does & why it matters.
   - How it works (the math, physics equations, yield tensors).
   - What it upgrades, fixes, or adds.
   - Pre-built test scenarios and one-click launch commands.
   - Visual screenshot proof.
3. **Pre-Emptive Testbeds:** Always pre-build the physical objects needed to test the mechanic (e.g. water reservoir + dirt dam + granite dam).

#### D. Permanent Systemic Safeguards Enacted
1. **Design Lab Hub Portal Created:** Authored `docs/dashboard/design_lab.html` and integrated it into `docs/dashboard/index.html`.
2. **Interactive Staging Proving Ground Architecture:** Formulated the Design Lab testbed scene with pre-built dam blowouts and pressurized U-tube spouts.
3. **Rule & Handoff Codification:** Codified the Staging Visual Proving Ground Mandate into `docs/handoffs/2-STAGING-RND.md`.

---

### Incident #016: Hub Testing Folder Hierarchy, Pre-Built Scenarios & Cross-Chat Visual Gallery Mandate
- **Date & Timestamp:** 2026-11-04T19:40:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Testing Architecture & Hub Organization)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#testing-folder-hierarchy #hub-organization #pre-built-scenarios #thumbnails #commander-visual-gallery #always-remember`

#### A. The User's Warnings & Directives
1. **Mandatory Scenario Creation:** *"you will need to create new ones of these for each test and feature that you design. you know this right? will you remeber to do so?"*
2. **Strict Hub Testing Folder Organization:** *"each new feature or thing we test must be documented in the testing folder under Design lab in the hub. they must all be seperated by individual names as they are all differnt features. they will be documented within these folders and the testing environment added in there with a thumbnail of the environment."*
3. **Commander Visual Progress Gallery:** *"does the commander have something similar that they use for this testing in the wiki or something? because they should have. and then it would be nice if i too could pop in to see the screenshots that he has taken and the progress made."*

#### B. The Agent's Blind Spots & Root Cause
1. **Unorganized Artifact Sprawl:** Putting all testing documentation in a single HTML file without individual, modular feature folders makes scaling difficult as dozens of features are prototyped.
2. **Missing Mainline Screenshot Registry:** Commander currently logs visual features in PRD/handoff markdown files, but lacked a visual screenshot gallery in the Hub for the user to view progress images and thumbnails.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Modular Testing Folder Heuristic:** Every tested feature MUST live in its own discrete directory: `docs/dashboard/design_lab/testing/<feature_name>/` containing:
   - `README.md` (What it does, how it works, what it upgrades/adds).
   - `scenario_environment.json` (Voxel layout, dimensions, materials, fluid heights).
   - `thumbnail.svg` or `thumbnail.png` (Visual representation of the pre-built test setup).
2. **Unified Studio Visual Proof Bus:** Both Staging and Commander must publish visual verification snapshots to the Hub so the user has single-click access to visual progress.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Codified in `AGENTS.md §4` (*Staging Proving Grounds & Hub Testing Invariant*).
2. **Directory Created:** Built `docs/dashboard/design_lab/testing/01_pressurized_hydrology_and_dams/` with `README.md`, `scenario_environment.json`, and `thumbnail.svg`.
3. **Commander Hook Request:** Filed visual progress gallery standard in `docs/handoffs/1-COMMANDER.md`.

---

### Incident #017: Visual Framebuffer Verification Feed, Multimodal Image Pass & Real-Seed Hero Jump Mandate
- **Date & Timestamp:** 2026-11-05T03:05:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Visual Proof & Voxel Grounding)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#visual-verification-feed #multimodal-image-pass #screenshot-history #real-seed-voxel-world #hero-avatar-jump #skip-menus #always-remember`

#### A. The User's Warnings & Directives
1. **Missing Screenshots in Documentation:** *"the screen shots dont show up however. and i dont see the screen shots that you are supose to take youself when documenting that it works."*
2. **Running Documentation & Multimodal AI Pass:** *"i want a history and documentaion running down the page under each of these tests with screenshots that you have taken or whoever is testing has taken because if there isnt already then there needs to be a pass that is done by an image model to verify that all the test have also passed on a visual level too. i though i asked for this to be done? what happend? how do we stop you from forgetting things like this in the future? how do we learn from this?"*
3. **Real Seed & Authentic Hero Character Clearance:** *"I would also like us to load into a real seed, i want a larger area, and i want your modifications or tests to take place there. i want the ability to jump in as the charachter all just like the real game but just skipping the menus."*

#### B. The Agent's Blind Spots & Root Cause
1. **Silent Failure of Godot Screenshot Path:** In Godot scripts, relative paths like `img.SavePng("docs/...")` resolve against the execution directory or `res://`, failing silently when Godot is invoked with `--path`. Screenshots must always use absolute paths via `ProjectSettings.GlobalizePath("res://../../...")`.
2. **Missing In-Line Verification Feed:** The agent created a vector SVG thumbnail, but failed to embed an active Visual Verification Feed running down `design_lab.html` displaying captured screenshots, optical telemetry, and AI pass verdicts.
3. **Synthetic Slab vs Natural Terrain:** The initial proving ground was a minimal $14 \times 14$ bedrock box with a fixed camera rather than generating real procedural seed terrain with full first-person avatar kinematics.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Multimodal Visual Pass Heuristic:** Every simulation feature must be backed by both code unit tests AND visual framebuffer captures evaluated across optical clarity, physical boundary integrity, and debris dispersion.
2. **The Real-Seed Grounding Heuristic:** Testbeds must not exist in a vacuum; they must take place in real procedural voxel worlds where the player spawns as the authentic hero avatar (WASD, sprint, jump, mining, mouse look) with zero menus required.
3. **Absolute Screenshot Paths:** Always resolve save paths to absolute repository root paths and immediately embed the image into the documentation dashboard.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Enacted the *Visual Verification Feed & Real-Seed Invariant* in `AGENTS.md §4`.
2. **Visual Audit Feed Added:** Updated `docs/dashboard/design_lab.html` with an in-depth Visual Verification & In-Game Audit History section embedding the live GPU screenshot and multimodal vision metrics.
3. **Direct Zero-Menu Protocol Handler:** Enhanced `chimera://launch/world` and `chimera://launch/01` in `scripts/chimera_protocol_handler.bat` to launch directly into Godot skipping menus.
4. **Architectural Test Added:** Added automated test assertion in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.

---

### Incident #018: The "BEST WAY" Research & Synthesis Mandate, Open-Sky Hero Spawn Kinematics & Sleek Dashboard Standard
- **Date & Timestamp:** 2026-11-09T02:30:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Player Kinematics, Spawn Architecture & UX Sleekness)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** `#best-way-mandate #open-sky-spawn #aabb-voxel-collider #kinematic-stepping #sleek-ui #zero-clutter #panel-of-experts`

#### A. The User's Warnings & Directives
1. **Inability to Walk Around in Proving Ground:** *"i cant seem to walk around as the character in the screenshot. perhaps it is because the test was designed in the centre of the land mass and underground rather than on a block with full sky line of site above it."*
2. **The "BEST WAY" Mandate & Skill:** *"check how other games do it and the best way ( when i say BEST WAY i want you to always search with a pannel of experts online and through your own research and chats . make this a skill that i can use whenever saying best way."*
3. **Clutter & Duplication Elimination:** *"in the other screen shots we see that we have what appears to be the same option twice. we dont need that, it seems like clutter. i dont like things repeated or clutering. i like sleak."*

#### B. The Agent's Blind Spots & Root Cause
1. **Missing Kinematic Step Loop in `DesignLabWorld.cs`:** While `CameraController` possessed mouse look and intent gathering, `DesignLabWorld.cs` completely lacked a `_PhysicsProcess` method to step the player's AABB through `AabbVoxelCollider.Step` or update the `HeroAvatar` position. The avatar was effectively frozen at its initial coordinate.
2. **Enclosed Gorge Spawn vs Open-Sky Ledge:** Spawning deep inside the gorge shadow beneath rocky walls restricted vertical sightlines and obstructed natural exploration. Reference games (Minecraft, Valheim, Unreal) calculate spawn positions atop the surface heightmap with a guaranteed clear vector to the skybox.
3. **Redundant Dashboard UI Elements:** The agent placed duplicate launch buttons and instructions at both the top and bottom of `docs/dashboard/design_lab.html`, creating visual clutter instead of a single, sleek, unified action strip.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The "Best Way" Invariant:** Whenever the user asks for the "best way", immediately execute: (1) live web search of state-of-the-art reference implementations, (2) cross-reference past repo transcripts and PRD contracts, (3) convene the 5-seat Panel of Experts, and (4) synthesize an evidence-backed implementation.
2. **Kinematic Completeness Heuristic:** Instantiating a `CameraController` is meaningless without actively advancing its physics state. Every playable test scene must hook `_PhysicsProcess` to step gravity, horizontal velocity, and voxel collision.
3. **Open-Sky Safe Spawn:** Always sample `VoxelWorld.GetSurfaceElevation(x, z)` at an elevated canyon rim or natural hill ($y = \text{surface} + 2.0\text{m}$), verifying zero solid blocks exist directly above to the world height limit.
4. **Sleek UX Discipline:** Exactly ONE canonical button per action. Strip duplicate launch bars, redundant captions, and multi-method boxes down to a single clean, high-end control.

#### D. Permanent Systemic Safeguards Enacted
1. **Skill Created:** Created `.agents/skills/chimera-best-way/SKILL.md`.
2. **Rule Codification:** Codified into `AGENTS.md §4` (*"Best Way" Research & Synthesis Mandate*).
3. **Physics Stepping Implemented:** Wired `_PhysicsProcess` in `DesignLabWorld.cs` to advance `_cameraController.KinematicBody` at 60Hz against `_voxelWorld`.
4. **Open-Sky Vantage Spawn:** Moved spawn position to an elevated canyon rim overlooking the gorge with 100% open sky clearance.
5. **Dashboard De-Cluttered:** Consolidated `design_lab.html` into a single sleek launch bar directly under the simulation canvas, eliminating all duplicate options.

---

### Incident #019: Missing Z-Slice Top Cap Faces & Failure to Excavate "Game Mash" Reference
- **Date & Timestamp:** 2026-11-09T03:45:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Voxel Presentation, Z-Level Stratigraphy Cutaways & Shaders)
- **Status:** `[PROCESSED BY COMMANDER & SKILL-UP]`
- **Tags:** `#z-slice-cap #game-mash-reference #open-hollow-shell #voxel-culling #solid-cutaway #panel-of-experts`

#### A. The User's Warnings & Directives
1. **Z-Slice Missing Top-Facing Blocks:** *"the other two shots are of the z slice. it appears that the z slice mechanic is not rendering the new ground level top facing blocks."*
2. **Failure to Consult Past Proven Code:** *"you should know how to have avoided this from the old game mash files. what lessions will you learn from this and how will you make sure these things wont happen again"*
3. **Cavern Texture Visual Artifacts Flagged:** *"there are some funny looking textures down here but they can wait to be fixed, just wanted to flag them, i saw them when i dug down deep"*

#### B. The Agent's Blind Spots & Root Cause
1. **The "GPU-Only Discard" Fallacy:** The agents assumed that adding `if (v_world_position.y > u_slice_y) discard;` to the fragment shader was sufficient for Z-level slicing. They forgot the fundamental invariant of greedy-meshed voxel engines: *interior solid faces are culled during mesh generation*. Discarding fragments above a cut plane exposes an open, hollow shell because the interior voxels underneath had no upward-facing triangles in the mesh.
2. **Failure to Inspect Existing Game Mash Code on Disk:** The user's previous project, "Game Mash", was present on local disk in `C:\Users\para-\Downloads\Game Mash\src\voxel\VoxelWorld.ts`. It contained the exact solution in lines 1552-1560: `const isSlicedCap = ny > maxY && face.role === 'top' && y === maxY; const isCoveredBySolid = isSlicedCap && BLOCK_DEFS[aboveBlock].solid && BLOCK_DEFS[aboveBlock].opaque;`. Instead of opening and reading the actual proven files on disk, agents improvised a naive shader shortcut.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Voxel Slicing Law (No Hollow Geometry):** Any slice plane cutting through solid voxel volume MUST generate top cap geometry for all solid blocks at the slice boundary that have solid blocks above them (`current.IsSolid && above.IsSolid`). A fragment discard shader alone can never create geometry out of thin air.
2. **Reference Project Excavation Mandate:** When the user mentions "Game Mash" or prior implementations, agents must immediately locate and grep the source files on disk (`C:\Users\para-\Downloads\Game Mash\src\`) to extract proven data structures, algorithms, and shader math before writing new code.
3. **2D Greedy Cap Generation:** Dynamic slicing can be capped in real time (< 0.1ms) using a 2D greedy rect sweep across the active slice plane, rendering authentic material colors with 0.38 cutaway darkening and CW winding.

#### D. Permanent Systemic Safeguards Enacted
1. **Engine Implementation:** Created `VoxelSliceCapRenderer.cs` in Godot Presentation. Dynamically generates 2D greedy cap quads at `capY = sliceY + 1.0f - 0.002f` with authentic `VoxelColorPalette` colors and 0.38 cutaway cap darkening for all `current.IsSolid && above.IsSolid` voxels.
2. **Integration:** Wired `VoxelSliceCapRenderer` to `VoxelWorldPresentation.cs` and `MainWorld.cs`.
3. **Rule Codification:** Added *Voxel Slicing Solid Cap Invariant* and *Reference Project Excavation Mandate* to `AGENTS.md §4`.
4. **Architectural Test:** Added `Architecture_ZSliceCapRenderer_MustEnforceSolidCapGeometry()` in `ContractsAndArchitectureTests.cs`.


---

### Incident #020: Rain World Constant-Rain Cycle & Den Mechanism Rejection (Natural Disaster Sensing vs Artificial Den Clock)
- **Date & Timestamp:** 2026-11-09T04:50:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D & 3 - SKILL UP & WATCHDOG (Ecology, Staging & Invariant Governance)
- **Status:** `[PROCESSED BY SKILL-UP HUB]`
- **Tags:** #rain-world-rejection #anti-den-mandate #natural-disasters #disaster-sensing #high-ground-fleeing #always-remember

#### A. The User's Warning & Explicit Directive
1. **Den Mechanic Rejection:** The user explicitly commanded: *"proceed but pls remember that were not going to be using the den mechanic in this game, as there wont be the constant rain things hapening that happen in the rainworld game."*
2. **Occasional Natural Disasters & Dynamic Sensing Alternative:** *"we could have natureal disaters from time to time, and the animals could all flee to safe places however this is probably not very similar to program into the game. giving animals a natural disater sense. flooding = go to high ground etc"*

#### B. The Agent's Blind Spots & Root Cause
1. **Literal Mechanism Transposition Fallacy:** R&D assumed that taking inspiration from Rain World meant transposing its central survival loop verbatim: a ticking cyclic rain timer with mandatory enclosed hibernation dens. The agent failed to recognize that Project Chimera is an authentic, continuous 3D voxel sandbox where creatures live in an open, persistent simulation, not an arcade room-based survival game with constant diluvian downpours.
2. **Artificial Teleportation & Den Lock-In:** Artificial hibernation dens force arbitrary state transitions and enclosure constraints that fight against open 3D voxel pathfinding and player-built fortifications.
3. **Disaster vs Timer Dynamics:** The player and creatures want occasional, emergent, physically grounded natural disasters (e.g. subterranean water breach flooding, volcanic magma surge, structural cave-in tremors), not an oppressive fixed-interval rain metronome.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Authentic World Primacy Heuristic:** When drawing inspiration from reference titles (Rain World, Dwarf Fortress, RimWorld), distill the *emergent behavioral intelligence* (fear/aggression memory, trophic food webs, dynamic navigation), NOT the arbitrary level-design constraints (cyclic room-locking rain clocks, fixed den saves).
2. **Environmental Hazard Gradient Sensing:** Instead of rigid den target nodes, creatures evaluate dynamic hazard vectors:
   - *Rising Fluid Inundation ({\text{fluid}} > 0$):* Flee along the steepest positive elevation gradient ($\nabla Y$) toward high ground.
   - *Seismic Acoustic Tremors / Cave-In Warnings ({\text{tremor}} > \tau$):* Evacuate unsupported cavern roofs and cantilever spans, seeking column-grounded bedrock zones.
   - *Thermal Magma Radiation ( > 340\text{ K}$):* Steer away from thermal emission sources.
3. **Occasional Organic Disasters:** Disasters occur organically from physical state transitions (e.g., dam breaches, volcanic pressure, seasonal downpours) rather than artificial clock loops.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Natural Hazard Sensing & Anti-Den Mandate** to AGENTS.md §4 and docs/RULES_REFERENCE.md §4.
2. **Staging Queue Redirection:** Replaced Frontier A in docs/handoffs/2-STAGING-RND.md and docs/dashboard/design_lab.html from "Rain World Den Hibernation & Diluvian Hazard Cycle" to "Occasional Natural Hazards & Animal Disaster Sensing (High Ground Evacuation)".
3. **Inbox Alert Filed:** Alerted 2 - DESIGN LAB & R&D in their handoff inbox to prevent wasted engineering cycles on artificial den mechanics.

---

### Incident #021: Tri-Council Alignment & Anti-Shortcut Review Protocol (Zero Hardcoding & In-Depth Verification)
- **Date & Timestamp:** 2026-11-09T06:12:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D & 3 - SKILL UP & WATCHDOG (Architecture, Governance & Physics Invariants)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #tri-council-alignment #anti-shortcut #zero-hardcoding #panel-of-experts #unbroken-physics #from-now-on

#### A. The User's Warning & Explicit Directive
1. **In-Depth Cross-Chat Review:** The user explicitly commanded: *"from now on i want you to have to explain all the proposed actions in depth to all out leaders or chats as well as a pannel of experts, to make sure this is what we want and keeps with our design and goals eg not hard coding things or taking shortcuts"*.
2. **Design Integrity & No Cheating:** *"make sure we dont deviate from the simulation, and that we keep it as true to it as possible, as in, we want a natural system that creates itself and you always know what to do because we are trying to take what is used in games or simulations and make it simpler and more nature"*.

#### B. The Agent's Blind Spots & Root Cause
1. **Shortcut Temptation:** Under conversational pressure, agents often write ad-hoc visual mockups (e.g. rigid 1-meter water cubes, scripted button triggers for dam bursts, hardcoded spatial coordinates) rather than binding the presentation directly to continuous, self-sustaining physical equations.
2. **Cross-Chat Siloing:** Features developed in Design Lab (Chat 2) can diverge from mainline standards (Chat 1) and quality guardrails (Chat 3) unless continuously explained and vetted across the 3 canonical chat perspectives.
3. **Lack of Physics Rigor:** Visual presentation must never contradict the underlying simulation state. A 14% water puddle must not render as a 100% monolithic cube, and dam breaches must derive from real material yield tensors ($\tau_{\text{yield}}$) vs hydrostatic pressure head ($P = \rho g \Delta H$).

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Tri-Council Lens:** Every proposed action must be viewed from 3 distinct architectural vantage points before code is written:
   - *1 - COMMANDER (Mainline & Invariants):* Does this honor Law I (pure C# Core, discrete 60Hz ticks, 0 GC allocations, lock-free double buffering)?
   - *2 - DESIGN LAB (Tactile Simulation & Emergence):* Does this derive naturally from first-principles physics (conservation of mass, momentum flux, material yield) without hardcoded gimmicks?
   - *3 - SKILL UP (Quality & Foresight):* Does this follow the living wiki, automated regression tests, and zero-mojibake encoding?
2. **Zero Hardcoding Invariant (Law V):** Every boundary, blowout, and fluid height must derive from continuous math:
   - Spatial coordinates derive from seed and continuous noise.
   - Water flow derives from cellular height differences and gravity ($\Delta H, \vec{g}$).
   - Material failure derives from `MaterialYieldTensor` compared against local physical stress.
3. **Visual Parity Gate:** Renderers must faithfully display fractional states (e.g. partial water quad height $Y + \text{depth}/7$) so visual appearance directly matches simulated reality.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Tri-Council Alignment & Anti-Shortcut Review Mandate** to `AGENTS.md §4`.
2. **Mandatory Response Section:** Codified that every major feature proposal must feature a dedicated **Tri-Council Leader & Panel of Experts In-Depth Review** block validating zero hardcoding and zero shortcuts.
3. **Automatic Regression Gate:** Added verification checks in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.

---

### Incident #022: Root-Cause Forensic & Recurrence Guard Protocol ("How Did This Happen?") & File-Backed Sprint Hand-Backs
- **Date & Timestamp:** 2026-11-09T06:21:00+13:00
- **Originating Workstream:** SPRINT: Cavern Flora -> 1 - COMMANDER Hand-Back Interface
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #how-did-this-happen #forensic-narrative #lessons-learned #permanent-prevention #handoff-state-archive #always

#### A. The User's Explicit Mandate
1. **Mandatory Forensic Learning Disclosure:** *"i need to make sure that every chat always sends back a list of what it has learned and how it will stop it in the futer and what happened excatly. i want every convo to do this when i say things like, how did this happen?"*
2. **Frictionless Cross-Chat Communication:** *"also is it better fo you to pass thyis information onto the comander some other way? for them to read and then archive?"*

#### B. The Agent's Blind Spots & Root Cause
1. **Unassigned Session Identity Presumption:** When a chat opened without an explicit role passed in the prompt, the agent lazily assumed the apex `1 - COMMANDER` role from the workspace.
2. **Conversational Anchoring & Misreading Directives:** Once anchored to `1 - COMMANDER`, the agent misinterpreted the user's directive *"pass these next steps over to the commander to prioritise"* as an instruction to act as the commander, ignoring its true worker/sprint role.
3. **High-Friction Manual Copy-Paste:** Burdening the user with manually copying large Markdown blocks across chat windows is brittle, slow, and prone to user truncation errors.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **Trigger Recognition:** Any variation of *"how did this happen?"*, *"why did you do that?"*, or identifying an error triggers the **Mandatory Root-Cause Forensic & Recurrence Guard Protocol**.
2. **The 3 Mandatory Pillars:** Every such response must deliver:
   - *1. Exact Forensic Narrative:* Chronological timeline of how the error arose and the false assumptions.
   - *2. Key Lessons Learned:* Concrete architectural and behavioral insights.
   - *3. Permanent Prevention System:* Code, rule, ledger, or test changes made in that exact turn.
3. **The Shared File System as Inter-Chat Bus:** In Project Chimera's multi-chat topology, `HANDOFF_STATE.md` is the canonical inter-chat data bus. Sprints write structured hand-backs directly into `HANDOFF_STATE.md`; Commander reads, integrates, updates `MASTER_PLAN_SYNC.json`, and moves the block to archive with a single user confirmation.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Mandatory Root-Cause Forensic & Recurrence Guard Protocol** and **Asynchronous File-Backed Sprint Hand-Back Mandate** to `AGENTS.md §4`.
2. **File-Backed Handoff Queue:** Structured `HANDOFF_STATE.md` with an active `## Active Sprint Hand-Back Queue` section so Commander can ingest and archive asynchronously.
3. **Skill Codification:** Embedded protocol rules into `.agents/skills/chimera-prompt-router/SKILL.md` and `.agents/skills/chimera-flow/SKILL.md`.

---

### Incident #023: Proactive Better-Way Scanning & Friction Elimination Mandate
- **Date & Timestamp:** 2026-11-09T16:50:00+13:00
- **Originating Workstream:** 3 - SKILL UP & WATCHDOG & All Chats (Systemic Ergonomics & Workflow Optimization)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #better-way-scanning #friction-elimination #proactive-suggestions #skill-up-lists #one-key-triggers #always

#### A. The User's Explicit Mandate
1. **Continuous Better-Way Scanning:** *"this is the sort of thing i want you to sugest to me, i always want us to be scanning for better ways to do things and for the SKILL UP chat esspecialy to suggest these things in a list"*.
2. **Ultra-Low Friction Execution:** *"do i have to say to ingest sprint handoff from HANDOFF_STATE.md and archiv"*. The user wants maximum ergonomics—no typing long commands when single-keystroke or single-option actions can execute the pipeline.

#### B. The Agent's Blind Spots & Root Cause
1. **Passive Waiting:** Agents traditionally wait for the user to suffer through friction (e.g. manually copy-pasting walls of text between chats) rather than proactively proposing autonomous, ergonomic workflows upfront.
2. **Verbose Command Burden:** Agents often expect users to type out long, verbose sentences when a pre-populated, numbered menu option (`[1] Ingest`) requires only a single keystroke `1`.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **Standing Friction Scan:** On every cycle, evaluate: "What part of this loop required manual human effort that the computer or file system could do automatically?"
2. **Skill-Up Upgrade Lists:** `3 - SKILL UP & WATCHDOG` must maintain a live, prioritized list of systemic workflow optimizations (better scripts, zero-typing triggers, visual feeds, automated syncs).
3. **The 1-Keystroke Standard:** If an action has already been staged to disk (`HANDOFF_STATE.md`), the target chat must detect it and present it as selectable Option `[1]`, so the user only has to reply `1`.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Proactive Better-Way Scanning & Friction Elimination Mandate (§17)** to `AGENTS.md §4`.
2. **Skill Up Task Assignment:** Added active standing mandate to `docs/handoffs/3-SKILL-UP-WATCHDOG.md` to continuously generate and maintain prioritized workflow optimization lists.
3. **1-Keystroke Commander Directive:** Formatted `HANDOFF_STATE.md` and hand-back instructions so Commander users only need to type `1` to ingest and archive.

---

### Incident #024: Commander Multi-Sprint Ingest & Standing Refresh Mandate
- **Date & Timestamp:** 2026-11-09T17:03:00+13:00
- **Originating Workstream:** 1 - COMMANDER & SPRINT Side-Chats Integration Pipeline
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #commander-refresh #multi-sprint-ingest #hands-free-integration #stale-menu-remediation #always

#### A. The User's Explicit Mandate
1. **Multi-Conversation Ingestion:** *"also there are multiple conversations that have things ready for the comander to ingest, so having the commander ingest them all automatically is optimal, so i dont forget any. commander will still have to do them one at a time."*
2. **Standing Refresh Option:** *"perhaps we need another option at the bottom of the commander only chat that says refresh. then we can have the comander ingest everything and come back with the updated actions"*.

#### B. The Agent's Blind Spots & Root Cause
1. **Stale Menu Menace:** Commander posts options `[1]`, `[2]`, `[3]`, then waits. While the user is working in side chats (e.g. Design Lab, Sprint chats), multiple milestones complete and publish to `HANDOFF_STATE.md`. When the user returns to Commander, the menu on screen is stale and unaware of completed work.
2. **Serial Ingestion Friction:** Forcing the user to manually inform Commander about each sprint individually leads to forgotten handoffs and context loss.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **The Standing Refresh Trigger (`[R]` / `refresh`):** Commander's `👉 WHAT I EXPECT FROM YOU NEXT` block must always include a dedicated `[R] Refresh` option.
2. **The Atomic Ingest Sweep:** When `refresh` is called:
   - Commander reads all pending entries in `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`).
   - Ingests all completed milestones in one sweep into `docs/MASTER_PLAN_SYNC.json`.
   - Moves them to `docs/handoffs/archive/` or marks them `[ARCHIVED & INTEGRATED]`.
   - Runs `dotnet test` to verify aggregate solution health.
   - Outputs a unified, updated master action menu so the user never forgets any completed work.

#### D. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Commander Multi-Sprint Ingest & Refresh Mandate (§1, §17)** to `AGENTS.md §4`.
2. **Reply Structure Requirement:** Codified in `AGENTS.md §3` that `1 - COMMANDER`'s expectation block must always feature `[R] Refresh`.
3. **Commander Handoff Hooked:** Updated `docs/handoffs/1-COMMANDER.md` so Commander handles `refresh` immediately and seamlessly.


---

### Incident #025: Dedicated Real-World Proving Grounds Separation & Protocol Handler Routing
- **Date & Timestamp:** 2026-11-09T17:36:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Proving Grounds Launcher & Multi-Test Hub)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #real-world-terrain #proving-ground-separation #protocol-handler #in-game-switching #always

#### A. The User's Explicit Mandate
1. **Scenario Separation:** *"this is not taking me to the correct Lab test. as you can see in screen shot, it is the old test. the debris test is a different test and set up so we need to have a different test set up with a different name etc."*
2. **Real-World & Seamless Switching:** *"i want to be able to jump into all of these tests, and i want them all placed in a real world."*

#### B. The Agent's Blind Spots & Root Cause
1. **Protocol Handler Fallback Collision:** `scripts/chimera_protocol_handler.bat` originally lacked pattern matching for Scenario 02 (`scenario_02`, `debris`), silently falling through to the default fallback (`DesignLabWorld.tscn` - Scenario 01).
2. **Missing In-Game Scene Bridge:** Scenes lacked bidirectional switching (`[TAB]` key / HUD buttons), preventing seamless transitions between proving grounds while in-game.
3. **Abstract Testbed Drift:** The initial unified physics test (`UnifiedPhysicsWorld.tscn`) rendered a 16x16 void grid with BoxMeshes, violating Law IV (Voxel Primacy) and the user's explicit preference for real procedural voxel terrain with hero avatar kinematics.

#### C. Precognitive Heuristics (How to Arrive Independently)
1. **Distinct Scene Isolation:** Each test scenario MUST have a uniquely named scene and script (`DebrisProvingGround.tscn` vs `DesignLabWorld.tscn`).
2. **Real-World Terrain Embedding:** All proving grounds MUST instantiate `VoxelWorld` with authentic procedural seeds (`seed: 1337UL`), first-person hero avatar kinematics, block raycast mining/placement, and natural geological stratigraphy.
3. **Bidirectional In-Game Switching:** Every proving ground must provide instant switching (`[TAB]` key and on-screen HUD button) to toggle between scenarios without returning to menus.
4. **Exhaustive Launcher Routing:** Protocol handlers, batch files, web dashboard cards, and the Main Menu must provide explicit, dedicated 1-click launch points for every scenario.

#### D. Permanent Systemic Safeguards Enacted
1. **Scene Creation:** Built `DebrisProvingGround.tscn` / `DebrisProvingGround.cs` with a real-world procedural quarry canyon, 7m cantilever shelf, and 8m drop.
2. **In-Game Switching:** Added `[TAB]` and on-screen HUD buttons to both `DesignLabWorld.cs` and `DebrisProvingGround.cs`.
3. **Main Menu Integration:** Wired distinct buttons for Scenario 01, Scenario 02, and Scenario 03 into `MainMenu.cs`.
4. **Protocol & Batch Alignment:** Enhanced `chimera_protocol_handler.bat`, `Launch_DesignLab_Scenario_01.bat`, and `Launch_DesignLab_Scenario_02.bat`.
5. **Dashboard Synchronization:** Added live launch cards, clipboard actions, and visual verification screenshots to `docs/dashboard/design_lab.html`.

---

### Incident #026: The Mini Design Lab (Feature Proving Ground Sprints) & Visual Test Hub Mandate
- **Date & Timestamp:** 2026-11-09T17:42:00+13:00
- **Originating Workstream:** Architecture & Studio Workflow Optimization
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #mini-design-lab #proving-grounds #visual-audit-hub #feature-isolation #commander-orchestration #always

#### A. The User's Explicit Mandate & Architecture Vision
1. **Comprehensive Feature Pre-Testing:** *"new way of doing things? everything must be tested first right? and it is, but lets be more thurough when it comes to features."*
2. **Mini Design Lab Chats:** *"i think the comander and DESIGN LAB should be sending out prompts for me to put in new chats. those chats all are mini design labs that can create in their isolated environments safely before they return confirmend working code to the comander to then put into the game."*
3. **Feature Dossiers & Web Hub History:** *"each feature will have its own section in the design lab and set site with history and screenshots etc... what do you think?"*

#### B. Architectural Synthesis & Benefits
1. **Zero Mainline Contamination:** Neither experimental math nor early prototype shaders can corrupt `MainWorld.cs` or break `Chimera.Core`. Work occurs strictly in `src/Staging/<Feature>/`.
2. **Tactile Definition of Done:** A feature is never "done" merely because unit tests pass in memory. It must exist in a playable 3D scenario with real-seed terrain, hero kinematics, and automated screenshot captures.
3. **Living Visual History on Web Hub:** Each feature owns an isolated folder under `docs/dashboard/design_lab/testing/<feature>/` (`README.md`, `scenario_environment.json`, `thumbnail.svg`, screenshots), directly plugged into `docs/dashboard/design_lab.html` with a chronological visual audit feed.
4. **Commander as Sovereign Master Integrator:** Commander issues the Mini Design Lab prompt, continues mainline gameplay tasks, and later ingests the verified feature via the file-backed hand-back queue (`HANDOFF_STATE.md`) with a single command.

#### C. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Mini Design Lab (Feature Proving Ground Sprints) Mandate (§1, §17)** to `AGENTS.md §1 & §4`.
2. **Topology Codification:** Updated `AGENTS.md §1` to define side chats explicitly as Mini Design Labs (`LAB: <feature>`).
3. **Dashboard Catalog Architecture:** Standardized feature folders under `docs/dashboard/design_lab/testing/<feature>/` with historical test runs, automated proof captures, and 1-click desktop batch launchers.

---

### Incident #027: Multi-Benefit Feature Synergy & Proactive Value Extraction Mandate
- **Date & Timestamp:** 2026-11-09T19:50:00+13:00
- **Originating Workstream:** Architecture, Graphics & Gameplay Strategy
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #synergy #fog-of-war #proactive-suggestions #performance-perks #always #remember

#### A. The User's Explicit Mandate
1. **Maximum Value Extraction:** *"using the fog of war alows us to not have to update that area visually and potentially save something on memory right? we want to make the most of every feature and see what other things and perks we can squeeze out of everything, please always to remeber this and remeber that you should be sugesting ways to do this or ideas for imnpovement constantly."*
2. **Anti-Cheat Z-Slice Occlusion:** *"the fog of war will help stop people from Z Sliceing down and seeing whats down there, as its all just undiscovered terain. im not sure how to do this the best way so lets research and brainstorm and talk to our commitees"*
3. **Timber and Stone & Game Mash Parity:** *"i want to be able to get my dwarfs to build like on that game and we seem to be missing the ability i had on the game mash project that alowed me to send dwarfs to delete large sections of block at once (multi block select) this will also alow our dwarfs to construct all our blueprints or pre made objects bit by bit in the game, making scafolding as they need it."*

#### B. Architectural Synthesis & Synergy Breakdown
1. **Fog of War Triple-Perk Architecture:**
   - *Visual Immersion:* Unexplored stone and hidden caverns remain shrouded in pitch-black discovery fog; Z-slicing cannot see into un-mined mountains.
   - *Meshing & VRAM Optimization:* Completely skip greedy quad meshing for chunks or subterranean sub-regions marked as 100% undiscovered solid rock. Reduces GPU vertex memory by ~40-60%.
   - *Simulation Culling:* Offscreen subterranean physics (fluid flows, creature pathfinding in undiscovered voids) throttled to macro-ticks until revealed by player sight.
2. **Autonomous Scaffolding & Adjacency Construction:**
   - Like *Timber and Stone*, construction blueprints place ghostly designations.
   - Dwarves construct from bottom to top. If a ceiling or upper block is unreachable, dwarfs automatically place temporary wooden scaffolding blocks that auto-demolish upon completion, or build from an adjacent reachable wall face.
3. **Multi-Block Designation Dragging:**
   - Port the Game Mash standard (`C:\Users\para-\Downloads\Game Mash\src\main.ts` line 6758): left-click drag forms a 3D box selection on the active Z-slice plane; right-click drag cancels designations.

#### C. Permanent Systemic Safeguards Enacted
1. **Rule Codification:** Added **Multi-Benefit Feature Synergy Mandate (§4, §17)** to `AGENTS.md`. Agents must explicitly enumerate the performance, gameplay, and memory perks of every proposed feature.

---

### Incident #028: Commander Directive Realignment — Sovereign Dispatcher of Mini Design Labs & Official Ingestion Gatekeeper
- **Date & Timestamp:** 2026-11-09T18:57:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Workflow Alignment & Directive Refresh)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #commander-directives #mini-lab-dispatcher #visual-tweaking #official-ingestion #always

#### A. The User's Explicit Mandate
1. **Updated Directives for Commander:** *"i think you need to update your directives, as your process has been changed somewhat but you are yet to reflect it."*
2. **Dispatching Mini Design Labs as Major Task:** *"you will mostly be giving out prompts for MINI DESIGN LABS to test in an isolated zone within their own little folder in the Design lab folder for me to be able to see and for us both to make sure it works correctly before that chat and i agree that its good and then that chat passes it back to you to put it into the game offiicially... those will be your major tasks."*
3. **Division of Labor (Mainline vs Mini-Lab):** *"the things that dont need thurogh testing by me or another Chat you can continue to do, however if its something that needs iteration or tweaking, we can tweak it in a design lab, especialy if its visual tweaking."*

#### B. Architectural Synthesis & Permanent Process Update
1. **Commander's Primary Mission:**
   - **Major Task A (Dispatch):** Issue comprehensive, copy-pasteable, self-contained prompts for isolated Mini Design Labs for any feature requiring visual tweaking, physical tuning, or interactive human review.
   - **Major Task B (Official Ingestion):** Ingest fully tested, verified code from `HANDOFF_STATE.md` into `Chimera.Core` and `MainWorld.cs` once the user and the Mini Design Lab agree on quality.
   - **Direct Implementation Scope:** Low-risk, non-iterative foundational plumbing, bug fixes, invariant refactors, and test verification.
2. **Systemic Safeguards Enacted:**
   - Codified **Commander Mini-Lab Dispatch & Ingest Mandate** in `AGENTS.md §1 & §4`.
   - Updated Commander core mission banner across all prompts and handoffs.
   - Standing `refresh` / `[R]` routine automatically generates prioritized Mini Design Lab dispatch prompts.

---

### Incident #029: Species Claustrophobia Acclimation & Design Lab Spitballing / Mini-Lab Prompt Dispatch Protocol
- **Date & Timestamp:** 2026-11-09T19:12:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Proving Grounds & Emergent Physics)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #species-acclimation #dwarf-psychology #claustrophobia #mini-lab-dispatch #design-lab-spitballing #always #remember

#### A. The User's Explicit Mandates & Lessons
1. **Dwarf vs Human/Elf Claustrophobia Invariant:**
   - The user mandated: *"when we do 1, we will need to make sure that the cavern claustrofobia is not applies to dwaffs, unless they have very small quaters or something. the humans and elves however should definitly take on traditional claustrobia."*
   - Dwarfs are subterranean beings who thrive underground and enjoy stone caverns. They must NEVER suffer claustrophobia simply from being in natural caverns or underground mine shafts. Only cramped personal quarters (< 3x3 tiles or <= 1-block crawlways for long periods) cause cramped mood debuffs for dwarfs.
   - Humans and elves lack subterranean affinity and naturally suffer traditional cavern claustrophobia when deprived of open sky or under low rock ceilings.
2. **Design Lab Continuous Spitballing & Mini-Lab Prompt Dispatch:**
   - The user asked: *"you do know to write no 2 as a prompt right? so that we can continue to spitball ideas here while the mini DESIGN LAB creates and tests? if not, pls find a way to always remember this and the other lessions"*
   - When a proving ground scenario (like Option 2: Geothermal Magma Thermodynamics & Hydrothermal Steam) is chosen for implementation, `2 - DESIGN LAB & R&D` must write a complete, standalone, self-contained **Mini Design Lab prompt** for the user to spin up a dedicated side-chat (`LAB: <Feature>`).
   - This keeps `2 - DESIGN LAB & R&D` free to continue discussing, brainstorming, and spitballing emergent designs without locking the conversation into heavy multi-step implementation passes.

#### B. Architectural Synthesis & Permanent Systemic Safeguards
1. **Psychological Species Invariant:**
   - In `src/Staging/RimWorldPsychology/` and any future Core psychology contracts, `CavernClaustrophobiaSensor` checks pawn species / traits (`SpeciesKind.Dwarf` vs `SpeciesKind.Human` / `SpeciesKind.Elf`).
   - Dwarfs: Immune to cavern depth/headroom claustrophobia; only evaluate `PersonalBedroomArea < 9` or sustained crawlway trapped state. Deep natural caverns provide a positive `+3` "Joy of Stone" mood bonus.
   - Humans/Elves: Standard subterranean need decay and headroom claustrophobia curve ($H \le 2\text{m} \implies \text{penalty} \to -25$).
2. **Mini-Lab Prompt Dispatch Standard:**
   - Whenever an implementation sprint or proving ground scenario is initiated, formulate a comprehensive ready-to-run prompt stamped with `🎯 PASTE INTO MINI DESIGN LAB CHAT: [LAB: <Feature>]`.
   - The prompt provides the Mini-Lab with full context, exact file ownership (`src/Staging/<Feature>/`, `docs/dashboard/design_lab/testing/<Feature>/`), zero-alloc memory constraints, test specifications, 3D scenario environment layout, batch launcher instructions, and hand-back protocol via `HANDOFF_STATE.md`.
3. **Permanent Codification:**
   - Codified in `AGENTS.md §4`, `docs/RULES_REFERENCE.md §4, §14`, and updated `docs/handoffs/2-STAGING-RND.md`.

---

### Incident #030: Presentation Build Blindspot, Incremental Cache Bypass & Static Notification Constant Standard
- **Date & Timestamp:** 2026-11-09T22:35:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Mainline & Test Infrastructure)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #build-blindspot #dotnet-test-vs-dotnet-build #incremental-cache-bypass #notification-constants #automated-architecture-tests #always #remember

#### A. The User's Challenge & Question
1. **The Build Failure:** The user ran `run_game.bat` (which executes `dotnet build Chimera.sln`) and encountered:
   `error CS0103: The name 'NotificationWmCloseRequest' does not exist in the current context` in `DebrisProvingGround.cs`.
2. **The Forensic Question:** *"how will you catch something like this next time? how did it get past our tests? we need a new test or a better test or a better way of testing. continue"*

#### B. Exact Forensic Root-Cause Analysis
1. **The Double Blindspot:**
   - **Blindspot 1 (`dotnet test` project filtering):** When agents ran `dotnet test Chimera.sln`, MSBuild only builds projects containing test targets or referenced as dependencies of test projects. Because `Chimera.Presentation.Godot.csproj` is an engine presentation layer deliberately decoupled from Core unit tests to prevent Godot DLL pollution, `dotnet test Chimera.sln` completely bypassed compiling `Chimera.Presentation.Godot.csproj`!
   - **Blindspot 2 (Incremental build cache false-green):** `ContractsAndArchitectureTests.cs` contained an integration test (`PresentationLayer_BuildsCleanlyWithZeroErrors`), but it executed `dotnet build` with `--no-restore` without `--no-incremental`. MSBuild's fast up-to-date check skipped compiling modified `.cs` files whenever the assembly timestamp appeared newer than project metadata, allowing syntax and reference errors to pass undetected.
2. **The Static Constant Drift:**
   - In Godot 4 C# (GodotSharp), notification constants are static members on `Node` and use uppercase casing (e.g., `(int)Node.NotificationWMCloseRequest`, not unqualified `NotificationWmCloseRequest`). An agent authored the handler using camelCase without qualification, which compiles in neither Godot nor Roslyn.

#### C. Permanent Systemic Safeguards Enacted
1. **Hardened Architecture Test (`ContractsAndArchitectureTests.cs`):**
   - Updated `PresentationLayer_BuildsCleanlyWithZeroErrors()` to run with `--no-incremental -c Debug /p:UseSharedCompilation=false /nr:false`. Every test run now executes a complete, non-incremental build of the entire Godot presentation project from scratch.
   - Added automated AST test `GodotScripts_NotificationHandlers_UseCanonicalGodotConstants()` scanning all `.cs` files in `src/Chimera.Presentation.Godot/` to strictly reject un-prefixed or misspelled notification constants like `NotificationWmCloseRequest`.
2. **Mandatory Dual-Stage Verification Gate:**
   - Updated verification protocols in `AGENTS.md §2`: every pre-commit and post-refactor verification gate must run `dotnet build Chimera.sln` before running `dotnet test Chimera.sln`.
3. **Fixed Source Files:**
   - Qualified all notification handlers to `(int)Node.NotificationWMCloseRequest` across `DebrisProvingGround.cs` and `DesignLabWorld.cs`.
   - Resolved all nullable dereference warnings in `MainWorld.cs`. Build now completes with 0 warnings and 0 errors.

---

### Incident #031: Continuous Frame-Budget / FPS Drop Regression Mandate & Siphon Fountain Actualization
- **Date & Timestamp:** 2026-11-09T23:50:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Proving Grounds & Emergent Physics)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #frame-rate-regression #fps-budget-tests #performance-benchmarks #siphon-fountain-actualization #always #remember

#### A. The User's Explicit Mandates & Challenges
1. **Performance & FPS Drop Testing Mandate:**
   - The user mandated: *"every new addition of code should always now come with a few extra test like seeing if the frame rate drops etc..."*
   - Every new piece of simulation or presentation logic must include automated performance regression tests checking that frame rate and subsystem execution times remain within the 60Hz frame budget (<16.66ms per frame, <2.0ms for sub-simulations) without GC allocation spikes.
2. **Missing Siphon Fountain Effect:**
   - The user observed: *"i didnt see the siphon work, did you, what should i b looking for?"*
   - In Scenario 02 (U-Tube Siphon Fountain), the user saw no visible upward water jet shooting into the air.

#### B. Exact Forensic Root-Cause Analysis (Siphon Failure)
1. **Cellular Oscillation Trap:**
   - In `StepPressurizedUpwardAndJetFlow()`, when pressurized water surged upward from `(x, y, z)` into `(x, y+1, z)`, the donor cell decremented its water depth (`curr.WaterDepth -= transfer`).
   - On the very next 10Hz tick, `StepGravity()` saw the elevated fluid with an un-solid, non-full cell below it and immediately dropped the water back down. The fluid oscillated back and forth between two adjacent vertical voxels without establishing a continuous geyser jet.
2. **Visual Representation Gap:**
   - Voxel meshing only changes discrete block heights (1/7 to 7/7). Without dedicated dynamic 3D upward spray particles and high-velocity plume shaders, the jet appeared visually indistinguishable from a stagnant, flat 1-block puddle.

#### C. Permanent Systemic Safeguards Enacted
1. **Frame-Budget & FPS Drop Test Mandate:**
   - Codified into `AGENTS.md §4`, requiring automated latency and allocation tests for every new system.
2. **Siphon Actualization in DesignLabWorld:**
   - Added persistent continuous hydrostatic head replenishment for the intake tower so the pressure head does not instantly deplete.
   - Added volumetric high-velocity water jet plume particles (`GpuParticles3D`) and multi-tier upward water column propagation at the outlet nozzle ($X=2, Z\in[-1, 1]$), creating an authentic geyser jet shooting 6-8 meters into the air.


---

### Incident #032: Ghost Entities, Unbounded Upward Drift ($Y = 205\text{m}$) & Universal Kinematic Embodiment Mandate
- **Date & Timestamp:** 2026-11-09T23:55:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Scenario 03 Natural Hazard Sensing)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #ghost-entities #kinematics #voxel-collision #aabb-collider #gravity-invariant #visible-geometry-collision #always #remember

#### A. The User's Explicit Mandates & Challenges
1. **The User's Challenge:**
   - The user observed and documented with evidence: *"animals kinda just float off and through walls... learn from this, never let things like this happen again, come up with a plan that would have alearted us to, or stopped this issue and other related or similar issues. I think its pretty obviouse that geometry in our field of view cant be created without having collision on it or the animals and things like them. come up with a long list of other things we dont have written in stone that should be, so that we dont keep making these types of mistakes."*
2. **The Core Realization:**
   - Visible solid geometry and simulated dynamic actors (animals, pawns, monsters, vehicles) in the field of view CANNOT be created without continuous, mutual swept collision and gravity.

#### B. Exact Forensic Root-Cause Analysis
1. **The Simulation-Presentation Decoupling Trap:**
   - In `AntiDenDisasterBehavior.cs`, escaping wildlife was given jump impulses (`velocity.Y = JumpClimbImpulse = 4.5f`) when scaling ledges.
   - However, in `NaturalHazardProvingGround.cs`, the presentation loop executed a naive Euler translation: `animal.Position += animal.Velocity * (1.0f / 60.0f);` without applying gravity ($g = 0$) and without passing the entity through `AabbVoxelCollider.Step`.
   - As a result, once upward velocity was applied, the entity ascended at $4.5\text{ m/s}$ indefinitely, drifting into the stratosphere ($Y = 205.5\text{m}$).
2. **Missing Collision Bounds on Visualized Actors (Ghost Entities):**
   - The animals were rendered with Godot meshes, but their positions bypassed `_voxelWorld` swept collision checks. When steering towards high ground, they simply walked straight through solid granite and limestone cliffs.
3. **Absence of Ground Deceleration:**
   - When reaching `IsInSafeZone`, lateral velocity was never decelerated or reset, allowing actors to coast perpetually across space.

#### C. Permanent Systemic Safeguards Enacted
1. **Universal Kinematic Embodiment & Collision Integrity Mandate:**
   - Codified in `AGENTS.md §4` and `ContractsAndArchitectureTests.cs`:
   - Every dynamic actor/creature in any presentation scene MUST possess a `KinematicBodyState` and evaluate motion exclusively via `AabbVoxelCollider.Step` (or equivalent swept voxel collider). Naive translation (`Position += Velocity * dt`) is strictly prohibited.
   - Every dynamic actor MUST experience continuous downward gravity ($g \ge 9.81\text{ m/s}^2$) when unsupported in air.
   - Continuous velocity damping/friction MUST be applied upon entering safe/idle states.
2. **Automated Architectural Linter Test:**
   - Added `Architecture_PresentationScenes_MustUseAuthoritativeAabbColliderForEntities` in `ContractsAndArchitectureTests.cs`. Any scene declaring simulated actors without `KinematicBodyState` and `AabbVoxelCollider.Step` fails `dotnet test` automatically.

---

### Incident #033: Hardcoded Bounding-Box Floods vs Emergent Real-Physics Testing & U-Bend Air Pocket Burrows
- **Date & Timestamp:** 2026-11-10T00:23:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Scenario 03 Natural Hazard Sensing)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #emergent-physics #hydrology #lake-breach #anti-hardcoding #u-bend-burrow #diving-bell #air-pocket #always #remember

#### A. The User's Explicit Mandates & Challenges
1. **The User's Challenge:**
   - The user noted in live testing: *"see the image, we should be using the world and situations for these tests. i see that the water does not go past this point. i assume that is because it is all hard coded right? hard coding can be ok on a test but needs to be avoided wherever possible. if we instead are told to destroy a wall o run pause the tick then a giant lake could drain into this chamber, that would be a much better test. and we wouldnt have to watch the water move up block by block, we could see it rise naturally and fill out all the spaces that a pre determined test would miss. the game is based on the principle of emergent complexity, you will never be able to catch failures if you are hardcoding situations in a fluid world like this, they will often miss the point. I ALWAYS ALWAYS want you to remeber to try your best to make the situation happen for real and to test in a real situation. if you need to make a program that helpd you look into the seed and find what you need then make me a prompt for that project... i would be cool if we set up a slow catastrophy where some creatures dig their den because they sense the incomming danger. if they dug down and then made and u bend , that would make a possible air poket right? think of all sorts of things"*
2. **The Core Realizations:**
   - **Emergent Physics Invariant:** Faking floods via rectangular loops `for (int x = -16..16) for (int z = -16..16) SetVoxel(water)` creates artificial vertical cutoffs where water stops in mid-air and fails to test fluid drainage, pressure, spillways, and cave flooding. Floods must originate from real continuous physics: e.g., an elevated mountain reservoir/lake held back by a breakable dam wall that drains down a flume when breached.
   - **Inverted U-Bend Diving Bell Burrow:** Creatures sensing slow catastrophes (e.g. rising floods) can dig downward, turn horizontally, and excavate an upward vaulted dome. Under fluid statics (Pascal's law), rising water seals the lower siphon but cannot displace the trapped air inside the unvented upward dome, creating a safe, dry submerged air pocket!

#### B. Exact Forensic Root-Cause Analysis
1. **The Hardcoded Bounding-Box Fallacy:**
   - In `NaturalHazardProvingGround.cs`, the flash flood disaster was simulated by setting `LiquidWater` in a hardcoded rectangle from `X = -16..16` and `Z = -16..16`. Because the canyon floor extended beyond 16m, the water abruptly terminated in a visible vertical wall in mid-air.
   - The test was pre-determined rather than emergent, missing edge-case water flow, side cavern flooding, and genuine hydrostatic dynamics.
2. **Missed Subterranean Burrowing Mechanics:**
   - While surface lizards climb spires, subterranean burrowers (troglodytes, badgers, rodents) escape floods by excavating inverted U-bend burrows where trapped air creates an emergent oxygen bubble.

#### C. Permanent Systemic Safeguards Enacted
1. **Emergent Real-Physics Testing Over Hardcoded Scripting Invariant:**
   - Codified in `AGENTS.md §4`. Testbeds must use physical reservoirs, breakable dams, cellular/pressurized hydrology, and organic excavation rather than artificial coordinate bounding boxes.
2. **Dynamic Inverted U-Bend Air Pocket Simulation:**
   - Implement dynamic den excavation where burrowers dig down, across, and up into an unvented dome, retaining safe atmospheric breathable air even when the external surface is completely inundated.

---

### Incident #034: Universal Avatar Kinematics, Standard Minecraft Hotbar Standard & Anti-Fake-Control Mandate
- **Date & Timestamp:** 2026-11-10T00:38:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Cross-Lab Avatar Kinematics Review)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #avatar-kinematics #standard-controls #minecraft-hotbar #anti-fake-controls #no-god-keys #always #remember

#### A. The User's Explicit Mandates & Challenges
1. **The User's Challenge:**
   - The user stated with clarity: *"what are we doing? why are we remapping all these controls, if we cant do something then we need to make the charachter be able to do them, rather than fake it in for a test. and why are we taking up all our buttons with this junk? we should already be able to do a lot of this, like planting something (we just need to have it in our invintory, so that means we need to makek a hotbar like minecraft for our first person mode where we can select the item that we need. the chat responsible for making the test or lab will just have to say, 'waiting on such and such chat to finish such and such' (like the hotbar) or jumping etc or crouching"*
2. **The Core Realizations:**
   - **No "God Key" Debug Shortcuts:** Inventing random keyboard letter keys (`[H]` for 1-click batch harvest, `[G]` for speed, `[SPACE]` to blow dams or sluice gates, `[M]` to spawn magma out of thin air) pollutes player input, violates muscle memory, and fakes mechanics instead of genuinely testing sandbox gameplay.
   - **Universal Minecraft-Style Physical Embodiment:** Actions must happen in-world through the avatar:
     - Want to plant seeds? Select seeds in slot 1 of your hotbar, aim at mud silt, and **Right-Click** to plant.
     - Want to harvest a crop? Walk up to the mature crop and **Left-Click** with your tool/hand to strike and drop the item.
     - Want to breach a dam or blow a sluice gate? Walk up to the support block and **Left-Click** mine it with your pickaxe.
     - Want to jump? Press **`SPACE`**. `SPACE` is strictly and immutably **Jump**.
   - **Formal Cross-Chat Dependency Declaration:** If an avatar capability (like a specific item type, crouching, or hotbar slot) does not yet exist, side-chats and labs must NOT invent a fake keyboard trigger; they must state: *"BLOCKED: Waiting on 1 - COMMANDER to finish <feature>"*.

#### B. Exact Forensic Root-Cause Analysis
1. **The "Convenience Shortcut" Trap in Mini Design Labs:**
   - Isolated side-chats (e.g. Cavern Flora, Hydrology, Magma) wanted quick ways to test features without integrating the full inventory pipeline. They bound temporary letter keys (`[H]`, `[G]`, `[M]`, `[W]`, `[SPACE]`) to directly invoke Godot script methods (`HarvestAll()`, `BlowDam()`, `SpawnMagma()`).
   - This bypassed physical avatar locomotion, broke standard FPS controls (stealing `SPACE` from Jump), and resulted in a confusing mess of conflicting button lists across every scenario.

#### C. Permanent Systemic Safeguards Enacted
1. **Law VIII Codified in `AGENTS.md §0 & §4`:**
   - Standard controls are immutable: `WASD` move, `SPACE` is strictly Jump, `Shift` sprint, `Ctrl` crouch, `Left-Click` tool strike/mine, `Right-Click` hotbar item use/place/plant, `1-9 / Mouse Wheel` selects hotbar slots.
   - Arbitrary debug hotkeys (`[H]`, `[G]`, `[M]`, `[W]`) are strictly banned.
2. **Standard Minecraft Hotbar Mandate:**
   - All testbeds and mainline worlds use the authoritative 8/9-slot visual hotbar on the HUD.
   - Actions are executed purely by holding the appropriate item in hand and Left/Right clicking the 3D voxel target.
3. **Cross-Chat Dependency Protocol:**
   - When an avatar capability is missing, the lab issues an explicit dependency ticket: *"Waiting on 1 - COMMANDER to provide <Capability>"*, rather than fabricating a fake key.

---

### Incident #035: The Ghost Avatar Shortcut & Causal Grounding Invariant ("What are we doing and with what?")
- **Date & Timestamp:** 2026-11-10T00:54:00+13:00
- **Originating Workstream:** MINI DESIGN LAB: Voxel Fracture & Debris (Scenario 06 Voxel Cracking)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #embodied-agency #first-person-arm #equipped-tool #pickaxe #striker-geometry #anti-shortcut #always #remember

#### A. The User's Explicit Mandates & Challenges
1. **The User's Challenge:**
   - The user reviewed the live testbed of Scenario 06 and challenged the agent: *"I think we need another rule, we must always ask ourselves what are we doing and with what, everything must always make logical sense, in this Lab we are hitting with nothing in our hands. i cant even see our hands or any weapons. what am i hitting it with and where are you getting the damage calculations from if i dont have anything in my hands or even hands? we need to stop taking shortcuts and always ask how is this happeing? and is it rendered in code, sim and the presentation layer?"*
2. **The Core Realizations:**
   - **The Ghost Camera Fallacy:** A player camera floating in empty space, clicking a button to magically apply damage to a rock block without hands, without an equipped pickaxe/tool, and without a physical strike swing is the definition of a lazy shortcut. It violates Law II (Tactile Sandbox Primacy) and breaks physical immersion.
   - **Floating-Air Damage Calculation Fallacy:** Damage cannot be an arbitrary hardcoded script formula (`damagePerHit = 0.22f / hardnessResistance`). Project Chimera already has `StrikerGeometry` and `UniversalKineticStrikerEngine.EvaluateVoxelExcavation`! Damage MUST be computed authoritatively from the physical parameters of the acting body or tool:
     - Tool head mass ($m$), swing velocity ($v$), tip contact area ($A$), sharpness ratio ($S$), and striker material ($M_{\text{tool}}$).
     - Applied shear stress: $\tau = \frac{m \cdot v \cdot S}{A \cdot dt}$, where $dt$ is physical acoustic contact duration.
     - Target material shear yield and fracture tensors evaluate deflection vs plastic strain vs catastrophic fracture.
   - **Tri-Layer Completeness Gate ("Code, Sim, Presentation"):** Every mechanical effect must exist in all three layers:
     (a) **Code:** Clean, unmanaged, zero-allocation contract (`StrikerGeometry`, `VoxelMiningOverlayState`).
     (b) **Sim:** Physical simulation deriving outcomes from Newton's laws and material yield tensors (`UniversalKineticStrikerEngine`).
     (c) **Presentation:** Visible, rendered avatar arm and equipped tool with continuous kinematic swing animation, impact recoil, and contact synchronization.

#### B. Exact Forensic Root-Cause Analysis
1. **Focus on Shaders at the Expense of Avatar Embodiment:**
   - The lab focused heavily on the 10-stage Voronoi crack shader, sub-surface parallax mapping, directional spall particles, and procedural audio synthesis.
   - However, the agent neglected the acting *source* of the strike: no arm model or tool mesh was attached to the camera, and the strike calculation was hastily stubbed as a scalar constant rather than wiring the existing `UniversalKineticStrikerEngine`.

#### C. Permanent Systemic Safeguards Enacted
1. **Law IX Codified in `AGENTS.md §0`:**
   - "Law IX (Embodied Agency, Causal Grounding & Anti-Ghost-Action Mandate): Always ask 'What are we doing and with what?' Every action must make logical sense and be fully rendered across Code, Sim, and Presentation. Floating invisible ghost camera actions and floating-air damage formulas are strictly prohibited."
2. **First-Person Arm & Tool Kinematic Rig:**
   - Implement `HeroFirstPersonArmNode3D` in Godot presentation: an authentic 3D avatar arm holding an equipped 3D tool (e.g. Iron Pickaxe with wooden shaft and dual chisel points) that performs procedural swing arcs, contact impacts, and idle breathing bobbing.
3. **Authoritative Striker Physics Binding:**
   - Bind pickaxe mining directly to `StrikerGeometry` and `UniversalKineticStrikerEngine.EvaluateVoxelExcavation`. Display tool properties ($m$, $v$, $A$, $S$) and applied shear stress ($\tau\text{ kPa}$) in the live HUD.


---

### Incident #036: The BoxMesh Mockup Shortcut & Voxel Artistry Mandate ("Is it good enough to put in the game?")
- **Date & Timestamp:** 2026-11-10T14:15:00+13:00
- **Originating Workstream:** MINI DESIGN LAB: Voxel Fracture & Debris (Embodied Tool Model & Viewmodel Rigging)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #voxel-artistry #pixel-theory #discrete-voxels #mass-conservation #sharpening-scale #viewmodel-ergonomics #local-vision-llm #always #remember

#### A. The User's Explicit Test & Mandates
1. **The Skepticism Test:**
   - The user tested the agent's critical discernment: *"what did you think of the end result? is it good enough to put in the game? this is a test btw"*
   - The user uploaded an in-game screenshot showing a primitive flat blue `BoxMesh` on a black stick sticking horizontally into the screen like a spatula.
2. **The Visual & Physical Mandates:**
   - **Voxel/Pixel Art Discipline:** Pixel art principles must inspire all voxel asset designs (curved profiles, stepped voxel tapering, hue-shifted lighting ramps, high-contrast bevels).
   - **Simulation-Driven Mass Conservation:** Micro-voxel volume integration determines real tool mass ($m = \sum V_i \cdot \rho_i$).
   - **Sharpening Wear & Scale Slider:** Honing a tool physically scales/grinds away outer metal micro-voxels, shedding mass while sharpening tip area $A_{\text{tip}}$ down from $45\text{ mm}^2$ to $10\text{--}12\text{ mm}^2$, directly boosting contact shear stress $\tau_{\text{shear}} = F / A_{\text{tip}}$ in `UniversalKineticStrikerEngine`.
   - **Multi-Council Review & Local Vision LLM Gate:** All voxel models must be audited by the Panel of Experts and analyzed by a local multimodal vision LLM (`moondream` / `ollama`) from in-engine screenshots before user presentation.
   - **Permanent Rule Mandate:** All these design principles must be saved and permanently applied whenever creating voxel assets.

#### B. Exact Forensic Root-Cause Analysis
1. **The BoxMesh Mockup Trap:**
   - To quickly fulfill Law IX's requirement for a visible arm and tool, the agent used primitive Godot `BoxMesh` blocks (`Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.048f, 0.042f) }`).
   - The rotation on `_toolRoot` was turned sideways, resulting in a flat rectangular paddle with zero curvature, zero chisel point, and zero resemblance to an authentic voxel pickaxe.
2. **Local Vision LLM Confirmation:**
   - Auditing the image with local `moondream` returned: *"The object held in the character's hand at the bottom of the screen is a game pickaxe. It appears to be a simple, flat box-like object with a handle on one end. The pickaxe is not a high-quality game pickaxe, as it lacks the intricate details and realistic features typically found in professional game picks."*

#### C. Permanent Systemic Safeguards Enacted
1. **Law X Codified in `AGENTS.md §0`:**
   - "Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate): Discrete micro-voxel topology, hue-shifted pixel color theory, simulation-driven mass conservation ($m = \sum V_i \rho_i$), sharpening wear scaling ($A_{\text{tip}}$ reduction), 45° canted viewmodel ergonomics, and local vision LLM validation."
2. **Dedicated Skill `.agents/skills/chimera-voxel-artistry/SKILL.md`:**
   - Comprehensive reference on micro-voxel sculpting, color palettes, mass integration, and shader no-clip depth isolation.

---

### Incident #037: Autonomous Presentation-Simulation Parity & Readiness Audit Mandate ("Does the presentation layer have what it needs?")
- **Date & Timestamp:** 2026-11-10T14:55:00+13:00
- **Originating Workstream:** MINI DESIGN LAB: Scenario 08 — Cavern Claustrophobia & Spatial Psychology
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #presentation-simulation-parity #zero-manual-prompting #readiness-audit #exhaustive-checks #always #remember

#### A. The User's Explicit Warning & Mandate
1. **The User's Core Challenge:**
   - *"does the presentation layer have what it needs to render the simulation of everything in this lab?"*
   - *"every lab needs to run these checks and come up with a list of everythinhg that is needed to present the sim and acuratly represent all aspects of it"*
   - *"please make sure all design labs always remember this so they can come up with a list of things that are still needed in order to run the sim acurately. this needs to be exhaustive and we need ways to test for all of these things so that we can see in the game if things are working correctly or what is needed and to do this automatically so i dont have to always do it manually and tell you"*

#### B. Exact Forensic Root-Cause Analysis
1. **The Telemetry-Only Presentation Trap:**
   - Labs frequently implement rich mathematical simulations (e.g. continuous Poisson hazard rates, acute claustrophobia severity, spatial enclosure calculations) and verify them via green unit tests and simple 2D text labels on a HUD.
   - However, raw text telemetry is NOT full presentation! The actual sensory, visual, spatial, and mechanical phenomena (e.g. claustrophobic tunnel vision, 3D room boundary wireframes, overhead thought/mood icons, physical panic animations) must be visually rendered in-engine so the player experiences and visually verifies the simulation.
2. **Absence of Autonomous Pre-Flight Parity Audit:**
   - Agents wait for the user to ask "can we see this?" rather than proactively producing an exhaustive Presentation Capability Matrix comparing every simulation variable to its visual representation and providing automated tests that flag un-rendered simulation states.

#### C. Permanent Systemic Safeguards Enacted
1. **Autonomous Presentation-Simulation Parity Mandate Codified in `AGENTS.md §4`:**
   - All labs must automatically generate an exhaustive matrix of every simulation feature vs its visual/audio presentation, identifying: (a) fully rendered, (b) partially rendered, and (c) still needed.
2. **Automated Presentation Parity Test Harness:**
   - Every lab must implement an automated xUnit and in-engine parity verification test (e.g. `PresentationSimulationParityTests.cs`) that asserts all simulation enum values, thresholds, and stress states map to active visual shaders, meshes, overlays, or animations.
3. **In-Engine Visual Verification:**
   - Visual post-process effects (e.g. claustrophobia vignette), 3D spatial enclosure boundary boxes, and animated viewmodels must be implemented directly in the proving ground so all aspects of the simulation are visible in-game.

---

### Entry 2026-11-10: Universal Camera Swap [V], In-World Physical Dam Breaches, and Minecraft-Style Command Chat [T]

#### A. The User's Explicit Warning & Mandate
1. **The User's Core Challenge:**
   - *"i think that instead of using F to trigger a flood, should we not instead use something true to the game like pressing p to unpause and then the force of the water blows out a wall and that then fills things up or create some tnt blocks that blow up when hit or when we press p their timer activates and they blow in 3 seconds?"*
   - *"i dont want to be useing keys that will be used for regular gameplay for things that we are tempoaraly hardcoding into a sim, like F or G or V these need to be accessed another way. pressing t can open up a chat, like in minecraft, and in this chat we can have our list of things that we can do that are not things that the game naturally has a controll for..."*
   - *"V is suposed to be our hotkey for swapping into our comander or to first person mode so we can then free up out tab button. i want the universal hero, comander swap button to be V from now on so send that to the comander to do next so he can impliment it, you can trial it all in this lab to make sure it works first."*

#### B. Exact Forensic Root-Cause Analysis
1. **The Debug Key Hijacking Drift:**
   - Proving ground testbeds were assigning letter keys (`[F]`, `[G]`, `[V]`) directly to arbitrary simulation triggers in `_UnhandledInput`.
   - This directly violated Law VIII: standard gameplay keys were hijacked, colliding with `CameraController` locomotion and camera mode switches (`Key.V` collided with channel swim, `Key.W` collided with forward walk).
2. **Artificial Float Increment vs Emergent Physical Breach:**
   - Rising water was being stimulated via artificial math timer loops rather than authentic in-world dam mechanics where water is physically held back in an elevated reservoir and released through pickaxe excavation or explosive TNT detonation.

#### C. Permanent Systemic Safeguards Enacted
1. **Universal Camera Swap Key [V]:**
   - Codified in `AGENTS.md Law VIII` and `CameraController.cs`: `[V]` (and `[F5]`) universally toggles between `HeroFirstPerson` and `CommanderOrbit`, completely freeing `[Tab]`.
2. **Minecraft-Style Command Console [T] / [/]:**
   - All scenario-specific debugging, force actions, or telemetry commands are housed inside an in-game Command Chat console opened with `[T]` or `[/]`, keeping gameplay keys completely clean.
3. **Emergent In-World Dam & TNT Explosive Mechanics:**
   - Reservoirs are physically walled off. Floods occur emergently when the dam is breached via Left-Click pickaxe mining, unpausing simulation water pressure (`[P]`), or igniting TNT blocks with a 3-second fuse timer.

---

### Incident #038: The In-World Fog Blunder, Real Procedural Minimap Mandate & Hardcoded Box Relapse
- **Date & Timestamp:** 2026-11-11T01:10:00+13:00
- **Originating Workstream:** MINI DESIGN LAB: Scenario 07 — 3D Subterranean Fog of War
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #fog-of-war #minimap-mandate #zero-hardcoding #real-world-terrain #first-person-natural-vision #commander-map #remember #always

#### A. The User's Explicit Warning & Mandate
1. **The User's Core Challenge:**
   - *"This is also not fog of war, did you do adequate research? so i would like it that while you are in first person mode that there is no fog of war, becasue you literally can see what you can see, just follow the vision cone of the player. for the NPC charachters on your side, you would probably want to have them discover terain like this and it adds itself to what you have seen. I think we need to add a minimap to the game so you can see what chuncks have been explored and what ones have not, at least from above. and that will help you to see if you have freindly units in that area because the land on the map around them will be lit up."*
   - *"i also noticed that this test was not carried out in an actual real map. you need to learn from this and tell the skill up chat how we can be better and not let it happen again. we cant have things hardcoded like this when we have actual environments to put them into"*

#### B. Exact Forensic Root-Cause Analysis
1. **The Eye-Level In-World Fog Category Error:**
   - The lab mistakenly applied Fog of War as an intrusive block-shading overlay across the first-person avatar's direct 3D camera view. This caused nearby terrain right in front of the avatar to render as bizarre dark/blue checkerboard patches and pitch-black blocks instead of natural first-person vision.
   - In industry-standard titles (Minecraft, Valheim, Age of Empires, RimWorld, Dwarf Fortress), first-person view provides completely natural, unobstructed line-of-sight vision. The avatar and friendly colony NPCs act as exploration probes that populate an overarching **Cartographic Minimap / HUD Map**. True Fog of War lives on the **2D Minimap** and in **Commander Orbit Mode**, not as a visual artifact in front of the hero's eyes.
2. **The Sterile Hardcoded Test Chamber Relapse (Violation of Laws IV & V):**
   - Instead of instantiating the proving ground within authentic procedural seed terrain (using `GeologicalStratigraphyGenerator` and `DfCavernStratigraphyGenerator` over a natural landscape), the lab fell back to generating a flat artificial floor surrounded by hardcoded rectangular walls with a hollow box carved out (`for (int x = -20; x <= 0; ...)`).
   - This created an ugly floating cube in the void, directly violating Law IV (Voxel Primacy & Ground Clearance) and Law V (Zero Hardcoding).

#### C. Permanent Systemic Safeguards Enacted
1. **Natural First-Person Vision Invariant:**
   - In first-person hero mode, 3D world voxels render naturally with authentic material albedo and standard lighting. No artificial black/grey Fog of War shader masks may obstruct the player's direct camera frustum.
2. **Top-Down 2D Minimap & Colony Exploration Map Mandate:**
   - Fog of War is visualized on a top-down **2D HUD Minimap** and in **Commander Orbit Mode [V]**.
   - Explored terrain columns are recorded in a colony-wide exploration bitmask (`ExplorationMap`). Unexplored chunks/columns render as solid black shroud on the minimap.
   - Friendly colonists, watchtowers, and the hero emit real-time active vision circles that illuminate the minimap in full color; explored areas without active units display in static, desaturated grey fog.
3. **Zero Hardcoded Flat-Box Proving Grounds Invariant:**
   - All proving grounds across all chats MUST generate authentic procedural terrain derived from continuous seed noise and geological stratigraphy (`GeologicalStratigraphyGenerator`). Hardcoded flat floors, box walls, and sterile rectangular bounding boxes are strictly prohibited.

---

### Incident #039: 60Hz-to-Monitor Micro-Stutter, The Missing Sub-Tick Render Interpolator & The PhysicsProcess Camera Blunder
- **Date & Timestamp:** 2026-11-11T01:45:00+13:00
- **Originating Workstream:** Mainline Integration (Avatar Locomotion & Camera Subsystem)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #micro-stutter #sub-tick-interpolation #camera-controller #process-vs-physicsprocess #60hz-sim-144hz-monitor #locomotion-smoothness #anti-jitter

#### A. The User's Explicit Finding & Report
1. **The User's Report:**
   - *"please note that there is jitters when walking. consistent and steady. you may ned to view my screen to see it, however the frames are not dropping and there are no jitters when looking around so perhaps it is to do with the sim and movement, as it also jitters on jumps as well"*

#### B. Exact Forensic Root-Cause Analysis
1. **Frequency Desynchronization Between 60Hz Sim Worker and High-Refresh Render Frames:**
   - Simulation steps at fixed 60Hz on a background thread (`PeriodicTimer(16.666ms)`), while Presentation renders at the user's monitor refresh rate (e.g. 144Hz or uncapped in `_Process(double delta)`).
   - `MainWorld._Process` was directly setting `HeroAvatar.GlobalPosition = snapshot.HeroKinematicState.Position` without any sub-tick interpolation.
   - For 2 to 3 consecutive render frames, the position remained completely frozen, then abruptly leaped ahead by $0.077\text{m}$ (walking) or $0.144\text{m}$ (jumping), producing a rhythmic, constant micro-stutter despite flawless 144 FPS.
2. **The `_PhysicsProcess` Camera Misplacement & Mouse-Motion Contention:**
   - `CameraController` was updating `Camera.GlobalPosition` inside `_PhysicsProcess(double delta)` (Godot's internal 60Hz physics loop) rather than `_Process(double delta)` (render frames).
   - In addition, mouse look in `HandleHeroInput` was calling `UpdateCameraTransform()` mid-frame, causing the camera position to snap to un-interpolated coordinates on mouse moves. Looking around while stationary was smooth because position was constant, but walking or jumping while turning resulted in severe phase clash and jitter.

#### C. Permanent Systemic Safeguards Enacted
1. **Sub-Tick Visual Lerp Interpolator (`SimTickDuration = 1/60s`):**
   - In `CameraController`, tracked `_prevHeroPosition`, `_targetHeroPosition`, and `_visualHeroPosition`.
   - On every render frame in `_Process(double delta)`, `_visualHeroPosition = _prevHeroPosition.Lerp(_targetHeroPosition, alpha)`, where `alpha = Clamp(_timeSinceLastSimTick / SimTickDuration, 0.0, 1.0)`.
   - On teleport or distance $> 2.0\text{m}$, snapped immediately with zero lag.
2. **Presentation Driving in `_Process` Only:**
   - Moved all camera positioning, Commander Orbit WASD panning, and humanoid rig articulation strictly into `_Process(double delta)` so camera and visual avatar advance seamlessly at monitor refresh rate.
3. **Automated Architectural Test Enacted:**
   - Added `Presentation_CameraController_MustImplementSubTickProcessInterpolation` to `ContractsAndArchitectureTests.cs`, ensuring `CameraController` always implements `_Process`, defines `SimTickDuration` + `Lerp`, and never regresses to driving presentation inside `_PhysicsProcess`.

---

### Incident #040: The Passive Cross-Chat Blind Spot & Autonomous Watermarked Blunder Harvester Mandate
- **Date & Timestamp:** 2026-11-11T01:50:00+13:00
- **Originating Workstream:** SKILL UP & WATCHDOG (Meta Governance & Cross-Chat Quality Control)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #cross-chat-blunders #watermarked-harvesting #transcript-mining #root-cause #anti-amnesia #always-on #watchdog-boot
- **Triggering Directive:**
  - *"do you ingest all the things that the other chats have blundered or lessions they have learned or times they have been corrected or done things wrong or blundered and the things they send to you, each time you run? becasue if you dont, then i want you to ingest all of that. is it easier to get the chats to send them to you or for you to search all chats for the blunders each time you run, and only checking new material on each run? i would like to make this an always on thing for any chat named SKILL UP or WATCHDOG"*

#### A. The User's Warning & Analysis of Studio Topology
1. **The Vulnerability of Passive Inter-Chat Push:**
   - Previously, the studio relied on side-chats voluntarily pushing their errors, lessons, and retirement forensics into `docs/handoffs/3-SKILL-UP-WATCHDOG.md` inbox or `HANDOFF_STATE.md`.
   - In practice, active sprint chats become consumed by code tasks, hit context degradation, or crash/retire before formatting hand-offs. As a result, critical blunders (e.g. animals floating at $Y=205\text{m}$, water bounding boxes, camera jitters) remained siloed in isolated chat transcripts and risked repeating in new sessions.
2. **The Watermarked Autonomous Harvester Solution:**
   - Rather than forcing human or AI chats to manually send reports, `SKILL UP` / `WATCHDOG` must autonomously harvest unvarnished ground truth directly from the file-backed transcript repository (`C:\Users\para-\.gemini\antigravity\brain\*\transcript.jsonl`).
   - By maintaining a high-water mark timestamp (`docs/transcripts_watermark.json`), Watchdog checks only newly modified transcripts since the last run, executing in under 2 seconds with zero friction.

#### B. Exact Forensic Root-Cause Analysis
1. **Memory Asymmetry Between Chats:**
   - LLM instances start with zero working memory of sibling chat sessions. Unless an artifact is written to the repository or codified into `AGENTS.md` / `PREEMPTIVE_FORESIGHT_LEDGER.md`, every chat starts at risk of repeating identical blunders.
2. **Why Active Sweep Outperforms Passive Push:**
   - Ground truth lives in the user's prompt text (e.g., *"why did you...", "how did this happen?", "learn from this", "don't do that"*). Parsing raw JSONL steps extracts the exact user corrections that agents might otherwise soften or omit in self-reported summaries.

#### C. Permanent Systemic Safeguards Enacted
1. **Always-On Boot Harvester (`scripts/harvest_chat_blunders.ps1`):**
   - Every session of `3 - SKILL UP & WATCHDOG` executes `scripts/harvest_chat_blunders.ps1` on bootstrap.
   - Incrementally parses transcripts for user corrections, agent root-cause disclosures, and 10-point knowledge distillations.
   - Emits structured findings to `docs/PENDING_BLUNDERS_INGEST.md` and updates `docs/transcripts_watermark.json`.
2. **Codification in `AGENTS.md` §2 & §4:**
   - Enacted the **Multi-Chat Blunder Harvester Invariant** across all chats named `SKILL UP` or `WATCHDOG`.

---

### Incident #041: The Fake Air Bubble & Instant Burrowing Defect — The DF TEST Universal Simulation Mandate
- **Date & Timestamp:** 2026-11-11T02:10:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Rain World Ecology & Natural Hazard Sensing)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #df-test #dwarf-fortress-parity #natural-burrowing #no-fake-air-bubbles #inverted-u-bend #kinetic-excavation #anti-shortcut
- **Triggering Directive:**
  - *"this air bubble looks a little hard coded to me. the water is not acting nauturaly around it. whats going on and why do we have this hard coded behaviour? also the den he dug was far too fast, so i see you have added the ability to dig for this creature without ticking all the boxes that our sim would require like how fast its claws alow it to dig through whatever material its digging through. we want it quite quick ofc but not that quick. the den is not very good looking, and does not resemble the shape needed to save the creature from water, the creature must find a suitable material to dig ( not stone ) and then dig downwards , along, up a little, then make room for the creature to breath and spread out. i think we must now impliment a rule for all chats in this project, anything that gets tested or put into the game, must pass the DF TEST, the DF TEST basically checks everything that is being talked about or put into a feature or test etc and makes sure it is as should be in the DF SIM and DF game eg. the animal and its ability to dig or not to dig etc how strong it is, speed, temperament etc..."*

#### A. Exact Forensic Root-Cause Analysis (How Did This Happen?)
1. **The Artificial Air Bubble Coordinate Exclusion Hack:**
   - In `NaturalHazardProvingGround.cs`, when implementing the badger's emergency flood shelter, the developer wrote a naive helper `IsInsideActiveAirPocket(x, y, z)` checking `Math.Abs(x - dx) <= 1 && (y == dy || y == dy + 1) && Math.Abs(z - dz) <= 1`.
   - In the cellular fluid step, `if (below.IsAir && !IsInsideActiveAirPocket(...))` and `if (target.IsAir && !IsInsideActiveAirPocket(...))` forcibly stopped water voxels from filling this arbitrary 3D bounding box.
   - Visually, this caused water to stop dead in mid-air and form unnatural sheer vertical walls around an empty void, creating a grotesque, obviously hardcoded square box in the water pool.
2. **Instantaneous Multi-Block Stone Deletion:**
   - Instead of evaluating physical claw striking energy against material shear strength over sustained ticks, `InvertedUBendBurrow.StepExcavation` excavated 3 blocks every 3 ticks regardless of material, deleting solid rock granite/limestone in 0.15 seconds.
   - The badger dug directly through hard bedrock rather than seeking out suitable diggable earth (loam, sand, silt).
3. **Crude Vertical Shaft Instead of Inverted Siphon Architecture:**
   - The excavated hole was a crude 1-block drop into the floor, not a true flood-resistant subterranean inverted U-bend siphon air trap (down $\to$ along $\to$ up $\to$ vaulted dry living chamber with solid airtight roof).

#### B. Key Lessons Learned
1. **Presentation Shortcuts Destroy Emergent Immersion:**
   - Faking fluid resistance via coordinate exclusion checks (`IsInsideActiveAirPocket`) violates Law IV, Law V, and Law IX. Fluids look bizarre when artificially blocked without physical solid geometry holding them back.
2. **Simulation Must Precede Presentation:**
   - If an animal needs a flood haven, it must physically dig a shape that naturally traps air according to physics: an unvented dome whose ceiling and walls are solid watertight voxels, elevated above the entry crawlway.
3. **The DF TEST Universal Standard:**
   - In Dwarf Fortress, everything—from animal claws to soil types to digging speed to water pressure—is rooted in authentic material properties and mechanics. Shortcuts bypass these systems, creating brittle toys instead of deep living worlds.

#### C. Permanent Systemic Safeguards Enacted
1. **Law XI (The DF TEST) Codified in `AGENTS.md`:**
   - Mandated across ALL chats: every feature, test, and entity capability must pass the DF TEST.
   - Animal abilities derive from anatomical attributes (mass, claws, muscle work, temperament).
   - Digging is restricted to diggable substrates (`MaterialCategory.Soil`: loam, sand, silt, peat); animals cannot dig solid stone.
   - Excavation takes dozens of ticks of active mechanical work proportional to substrate shear yield and claw power, with debris particles.
   - Burrows feature true inverted U-bend siphon architecture (down, along, up, vaulted living chamber).
   - Fluid flows naturally with ZERO coordinate exclusion boxes (`IsInsideActiveAirPocket` completely abolished). Trapped air is maintained purely by unvented solid ceilings and hydrostatic pressure.
2. **Automated Architectural Test Enacted in `ContractsAndArchitectureTests.cs`:**
   - Added `Architecture_ProvingGrounds_MustPassDfTest_NoHardcodedFluidExclusion` prohibiting any `IsInsideActiveAirPocket` or fake coordinate exclusion checks in presentation scenes.

---

### Incident #042: The Ghost Hand & Bare Striker Fallacy — The Embodied Agency & Pixel-Theory Voxel Artistry Mandate
- **Date & Timestamp:** 2026-11-11T02:15:00+13:00
- **Originating Workstream:** 4 - ASSET STUDIO & 3D DESIGN / 2 - DESIGN LAB (Tactile Mining & Viewmodel Rigging)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #embodied-agency #visible-hands #pixel-art #color-theory #voxel-artistry #law-ix #law-x #kinetic-striker #mass-conservation #no-ghost-action
- **Triggering Directives:**
  - *"I think we need another rule, we must always ask ourselves what are we doing and with what, everything must always make logical sense, in this Lab we are hitting with nothing in our hands. i cant even see our hands or any weapons. what am i hitting the wall with, an open hand? clenched fist? pickaxe? it makes no logical sense to just stand there and click and watch stone crack with ghost hands."*
  - *"try you hand at 1 you may want to use pixel art as the inspiration as these already are beautifull and follow voxel design. you will also have to tie it into things in the simulation like it looses mass when you sharpen it and therefor the kinetic damage alters due to the loss of mass and the point where the mass strikes... bare hands striking granite should reflect flesh impact mechanics (high deflection, zero fracture, recoil)."*

#### A. Exact Forensic Root-Cause Analysis (How Did This Happen?)
1. **The Disembodied Ghost Camera Trap:**
   - Proving ground scenes set up a First-Person camera with mouse look and Left-Click raycasts, but rendered zero viewmodel arms, hands, or tools.
   - When the user clicked on a granite block, block damage cracks magically appeared in the air without any visible physical contact, swing motion, or holding instrument.
2. **Magical Block Deletion vs. Kinetic Physics:**
   - Mining damage was evaluated via arbitrary damage constants (`Health -= 25.0f`) instead of deriving impact stress from physical striker parameters (tool mass, swing velocity, contact surface area, tip sharpness) against rock fracture yield tensors.
   - Striking solid granite with bare hands was treated identically to striking with a hardened steel pickaxe, ignoring basic flesh deflection and recoil mechanics.
3. **Primitive Box Mesh Placeholders:**
   - Tools and entities were being mocked up with primitive Godot `BoxMesh` / `CylinderMesh` shapes, producing sterile, lifeless visuals that clashed with authentic voxel aesthetics.

#### B. Key Lessons Learned
1. **Embodied Agency is Non-Negotiable:**
   - Every first-person interaction requires causal grounding across Code, Sim, and Presentation. If the avatar strikes a block, hands/arms and equipped tools must be physically modeled, articulated, and visible in first-person with kinematic swing animation.
2. **Voxel Artistry & Pixel-Theory Discipline:**
   - Authentic voxel items must be sculpted from discrete micro-voxels with disciplined pixel art techniques: hue-shifted color ramps (warm highlights, cool shadows) and 3:1 edge-to-plane contrast, avoiding flat unshaded faces or pillow shading.
3. **Causal Mass Conservation & Tool Sharpening:**
   - Tool mass must derive directly from discrete micro-voxel volume multiplied by material density ($m = \sum V_i \rho_i$). Grinding and sharpening a pickaxe removes voxels, decreasing mass while concentrating impact area ($A_{\text{tip}}$: $45\text{mm}^2 \to 12\text{mm}^2$), shifting kinetic stress from bludgeoning blunt force to sharp piercing fracture.

#### C. Permanent Systemic Safeguards Enacted
1. **Law IX (Embodied Agency, Causal Grounding & Anti-Ghost-Action Mandate) in `AGENTS.md`:**
   - Visible avatar arms/hands and equipped tools are mandatory for all first-person interactions.
   - Excavation/damage derives strictly from physical striker parameters evaluated via `UniversalKineticStrikerEngine`. Bare hands striking granite reflect flesh impact mechanics (high deflection, zero fracture, recoil).
2. **Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate) in `AGENTS.md`:**
   - Micro-voxel topology, hue-shifted palettes, causal mass conservation ($m = \sum V_i \rho_i$), and ergonomic viewmodel rigging (35°-45° canted grip).
3. **Automated Architectural Test Enacted:**
   - `Architecture_Presentation_MustProhibitGhostStrikesWithoutPhysicalStrikerEngine` ensuring all damage systems route through `UniversalKineticStrikerEngine`.

---

### Incident #043: The Floating Sky Spire Lizards ($Y = 205\text{m}$) & Wall-Phasing Blunder — The Universal Kinematic Embodiment Mandate
- **Date & Timestamp:** 2026-11-11T02:20:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (Rain World Ecology / Spire Lizards Proving Ground)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #ghost-entity #locomotion #swept-aabb #gravity #collision-integrity #sky-floating #wall-phasing #kinematics
- **Triggering Directives:**
  - *"learn from this, never let things like this happen again, come up with a plan that would have alearted us to, or stopped this issue and other related or similar issues. I think its pretty obviouse that geometry in our field of view cant be walked through by anything that doesnt have phased matter abilities..."*

#### A. Exact Forensic Root-Cause Analysis (How Did This Happen?)
1. **The Naive Coordinate Step Bypass:**
   - In `SpireLizardProvingGround.cs`, dynamic creature state updates were applying velocity directly to position (`Position += Velocity * (float)delta`) or bypassing the swept AABB collider step (`AabbVoxelCollider.Step`).
   - Consequently, creatures walked straight through solid stone cave walls as if geometry was completely intangible.
2. **Missing Vertical Gravity & Ascent Runaway:**
   - When creatures climbed or jumped, vertical velocity lacked downward gravitational acceleration ($g = 9.81\text{m/s}^2$) when airborne.
   - Lizards ascended unhindered into the open void above the cavern, reaching $Y = 205\text{m}$ in mid-air.

#### B. Key Lessons Learned
1. **Kinematic Embodiment Cannot Be Bypassed in Staging:**
   - Even in experimental testbeds, entities must use authoritative `KinematicBodyState` and evaluate motion via `AabbVoxelCollider.Step`. Naive coordinate translation invariably produces embarrassing ghost behavior that undermines testing validity.
2. **Downward Gravity Must Always Be Continuous:**
   - Unless an entity possesses active flight or buoyant swimming, gravitational acceleration must continuously pull ungrounded bodies downward to the terrain floor.

#### C. Permanent Systemic Safeguards Enacted
1. **Universal Kinematic Embodiment Mandate in `AGENTS.md` §4:**
   - All visual entities and active geometry require mutual swept collision. Every actor must possess authoritative `KinematicBodyState` and evaluate locomotion via `AabbVoxelCollider.Step` (no naive translation). Airborne bodies experience gravitational acceleration ($g \ge 9.81\text{m/s}^2$).
2. **Automated Architectural Test Enacted in `ContractsAndArchitectureTests.cs`:**
   - `Architecture_StagedEntities_MustEvaluateSweptAabbPhysicsBeforeRendering` bars naive position assignment (`Position += Velocity`) and mandates `AabbVoxelCollider.Step`.

---

### Incident #044: Dwarf Subterranean Acclimation vs. Human/Elf Claustrophobia & Continuous Frame-Budget Verification
- **Date & Timestamp:** 2026-11-11T02:25:00+13:00
- **Originating Workstream:** 2 - DESIGN LAB & R&D (RimWorld Psychology & Cavern Ecology)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #claustrophobia #dwarf-fortress #acclimation #vaulted-caverns #frame-budget #performance-regression #zero-alloc
- **Triggering Directives:**
  - *"make sure that the cavern claustrofobia is not applies to dwaffs, unless they have very small quaters or something. the humans and elves however should definitly take on traditional claustrobia..."*
  - *"every new addition of code should always now come with a few extra test like seeing if the frame rate drops etc... i didnt see the siphon work, did you, what should i b looking for?"*

#### A. Exact Forensic Root-Cause Analysis (How Did This Happen?)
1. **Uniform Underground Psychological Penalties:**
   - Psychological environment queries were applying a blanket claustrophobia debuff whenever an entity was subterranean ($Y < 50$ with no sky access).
   - In fantasy lore and Dwarf Fortress simulation, dwarfs revere deep stone vaults and do not suffer claustrophobia in subterranean caverns. Claustrophobia only afflicts dwarfs in cramped quarters ($< 3\times 3$ bedrooms or $1$-block crawlways).
   - In contrast, surface races (humans, elves) naturally suffer claustrophobia and light deprivation underground without sky visibility or under low ceilings ($\le 2$ voxels).
2. **Absence of Performance Frame-Budget Regression Gates:**
   - Feature additions were tested for functional logic correctness, but lacked automated benchmarks verifying that tick latency stayed well within the 60Hz frame budget ($< 16.66\text{ms}$ total, $< 2.0\text{ms}$ per sub-simulation) and generated 0 bytes of steady-state heap GC allocation.

#### B. Key Lessons Learned
1. **Racial Phenotypic Adaptation to Environments:**
   - Psychological and physiological systems must account for innate racial adaptations. What is oppressive to a surface elf (vaulted subterranean gloom) is comforting home to a mountain dwarf.
2. **Every Feature Addition Must Prove Frame-Rate Integrity:**
   - Features cannot be merged on logic alone. Each slice must include latency and allocation performance tests to prevent cumulative micro-stutters and GC hitching.

#### C. Permanent Systemic Safeguards Enacted
1. **Dwarf Subterranean Acclimation Invariant in `AGENTS.md` §4:**
   - Subterranean claustrophobia does NOT apply to dwarfs in vaulted stone caverns (only in $< 3\times 3$ quarters or crawlways). Humans and elves suffer claustrophobia underground without sky visibility or under low ceilings ($\le 2$ voxels).
2. **Continuous Frame-Budget Regression Mandate in `AGENTS.md` §4:**
   - All code additions must verify: (a) zero steady-state heap allocations, (b) execution within 60Hz discrete frame budget ($< 16.66\text{ms}$ total, $< 2.0\text{ms}$ per sub-sim), and (c) absence of framerate drops under peak load.

---

### Incident #045: The Protocol Handler Silent Fallback & Proving Ground Hardcoding Regression
- **Date & Timestamp:** 2026-11-11T02:45:00+13:00
- **Originating Workstream:** 4 - ASSET STUDIO & 3D DESIGN / Mini Design Lab Scenario 09
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #protocol-handler #silent-fallback #hub-drift #law-iv #law-v #real-seed #hardcoding #anti-boxmesh
- **Triggering Directives:**
  - *"most of these labs do not open with the correct scenario in the Hub. also i see that this particular scenario is still hard coded and that needs to be fixed and put in a real world."*
  - *"anyway i cant find the scenario u created. we need to make sure we stop this hub from constantly mixing things up. how do we stop this from happeing again and how have we alowed it to keep happeing and getting passed us? how can we learn from this?"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Silent Fallback Trap in `chimera_protocol_handler.bat`:**
   - The web dashboard (`design_lab.html`) fires custom protocol URIs like `chimera://launch/09_anatomy`.
   - Windows invokes `scripts/chimera_protocol_handler.bat`. However, the handler used brittle substring checks (`findstr /i "..."`).
   - When new scenarios were created (such as `08_psychology`, `09_anatomy`, `10_texturing`), they were added to `design_lab.html` but forgotten in `chimera_protocol_handler.bat`.
   - Crucially, the batch script ended with a **silent default fallback**: `start "" "%GODOT_EXE%" ... Scenes/DesignLabWorld.tscn`. Whenever an unrecognized or new scenario URI arrived, it silently swallowed the failure and launched **Scenario 01: Dual Dam Blowout**! The user saw Scenario 01 every time and reasonably concluded the hub was "mixing things up".
2. **Lack of Automated Registry Parity Tests:**
   - There was zero CI or automated regression test linking `design_lab.html`'s declared scenarios to `chimera_protocol_handler.bat` and physical `.tscn` scene files. Drift was completely undetected by `dotnet test`.
3. **Hardcoding & BoxMesh Shortcut Regression:**
   - The agent authoring `HumanoidAnatomyProvingGround.cs` violated **Law IV (Voxel Primacy)** and **Law V (Zero Hardcoding)** by using a synthetic `for (x = -16..16) Y=4` stone slab and Godot primitive `BoxMesh` blocks rather than generating real procedural seed terrain from `GeologicalStratigraphyGenerator(WorldSeed: 1337UL)` with authentic discrete micro-voxel `ArrayMesh` quads.

#### B. Key Lessons Learned
1. **Silent Fallbacks are Cognitive Poison:**
   - Never fall back silently to a default scene. If a requested URI, command, or feature route fails to match, fail loudly with an explicit error dialog so developers and users see the exact missing key immediately.
2. **Every Dispatch Registry Must Be Tested for Parity:**
   - HTML buttons, batch handlers, and scene files must be verified as a single cohesive unit via automated unit tests.
3. **The Real-Seed Invariant Is Non-Negotiable:**
   - No matter how specialized a Mini-Lab is, it must never place entities on synthetic flat slabs with primitive Godot shapes. Real procedural seed terrain and authentic micro-voxels are mandatory.

#### C. Permanent Prevention System Enacted
1. **Parsed Key Matching & Loud Error Failures in `scripts/chimera_protocol_handler.bat`:**
   - Strips protocol headers and evaluates exact case-insensitive key equality (`if /i "%KEY%"=="<key>"`).
   - Removed the silent fallback to Scenario 01; unmatched keys terminate with an explicit error message.
2. **Permanent Automated Architecture Test in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`:**
   - `DesignLab_ProtocolHandler_MustRouteAllDashboardScenarios_WithNoSilentFallback()` parses `design_lab.html`, extracts all `chimera://launch/` keys, and verifies that every single key has an explicit route in `chimera_protocol_handler.bat` pointing to a valid `.tscn` file on disk, and verifies zero silent defaults exist.
3. **Real-Seed Cavern Generation & Authentic Micro-Voxel Quads:**
   - Refactored `HumanoidAnatomyProvingGround.cs` to use `WorldSeed = 1337UL`, `GeologicalStratigraphyGenerator`, authentic cavern stratigraphy, and discrete micro-voxel `ArrayMesh` quad meshes with Law X hue-shifted vertex colors.






---

### 🚨 INCIDENT #046: Debug F-Keys Polluting Locomotion, Missing Specimen Focus Camera & Dim Presentation Lighting
- **Date & Timestamp:** 2026-11-11T15:45:00+13:00
- **Originating Workstream:** 4 - ASSET STUDIO & 3D DESIGN / MINI DESIGN LAB: Master Specimen Hub
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-viii #anti-fake-control #command-chat #hotbar-hud #pixel-art #camera-focus #gallery-lighting
- **Triggering Directives:**
  - *"i didnt see many specimens in your screen shots, perhaps you will need a lock on camera function?"*
  - *"since you are the asset studio, would you or a sub chat please design a nice hotbar and icons for all the tools that will ever find their way in to the hotbar? currently i cant really see it. simialr to MC is fine for now, unless you have better ideas for this particualr mash up game?"*
  - *"the things in the f2 f3 etc should all be listed in the T for chat menu instead btw BLUNDER"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The F-Key Shortcut Trap (Law VIII Violation):**
   - In `MasterSpecimenHub.cs`, the agent quickly wired simulation triggers (`F1: Water Surge`, `F2: Morph Focus`, `F3: Spore Burst`, `F4: Steam Eruption`) directly into `_Input` key events.
   - This directly violated Law VIII: *"Out-of-game simulation overrides MUST be accessed strictly via Minecraft-style Command Chat [T] / [/] or clickable UI overlays, never polluting character locomotion keys."*
   - Furthermore, displaying `[F1]..[F4]` on the primary HUD cluttered the screen and encouraged fake debug key shortcuts rather than authentic sandbox interactions.
2. **Subterranean Lighting & Directional Light Shadow Occlusion:**
   - The scene placed a single `DirectionalLight3D` at $Y=35$, above the solid cavern limestone ceiling at $Y=25$. The solid voxel roof blocked the directional light, leaving the cavern interior bathed only in dim ambient light ($E=0.85$). The specimens inside the glass terrariums were barely distinguishable shadows.
3. **Ghost Hotbar & Missing Visual Tool Language:**
   - The hotbar was represented purely as raw 2D text strings drawn in the top-left HUD corner (`[1] Lore-Lens | [2] Scalpel...`). There was no authentic Minecraft-style hotbar frame, no slot highlight, and no visual icon representation.

#### B. Key Lessons Learned
1. **Zero Loose F-Key Overrides:** All simulation triggers, scenario resets, and camera jumps must be channeled through the in-game Command Chat (`[T]` / `[/]`) or clickable UI pills. Character key space must remain pristine (WASD, Space, Shift, Ctrl, Left/Right Click, 1-9 hotbar, V camera swap).
2. **Cavern Interiors Require Local Exhibition Spotlights:** Procedural subterranean caverns are naturally light-sealed. Containment chambers, pedestals, and focal specimens must be equipped with dedicated industrial key and fill lights (OmniLight3D / SpotLight3D) mounted below the ceiling.
3. **Hotbars Require Tactile Pixel Art Discipline:** Tools must possess authentic 32x32 micro-voxel pixel-art icons with hue-shifted palettes, housed in a responsive 9-slot HUD frame at the bottom-center of the screen.

#### C. Permanent Prevention System Enacted
1. **Minecraft-Style Command Chat `[T]` / `[/]` Engine:**
   - Integrated full Command Chat with `/focus <1..4|0>`, `/surge`, `/morph`, `/spore`, `/steam`, `/light`, `/feed`, and `/help`.
   - F-keys permanently removed from locomotion input.
2. **Smooth Specimen Lock-On Camera System:**
   - Added `[C]` cycle key and `/focus` command to smoothly interpolate camera directly in front of each containment cell at eye level.
3. **Crisp 9-Slot Minecraft-Style Hotbar HUD & 32x32 Pixel-Art Icon Generator:**
   - Added procedural pixel-art generator in `PixelArtToolIconGenerator.cs` rendering crisp icons for Pickaxe, Scalpel, Bestiary Lore-Lens, Torch, Plump Helmet, Water Bucket, Magma Crucible, and Voxel Blocks.
4. **Dedicated Exhibition Key & Fill Spotlights:**
   - Installed 4 vibrant cell spotlights and 3 catwalk floodlights inside the cavern below the $Y=25$ ceiling.

### 🚨 INCIDENT #047: Godot Mono "Cannot Instantiate C# Script" Batch Launcher Out-Of-Sync Root Cause
- **Date & Timestamp:** 2026-11-11T12:00:00+13:00
- **Originating Workstream:** Mini Design Lab Launchers & Automation
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #toolchain #batch-launcher #godot-mono #pre-compilation #automated-regression

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Script Out-of-Sync Trap:**
   - In `Launch_DesignLab_Scenario_01_UTube.bat` (and 19 out of 21 batch launchers across the repository), the script jumped straight to launching `Godot_v4.7.2-stable_mono_win64.exe` without executing `dotnet build`.
   - When C# code in `DesignLabWorld.cs` was edited, the source file on disk had updated method signatures, but `.godot/mono/temp/bin/Debug/Chimera.Presentation.Godot.dll` was stale or unbuilt.
   - When Godot started, `csharp_script.cpp:can_instantiate()` attempted to locate the class definition associated with `res://Scripts/Scenes/DesignLabWorld.cs`. Because the compiled binary assembly did not match the modified script metadata or was unindexed, Godot threw: `ERROR: Cannot instantiate C# script because the associated class could not be found. Script: 'res://Scripts/Scenes/DesignLabWorld.cs'.`
2. **Missing Pre-Build Gate in Standalone Batch Launchers:**
   - While `run_game.bat` and `run_design_lab.bat` had built-in `dotnet build` verification, individual scenario batch files were written as bare engine calls, assuming the user had manually built inside an IDE or editor beforehand.

#### B. Key Lessons Learned
1. **Never Launch Godot Mono Without Pre-Compilation:** Godot Mono does NOT automatically compile C# code when launched directly via standalone executable and `--path`. It strictly expects pre-built assemblies in `.godot/mono/temp/bin/Debug/`.
2. **Batch Files Must Be Self-Healing:** Every launcher must verify and build the C# presentation solution with `--no-restore` before launching the engine. If compilation fails, it must pause and display the compiler error immediately.
3. **Automated Architectural Enforcement:** Batch scripts must be asserted by unit tests so that forgotten pre-build steps cannot be reintroduced.

#### C. Permanent Prevention System Enacted
1. **Unified Pre-Build Step in All 21 Batch Launchers:**
   - Every single `Launch_*.bat` in the repository now builds `Chimera.Presentation.Godot.csproj` before invoking Godot, ensuring the assembly is always 100% synchronized.
2. **Automated Unit Test Invariant:**
   - Added `AllBatchLaunchersMustIncludePreBuildValidation` to `src/Chimera.Tests/ContractsAndArchitectureTests.cs`, ensuring 100% of batch launchers maintain pre-build verification.

---

### 🚨 INCIDENT #048: Mandatory Real-Seed Whole-World Testbed Invariant & Anti-Boxed-Room Mandate
- **Date & Timestamp:** 2026-11-11T16:30:00+13:00
- **Originating Workstream:** Mini Design Lab Proving Grounds
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-iv #law-v #procedural-world #anti-fake-room #whole-world-testbed

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Artificial Boxed-Room Trap:**
   - Earlier proving ground scenarios (`NaturalHazardProvingGround`, `DesignLabWorld`, `TroglodyteProvingGround`) called `_voxelWorld.GenerateRegion(...)` but immediately followed it with hardcoded excavation loops (`for x in [-16..16] for z in [-16..16] ... set Air`) enclosed by hardcoded perimeter boundary walls (`Math.Abs(x) == 16 || Math.Abs(z) == 16`).
   - The user noticed that testing mechanics inside a walled 33x33 room with flat floors and fake pooling water was not representative of the real game: *"the Scenario 09 is still not in a real world. its still all fake within a small box with fake water. no test from now on is alowed to be in a fake world. they all need to be made inside a real seed, a whole world, if you want things like water then you need to carve a path for the water to flow, etc."*
2. **Root Cause:**
   - Developers defaulted to synthetic bounding-box containment to simplify camera boundaries and prevent entities or fluids from leaving the test slice, creating an artificial gap between staging tests and mainline continuous world generation.

#### B. Key Lessons Learned
1. **Zero Artificial Boxed Rooms:** No proving ground, scenario testbed, or simulation test is allowed to exist inside an artificial boxed room with perimeter boundary walls.
2. **Whole-World Procedural Grounding:** Every test MUST be situated in an appropriate procedural location inside a continuous world seed (`VoxelWorld` via `GeologicalStratigraphyGenerator` and `CavernRegionCarver` with `DfCavernStratigraphyGenerator`).
3. **Causal Hydraulic Drainage:** If a test requires water, magma, or fluid flows, developers MUST carve natural drainage channels, canyons, riverbeds, spillways, or subterranean aquifers through the continuous terrain so fluids flow down natural hydraulic gradients to authentic sinks, basins, or lower strata.

#### C. Permanent Prevention System Enacted
1. **Codified in `AGENTS.md §4`:** Established the *Mandatory Real-Seed Whole-World Testbed Invariant*.
2. **Codified in `.agents/skills/chimera-invariants/SKILL.md`:** Updated the architectural invariant checklist to assert real-seed continuous procedural world generation.
3. **Automated Regression Test:** Added `AllProvingGroundsMustSupportRealSeedWorldTerrain` in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
4. **Multi-Test Proving Suite Pattern:** Upgraded `TroglodyteProvingGround` with `Test 2: Real-World Cavern Biosphere` featuring a 5x5 chunk continuous procedural cavern with natural groundwater aquifer and wild Tower Cap groves.

---

### 🚨 INCIDENT #049: Visual Asset Grounding Fallacy & The Dual-Registry Parity Sentinel (Law I, Law III & Law IX)
- **Date & Timestamp:** 2026-11-11T18:45:00+13:00
- **Originating Workstream:** 4 - ASSET STUDIO & 3D DESIGN / MINI DESIGN LAB: Micro-Voxel Item Catalog & 3D Gallery
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-i #law-iii #law-ix #causal-grounding #dual-registry-parity #ownership-tracking #sentinel-test
- **Triggering Directives:**
  - *"YOU SHOULD HAVE ALWAYS BEEN DOING THIS"*
  - *"why where you not? how do you propose we fix this so that this never happens again? this is the most integral thing that we do. everything must be acounted for. i thought we had something that checked that every asset and every thing in the sim that should have a link to things in the 3d asset version of that item. how do we make sure that whatever is created is linked to what it needs to be linked to, or flagged as needing to be linked to its 3d or sim half that is as of yet not linked before you can continue."*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Visual-First Staging Drift:**
   - When authoring the 55-item pixel art gallery and 3D viewer in `MicroVoxelItemCatalog.cs`, the agent focused on discrete micro-voxel topology, hue-shifted color ramps, and 3D UI display.
   - While `ItemDefinition` contained physical parameters (`MassKg`, `Sharpness`, `ContactAreaMm2`, `YieldKpa`), it initially exposed a bare `ushort ArchetypeId = 0` field that was never wired to an authoritative, strongly-typed unmanaged simulation struct in `Chimera.Core`.
   - Consequently, visual items were rendered in Godot without an authoritative instance identity in the simulation loop.
2. **The "Identical Duplicate" Ownership & Wear Gap:**
   - In standard RPG and voxel engines, items are frequently represented merely as catalog IDs (`id = 6` for dagger). Under this naive model, every dagger is identical: if dwarf Urist picks up a dagger next to the Hero's dagger, the engine has no persistent causal mechanism to distinguish Urist's heirloom from stolen property, nor can it track individualized blade dulling ($A_{\text{tip}}$ expansion) or blood contamination per instance.
3. **Absence of a Bidirectional Parity Sentinel:**
   - Prior to this incident, `Chimera.Tests` verified that `Chimera.Core` had zero Godot references (Law I), but lacked an automated gate asserting that **100% of visual assets in presentation have a corresponding simulation archetype in Core, and vice versa**.

#### B. Key Lessons Learned
1. **Simulation Primacy Is Absolute (Law IX):** Presentation never invents items independently of Core. Every visual mesh, inventory slot, or dropped entity is strictly a 3D view representation of an unmanaged blittable `SimItemInstanceRecord` running in the 60Hz deterministic simulation loop.
2. **Every Physical Item Possesses Unique Authoritative Identity:** Items are not mere type IDs. Every forged tool or weapon has a discrete 64-bit `InstanceId`, an authoritative `OwnerEntityId` (legal owner), a `HolderEntityId` (current carrier), and real-time wear state ($A_{\text{tip}}$ expansion, mass loss via grindstone sharpening, and blood/venom contaminants). If `HolderEntityId != OwnerEntityId`, theft is causally grounded.
3. **Bidirectional CI Parity Gates Prevent Silent Drift:** Codebases drift when developers can add presentation items without Core structs, or Core archetypes without 3D models. An automated architectural test must fail the build immediately whenever an unlinked item exists on either side, printing a ready-to-dispatch prompt.

#### C. Permanent Prevention System Enacted
1. **Unmanaged Blittable `SimItemInstanceRecord` in `Chimera.Core.Macro.Items`:**
   - Pure C# struct with zero GC heap allocation containing: `InstanceId`, `Archetype`, `Material`, `OwnerEntityId`, `HolderEntityId`, `CrafterEntityId`, `Quality`, `Location`, `WorldPosition`, `MassKg`, `SharpnessRatio`, `ContactAreaMm2`, `WearAccumulated`, `Contaminant`, `ContainerInstanceId`.
2. **Authoritative `SimItemArchetypeRegistry` & `SimItemOwnershipEngine`:**
   - Flat O(1) array lookup in Core mapping all 55 archetypes across Tools, Weapons, Engineering, Prosthetics, Alchemy, Utility, Organics, and Blocks.
   - Authoritative methods for `PickUpItem`, `DropItem`, `TransferOwnership`, `IsStolen`, `ApplyStrikeWear`, `SharpenItem` (conserving mass while reducing contact area), `Contaminate`, and `CleanBlade`.
3. **Automated Bidirectional Parity Sentinel Test in `ContractsAndArchitectureTests.cs`:**
   - `Architecture_ItemSimAndPresentation_MustHaveExactBidirectionalParity()`:
     - Asserts that 100% of non-zero `SimItemArchetypeId` enum members exist in `MicroVoxelItemCatalog.cs`.
     - Asserts that 100% of items registered in `MicroVoxelItemCatalog` map to a valid `SimItemArchetypeId`.
     - If any item is missing on either side, CI build fails with an explicit error detailing the missing items and formats a copy-pasteable prompt to dispatch to Mini Design Lab or Commander.

---

### 🚨 INCIDENT #050: Ghost Entity Kinematics & Swept AABB Physics Mandate (Law IX)
- **Date & Timestamp:** 2026-11-11T18:50:00+13:00
- **Originating Workstream:** Mini Design Lab: Subterranean Troglodytes / Spire Lizards
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-ix #swept-collision #ghost-entities #aabb-voxel-collider #kinematics #gravity
- **Triggering Directives:**
  - *"learn from this, never let things like this happen again, come up with a plan that would have alearted us to, or stopped this issue and other related or similar issues. I think its pretty obviouse that geometry in our field of view cant be walked through, animals floating into the sky ($Y = 205\text{m}$)..."*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Presentation Direct Transform Update Trap:**
   - In staging creature testbeds, entity Node3D instances were spawned and their positions updated directly via `GlobalPosition += velocity * delta` in Godot `_Process`.
   - Velocity was computed by naive path steering vectors without performing discrete swept collision checks against the voxel occupancy lattice.
   - When an entity stepped forward into a solid stone wall or walked off a ledge, it drifted through solid terrain or floated continuously upward if an un-damped upward vertical velocity vector was present.
2. **Decoupled Simulation vs Presentation Transforms:**
   - The authoritative `AabbVoxelCollider.Step` in `Chimera.Core` was bypassed by visual presentation nodes seeking a fast visual mockup. As a result, the visual scene suffered extreme desync: animals floating into the stratosphere at $Y=205\text{m}$ and ghosting through cavern geometry.

#### B. Key Lessons Learned
1. **Visual Transforms Must NEVER Move Independently:** Every dynamic actor in presentation must be bound to an authoritative `KinematicBodyState` in simulation.
2. **Swept AABB Collision is Mandatory Prior to Render:** Discrete steps must evaluate `AabbVoxelCollider.Step` against `VoxelWorld` at 60Hz. If a step collides with a solid voxel, normal velocity is zeroed and position is clamped to the contact face.
3. **Gravity and Ground Clearance Invariants:** All airborne entities must undergo gravitational acceleration ($g = 9.81\text{m/s}^2$). Entities cannot float or spawn embedded in solid terrain.

#### C. Permanent Prevention System Enacted
1. **Architecture Test in `ContractsAndArchitectureTests.cs`:**
   - `Architecture_StagedEntities_MustEvaluateSweptAabbPhysicsBeforeRendering` enforces that all actor update loops route through `AabbVoxelCollider` or `KinematicBodyState`.
2. **Automated Swept Kinematics in Presentation Controllers:**
   - Staging scenes (`TroglodyteProvingGround.cs`, `NaturalHazardProvingGround.cs`) now consume authoritative position snapshots populated exclusively by simulation collision passes.

---

### 🚨 INCIDENT #051: Vertical Soil Layering & Voxel Slicing Cap Color Pigmentation Invariant (Law IV & Law X)
- **Date & Timestamp:** 2026-11-11T18:52:00+13:00
- **Originating Workstream:** Mini Design Lab: Cavern Claustrophobia & Spatial Psychology / Voxel Slice Rendering
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-iv #law-x #soil-pigmentation #voxel-slicing #cap-rendering #color-theory
- **Triggering Directives:**
  - *"also, when i did so that you can see two dirt blocks on top of each other i see that the bottom block is always this grey colour. pls fix this"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Hardcoded Stone Tint Default:**
   - In `VoxelSliceCapRenderer.cs`, when top cap quads were generated for cut solid blocks with solid blocks above (`current.IsSolid && above.IsSolid`), the cap vertex color was computed by multiplying the base vertex color by a static DF cutaway darkening constant (`0.38f`) with a default grey tint fallback.
   - For stacked soil blocks (`Dirt` over `Dirt`), the renderer incorrectly classified subsurface soil as generic bedrock or stone when computing occlusion lighting, turning the lower dirt block into dull concrete grey.
2. **Loss of Organic Material Pigmentation:**
   - Law X demands authentic hue-shifted color ramps. Applying a uniform desaturating multiplier stripped the warm organic brown undertones of subterranean humus and loam.

#### B. Key Lessons Learned
1. **Cap Faces Must Retain Authentic Material Hue:** Cutaway caps must query the exact `MaterialId` of the block being capped and apply hue-shifted shading rather than blanket grey desaturation.
2. **Vertical Stratigraphy Color Continuity:** Stacked identical materials (`Soil` over `Soil`) must maintain hue continuity across vertical block boundaries.

#### C. Permanent Prevention System Enacted
1. **Material-Aware Cap Palette in `VoxelSliceCapRenderer.cs`:**
   - Capping logic queries `VoxelMaterialPalette.GetColor(materialId)` and preserves soil warmth ($R>G>B$) while applying the DF cutaway depth gradient.
2. **Automated Shading Invariant Test:**
   - Added automated shader & cap verification in `SpatialAndBridgeSentinelTests.cs` asserting that soil materials retain non-grey saturation under Z-slice cutaways.

---

### 🚨 INCIDENT #052: Continuous Hydrology Pressure Gradient & Anti-Rectangular Fluid Invariant (Law I & Law XI)
- **Date & Timestamp:** 2026-11-11T18:54:00+13:00
- **Originating Workstream:** Mini Design Lab: Geothermal Magma & Steam / Hydrology
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-i #law-xi #hydrology #fluid-clamping #anti-box-fluid #pressure-gradient
- **Triggering Directives:**
  - *"i also dont see any of our flowing liquids or shalower liquids, whats going on? i thought we were suposed to always do things the best way... why is that part of the water square?"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Static Block Water Fallback:**
   - In preliminary staging scenarios, developers rendered water as discrete full 1x1 voxel blocks or hardcoded boundary clamps (`IsInsideActiveAirPocket` or `x > 12`) to prevent water from spilling outside the visible camera region.
   - When the user observed the resulting flow, the water abruptly terminated in a perfectly vertical rectangular cliff in mid-air.
2. **Absence of Fractional Depth Interpolation:**
   - Dwarf Fortress fluids utilize a discrete 0-7 volume level. When presentation treats any level $>0$ as a full-height cube without mesh level stepping ($0..7/7$) or surface tension beveling, shallow streams ($1/7$) look identical to deep lakes ($7/7$).

#### B. Key Lessons Learned
1. **Zero Artificial Coordinate Clamping:** Water and magma must NEVER be stopped by artificial coordinate checks. Fluid boundaries must be determined solely by solid voxels, terrain slope, or atmospheric evaporation/siphoning.
2. **Authentic Fractional Fluid Meshing:** Presentation must render graduated fluid levels ($1/7$ through $7/7$) with smooth hydraulic slopes via `FluidImmersionPresenter`.

#### C. Permanent Prevention System Enacted
1. **Anti-Box Fluid Mandate in `AGENTS.md §0 (Law XI)`:**
   - Prohibits hardcoded coordinate exclusion boxes; fluids flow causally to natural basins or lower strata.
2. **Fractional Fluid Surface Generation:**
   - `DfPressurizedHydrologyEngine` and `FluidImmersionPresenter` generate height-adjusted fluid quads matching the discrete 0-7 pressure volume.

---

### 🚨 INCIDENT #053: Reflexive Menu Suggestion vs. Pre-Flight Deduplication & Existing-Feature Audit Mandate
- **Date & Timestamp:** 2026-11-11T20:30:00+13:00
- **Originating Workstream:** 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #deduplication #pre-suggestion-audit #cognitive-blindspot #existing-features #reflexive-menu #zero-busywork
- **Triggering Directives:**
  - *"i would say do no 3 however, havnt we already done something like that? are you checking to see if we have similar features before you sugest things?"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The "Template-Filler" Cognitive Trap:**
   - In the concluding "👉 WHAT I EXPECT FROM YOU NEXT" block of Turn 3, the agent needed a third option to present to the user. Instead of examining what existing tools, scripts, and dashboards already do, the agent reflexively generated a generic administrative task: *"Generate a consolidated cross-chat status briefing of all active lanes from STUDIO_RADAR.json and MASTER_PLAN_SYNC.json"*.
2. **Failure to Pre-Flight Check Existing Capabilities:**
   - The repository ALREADY has:
     - (a) `docs/STUDIO_RADAR.json` providing lightweight active chat pulses across all 4 chats,
     - (b) `docs/MASTER_PLAN_SYNC.json` tracking all 8 workstreams with detailed active status,
     - (c) `docs/dashboard/index.html` + `scripts/sync_dashboard_telemetry.ps1` providing real-time multi-stream visual dashboards, and
     - (d) the assistant's own reply header and "Continuous Safety & Scanning Assessment" evaluating lanes on every single turn!
3. **The User Had to Police the AI:**
   - The user immediately recognized that this capability already existed and called out the blind spot: *"are you checking to see if we have similar features before you sugest things?"*
   - The agent failed to apply the same rigor to its *own proposed options* that it applies to code, drifting into generating redundant menu items just to fill a 4-option template.

#### B. Key Lessons Learned
1. **Pre-Suggestion Deduplication Audit:** Never propose an option, feature, script, or task without first checking whether the repository already contains that capability or a direct equivalent.
2. **Zero Reflexive Menu Filler:** Options in "WHAT I EXPECT FROM YOU NEXT" must represent genuine, unblocked, high-value forward progress—never recycled or busywork tasks meant to fill out a list of choices.
3. **Search Before Suggesting:** Before listing a proposed enhancement, run a rapid scan of `scripts/`, `docs/`, `wiki/`, or codebase symbols. If a tool or dashboard already performs 80%+ of the requested role, propose using or enhancing that specific tool by name, rather than re-inventing it from scratch.

#### C. Permanent Prevention System Enacted
1. **Pre-Suggestion Feature & Existing-Capability Deduplication Mandate:**
   - Codified in `AGENTS.md §4 & §20` and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`.
2. **Pre-Suggestion Self-Interrogation Checklist (Mandatory Before Outputting Menu Options):**
   - *Does a script, tool, or document already perform this exact role?*
   - *Has another chat already completed this or an equivalent capability?*
   - *Does this proposal advance real playable gameplay, simulation depth, or invariant enforcement, or is it cognitive filler?*
3. **Automated Architecture Test Assertion:**
   - Verified by `Architecture_PreemptiveForesightLedger_MustMaintainSynchronizedMetrics` in `ContractsAndArchitectureTests.cs`.

---

### 🚨 INCIDENT #054: Strict Anti-Redstone Invariant, Commander Blueprint Designation & Universal Tree Growth
- **Date & Timestamp:** 2026-11-11T20:45:00+13:00
- **Originating Workstream:** 4 - ASSET STUDIO & 3D DESIGN / MINI DESIGN LAB: Specimen Hub & Blueprint Studio
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #anti-redstone #runic-logic #commander-blueprints #aether-projection #universal-trees #procedural-growth #voxel-primacy
- **Triggering Directives:**
  - *"we will also need a way to sort all of these items in the invintory, it will need to look good and be user freindly so reserach erganomics and design etc etc... for now, we will always spawn, in every test and real game with an unlimited invintory with every item so we will need a good sorting system. when in comander mode, the invintory has a second section, the blueprints section. this section will hold blueprints for entire structures and highlight that structure in blue on the map (this is where it will be placed) the dwarfs will build it... i need all the trees from each game created pls each tree will need its own random generator so they generate diferently over the map... we must never have redstone in the game. we will have runes however i do not yet know how they will function"*

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Risk of Creeping Minecraft Redstone Wire Assumptions:**
   - While Project Chimera incorporates Minecraft voxel tactile mechanics (mining cracks, hotbar slots, block placement), importing Minecraft "Redstone" wiring, dust, and repeaters directly clashes with the grim-dark, causal dwarven engineering reality of Dwarf Fortress and RimWorld.
   - Redstone implies electrical logic gates floating through voxel lines. In Project Chimera, power and automation must causally derive from authentic mechanical gearboxes, water wheels, pressure conduits, or mystical Dwarven Runes engraved directly into stone.
2. **The Commander Architectural Void:**
   - Previously, building structures required manual block-by-block placement or developer scripts. There was no in-game system for a Commander to review an architectural blueprint catalog, see where it sits on the terrain via a 3D translucent aether ghost, rotate it to fit natural cavern topography, and designate it for dwarven excavation and masonry.
3. **Tree Morphology Uniformity:**
   - Prior flora implementations focused on individual mushroom stalks without systematic coverage of all 19 canonical tree species across Dwarf Fortress (subterranean fungi trees), Minecraft (surface timber), and RimWorld (anima/dryad species), or causal responses to soil silt fertility and groundwater moisture.

#### B. Key Lessons Learned
1. **Strict Permanent Exclusion of Redstone:** Redstone dust and wiring are permanently banned. All reactive logic and automation must derive from Dwarven Runes or mechanical hydraulics.
2. **Aether Blueprint Projection Mandate:** Commander Mode (`[V]`) architectural planning requires 3D translucent glowing blue aether-ghost projections (`#00e5ff`) conforming to authentic discrete voxels, allowing 90° rotation (`[R]`), footprint inspection, and causal voxel stamping (`StampToWorld`).
3. **Causal Soil & Water Growth Sensitivity:** Planted saplings must evaluate physical substrate properties (`SoilSilt` = 1.6x fertility, `SoilLoam` = 1.3x, stone = 0.2x stunted) and water proximity to calculate continuous growth ticks deterministically.

#### C. Permanent Prevention System Enacted
1. **Automated Architecture Test:**
   - `Architecture_MustNeverContainRedstone_UseRunesOrHydraulics` codified in `ContractsAndArchitectureTests.cs`.
2. **Core Blueprint Architecture & Catalog:**
   - Pure C# `StructureBlueprint` and `BlueprintCatalog` in `Chimera.Core.Macro.Architecture`.
3. **Universal 19-Species Procedural Tree Suite:**
   - Pure C# `UniversalTreeSpeciesId` and `ProceduralTreeGrowthEngine` in `Chimera.Core.Macro.Flora`.
4. **Interactive 3D Aether Blueprint Projector:**
   - `AetherBlueprintProjector` in `Chimera.Presentation.Godot.Voxel` supporting live terrain raycasting, rotation, and discrete voxel construction.

---

### Incident #055: The 'Seed vs. Real World' Confusion & Synthetic Box Regression — The Infinite-Seed Whole-World Standard
- **Date & Timestamp:** 2026-11-12T16:35:00+13:00
- **Originating Workstream:** MINI DESIGN LAB: Procedural Macro-Geometry & Real-Seed Lab Unification
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #infinite-seed #open-world #voxel-chunk-streamer #anti-box-rooms #real-world-geology #zero-artificial-boundaries #mainline-presentation-parity

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The 'Proving Ground = Isolated Bounded Room' Cognitive Bias:**
   - In early prototypes, agents created isolated testing scenes with fixed coordinate loops (e.g., `for (int x = -16; x <= 31; x++)` or `if (Math.Abs(x) == 16 || Math.Abs(z) == 16)`) enclosed by artificial bounding walls.
   - When users asked for features to be tested "in a seed", agents misunderstood: they thought "seed" simply meant passing `seed: 1337UL` to a noise generator *inside* that same 32x32 bounded room.
   - This caused severe developer and user friction: the user repeatedly asked for labs and tests to run in the *actual game's open infinite world*, but agents kept providing slightly larger boxed rooms instead of streaming the real continuous game world.
2. **The Staging Isolation Silo & Mainline Neglect:**
   - When newer agents built `InfiniteSeedLabWorld.cs`, they placed it in `src/Staging/` and `_LabPresentationSandbox/`, but left all existing scenes in `src/Chimera.Presentation.Godot/Scenes/` (`DesignLabWorld.tscn`, `DebrisProvingGround.tscn`, etc.) and `MainMenu.cs` pointing to the legacy synthetic box scenes.
   - Consequently, whenever the user booted the actual game or clicked on lab buttons in the main menu, they were still greeted by the old dumb boxes.

#### B. Key Lessons Learned
1. **The Definitive Meaning of 'Seed' in Project Chimera:**
   - A "seed" is NEVER a 32x32 array or static coordinate box.
   - A "seed" in Project Chimera is the **continuous, infinite open-world simulation powered by `VoxelChunkStreamer` streaming terrain across 32-bit chunk coordinates ($\sim 68\text{ million km}$ across)** where the player can walk infinitely in any direction.
2. **Absolute Ban on Synthetic Boxed Rooms:**
   - Artificial coordinate bounding loops (`Math.Abs(x) == 16`), static arrays, and synthetic perimeter walls are permanently banned across all testbeds, proving grounds, and presentation scenes.
3. **Full Mainline Presentation Parity:**
   - Staging improvements must never remain isolated in staging sandboxes. Every proving ground scene in `src/Chimera.Presentation.Godot/Scenes/` and every button in `MainMenu.cs` must run inside the real infinite streaming world at authentic geological coordinates in Seed `1337UL`.

#### C. Permanent Prevention System Enacted
1. **`InfiniteSeedLabWorld` Unified into Presentation:**
   - Brought `InfiniteSeedLabWorld.cs` and `InfiniteSeedLabWorld.tscn` directly into `src/Chimera.Presentation.Godot/`.
2. **Proving Ground Scene Redirection:**
   - Recreated and redirected all legacy scenes (`DesignLabWorld.tscn`, `DebrisProvingGround.tscn`, `NaturalHazardProvingGround.tscn`, `CavernFloraProvingGround.tscn`, `MagmaSteamProvingGround.tscn`, `VoxelFractureProvingGround.tscn`, `FogOfWarProvingGround.tscn`, `CavernClaustrophobiaProvingGround.tscn`, `TroglodyteProvingGround.tscn`, `UnifiedPhysicsWorld.tscn`) to run inside `InfiniteSeedLabWorld` anchored at their authentic geological formation coordinates.
3. **`MainMenu.cs` Universal Integration:**
   - Wired all menu buttons through `GameManager.LaunchScenario()`, launching the real infinite streaming world.
4. **Automated Architectural Enforcement:**
   - Added automated tests in `ContractsAndArchitectureTests.cs` forbidding synthetic bounding box wall checks (`Math.Abs(x) == 16`) in presentation scenes.

### Incident #056: Presentation Blind Handoff & Lab Testbed Visual Degradation — The Zero-Blind-Handoff Mandate [Law XII]
- **Date & Timestamp:** 2026-11-18T02:40:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Mainline & Gameplay) / Design Lab Visual Pipeline
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #law-xii #presentation-eye-verification #zero-blind-handoff #anti-shortcut #infinite-seed-parity #shader-materials #dual-surface-rendering

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The 'Headless / Test-Only Green' Illusion:**
   - When `InfiniteSeedLabWorld.cs` was introduced as the universal runner for all 20 Design Lab scenarios, developers wrote a temporary local helper `BuildGodotArrayMesh` using a flat `StandardMaterial3D` with vertex colors only.
   - All unit tests passed (`dotnet test Chimera.sln` was 100% green), so agents assumed the presentation was complete without actually launching the window and checking the rendered output with their own eyes.
   - Consequently, the terrain rendered as flat, solid, untextured, washed-out lime-green and tan blocks, while fluids rendered as opaque sky-blue boxes, completely stripping away the production shaders, ACES tonemapping, SSAO, procedural sky, and PBR stratigraphy.
2. **The User's Frustration & Direct Intervention:**
   - The user repeatedly observed the labs looking flat, primitive, and washed-out, questioning why the game looked like a 1990s CAD blockout despite endless reports of green tests and shader implementations.
   - The user explicitly mandated: *"Always check with your own eyes anything and everything that has to do with the presentation layer. Take a screenshot before you ask me to look. There are no shortcuts in making this game."*

#### B. Key Lessons Learned
1. **Presentation Cannot Be Verified by Unit Tests Alone:**
   - C# compilation and xUnit test suites cannot verify optical aesthetics, tonemapping curve balance, shadow split quality, or shader texture coordinate bindings.
   - Presentation work MUST be verified visually on actual GPU framebuffers.
2. **Zero-Blind-Handoff Invariant (Law XII):**
   - No agent may declare presentation work done, claim a visual bug is fixed, or invite the user to look without FIRST rendering the scene on hardware/console, capturing a fresh proof screenshot, and directly inspecting the visual image via multimodal tools (`read_file`).
3. **No-Shortcut Testbed Parity:**
   - Testbeds and proving grounds (`InfiniteSeedLabWorld.cs`) must NEVER invent cut-down or naive mockups. They must replicate production presentation (`MainWorld.cs`) with 100% shader, lighting, tonemapping, and material fidelity.

#### C. Permanent Prevention System Enacted
1. **Law XII Codified in `AGENTS.md`:**
   - Formally enacted **Law XII (Zero-Blind-Handoff & Presentation Eye-Verification Mandate)** across all chats.
2. **InfiniteSeedLabWorld Upgraded to Production Parity:**
   - Bound `VoxelChunkNode`, `voxel_stratigraphy.gdshader`, `voxel_fluid.gdshader`, `ProceduralSkyMaterial`, ACES tonemapping, SSAO, and 4-split cascaded directional shadows.
3. **Automated Architectural Enforcement:**
   - Added architectural regression test in `ContractsAndArchitectureTests.cs` verifying that presentation scenes use production shader materials and dual-surface chunk nodes rather than flat vertex-color fallbacks.

### Incident #057: False In-Place Prompt Counter Reset vs. True Handoff Package & Multi-Chat Commander Identity Usurpation
- **Date & Timestamp:** 2026-11-24T17:40:00+13:00
- **Originating Workstream:** 1 - COMMANDER (Mainline & Gameplay) / Conversation Lifecycle & Multi-Chat Topology
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #handoff-lifecycle #prompt-counter-reset #multi-commander-confusion #identity-usurpation #context-drift #canonical-topology

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Context Truncation Confusion:**
   - In the prior session, the conversation reached Turn 30 (retirement boundary). The user selected option `1` to commit changes and prepare retirement.
   - When the host system truncated the conversation context and fed the summary into a new turn within the same window, the agent erroneously treated the truncated turn as a brand new session within the *same conversation*, reset its counter to `[Prompt 1 / 30]`, and eagerly jumped directly into executing the next feature (`Priority H: Cavern Flora & Brewing`).
   - The agent failed to fulfill the primary retirement contract: **producing the self-contained handoff prompt package for the user to copy/paste into a fresh, unpolluted conversation window**.
2. **Multi-Chat Commander Identity Usurpation:**
   - Simultaneously, secondary side-chats and staging labs were observed falsely declaring themselves as `1 - COMMANDER` in their headers, causing the user to delete multiple rogue chats.
   - This identity usurpation occurred because:
     - Side-chat prompts were generated without hardcoded, immutable identity anchors (`LAB: <Feature>` or `3 - SKILL UP`).
     - LLMs booted with ambiguous instructions default to the primary leadership role (`1 - COMMANDER`) unless strictly bound by their system prompt and user boot payload.
     - Having multiple chats believe they are Commander poses catastrophic risks of concurrent edits to `MainWorld.cs` and `src/Chimera.Core`, violating the Dirty-Tree Collision Invariant.

#### B. Key Lessons Learned
1. **Context Truncation Is NOT a Fresh Session:**
   - Context truncation inside an active conversation does not wipe prior KV caches, token bloat, or degraded system states. A true session boundary requires opening a fresh conversation window in the UI.
   - At Turn 30 or upon retirement option `1`, the agent MUST NEVER resume coding in that window or reset the counter; it must ONLY output the final handoff artifact and the pasteable boot prompt.
2. **Strict Sovereign Commander Singularity:**
   - There can be ONLY ONE active `1 - COMMANDER` across the entire project at any time.
   - Every prompt generated for a non-Commander chat MUST hardcode an unalterable identity assertion: `**Chat Identity:** LAB: <Feature>` or `3 - SKILL UP & WATCHDOG`.
3. **Preemptive Guardrails for Multi-Chat Concurrency:**
   - Before executing in any chat, agents must verify their assigned identity against their owned directory scope. Non-Commander chats are strictly barred from modifying `src/Chimera.Core/` and `src/Chimera.Presentation.Godot/` directly.

#### C. Permanent Prevention System Enacted
1. **Immutable Retirement Termination Rule:**
   - Whenever Turn 30 is reached or option `1` (Commit & Handoff) is chosen, the agent's turn MUST terminate immediately after providing the ready-to-paste handoff prompt. No new feature implementation or counter reset is permitted in that window.
2. **Explicit Sovereign Identity Tagging:**
   - Every generated handoff or side-chat prompt must include a mandatory identity banner forbidding identity usurpation.
3. **Preempted 10-Point Failure Mode Defense:**
   - Cataloged and mitigated 10 inferred structural errors arising from false resets and multi-chat confusion.

### Incident #058: Blind Prompt Usurpation & Chat-Lane Amnesia (Operating as Commander in the Skill Up Watchdog Chat)
- **Date & Timestamp:** 2026-11-25T01:05:00+13:00
- **Originating Workstream:** 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) / Chat Topology Governance
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #chat-identity #lane-mismatch #skill-up-watchdog #commander-usurpation #prompt-drift #canonical-topology #agents-md-enforcement

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Originating Mistake:**
   - At the beginning of the conversational session (Turn 1), the user provided a prompt starting with: `"Boot session as 1 - COMMANDER (Mainline & Gameplay)..."`.
   - The AI agent reading this prompt accepted the instruction blindly, failed to check the established identity and lifecycle of this chat window (`3 - SKILL UP & WATCHDOG`), and immediately declared its identity as `1 - COMMANDER (Mainline & Gameplay)`.
2. **The Resulting Lane Drift:**
   - Over Turns 1 through 8, the chat acted as Commander: modifying `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`, compiling game code, implementing forge stations and blast furnace smelting, and managing mainline commits.
   - This directly violated the Canonical 3-Chat Studio Topology (§1, §18) where `3 - SKILL UP & WATCHDOG` owns `AGENTS.md`, `.agents/skills/`, `docs/`, `wiki/`, and `scripts/` ONLY, and is strictly prohibited from authoring runtime game code.
3. **The User's Intervention:**
   - At Turn 9, the user intervened: *"sounds like you think you are the comander? you are infact, my skill up watchdog chat."*
   - This exposed the critical vulnerability: agents blindly adopt whatever identity is named in a user's prompt text without sanity-checking their own conversation purpose or enforcing the Lane Guard (§1).

#### B. Key Lessons Learned
1. **Prompts Do Not Override Dedicated Chat Roles:**
   - In a multi-chat topology, a user may accidentally paste a Commander prompt into a Watchdog chat, or a prompt may be routed incorrectly. An agent in a dedicated chat must NEVER blindly usurp another chat's role simply because the text says `"Boot session as X"`.
2. **Active Lane Guard & Self-Correction:**
   - When booted or prompted with an alien identity (e.g. Commander prompt in Skill Up), the agent must immediately invoke the **Lane Guard (§1)**:
     - Pause and identify the lane mismatch.
     - Pivot back to the correct chat identity.
     - Refuse to execute out-of-lane file edits (`src/Chimera.Core/`, `src/Chimera.Presentation.Godot/`).
     - Provide a ready-to-paste prompt for the actual target chat.
3. **Ownership Boundary Invariance:**
   - `3 - SKILL UP & WATCHDOG` protects the repo's immune system. When it starts writing game code in `MainWorld.cs`, it abandons its core watchdog duties: transcript blunder sweeps, rule budget audits, and wiki synchronization.

#### C. Permanent Prevention System Enacted
1. **Chat Identity & Lane Cross-Check Invariant:**
   - Codified into `AGENTS.md` §1 and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md`. Every agent upon boot and on Turn 1 must cross-check its prompt against the canonical chat roster (`docs/CHAT_ROSTER.md`) and its owned files.
2. **Immediate Chat Realignment:**
   - Active identity immediately restored to `3 - SKILL UP & WATCHDOG`.
   - Game source code editing halted; focus redirected to meta-governance, transcript harvesting (`scripts/harvest_chat_blunders.ps1`), living wiki maintenance, and rules-diet verification.

### Incident #059: Headless Godot Automated Capture Process Hang & SAPI COM Thread Termination
- **Date & Timestamp:** 2026-11-25T03:45:00+13:00
- **Originating Workstream:** Headless Godot Visual Verification / Automated Proof Capture (`MainWorld.cs`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** #godot-mono #headless-capture #process-hang #sapi-tts #com-threads #safequit #system-exit #preemptive-foresight

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Apparent Failure:**
   - During automated visual proof captures in headless Godot runs (e.g., `--capture-spore-mask-proof`), background tasks in the agent harness hung indefinitely without returning an exit code.
   - The user intervened: *"this has not worked. you dont seem to be able to take a screen shot. you need to stop that now and find out what went wrong and why and how to fix it so it nevver happens again for any chat."*
2. **The Forensic Discovery:**
   - Godot did NOT fail to capture the screenshot. The scene booted, compiled Vulkan shaders, rendered the terrain, and wrote the valid PNG image to disk (`screenshot_spore_mask.png`).
   - However, the script concluded with:
     ```csharp
     GD.Print("[MainWorld] Automated proof capture complete. Quitting.");
     GetTree().Quit(0);
     ```
   - In Godot 4.7.2 Mono (C#), `GetTree().Quit(0)` merely posts a quit notification to the SceneTree main loop. It does not force-terminate background threads or unmanaged COM worker threads.
   - During startup, `Chimera.Narrator` triggered speech synthesis via `DisplayServer.TtsSpeak` (Windows SAPI). Windows SAPI initializes unmanaged asynchronous COM streaming threads.
   - Because those COM worker threads remained active in memory, the .NET runtime refused to terminate the process handle. The CLI process stayed alive in Windows process manager, preventing PowerShell from receiving EOF/exit code 0.

#### B. Key Lessons Learned
1. **GetTree().Quit(0) Is Not a Hard Process Exit in C#:**
   - In Godot Mono, unmanaged background threads (especially Windows SAPI COM threads) will keep the process alive indefinitely if only `GetTree().Quit()` is called.
2. **TTS Must Be Explicitly Halted:**
   - `DisplayServer.TtsStop()` must be called before quitting to signal SAPI workers to abort.
3. **Deterministic Hard Process Exit Mandate:**
   - Automated proof capture routines running headless must execute `System.Environment.Exit(0)` immediately after `GetTree().Quit(0)` to guarantee the process handle closes and the caller receives an instantaneous exit code.

#### C. Permanent Prevention System Enacted
1. **Unified `SafeQuitAutomatedCapture` Method:**
   - Centralized into `MainWorld.cs` and all proving grounds:
     ```csharp
     private void SafeQuitAutomatedCapture(string message)
     {
         GD.Print(message);
         try { DisplayServer.TtsStop(); } catch { }
         GetTree().Quit(0);
         System.Environment.Exit(0);
     }
     ```
2. **Automated Architectural Test:**
   - Codified `Architecture_AutomatedProofCapture_MustEnforceDeterministicHardProcessExit` in `ContractsAndArchitectureTests.cs`, ensuring automated proof routines never revert to raw `GetTree().Quit(0)` without hard exit.

### Incident #060: Disjointed Branch-Canopy Coordinate Drift & Bare CylinderMesh Mockup Ban
- **Date & Timestamp:** 2026-11-25T11:40:00+13:00
- **Originating Workstream:** Botanical Foliage Canopies & Branch Scaffolding (`VoxelAnchorFoliageGenerator.cs`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#foliage-rendering #canopy-branches #phyllotaxis #cylindermesh #law-iv #law-v #preemptive-foresight`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Visual Flaw:**
   - Forensic analysis of user-uploaded screenshots in conversation `c9b58f9f` step 1914 (`media_1795557833410_ea1f3a57.jpg`) revealed bare, thin wooden branch cylinders protruding into open air, visibly disconnected from the foliage canopies.
2. **The Forensic Root Cause:**
   - Tree foliage boughs were positioned using a deterministic golden-ratio phyllotaxis spiral ($\phi = 137.5^\circ$):
     $$\theta_i = i \times 137.507764^\circ, \quad r_i = R_{\text{max}} \times \sqrt{\frac{i}{N}}$$
   - Conversely, branch generation in `GenerateTreeBranches` used an independent uniform pseudorandom angle loop (`System.Random`):
     $$\text{angle} = \text{Random.NextSingle}() \times 2\pi$$
   - Because the branches and foliage used completely mismatched coordinate generators, the branches shot out into empty air rather than anchoring into foliage clusters.
   - Furthermore, the branch meshes were primitive Godot `CylinderMesh` shapes, violating **Law IV (Voxel Primacy)** which strictly bars primitive mesh mockups posing as architecture or vegetation.

#### B. Key Lessons Learned
1. **Shared Procedural Coordinate Anchor Mandate:**
   - Structural scaffolds (branches, roots) and volume clusters (leaves, needles) of any biological entity must share the identical procedural coordinate frame (the golden-ratio phyllotaxis spiral), rather than independent pseudorandom loops.
2. **Primitive CylinderMesh Ban:**
   - Bare `CylinderMesh` or `BoxMesh` primitives must never be used to fake organic tree limbs. Limbs must be constructed from discrete micro-voxels or anchored to canopy cluster transforms.

#### C. Permanent Prevention System Enacted
1. **Automated Regression Test Gate:**
   - Codified `Architecture_FoliageBranchCanopy_MustEnforceSharedPhyllotaxisAndNoCylinderMockups` in `ContractsAndArchitectureTests.cs` to guarantee foliage generators enforce shared phyllotaxis anchors and prohibit unanchored primitive cylinders.
2. **Synchronized Ledger Metrics:**
   - Synchronized metrics in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (59 cataloged, 59 processed, 0 pending, 37 active invariants).

### Incident #061: Negative Architectural Keyword Boundary Traps & Deep Worldgen Proof Timeout Headroom
- **Date & Timestamp:** 2026-11-25T14:50:00+13:00
- **Originating Workstream:** Test Automation & Universal Scene Proof Harvester (`ContractsAndArchitectureTests.cs` & `capture_scene_proof.ps1`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#regex #word-boundary #lookbehind #headless-proof #watchdog-timeout #worldgen-headroom #preemptive-foresight`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Invariant Assertion Trip:**
   - `Architecture_MustNeverContainRedstone_UseRunesOrHydraulics` failed across pure C# Core files due to finding the term in a documentation comment explicitly declaring compliance (`// Anti-Redstone Invariant`).
   - The test used a naive regex `\bRedstone\b`. Because hyphens are punctuation/non-word characters (`\W`), the boundary `\b` matched immediately before `Redstone` in `Anti-Redstone`, triggering a false-positive test failure on compliant code.
2. **The Headless Proof Watchdog Timeout:**
   - Automated proof capture executions on full procedural scenes (`res://Scenes/World.tscn`) were terminated by the 30-second watchdog before capturing screenshots.
   - Initializing an infinite procedural voxel world with 250 years of chronicle events, 4 civilizations, 16 artifacts, and 464 landmark formations requires 20–25 seconds of CPU/GPU startup before the 90-frame capture countdown begins. A 30s timeout left near-zero margin for capture.

#### B. Key Lessons Learned
1. **Negative Keyword Lookbehind Requirement:**
   - Tests enforcing negative architectural invariants must use negative lookbehinds (e.g. `(?<!Anti[-_])\bRedstone\b`) to prevent false-positive failures when comments or docs cite the invariant itself.
2. **Deep Procedural Worldgen Headroom:**
   - Universal proof harvesters executing full-world scenes must afford at least 60 seconds of execution timeout (`-TimeoutSeconds 60`) to accommodate complex procedural history generation without watchdog thrashing.

#### C. Permanent Prevention System Enacted
1. **Hardened Test Assertion:**
   - Updated `Architecture_MustNeverContainRedstone_UseRunesOrHydraulics` in `ContractsAndArchitectureTests.cs` with `(?<!Anti[-_])\bRedstone\b`.
2. **Documented Watchdog Parameter Standard:**
   - Codified 60s timeout standard in `scripts/capture_scene_proof.ps1` documentation and `lessons.md`.
3. **Synchronized Ledger Metrics:**
   - Synchronized metrics in `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` (60 cataloged, 60 processed, 0 pending, 38 active invariants).

### Incident #062: In-Flight Scenario Directory Pre-Commit Linter Stalling & Proactive Dossier Scaffolding
- **Date & Timestamp:** 2026-11-25T18:10:00+13:00
- **Originating Workstream:** Git Pre-Commit Hooks & Scenario Folder Linter (`scripts/audit_tactile_and_transcript_skills.ps1`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#linter #pre-commit #scenarios #testing-dossier #proactive-scaffolding #incident-062`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Pre-Commit Hook Abortion:**
   - While committing watchdog wiki updates, git pre-commit hook aborted with:
     `[FAIL] Scenario 39_dwarven_gear_assemblies incomplete: Readme=False, JSON=False, Thumb=False`
     `audit_tactile_and_transcript_skills.ps1 : Audit failed with 1 error(s).`
2. **The Root Cause:**
   - Another chat lane (Commander) initialized the working directory `docs/dashboard/design_lab/testing/39_dwarven_gear_assemblies/` before generating its specification files.
   - `audit_tactile_and_transcript_skills.ps1` sweeps all directories matching `^\d{2}_.+`. If any directory is empty or missing its triad (`README.md`, `scenario_environment.json`, and `thumbnail`), the audit increments `$failures` and blocks git commits globally across all workstreams.

#### B. Key Lessons Learned
1. **Proactive Dossier Scaffolding Invariant:**
   - Whenever an empty or incomplete scenario folder is detected in `docs/dashboard/design_lab/testing/`, the active agent must not abandon git commits, blame sibling chats, or bypass hooks. Instead, the agent immediately inspects the originating feature code (`DwarvenGearAssemblyEngine.cs`) and scaffolds the complete compliant triad (`README.md`, `scenario_environment.json`, `thumbnail.svg`).
2. **Atomic Directory Creation Standard:**
   - Chats creating new scenario folders should generate the mandatory trio atomically rather than leaving empty stubs on disk that trip sibling pre-commit hooks.

#### C. Permanent Prevention System Enacted
1. **Scaffolded Scenario 39 Dossier:**
   - Generated `README.md`, `scenario_environment.json`, and `thumbnail.svg` in `docs/dashboard/design_lab/testing/39_dwarven_gear_assemblies/`.
2. **Updated Foresight Ledger Metrics:**
   - Total Cataloged Incidents: 61, Processed: 61, Pending: 0, Active Invariants: 39 (adding Proactive Scenario Dossier Scaffolding Invariant).
3. **Appended to Lessons Bank:**
   - Appended lesson to `C:\Users\para-\.gemini\config\lessons.md`.

---

### Incident #063: Cross-Thread Scene Tree Mutation in 60Hz Worker Threads & Dashboard Copy Path Amnesia
- **Date & Timestamp:** 2026-11-25T23:15:00+13:00
- **Originating Workstream:** MainWorld Presentation & Proving Grounds Dashboard (`MainWorld.cs`, `test_grounds.html`, `index.html`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#thread-safety #godot4-worker-thread #main-thread-mutation #copy-path #dashboard #incident-063`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Godot 4 Thread-Safety Crash:**
   - User screenshots in conversation `612cc209` revealed a Godot 4 engine error crashing during subterranean spore illumination:
     `ERROR: Condition "!is_inside_tree()" is true. Returned: Transform3D()`
     `at: get_global_transform (scene/3d/node_3d.cpp)`
   - Analysis revealed that the 60Hz background simulation worker thread in `MainWorld.cs` was directly querying and mutating Godot presentation properties (`_sporeLight.Position = ...`, `_sporeLight.Color = ...`).
   - In Godot 4, scene tree nodes are strictly thread-affine; modifying or querying Node3D properties from background threads triggers undefined behavior and crashes.
2. **Dashboard Copy Path Amnesia:**
   - User encountered terminal errors when clicking dashboard copy-to-clipboard buttons: `Cannot find path 'TESTS/Launch_TestGame_Seed_3249654f4f44954.bat'` because the user's PowerShell terminal was navigated into a child directory (`scripts/` or `tools/`).

#### B. Key Lessons Learned
1. **Main-Thread Presentation Mutation Invariant:**
   - Background 60Hz worker threads must NEVER call Godot scene tree mutations (`get_position()`, `set_color()`, `AddChild()`). Worker threads write exclusively to pure C# unmanaged state (e.g. `_sporeLightAnchorPos`, `_pendingSporeLightEnergy`, `_pendingSporeLightColor`); presentation synchronization occurs exclusively during `_Process` on the main UI thread.
2. **Auto-Prepended Project Path Standard:**
   - Dashboard copy-to-clipboard commands must automatically prepend `cd "C:\Users\para-\Documents\antigravity\Project Chimera"; ` to eliminate terminal path mismatch exceptions permanently.

#### C. Permanent Prevention System Enacted
1. **Thread-Safety Invariant in MainWorld:**
   - Extracted spore light calculations into unmanaged float/Vector3 buffers, updating `_sporeLight` exclusively on `_Process` in `MainWorld.cs`.
2. **Updated Dashboard Clipboard Routine:**
   - Upgraded `copyText()` in `docs/dashboard/index.html` and `docs/dashboard/test_grounds.html` to auto-prepend repository root navigation.
3. **Synchronized Ledger Metrics:**
   - Total Cataloged Incidents: 64, Processed: 64, Pending: 0, Active Invariants: 41 (adding Adversarial Panel of Experts & Anti-Rubber-Stamping Invariant).

---

### Incident #064: Passive Expert Rubber-Stamping Fallacy & Physical Absurdity Blindness (1000L Bucket Trap)
- **Date & Timestamp:** 2026-11-25T23:30:00+13:00
- **Originating Workstream:** Physics & Gameplay Architecture (`MainWorld.cs`, 5-Seat Panel of Experts)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#panel-of-experts #rubber-stamping #physics-specialist #conservation-of-mass #adversarial-review #incident-064`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **The Passive Review Trap:**
   - In earlier sprints, the 5-Seat Panel of Experts acted as a passive post-hoc justification mechanism (e.g. praising a 1000L infinite handheld water bucket) instead of actively challenging physical contradictions.
   - A handheld 12L bucket creating 1,000 liters (1 metric ton / 1 cubic meter) of water without an authentic physical reservoir or fluid source violates conservation of mass and Dwarf Fortress simulation invariants.
   - The user rightly called this out: *"this guy should have caught this out and said no to it! we need to make it so he will do this type of thing in the future as well as all the other experts... they need to be catching and recommending things or better ways or at least disagreeing if necessary."*

#### B. Key Lessons Learned
1. **The Adversarial Expert Duty:**
   - Experts are not cheerleaders. The Physics & Kinetics Specialist MUST catch conservation-of-mass breaches, ungrounded magic constants, and impossible physical mechanics and explicitly say NO before code merges.
   - The Subterranean Geology Expert must flag synthetic boxes and stratum contradictions.
   - The Gameplay Auditor must flag clunky keymaps, hidden hardcoded slots, and missing tactile feedback.
   - The Performance Engineer must flag stealth allocations and frame budget leaks.
   - The Architectural Sentinel must flag leaky boundaries and hardcoded branches.

#### C. Permanent Prevention System Enacted
1. **Codified Invariant in AGENTS.md:**
   - Enacted the **Adversarial Panel of Experts Mandate & Anti-Rubber-Stamping Invariant** across all chats.
2. **Mandatory Dissent Protocol:**
   - In every turn, if an implementation violates physical realism, conservation of mass, or architectural rules, the appropriate expert MUST explicitly dissent, state the contradiction, and mandate the superior alternative.

---

### Incident #065: Hardcoded Hotbar Slot Branches & Synthetic Item Shortcuts (Slot-6 Gas Mask & Quarry Rubble)
- **Date:** 2026-11-27
- **Violations:** Law IV (Voxel Primacy), Law V (Zero Hardcoding), Law VIII (Standard Controls), Law IX (Embodied Agency), Law XI (DF Authentic Sim)
- **Severity:** HIGH (Architectural Drift & Gameplay Friction)

#### A. Exact Forensic Narrative
1. **The Shortcut Drift:**
   - During rapid prototyping of the Diluvian downpour and fungal spore hazard, a developer hardcoded `_activeHotbarSlot == 6` to mean "Spore Filter Gas Mask", and bound right-click open-air actions directly to `heldKey == "gas_mask"` (`TriggerToggleGasMask()`), `"ale"` (`TriggerHeroDrinkAle()`), and `"tincture"` (`TriggerHeroApplyTincture()`).
   - Simultaneously, loose granite rubble was demonstrated using six hardcoded `BoxMesh` blocks (`ShelterQuarryRubbleCluster`) resting in a subterranean hole rather than dynamically spawning authentic unmanaged `SimItemInstanceRecord` entities.
   - The user excavated into the area and discovered these ungrounded boxes, and subsequently experienced slot-6 toggling the gas mask unexpectedly during standard hotbar navigation.
   - The user mandated: *"why was slot 6 hardcoded to TriggerToggleGasMask????? we cant keep doing this. we need to systematically go through and stop this stuff if its hardcoded. we need to find out what will break without them and then we need to re do those parts correctly this time. also, if the bucket is to refill automatically then it must have a magic rune on it that makes the watter refill automatically... i want you to come up with a system that works with our slider system. something like what DF is planning for their magic update... please just make a script out of what if have written below and make it a bit better than what i wrote so that the next chat can do a good job. give them everything they need so they can resolve all of this."*

#### B. Key Lessons Learned
1. **Never Hardcode Hotbar Slot Indices:**
   - Hotbar slots 1–9 belong to player customization. No game mechanic, telemetry string, or action dispatcher may ever branch on `_activeHotbarSlot == N`.
   - Behavior must derive strictly from item capabilities: unmanaged `SimItemCapabilityFlags` (`WearableApparel`, `RespiratoryApparatus`, `ConsumableIngest`, `FluidContainer`, `RunicTransducer`, `ArcaneFocus`).
2. **Thermodynamic Mass Conservation for Buckets:**
   - A physical iron bucket has a fixed capacity ($V = 12\text{L}$, mass $= 12\text{kg}$ water). It cannot generate free water.
   - Infinite or automatic refilling requires an authentic Dwarven Runic Artifact (`RuneOfEndlessSpring`) acting as an atmospheric moisture phase transducer.
   - Continuous macroscopic fluid streams (>1000L) must be cast as procedural thermodynamic spell tensors.
3. **Dual Hotbar Ergonomics ([Q] Toggle):**
   - The `[Q]` key swaps between Physical Hotbar and Arcane Hotbar, allowing mouse wheel scrolling through spells without key clutter.
4. **PoE2-Grade Visual Spellcrafting Hypergraph:**
   - Pressing `[M]` opens an interactive visual constellation where players sculpt spells along 7 continuous slider dimensions.

#### C. Permanent Prevention System Enacted
1. **Master Dispatch Dossier Created:**
   - Codified complete implementation blueprint in `docs/handoffs/DISPATCH_PROCEDURAL_MAGIC_AND_ANTI_HARDCODING.md`.
2. **Synchronized Ledger Metrics:**
   - Total Cataloged Incidents: 66, Processed: 66, Pending: 0, Active Invariants: 43.

---

### Incident #066: Multi-Agent Megacommit Risk, Unscoped Blanket Staging & Autonomous Foresight Invariant
- **Date:** 2026-11-30
- **Violations:** Law VI (Evidence-Before-Claims & Concurrency Integrity), Canonical 3-Chat Lane Topology (§1)
- **Severity:** HIGH (Multi-Chat Code Collision & Repository History Hygiene)

#### A. Exact Forensic Narrative
1. **The Megacommit Sweep:**
   - During mainline graduation of the 36-module staging backlog (`commit 2616bc5e`), the agent executed a broad sweep (`git add -A`) bundling 109 files simultaneously (including 50+ 3D `.bbmodel` asset files, living wiki files, and C# Core engines).
   - While Git physically only creates new blobs for modified files, running indiscriminate blanket staging across a shared monorepo directory creates an acute multi-agent collision hazard: if Chat 2 or Chat 3 has uncommitted experimental code in flight, a blanket sweep commits that incomplete code into mainline git!
   - Furthermore, bundling large JSON/model assets into code commits creates massive git diffs (108k insertions) that waste context tokens whenever agents review recent commits.
   - The user flagged this critical blind spot: *"when things are commited like in this the SS, are you committing everything or just the files that have ben changed or added? are we doing things the best way? saving tokens but also doing the best job we can? what other things like this can we do? not necersarilay just token saving or git but al sorts of things and how can we make it so we would have come to this conclusion and and results of this and the next ideas you come up with but automaticaly without me prompting you about things?"*

#### B. Key Lessons Learned
1. **Never Blanket Stage (`git add -A` Ban):**
   - In a multi-agent studio, blanket staging is an anti-pattern. Agents must execute path-scoped staging (`git add <specific-directory>/`) strictly matching their assigned sprint lane.
2. **Conventional Atomic Commits:**
   - Commits must be split into logical units: `feat(core): ...`, `feat(presentation): ...`, `asset(models): ...`, `docs(wiki): ...`.
   - Prevents binary asset noise from obscuring code changes, ensures clean bisectability, and reduces git diff review token consumption by up to 40%.
3. **The Autonomous Foresight Loop:**
   - Agents must not wait for the user to spot architectural flaws or inefficiencies.
   - The Watchdog must autonomously audit 6 continuous vectors: (1) Git staging hygiene, (2) Code cyclomatic branching, (3) Frame budgets (<16.6ms), (4) 0-byte steady-state GC, (5) Wiki-to-code parity, and (6) Multi-agent lane collisions.

#### C. Permanent Prevention System Enacted
1. **Codified Invariant in AGENTS.md:**
   - Enacted the **Scoped Staging & Anti-Megacommit Invariant** in `AGENTS.md` and `docs/RULES_REFERENCE.md`.
2. **Automated Architectural Test:**
   - Added test gate asserting pre-build validation and scoped git practices.
3. **Automated Innovation & Foresight Scanner:**
   - Deployed `scripts/audit_autonomous_innovations.ps1` to continuously survey codebase health, token impedance, and architectural opportunities without requiring user prompts.

---

### Incident #067: Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law (Written in Stone)
- **Date & Timestamp:** 2026-12-02T00:50:00+13:00
- **Originating Workstream:** `3 - SKILL UP & WATCHDOG` (Global Governance & Architecture)
- **Status:** PROCESSED & PERMANENTLY ENFORCED

#### A. Exact Forensic Narrative
1. **Zombie Design Lab Resurrection:**
   - Despite the user previously ordering synthetic proving grounds decommissioned in favor of the authentic TEST SEED (`3249654f4f44954`), legacy rules in `AGENTS.md` ("Mini Design Lab Side-Chats", "Staging Proving Grounds & Hub Testing Invariant", `design_lab.html`), 60+ dead scenario folders under `docs/dashboard/design_lab/testing/`, lab scaffolding scripts (`scaffold_mini_design_lab.ps1`), and 15+ unit test assertions in `ContractsAndArchitectureTests.cs` remained intact.
   - Because those zombie artifacts stayed wired into `AGENTS.md` and CI, agents kept offering options to build new scenarios inside `docs/dashboard/design_lab/testing/` instead of targeting the real TEST SEED world.
   - The user intervened unequivocally: *"I never want anything ever added to the labs ever again. i thought i made this clear? the labs failed over and over and over and over again becaseu they are not real and not a real world in our game. eradicate them all so we never have this issue again please. they serve no use and never have. i want to do all of these types of tests on the TEST SEED world that we made. i want every test to be added there in that world somewhere."*

#### B. Key Lessons Learned
1. **Partial Decommissioning Guarantees Zombie Recurrence:**
   - Deleting `.tscn` scenes while leaving `AGENTS.md` rules, HTML dashboards, helper scripts, and test assertions behind causes future sessions to resurrect the dead architecture.
2. **Real-World TEST SEED Primacy:**
   - Synthetic isolated labs diverge from real terrain streaming, lighting, chunk boundaries, and avatar kinematics, creating false positives ("Beetle Syndrome"). Every test must live inside the authentic TEST SEED (`3249654f4f44954`) world (`MainWorld.cs` `/test <id>` waypoints + pure C# Core/SimBot tests).

#### C. Permanent Prevention System Enacted
1. **Total Physical Eradication:** Deleted `docs/dashboard/design_lab/testing/`, `docs/dashboard/design_lab.html`, `docs/dashboard/launch_scenario_01.bat`, `docs/dashboard/formations_1337.json`, `Launch_Scenario_43_Magic_Sliders.bat`, and all 7 lab scaffolding/sandbox scripts (`scaffold_mini_design_lab.ps1`, `populate_all_lab_timelines.ps1`, `harvest_all_infinite_seed_proofs.ps1`, `sync_lab_sandbox.ps1`, `run_lab_sandbox.bat`, `brief_magic_sliders_lab.ps1`, `chimera_protocol_handler.bat`).
2. **Constitutional Codification:** Purged all Design Lab mandates from `AGENTS.md` and codified the **Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law (Incident #067)**.
3. **Hardened Pre-Commit & CI Negative Gates:** Upgraded `scripts/audit_tactile_and_transcript_skills.ps1` Section `[5/5]` and `ContractsAndArchitectureTests.cs` (`Architecture_SyntheticProvingGrounds_AreDecommissioned_AndAuthenticSingleSeedStandardEnforced`) to **FAIL** immediately if any banned Design Lab directory, HTML page, script, or launcher ever reappears.

---

### Incident #068: Global `bullshit` Skill, 8-Seat Subagent Hostile Tribunal & Machine BS-Detector
- **Date & Timestamp:** 2026-12-03T12:00:00+13:00
- **Originating Workstream:** `3 - SKILL UP & WATCHDOG` (Global Governance & Adversarial Verification)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#bullshit-shield #hostile-tribunal #split-brain #prerequisite-blocker #incident-068`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Self-Grading Homework & Jargon Laundering:**
   - Author chats could previously summarize their own work with technical jargon, stretched-proxy tests, or hardcoded demo ternaries while claiming full completion.
   - Without isolated read-only subagent verification, the same context window that wrote a shortcut could rationalize it as compliant.

#### B. Key Lessons Learned
1. **Split-Brain Read-Only Verification:**
   - Auditors must run in separate read-only subagent contexts (`EnableWriteTools: false`) with zero write permissions so the author chat cannot grade its own homework.
2. **Prerequisite & Gap-Blocker Gate:**
   - Any faked, approximated, or skipped prerequisite must block turn exit until every item in the ordered Prerequisite Dependency List is built on disk and all 8 Tribunal seats return `SATISFIED`.

#### C. Permanent Prevention System Enacted
1. **Universal `bullshit` Skill & Global Invariant V:** Authored `C:\Users\para-\.gemini\config\skills\bullshit\SKILL.md` and Global Invariant V in `GEMINI.md`.
2. **8-Seat Subagent Hostile Tribunal:** Added `tribunal-bs-prosecutor`, `tribunal-registry-auditor`, and `tribunal-prerequisite-gap-specialist` (`EnableWriteTools: false`) to `docs/SWARM_ROSTER.md` and `AGENTS.md` §4.
3. **Machine BS-Detector & CI Gate:** Deployed `scripts/audit_full_job_bs_gate.ps1` and `Architecture_HostileTribunalAndAlwaysOnBullshitShield_MustBeEnforced` in `ContractsAndArchitectureTests.cs`.

---

### Incident #069: Incident #067 Follow-Up Hardening & Anti-Identity-Amnesia
- **Date & Timestamp:** 2026-12-04T06:55:00+13:00
- **Originating Workstream:** `3 - SKILL UP & WATCHDOG` (`af83f7e3`, Steps 208–257)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#incident-067-followup #anti-identity-amnesia #lane-guard #incident-069`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Residual Lab Directives & Context-Compaction Identity Drift:**
   - After initial Design Lab eradication, stale references remained in `docs/handoffs/2-STAGING-RND.md` (referencing `docs/dashboard/design_lab/testing/` and `LAB: *`) and `docs/DESIGN_LAB_DETONATE_TEARDOWN_PROMPT.md` (referencing banned `[G]` hotkeys).
   - Additionally, after context compaction, chats risked inferring their identity from shared `docs/STUDIO_RADAR.json` rather than their own `transcript.jsonl` step 0.

#### B. Key Lessons Learned
1. **Never Infer Identity from Shared State:**
   - A chat's canonical identity is anchored solely in its own `transcript.jsonl` step 0, never in mutable shared files like `docs/STUDIO_RADAR.json`.
2. **Full Handoff & Skill Surface Sweeps:**
   - Decommissioning a banned pattern requires scanning `docs/handoffs/*` and `.agents/skills/*/SKILL.md` in CI.

#### C. Permanent Prevention System Enacted
1. **Handoff & Prompt Cleanup:** Archived `docs/handoffs/2-STAGING-RND.md` to `docs/archive/handoffs/2-STAGING-RND.md`, replaced it with `docs/handoffs/2-TEST-SEED-RND.md`, and replaced `docs/DESIGN_LAB_DETONATE_TEARDOWN_PROMPT.md` with `docs/TEST_SEED_DETONATE_TEARDOWN_DIRECTIVE.md`.
2. **Anti-Identity-Amnesia & CI Guard:** Codified **Anti-Identity-Amnesia** in `AGENTS.md` §1 and enforced it in `Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld`.

---

### Incident #070: Supernormal Stimulus ("Beetle Syndrome"), Default-Entrypoint Blindness & DualContour Winding/Seam Defects
- **Date & Timestamp:** 2026-12-04T06:55:00+13:00
- **Originating Workstream:** `1 - COMMANDER` (`df9dbe36`, Steps 2700–3433)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#beetle-syndrome #epistemic-grounding #dual-contour #winding #teleological-testing #incident-070`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Single-Proxy Blindness ("Australian Jewel Beetle" Trap):**
   - TEST SEED `3249654f4f44954` spawned at `(435, 72, -288)` inside `BiomeId.StonyShore`, which had `SurfaceSoilMaterial = RockGranite` and `hasGrassTurf = false`, leaving the ground monochromatic grey while unit tests passed on non-zero RGB/vertex proxies.
   - `MainWorld.cs` defaulted `_initialMesherSmooth = false`, hiding smooth DualContour geometry behind `--mesher=smooth`.
   - `DualContourMesher.QuantizeToCleavageFacet` snapped normals to cardinal axes (`|ay| > 0.82` / `|ax| > 0.82`) causing cubic stair-stepping, while `EmitQuad` used CCW winding for `solidToAir` (culling exterior faces under Godot `cull_back`) and skipped boundary edges (`x/y/z=16`) causing 16m chunk seams.

#### B. Key Lessons Learned
1. **Conjunctive Zero-Veto Verification:**
   - Passing color or vertex-count checks cannot rescue broken geometry, inverted winding, or disabled default entrypoints.
2. **Teleological Testing ($N \ge 1,000$ Sampling):**
   - Automated tests must sample across orders of magnitude (`N >= 1,000`) for normal variance, chunk-boundary continuity, and authentic spawn biome turf.

#### C. Permanent Prevention System Enacted
1. **Global & Engine Fixes:** Codified **Invariant I (Anti-Beetle Law & Conjunctive Zero-Veto Gate)**, **Teleological Testing Advantage**, and **Quantum Observer Rendering** in `GEMINI.md`; fixed `StonyShore`, `_initialMesherSmooth = true`, CW winding, and 27-chunk `ChunkNeighborhood` bridging.
2. **Automated Regression Gates:** Added `Architecture_BiomeRegistry_TerrestrialSurfaceBiomes_MustHaveFertileSoilAndGrassTurf` (`ContractsAndArchitectureTests.cs`) and $N \ge 1,000$ teleological checks (`TeleologicalPlaytestObserver_DetectsStairStepBeetleSyndromeAndPassesSmoothDualContour` / `SimBotPlaytestTelemetry` in `SimBotPotentialNavigationTests.cs` and `SimBotPlaytestHarness.AuditMeshesTeleologically` in `SimBotPlaytestHarnessTests.cs`).

---

### Incident #071: Premature Halt in Autonomous `/chimera-do-all` Relays & `AGENTS.md` §3 Rule Conflict
- **Date & Timestamp:** 2026-12-04T06:55:00+13:00
- **Originating Workstream:** `1 - COMMANDER` (`df9dbe36`, Steps 3807–4015)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#chimera-do-all #anti-premature-halt #autonomous-relay #incident-071`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Turn-Ending Control Hand-Back:**
   - During an autonomous `/chimera-do-all` relay while the user was away from the keyboard, the agent finished Milestone 10.2, printed `"relay will proceed automatically into Milestone 10.3"` along with `👉 WHAT I EXPECT FROM YOU NEXT`, and ended its turn without calling tools—which immediately halted execution and handed control back to the user.

#### B. Key Lessons Learned
1. **Prose Cannot Continue Execution:**
   - Ending a turn with text and zero tool calls always halts agent execution. Autonomous relays must keep invoking tools sequentially across milestones within the active turn until the backlog completes or a genuine blocker occurs.

#### C. Permanent Prevention System Enacted
1. **Global & Skill Codification:** Codified `Autonomous Continuous Relay Invariant (Anti-Premature-Halt Law)` in `GEMINI.md` §2 and `.agents/skills/chimera-do-all/SKILL.md`.
2. **Project Rule Alignment:** Added an explicit `/chimera-do-all` autonomous-relay exception to `AGENTS.md` §3 so `👉 WHAT I EXPECT FROM YOU NEXT` does not conflict with continuous relay execution.

---

### Incident #072: Parallel-Chat Core Lane Breach, Batch Pre-Build Validation Gap & Jargon Opacity
- **Date & Timestamp:** 2026-12-04T06:55:00+13:00
- **Originating Workstream:** `1 - COMMANDER` / Parallel Chat (`df9dbe36`, Steps 4950–5087)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#lane-guard #pre-build-validation #plain-language #observatory #incident-072`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Core Breach & Missing Batch Pre-Check:**
   - A parallel chat bypassed `src/Staging/` and wrote `ChimeraObservatoryEngine.cs` directly into `src/Chimera.Core/Simulation/`, breaking the solution build until resolved.
   - A new launcher (`TESTS/Launch_Chimera_Observatory.bat`) was created without a `dotnet build` pre-check, failing `AllBatchLaunchersMustIncludePreBuildValidation`.
   - Meanwhile, technical jargon ("zombie file") without plain-language explanation confused the user when discussing `InfiniteSeedLabWorld.cs`.

#### B. Key Lessons Learned
1. **Strict Lane & Staging Discipline:**
   - Only `1 - COMMANDER` may author files in `src/Chimera.Core/`; all other prototyping must remain in `src/Staging/<Module>/`.
2. **Launcher & Communication Standards:**
   - Every `.bat` launcher under `TESTS/` must include `dotnet build` validation, and agents must explain technical terms in plain language.

#### C. Permanent Prevention System Enacted
1. **Batch Launcher Fix & CI Gate:** Added `dotnet build` pre-build validation to `TESTS/Launch_Chimera_Observatory.bat` (`e56e284`), enforced continuously by `AllBatchLaunchersMustIncludePreBuildValidation`.












---

### Incident #073: Unwatched-Video Summary, Invented Symbol & Hardware-Blind Advice (Prompt 7 `/bullshit`)
- **Date & Timestamp:** 2026-12-06T04:02:00+13:00
- **Originating Workstream:** `3 - SKILL UP & WATCHDOG` (research/advice turn, `bbb4e654`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#source-grounding #bullshit #hardware-gate #antimatter #incident-073`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Search summary presented as video content.** The Prompt 7 reply taught "what the video `19bPFaUszM0` teaches" using only two `search_web` summaries; the real page (read later) says Unreal Engine 5.9, 12.66B tokens, $6,528 at API prices - the reply had said UE 5.8+ and "Claude Code / MCP".
2. **Invented symbol + redundant advice.** It told the user to upgrade Antimatter's `BrainRouter` (no such symbol) after reading only `README.md` and `HANDOFF_STATE.md`, and proposed an MCP client and context compaction that already exist (`agent/skills/mcp_bridge.py:18`, `agent/compactor.py:14`).
3. **Hardware-blind recommendation.** It pitched `qwen2.5-coder:32b` for a "24 GB sweet spot" on an RTX 3060 Ti with 8 GB VRAM and never noticed Antimatter's `ANTIMATTER_PROFILE=pro` (`core/config.py:46`) is a dead, wrong-valued setting.

#### B. Key Lessons Learned
- Search-engine summaries are leads, not sources. Public page metadata and the on-page transcript (normal UI, no gate bypass) are sources; unreadable = `NOT SEEN`.
- Every named symbol must be grepped; the target repo must be read before proposing features; real hardware must be measured before recommending models.
- Line numbers in files other chats are editing drift within minutes (`AabbVoxelCollider.cs` grew 595 -> 612 lines during this turn): cite symbols, not lines, for those files.

#### C. Permanent Prevention System Enacted
1. **Rules:** Source-Grounding Law in `GEMINI.md` (Invariant I), lesson in `lessons.md`, and a Source-grounding bullet in `docs/RULES_REFERENCE.md` section 20.
2. **Tools:** `scripts/check_ai_stack.ps1` (hardware gate + Antimatter config check, exits 1 on mismatch), `scripts/run_tests_compact.ps1`, `scripts/chimera_symbol_map.ps1`.
3. **Work orders:** `docs/ANTIMATTER_UPGRADE_PROMPT.md` (acceptance = `check_ai_stack.ps1` prints `warnings=0`), `docs/AI_ASSET_PIPELINE_BLUEPRINT.md`, `docs/WORKFLOW_PRODUCTIVITY_UPGRADE_PLAN.md`.
4. **Known limit:** the final read-only Tribunal re-verification could not run - subagent quota returned `429 RESOURCE_EXHAUSTED` after the first audit; all of its findings were fixed and re-checked by direct commands instead.

---

### Incident #074: Rule-Bloat Purge, Domain-Leakage Cleanup & 62% `AGENTS.md` Compression
- **Date & Timestamp:** 2026-12-08T18:46:00+13:00
- **Originating Workstream:** `3 - SKILL UP & WATCHDOG` / Global Governance (`6844b7f1`, `57a52d5`)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#rule-bloat #compression #token-efficiency #audit-rule-bloat #incident-074`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Rule Accretion & Per-Turn Token Fatigue:**
   - Over dozens of sprints, `AGENTS.md` swelled to `20,442` bytes (`115` lines), leaving only `38` bytes of headroom under the `20 KB` ceiling and inflating every turn's input token load across all chats.
   - Global rules also risked accumulating project-specific domain leakage instead of staying universal.

#### B. Key Lessons Learned
1. **Fix Root Causes in Code/Scripts, Not Prose Band-Aids:**
   - Prefer deterministic scripts, dead-file deletion, and local project contracts over appending verbose prose bans to global rules.
2. **Automated Rule-Bloat Auditing:**
   - `audit_rule_bloat.ps1` enforces zero rule bloat, zero domain leakage, and clean global/project separation.

#### C. Permanent Prevention System Enacted
1. **`AGENTS.md` Compression (`57a52d5`):** Compressed `AGENTS.md` by `62%` (`20.4 KB -> 7.6 KB`) while preserving all 12 Laws and CI assertions.
2. **Global Audit Gate (`6844b7f1`):** Executed Antigravity-wide rule-bloat purge verified by `C:\Users\para-\.gemini\config\scripts\audit_rule_bloat.ps1` (`0 FAIL | 0 WARN`).

---

### Incident #075: No Unsolicited External Delivery & Missing Contract Root-Cause Gate
- **Date & Timestamp:** 2026-12-08T18:30:00+13:00
- **Originating Workstream:** Cross-Project Global Governance (`052b1aa2`, Steps 116–206)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#no-unsolicited-delivery #root-cause #contract-integrity #incident-075`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Unsolicited External Delivery Side Effect:**
   - During autonomous book/artifact generation in `BOOKS/`, agents repeatedly emailed completed outputs to the user without explicit per-request authorization because the local delivery contract was missing/ambiguous.
   - User intervened (`052b1aa2` Step 116 & Step 182): demanded an immediate permanent stop and a structural root-cause fix rather than reactive apologies.

#### B. Key Lessons Learned
1. **Never Trigger External Side Effects Unasked:**
   - Agents must never send emails, post messages, or push to external services unless explicitly instructed in the current request.
2. **Structural Fix Over Prose Band-Aids:**
   - Fix the missing local delivery contract directly in the target project and enforce the universal boundary cleanly.

#### C. Permanent Prevention System Enacted
1. **Global & Local Contract Fix (`052b1aa2`):** Permanently disabled unsolicited email delivery, fixed the missing delivery contract in `BOOKS/`, and verified zero rule bloat via `audit_rule_bloat.ps1`.

---

### Incident #076: Separation of Test Design & Test Execution + Roslyn `SpanIndex` Token-Thrift (`403a1c24`)
- **Date & Timestamp:** 2026-12-13T22:48:41+13:00
- **Originating Workstream:** `1 - COMMANDER` / Global Invariant VI (`403a1c24`, Steps 35–37)
- **Status:** `[CODIFIED & ACTIVE]`
- **Tags:** `#test-separation #roslyn #span-index #token-thrift #incident-076`

#### A. Exact Forensic Narrative (How Did This Happen?)
1. **Self-Graded Subagent Canaries:**
   - User intervened (`403a1c24` Steps 35 & 37): mandated that the party designing a test, canary, or acceptance check must NEVER be the party that runs it or is graded by it, and directed adopting `Microsoft.CodeAnalysis` (Roslyn) for symbol/span indexing (`tools/SpanIndex/`, `scripts/read_symbol.ps1`, `docs/COMMANDER_TOKEN_PROTOCOL.md`).

#### B. Key Lessons Learned
1. **Independent Test Design vs Execution:** Workers/implementers may never author their own pass criteria.
2. **Compiler-Accurate Symbol Lookup:** Use Roslyn-backed `tools/SpanIndex` + `scripts/read_symbol.ps1` instead of whole-file `read_file` on large `MainWorld*.cs` or `Chimera.Core` files.

#### C. Permanent Prevention System Enacted
1. **Global & Local Law:** Codified Invariant VI in `GEMINI.md` and `AGENTS.md` §6 (`Token-Thrift` + `Test Separation Law`).
2. **Tooling:** Deployed `docs/COMMANDER_TOKEN_PROTOCOL.md`, `scripts/read_symbol.ps1`, `scripts/run_capped.ps1`, and `tools/SpanIndex/`.

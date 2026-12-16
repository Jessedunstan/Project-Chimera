# Project Chimera & Antigravity — Token Breakthrough Architecture

> **Date:** 2026-12-15  
> **Goal:** Slash per-turn and Turn-1 token burn by **60–80%** in Project Chimera and Antigravity while keeping **100% of the 12 Unbreakable Laws**, **Gap Analysis**, **Do-All**, **Goal Engine**, and **Anti-Bullshit** guarantees intact.

---

## 1. Root-Cause Forensics: Where Your Tokens Are Actually Going

Measured directly from your local machine (`C:\Users\para-\.gemini\config\` and `C:\Users\para-\Documents\antigravity\Project Chimera\`):

| # | Token Drain | Measured Footprint | Why It Hurts Every Chat |
| :--- | :--- | :--- | :--- |
| **1** | **Global Plugin & MCP Bloat** | **20 installed plugins** → **136+ plugin skills** + **6 MCP servers (~160 lazy tools)** + 20 user skills + 12 builtin skills (**~168 total skills**) | Every single turn injects ~130+ skill descriptions + ~160 MCP tool names (`robotics` 26 skills, `flutter` 25, `figma` 18, `firebase` 13, `invideo` 11, `canva` 7, `mobbin` 4, `kling-ai` 3) into Project Chimera chats — burning **~6,000–9,000 tokens/turn** AND overflowing the `<skills>` context budget (evicting 36 skills, including `modern-web-guidance`). |
| **2** | **Turn-1 Chimera Bootstrap Stampede** | **58,824 bytes (~14,706 tokens)** across 8 files + **12× `define_subagent` calls** | `AGENTS.md` §2 forces every fresh Chimera chat to read `CHAT_ROSTER.md` (588 tok), `HANDOFF_PROTOCOL.md` (1,621 tok), `PRD_MASTER.md` (1,120 tok), `PROJECT_GOALS_AND_TODO.md` (4,055 tok), `wiki/README.md` (2,276 tok), `SWARM_ROSTER.md` (1,718 tok) AND register all 12 subagents upfront before doing any work. |
| **3** | **28 Overlapping Chimera Skills** | **28 `.agents/skills/chimera-*`** (136 KB total) + **20 global skills** (63 KB) | ~12 `chimera-*` skills duplicate global skills (`do-all`, `gap-analysis`, `feature-closer`, `prompt-router`, `traffic-controller`, `relay-slice`, `checkpoint-handoff`, `best-way`, `chaos-fuzzer`). Every extra skill adds description tokens to every turn's prompt. |
| **4** | **8-Seat Tribunal vs 2–3 Seat Cap** | `AGENTS.md` §3–4 mandates **8-Seat Tribunal** + 4-line headers + 5 concluding blocks | Contradicts `GEMINI.md` §3 (which caps Tribunals at **2–3 targeted `flash_lite`/`flash` seats**), multiplying subagent & output token burn by **3×–4×**. |
| **5** | **Flat Always-On Rules vs Progressive Disclosure** | `GEMINI.md` (~2,340 tok) + `AGENTS.md` (~2,390 tok) = **~4,730 always-on tokens/turn** | Antigravity supports progressive disclosure (only `name + description` of skills load until triggered). Grouping workflows into **Goal Packs** lets you keep always-on rules lean while activating full multi-skill combos from natural-language phrases. |

---

## 2. The 4-Pillar Breakthrough Architecture

### Pillar 1: Goal-Packaged Intent Routing (LIVE NOW)
Implemented in [`C:\Users\para-\.gemini\config\skills\goal-packs\SKILL.md`](file:///C:/Users/para-/.gemini/config/skills/goal-packs/SKILL.md) and wired into [`C:\Users\para-\.gemini\config\GEMINI.md`](file:///C:/Users/para-/.gemini/config/GEMINI.md).

You no longer need to memorize skill names or slash commands. Speak naturally and the agent routes to the exact bundle:

- **`THRIFT`** (*"be careful"*, *"keep token usage low"*, *"running out of tokens"*, *"budget mode"*) → `flash_lite` workers, line-ranged/symbol reads only, minimal ceremony, handoff at 80k ctx.
- **`RESEARCH` (Single)** (*"research this"*, *"investigate X"*) → 1 `flash` `research` subagent returning a `<=300`-word cited brief (raw reading stays out of parent context).
- **`RESEARCH` (Parallel Fan-Out)** (*"research every concept in this book"*, *"deep dive all X"*) → reads TOC/index once, partitions into $N$ disjoint concepts, spawns **parallel `flash_lite` specialist subagents** (`<=250`-word structured cap each), synthesizes to disk.
- **`CONVERGE`** (*"do all"*, *"close the gap"*, *"don't be lazy"*, *"iterate until gold"*, `/goal`, `/bullshit`) → **Unbreakable Lock** on `do-all` + `gap-analysis` + `goal-engine` + `bullshit` + `feature-closer` + `relay-slice` + 2–3 seat Read-Only Tribunal.
- **`WEB-CRAFT`** (*"audit web"*, *"modernize web"*, *"build UI"*) → reads `modern-web-guidance` directly (immune to skill-budget eviction) + applies Browser Support Policy.
- **`CHIMERA-SHIP`** (*"chimera sprint"*, *"wire into MainWorld"*) → lazy-loads ONLY active lane handoff + 1 unblocked task + 1–2 needed subagents.
- **`FORENSICS`** (*"how did this happen"*, *"retire chat"*, *"handoff"*) → `prompt-router` + `traffic-controller` + `checkpoint-handoff` + `compound`.

---

### Pillar 2: Global Plugin Pruning (Immediate ~6,000–9,000 Tokens/Turn Savings)
In Antigravity **Plugins Manager**, disable plugins you aren't actively using during Project Chimera sessions (re-enable in 1 click when needed):

| Priority to Disable for Chimera | Plugin | Skills Freed | MCP Tools Freed |
| :--- | :--- | ---: | ---: |
| **Disable when not doing robotics** | `robotics` | 26 | — (+3 rules freed) |
| **Disable when not doing Flutter** | `flutter` | 25 | — (+1 rule, 1 agent) |
| **Disable when not designing in Figma** | `figma` | 18 | ~55 MCP tools |
| **Disable when not using Firebase** | `firebase` | 13 | — (+1 rule, 1 agent) |
| **Disable when not editing video** | `invideo` | 11 | ~45 MCP tools |
| **Disable when not using Canva** | `canva` | 7 | ~27 MCP tools |
| **Disable when not using Mobbin / Kling** | `mobbin`, `kling-ai` | 7 | ~26 MCP tools |
| **TOTAL RECLAIMED** | **8 plugins** | **107 skills** | **~153 MCP tools + 5 rules** |

**Result:** Your active skill count drops from **~168 → ~61**, **completely eliminating `<skills>` context-budget eviction** and cutting ~6,000–9,000 tokens from **every single prompt**!

---

### Pillar 3: Project Chimera Lazy Bootstrap (`AGENTS.md` §2 Upgrade)
Replace the 6-file Turn-1 read + 12× `define_subagent` stampede with a **Lazy Bootstrap** (keeping all 12 Unbreakable Laws intact):

| Current (`AGENTS.md` §2) | Breakthrough (Lazy Bootstrap) | Tokens Saved on Turn 1 |
| :--- | :--- | ---: |
| Read 6 files (`CHAT_ROSTER`, `HANDOFF_PROTOCOL`, `PRD_MASTER`, `PROJECT_GOALS_AND_TODO`, `wiki/README`, `SWARM_ROSTER`) | Read **ONLY** `docs/handoffs/<your-chat>.md` + top unblocked task in `docs/PROJECT_GOALS_AND_TODO.md` (`StartLine: 1, EndLine: 80`) | **~11,500 tokens** |
| Call `define_subagent` **12 times** upfront | Define **ONLY** the 1–2 roles actually needed for the current sprint (e.g., `bs-prosecutor` + `gap-blocker`) | **~4,500 tokens** + 10 tool calls |
| 8-Seat Read-Only Tribunal on every sprint | Align with `GEMINI.md` §3: **2–3 targeted `flash_lite`/`flash` seats** (`BS Prosecutor` + `Prerequisite & Gap-Blocker` + optional domain seat), max 2 cycles | **~60–70% subagent cost** |

---

### Pillar 4: Consolidate Chimera's 28 `.agents/skills/` into 3 Chimera Goal Packs
Instead of 28 separate `.agents/skills/chimera-*` folders (many duplicating global skills), consolidate into **3 Chimera-specific Goal Packs** (while delegating generic `do-all`/`gap-analysis`/`checkpoint-handoff`/`best-way` to the global `goal-packs` router):

1. **`chimera-ship`** — Merges `chimera-relay-slice`, `chimera-core-integrator`, `chimera-tactile-parity`, `chimera-voxel-artistry`, `chimera-toolchain` (building Core→Snapshot→Godot vertical slices in TEST SEED `3249654f4f44954`).
2. **`chimera-verify`** — Merges `chimera-invariants`, `chimera-bridge-sentinel`, `chimera-benchmark-guard`, `chimera-spatial-profiler`, `chimera-structural-guard`, `chimera-chaos-fuzzer`, `chimera-visual-sentinel`, `chimera-sentinel` (all automated verification, 0B GC, frame budgets, and eye-verification).
3. **`chimera-meta`** — Merges `chimera-wiki-manager`, `chimera-prioritizer`, `chimera-assessor`, `chimera-ideator`, `chimera-voice-narrator` (wiki sync, backlog grooming, watchdog audits).

---

## 3. Projected Total Savings in Project Chimera

| Metric | Before | After Pillars 1–4 | Reduction |
| :--- | ---: | ---: | ---: |
| **Turn-1 Bootstrap Cost** | ~19,200 tokens (6 files + 12 `define_subagent`) | ~2,500 tokens (1 handoff + top task + lazy roles) | **-87%** |
| **Per-Turn System Prompt Tax** | ~13,500+ tokens (168 skills + 160 MCP tools + rules) | ~4,800 tokens (61 skills + lean rules + Goal Packs) | **-64%** |
| **Tribunal Verification Cost** | 8 subagent seats/sprint | 2–3 `flash_lite`/`flash` seats/sprint | **-65%** |
| **Zero-Gap / Do-All / 12 Laws Rigor** | 100% | **100% (Unbreakable Lock)** | **0% loss** |

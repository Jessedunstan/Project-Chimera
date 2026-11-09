---
title: "Antigravity & Citadel Operator's Guide — Skills, Swarms & Workflow Superpowers"
category: "operations"
status: "active"
last_updated: "2026-11-04"
owner_role: "chimera-core-integrator"
depends_on:
  - "wiki/operations/developer_runbook.md"
  - "AGENTS.md"
  - "HANDOFF_PROTOCOL.md"
---

# ⚡ Antigravity & Citadel Operator's Guide

This guide is your single-source reference for navigating **Antigravity IDE**, your **7 installed Grimoire skill packs**, your dedicated Mystics (**Demiurge** and **Aphaisia**), and Sean's **Citadel & Cortex Fleet Exchange** (`\\j11\TRANSFERS`).

---

## 🗺️ Visual Map: How Everything Connects

```mermaid
flowchart TD
    subgraph Antigravity["🚀 Google Antigravity IDE (Jesse's Local Cockpit)"]
        Skills["⚡ Skill Packs (.agents/skills/)\n(/grill-me, /compose, /formalize, /compound, /quick-capture, /iso-pack)"]
        Swarm["9-Role Chimera Swarm\n(qa-peer-auditor, chimera-chaos-fuzzer, etc.)"]
    end

    subgraph District11["🏛️ District 11 (Telemetry & Operations Deck)"]
        Mystics["⚒️ Demiurge (chimera-dev)\n🗝️ Aphaisia (jesse-personal)"]
        ISOs["📜 Bound ISO Standards\n(ISO-CHIMERA-CORE-01: 60Hz discrete ticks, 0-alloc, DoD)"]
        Vaults["📁 WisdomArchives & Planning Vaults"]
    end

    subgraph Chimera["🎮 Project Chimera Mainline"]
        Core["Pure C# Chimera.Core"]
        Godot["Chimera.Presentation.Godot"]
        Wiki["Living wiki/ (You are here)"]
    end

    subgraph Citadel["🚢 Sean's Citadel Exchange (\\\\j11\\TRANSFERS)"]
        Engine["00-Grimoire-Engine"]
        ToSean["02-From-Jesse-To-Sean (Sanitized Receipts)"]
    end

    Antigravity --> District11
    District11 --> Chimera
    District11 <==>|"Sanitized Tear-Off Gates (ISO-SEC-08)"| Citadel
```

---

## ⚡ The 7 Supercharge Slash Skills (Copy & Run Anytime)

| Command | What It Does | When To Run It in Chimera |
| :--- | :--- | :--- |
| **`/grill-me`** | Conducts a deep, adversarial requirements interview before writing code. | When designing tricky simulation mechanics (e.g. cavern stratigraphy, unmanaged buffers, continuous mood curves). |
| **`/compose`** | Formulates a structured 5–10 step sprint queue with paired relay shifts (Core ➔ Godot). | When kicking off an autonomous feature sprint. |
| **`/formalize`** | Converts raw chat notes, terminal runs, and code changes into clean wiki documentation. | Immediately after completing a sprint to sync `wiki/`. |
| **`/compound`** | Distills hard bug fixes and GC allocation discoveries into `WisdomArchives`. | After hunting down memory leaks, coordinate mismatches, or test assertions. |
| **`/quick-capture`** | High-speed triage: executes `=== TASK ===` now and files `=== CATCH ===` into your inbox. | When an idea strikes mid-sprint so you don't lose focus. |
| **`/iso-pack`** | Authors and audits formal engineering & safety standards (`ISO-*`). | When codifying a new unbreakable architectural rule. |
| **`/mystic-uprev`** | Upgrades your custom Mystics with new tools, capabilities, and brooches. | When adding automated test or screenshot capabilities to Demiurge. |

---

## 🚀 Under-Utilized Superpowers (Things You Haven't Used Much Yet)

### 1. Deep Autonomous Sprints ("Work Longer Before Coming Back")
Stop micro-prompting turn-by-turn. Give the agent an explicit 5-step queue and command it to diagnose its own compile errors and test failures autonomously:
```text
Execute an autonomous sprint for SweptAABBCollision:
1. Write pure C# unmanaged struct in src/Chimera.Core/Kinematics/
2. Write unit tests in src/Chimera.Tests/Kinematics/
3. Run dotnet test Chimera.sln and fix any test/build errors self-sufficiently
4. Wire into DoubleBufferedSnapshot
5. Update wiki/simulation/voxels_and_kinematics.md and present completed diffs.
```

### 2. Headless Godot Verification
Validate Godot scenes and shaders in headless mode from terminal:
```powershell
cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose
```
Catches broken Node paths and shader compilation warnings before launching the window.

### 3. Local Model Acceleration (Ollama + RTX 3060 Ti)
You have Ollama in `C:\Users\para-\chimera_tools\ollama\` with an **RTX 3060 Ti (8GB VRAM)**. Use local models for instant, offline doc generation and background telemetry without burning cloud quotas.

---

## 🚢 Navigating Sean's Exchange Hub (`\\j11\TRANSFERS`)

| Folder | What It Contains | How To Use It |
| :--- | :--- | :--- |
| **`00-Grimoire-Engine\`** | Python tools (`forge_district_mystic.py`, `sanitize_and_export.py`) & bootstrap rules. | Used automatically by Antigravity during Grimoire runs. |
| **`01-From-Sean-To-Jesse\`** | The 5 Grimoires designed to arm your IDE and setup your fleet. | Pasted one prompt at a time from `README.md`. |
| **`02-From-Jesse-To-Sean\`** | **Your sanitized return dropbox.** | Where your Tear-Off previewed receipts go for Sean to ingest. |
| **`03-System-Management\`** | Blueprints for your upcoming Docker vessels (`:8090` Citadel & `:8091` Cortex). | Reference specs for container bring-up. |

---

## 💡 How to Add More Skills, Standards & Mystics

1. **To add a new skill**: Create `.agents/skills/<skill-name>/SKILL.md` with instructions. Antigravity discovers it immediately as a slash command.
2. **To add an ISO standard**: Add `districts/chimera-dev/standards/iso-protocols/~STD-ISO-<NAME>.md`.
3. **To upgrade Demiurge**: Run `/mystic-uprev demiurge` with your desired feature.

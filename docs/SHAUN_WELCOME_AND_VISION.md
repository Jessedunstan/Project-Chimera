# Welcome to Project Chimera, Shaun!

> **The Pitch:** *Dwarf Fortress* × *Minecraft* × *Crimson Desert* × *Rain World* × *RimWorld* — built on a pure C# 60Hz deterministic simulation (`Chimera.Core`) with a Godot 4.7.2 Vulkan presentation layer.

---

## 1. The Core Philosophy: Total Emergence, Zero Hardcoding

1. **Simulation First (`Chimera.Core`):** Everything happens in pure C# (`Chimera.Core`) with **zero references to Godot**. Godot is strictly a visual/audio presenter. Steady-state simulation loops enforce **0-byte GC allocation** at 60Hz.
2. **Connected Slider Networks (No `if/else` Ladders):** Almost every system—materials, evolution, magic, weather, psychology—is driven by **continuous weighted sliders** (like a neural net). Adjusting one slider (e.g., moisture, temperature, hardness, faith commitment) ripples through connected systems naturally.
3. **Quantum States & Predictive-Brain Rendering:**
   - Terrain and ground materials are stored as **continuous percentage blends** (rock + dirt + gravel + moisture + temperature).
   - They only **quantize into discrete 12.5cm micro-voxels** when fractured, mined, or inspected up close.
   - The presentation layer acts like the human brain: coarse predictive approximations in the periphery, collapsing into full micro-voxel detail under foveal focus.
4. **2,000+ Years of Pre-Play History:** Before you even spawn, the world simulates **2,000+ years of timeline**—creatures evolve and adapt, civilizations rise and fall, and people form **religions** whose real power scales with belief, prayer, commitment, and sacrifice. Nothing spawns magically out of thin air unless a character actually casts a conjuring spell.
5. **Everything Is Destructible:** Hybrid *Detonate* (load-bearing structural joints, hinges, nails, bolts, Rankine tornado vortices) × *Teardown* (12.5cm micro-voxel carving & debris).
6. **Deeply Simulated Supporting Pillars:** Subterranean hydrology & mud-silt deposition, volumetric cavern acoustics & reverb, 3D orographic atmospheric weather, hypergraph genetics & evolution, RimWorld-style psychology & alchemical pharmacokinetics, Dual Contouring smooth terrain, and local AI narrative/voice generation.
7. **Full Creative Freedom for You:** You have complete freedom to shape the project—propose ideas, add new systems, invent a race/society, build creatures, or improve any existing mechanics.

---

## 2. How the Game Plays

- **First-Person Hero Mode:** Spawn as a random, custom, or historical character from the timeline. Explore, take quests for your kingdom, travel, fight, trade, and gather **7 pledged companions**.
- **Commander Mode (Press `V`):** Switch to an isometric tactical/building view (*Dwarf Fortress* / *RimWorld* / roaming-beast nomad style) where your pledged companions build from blueprints, inhabit your settlement, and fight with DF-level anatomical detail (e.g., ripping out eyes and eating them to terrify enemies).
- **Play Any Race & Society:**
  - **Dwarves:** Deep subterranean fortresses, hydrology, magma, forging.
  - **Elves:** Colossal living giant-tree societies.
  - **Humans:** Grand castles and kingdoms.
  - **Nomad Beast-Tamers:** Living on **giant roaming crabs** and flying creatures that migrate and raid.
  - **Goblins, Giants & More:** Full ecosystem loops, trade, romance, and **your own custom race/society** if you want to design and build one from scratch!

---

## 3. High-Value Weekend Missions for Your Tokens

1. **Commander Building Mode (High Priority!):** Wire blueprint placement + AI companion construction/habitation in Commander Mode (`V`).
2. **Design & Build a New Race + Society:** Pick a race (or invent one!), define its unique architecture, social rules, and ecosystem loop.
3. **Giant Roaming Crabs & Ecosystem Creatures:** Build creature rigs, locomotion, and predator/prey/tamer loops (giant crabs you can build on, aquatic/flying mounts, cavern fauna).
4. **Hardening & Stress Testing:**
   - Convert the 44 static-scan tests in `src/Chimera.Tests` into real runtime behavioral tests.
   - Run 10,000-tick multi-system chaos fuzzing (`chimera-chaos-fuzzer`).
   - Make `FEATURE_GAP_MANIFEST.json` require real Presentation wiring + behavioral tests.

*(See `docs/WEEKEND_MISSION_PACK.md` for git worktree setup, `MainWorld.cs` safety rules, and `antigravity_oracle_auditor.ps1`.)*

---

## 4. The 3-Chat Studio Structure & Starter Prompts

Project Chimera runs on a **3-Chat Topology** (all testing in **TEST SEED `3249654f4f44954`**):

### Chat 1: `1 - COMMANDER` (Mainline & Gameplay)
```text
You are 1 - COMMANDER (Mainline & Gameplay) for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/SHAUN_WELCOME_AND_VISION.md and docs/WEEKEND_MISSION_PACK.md first.
All testing runs in TEST SEED 3249654f4f44954.
Current priority: Design and implement Commander Building Mode (pressing V, placing blueprints, and having pledged AI companions build and inhabit the settlement).
Follow Path B craftsmanship, 0-alloc Core, and verify with dotnet test + antigravity_oracle_auditor.ps1 -StrictMode.
```

### Chat 2: `2 - TEST SEED & R&D` (Creatures, Races & Chaos Fuzzing)
```text
You are 2 - TEST SEED & R&D for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/SHAUN_WELCOME_AND_VISION.md and docs/WEEKEND_MISSION_PACK.md first.
Focus on: (1) Giant roaming crab / flying nomad creature ecosystem loops, (2) converting the 44 static-scan tests in src/Chimera.Tests into runtime behavioral tests, and (3) 10,000-tick chaos fuzzing.
Never edit MainWorld.cs directly; file hook requests in docs/HOOK_REQUESTS_WEEKEND.md.
```

### Chat 3: `3 - SKILL UP & WATCHDOG` (Audit, Gap Analysis & Wiki)
```text
You are 3 - SKILL UP & WATCHDOG for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/WEEKEND_MISSION_PACK.md first.
Audit FEATURE_GAP_MANIFEST.json against actual Presentation wiring, run antigravity_oracle_auditor.ps1 -StrictMode across src/Chimera.Tests, and keep docs/ in sync with code.
```

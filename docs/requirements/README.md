# Project Chimera — Categorized Requirements & Verification Registry

> **Purpose:** Every system in Project Chimera is governed by a Requirement Sheet in `docs/requirements/`. No feature is considered complete or up-to-date until every `[REQ-*]` item on its sheet passes automated verification in `scripts/audit_requirements_watchdog.ps1`.
> **Incremental Watchdog Cache:** Verified items are recorded in `docs/requirements/REQUIREMENTS_STATUS.json` with file hashes so the Watchdog skips re-scanning unchanged passing items and flags only `PENDING`, `GAP`, or `DRIFTED` items for Watchdog auto-fix or Commander dispatch.

---

## Domain Categorization (All 9 Parts of Project Chimera)

| Category ID | Domain | Requirement Sheet | Scope |
|---|---|---|---|
| `01_CORE` | Core Laws & Determinism | [CORE_LAWS_AND_TENETS.md](../CORE_LAWS_AND_TENETS.md) | Pure C# Core, 0 Godot/audio hardware refs, 0 RNG, 60Hz ticks, 0B GC, zero faking |
| `02_MATERIALS` | Materials & Matter | [REQ_MATERIALS.md](REQ_MATERIALS.md) | `MaterialId`, `MaterialRegistry`, `MicroVoxelItemCatalog`, mass, thermodynamics, yield |
| `03_CHARACTERS` | Characters, NPCs & Anatomy | [REQ_CHARACTERS_AND_NPCS.md](REQ_CHARACTERS_AND_NPCS.md) | Fantasy races (Human/Elf/Dwarf/Goblin/Giant, M/F), `Humanizer`/MPFB2 morphs, genome, tissues, psychology |
| `04_TIMELINE` | Giant Timeline & Histomap | [REQ_TIMELINE_AND_HISTOMAP.md](REQ_TIMELINE_AND_HISTOMAP.md) | 2,000-yr deterministic history, predictive lookahead, post-seed Histomap UI, timeline character pick/create |
| `05_PHYSICS` | Voxels, Fluids & Destruction | [REQ_PHYSICS_VOXELS.md](REQ_PHYSICS_VOXELS.md) | `AabbVoxelCollider`, `FluvialHydrologyEngine`, `DetonateStructuralJointEngine`, cave-ins, ballistics |
| `06_ECOLOGY` | Ecology, Flora & Fauna | [REQ_ECOLOGY.md](REQ_ECOLOGY.md) | `EcosystemSimulation`, `CreatureSpeciesCatalog`, camouflage, hazard sensing, locomotion |
| `07_SETTLEMENTS` | Settlements, Economy & Faith | [REQ_SETTLEMENTS.md](REQ_SETTLEMENTS.md) | `[V]` Blueprints, `ElvenSettlementEngine`, `HumanCastleSettlementEngine`, `ColonistLogisticsEngine`, faith |
| `08_PRESENTATION` | Shaders, Camera & Controls | [REQ_PRESENTATION.md](REQ_PRESENTATION.md) | `DoubleBufferedSnapshot<T>`, CW winding, `cull_back`, Z-slicing, audio playback, immutable controls |
| `09_VOICE_AI` | Voice-to-Sim & LLM Dialogue | [REQ_VOICE_AI.md](REQ_VOICE_AI.md) | `VoiceIntentParser`, `VoiceEntityIndex`, `VoiceSynonyms.txt`, Ollama NPC humanizer, deterministic fallback |
| `10_VECTOR_SDF` | Vector Graphics, MSDF & SDFs | [REQ_VECTOR_GRAPHICS_AND_SDF.md](REQ_VECTOR_GRAPHICS_AND_SDF.md) | Hidden SDF primitives, SDF ground-contact shadows, MSDF diegetic text/UI, parametric anatomy/cuts |
| `11_TURN_COOP` | Isometric Turn-Mode & Co-op Pause | [REQ_ISOMETRIC_TURN_AND_COOP_PAUSE.md](REQ_ISOMETRIC_TURN_AND_COOP_PAUSE.md) | Turn-mode auto-pause/unpause, BG3 min-distance approach, Host authority, proximity pause bubble |
| `12_ORB_POSSESSION` | Soul Orb, Possession & Codex | [REQ_ORB_AND_POSSESSION.md](REQ_ORB_AND_POSSESSION.md) | Birth intro, orb familiar, spellcraft, afterlife possession, Creature Codex, Conspiracy Director |
| `13_PORTALS_ENDGAME` | Portals, Quest Guild & Endgame | [REQ_PORTALS_AND_ENDGAME.md](REQ_PORTALS_AND_ENDGAME.md) | Alien physics portals, central portal column, Quest Guild, Campfires, Abyssal strata, Hollow Earth |
| `14_VISUAL_PHYSICS_PARITY` | Visual & Physical Parity (Retroactive + Future) | [REQ_VISUAL_PHYSICS_PARITY.md](REQ_VISUAL_PHYSICS_PARITY.md) | Dual-layer ground bump, rock/boulder bump, tree bark ribs & tree/mushroom collision, GTA 6 proximity reflection orbs & amethyst geodes, heat-wave refraction & real self-light |

---

## How Requirement Verification Works
1. Every requirement sheet uses machine-parseable IDs: `- [ ] **[REQ-DOM-01]** ...` (or `- [x]` when verified).
2. Each `[REQ-*]` has a deterministic check rule in `scripts/audit_requirements_watchdog.ps1`.
3. Running the Watchdog scanner:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_watchdog.ps1
   ```
   - Checks Core Laws across `src/`.
   - Checks each `REQ_*.md` item whose target files changed since `REQUIREMENTS_STATUS.json` (use `-Force` for a full cold scan).
   - Updates `docs/requirements/REQUIREMENTS_STATUS.json` and `[x]`/`[ ]` checkboxes, and prints a concise **Commander Dispatch** for any remaining `GAP` items.

# 12_ORB_POSSESSION — Orb Familiar, Soul Trails, Possession & Creature Codex

> **Domain:** `Chimera.Core` (60 Hz deterministic simulation) + `Chimera.Presentation.Godot` (2.5D Commander Mode & AI-image speech).
> **Law V Compliance:** All distances, durations, and thresholds below (`AgeBond`, `AgeOpenWorld`, `LeapRadiusM`, `HardLeashM`, `HostLockSec`, `ConspiracyDelaySec`, `CodexRedeemMin`) MUST be stored in `WorldConfig` / `SliderId` rather than hardcoded constants.

---

## 1. Birth, Coming-of-Age & Orb Familiar

- [ ] **[REQ-ORB-01] Mandatory Fresh Birth Intro:** First playthrough starts as a newly created character from birth, displaying an AI-generated age-up image slideshow until playable age (`16` = Orb bonding & origin-portal quest; `18` = open-world departure & Narrative Director activation).
- [ ] **[REQ-ORB-02] Orb Manifestation & Bonding:** A seemingly useless floating orb of light manifests at birth. At age `16`, the player tames/bonds with it as an equal or superior, unlocking its active abilities.
- [ ] **[REQ-ORB-03] Filtered Cliff-Dump Portal:** Instead of infinite storage, the orb collects items/blocks and ejects anything failing player-configured keep filters out of a random cliff-facing portal, scheduled during low-CPU idle ticks to preserve the 60 Hz frame budget.
- [ ] **[REQ-ORB-04] Combinatorial Spellcraft:** The orb grants unique spell creation, adaptation, and combination mechanics (setting the player and their descendants apart from NPC wizards, who also attempt spellcraft with lower efficiency; requires explicit lore backing).
- [ ] **[REQ-ORB-05] Non-Combat Regeneration & Stabilization:** Slowly heals HP only while out of combat and not jumping. Cannot self-revive the player, but stabilizes wounds so a reviver will not lose the body again.
- [ ] **[REQ-ORB-06] Image-Only Orb Communication:** The orb has personality, cannot output text, and communicates exclusively through curated, stylized AI-generated images from the async VLM/image pipeline.

---

## 2. Death, Possession, Tether & Soul Trails

- [ ] **[REQ-ORB-07] Rescue & Host Possession:** On player death/incapacitation, the orb fetches a healer/Monk within `40 m` (friends recognize the orb and follow it to the body), or possesses any creature/humanoid within `40 m` (even a slug) to seek a reviver.
- [ ] **[REQ-ORB-08] Tether Range & Empty-Radius Fast-Forward:** Each possession resets the `40 m` leap/acquisition origin to the new host. Hard disconnect leash is `60 m` (or `40 min` hostless), which pulls the player into the sky Timeline Screen. If no host exists within `40 m`, the camera enters 2.5D isometric Commander Mode and fast-forwards simulation ticks (`1 hour` to `2,000 years`) until a creature enters range.
- [ ] **[REQ-ORB-09] 40-Minute Host Lock-In & Resurrection Rip:** After `40 min` in a new host, the orb auto-ejects (with popup) unless the player selects **Stay as host** (re-possessing after eject prompts a *"primary host"* lock-in confirmation). If any dead reincarnation is resurrected, the player is immediately ripped back into it.
- [ ] **[REQ-ORB-10] First-Soul Lore & Red-to-Blue Trails:** Every creature/humanoid has an orb (only the player sees theirs; everyone else sees the player's). Orbs emit trails fading **Red** (past/expiring) → **Pinky-Purple** (current host) → **Blue** (predicted future path). Killing a creature absorbs its orb as a newer incarnation of the player's soul.

---

## 3. Timeline Respawn & Numbered Creature Codex

- [ ] **[REQ-ORB-11] Timeline Respawn Modes:**
  - **Baby:** Plays AI age-up slideshow until playable age.
  - **Existing Character:** Spawns in 3rd-person showing live thought dialog; pressing `Spacebar` snaps to 1st-person, blacks out, collapses, and wakes with *"You realize you aren't just you anymore. You remember everything!"*
  - **"Take a chance, forget everything!":** Erases memories and drops the player into a random `18`-year-old in the timeline (including rare/unseen species).
- [ ] **[REQ-ORB-12] Numbered Creature Codex (`absorbed` vs. `became`):** Every creature/humanoid has a sequential ID (new additions append at the end). Killing unlocks **`absorbed`**. At **30 discovered creatures**, the **`Redeem`** button unlocks **`became`**, earned by (1) completing its lifecycle / spawning offspring, (2) locking in via possession, or (3) empathizing/befriending it (e.g., feeding/patting a deer). Requires per-species rules in `docs/CREATURE_REFERENCE_CATALOG.md`.

---

## 4. Narrative Director & NPC Rationalization Boundary

- [ ] **[REQ-ORB-13] Escalating Conspiracy Director:** Starting `2 hours` after orb bonding, the Narrative Director secretly injects hostile goals into NPCs (goblin raids, castle poisonings), compounding with survival time.
- [ ] **[REQ-ORB-14] Goal-to-Justification Boundary:** In `Chimera.Core`, every NPC action traces deterministically to a **Goal** or **Biological Imperative** (including addiction). When questioned, the LLM generates a post-hoc justification (e.g., *"because I didn't want anyone to get hurt"* for taking a bucket during a fire). Only the recorded utterance is stored; LLM prose never drives simulation state.

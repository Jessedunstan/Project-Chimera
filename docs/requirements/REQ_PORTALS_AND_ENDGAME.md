# 13_PORTALS_ENDGAME — Portals, Safe Hub, Quest Guild, Campfires & Abyssal Endgame

> **Domain:** `Chimera.Core` + `Chimera.Presentation.Godot`
> **Hollow Earth Architecture:** Locked to **Option A — Flat-Grid Dimension + Inverted Antipodal Sky** (radial-gravity R&D is tracked separately in `src/Staging/HollowEarthRadial/`).

---

## 1. Procedural Portals & Safe Hub

- [x] **[REQ-PRT-01] Alien Physics Portals (*Midnight Gospel* Style):** Random world portals transport players into alien universes with altered physical laws and bodies (e.g., bouncing as a ball under inverted gravity, or **mini walkable/destructible spherical planetoids** powered by the unified radial-gravity R&D engine). Includes community-created portals, an *Interstellar*-bookshelf-style portal area, friend invites, and public server publishing.
- [x] **[REQ-PRT-02] Birth Origin Portal & Central Column:** A portal opens near the player's birthplace on day one; the age-`16` intro quest meets the nearest relative there. Bonded NPCs and friended players can traverse each other's portals. Central map houses all portals in a towering vertical column inside a `2 km` protected zone (indestructible, non-editable, zero damage).

---

## 2. Quest Guild & Co-op Campfires

- [x] **[REQ-PRT-03] Citizen Quest Guild:** Solves the procedural curation gap by letting citizens post job/farm requests (e.g., clearing pests from farms) driven by live settlement needs.
- [x] **[REQ-PRT-04] WoW-Style Campfires:** Heals, restores mana/stamina, nourishes, counts as sleep, and stacks unique party buffs from everyone resting at the fire.

---

## 3. Abyssal Strata, Mana Poisoning & Endgame Bosses

- [x] **[REQ-PRT-05] Abyssal Magma & Triple-Barrier Floor:** At `2+ miles` depth, glowing purple mana-rich magma pools sit above a pure mana lake. `100 m` below the magma sits the map bottom: `3` impassable barrier walls spaced `2 m` apart.
- [x] **[REQ-PRT-06] Depth Mana Poisoning:** Extreme depth drains/kills even high-level players; upgrading the spirit beast's **mana absorption rate** extends safe depth and dwell time.
- [x] **[REQ-PRT-07] Territorial Adolescent Bosses *(Law IX/XI Compliant)*:** Endgame bosses are adolescents emerging from metamorphosis in the pure mana lake into the magma layer (never *"spawning out of thin air"*). They inhabit large shared territorial arenas, retreat below `50% HP`, and only invade a rival's arena opportunistically when a real player is already fighting there.

---

## 4. Hollow Earth & Primordial Dragon

- [x] **[REQ-PRT-08] Primordial Dragon "False Sun":** Floating at the center of the Hollow Earth is a glowing "sun"—a curled-up primordial dragon egg nearing metamorphosis (hatching consumes the planet). It is the source of all planetary mana and rapid evolution, splitting Hollow Earth ecology into **mana-grazers** and **predators**.
- [x] **[REQ-PRT-09] Hollow Earth Voxel & Gravity Architecture (Option A Locked):** Implemented as a **separate flat-grid voxel dimension** (`+Y` up, preserving native `AabbVoxelCollider`, `0–7` fluids, and `DfStructuralIntegrityScanner`) paired with an **inverted antipodal sky projection** rendering the opposite interior terrain and central Primordial Dragon overhead. *(Full 3D radial-gravity sphere R&D is isolated in `src/Staging/HollowEarthRadial/`.)*

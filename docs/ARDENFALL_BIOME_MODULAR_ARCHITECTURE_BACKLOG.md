# Project Chimera — Ardenfall Dissection, Game-Biome Registry, Modular Seed Structures & Embodied Dwarf Backlog

> **Created:** 2026-12-31 | **Status:** Authoritative Dependency-Ordered Backlog (Linked from `docs/PROJECT_GOALS_AND_TODO.md` Pillar 10)
> **Law XIV Compliance:** All player-facing names, items, biomes, and structures MUST use Fantasy terminology (runes, aether, stone, alchemical flasks, dwarven/elven/ancient lore — zero sci-fi).
> **Law III / Law IV Compliance:** Every item follows `Core (0B GC, 60Hz) -> DoubleBufferedSnapshot<T> -> Godot Presentation (real VoxelWorld voxels, CW winding, physical collision)`.

---

## 1. Dissection of *Ardenfall* (`yWaOhkLSZ4I` — "Ardenfall - An Elder Scrolls Fan's Dream")

*Ardenfall* (Spellcast Studios, inspired by *Morrowind* & *Fallout: New Vegas*) combines compact, dense, hand-crafted-feeling alien biomes with deep immersive-sim combat, magic, alchemy, stealth, and zero-handholding RPG exploration.

### 1.1 Feature Inventory & Dependency-Ordered Implementation Backlog

#### Phase 10A — Tactile Directional Melee, Kick & Sandbox Throwables *(Prerequisite: `UniversalKineticStrikerEngine`, `AnatomicalCombatResolver`)*
1. **Directional Weapon Swings (Mouse-Vector + Movement Coupling):**
   - Same weapon performs distinct attacks based on mouse swing vector / movement direction: **horizontal slash**, **overhead cleave**, **thrust/stab**, and **diagonal chop**.
   - Each swing vector has distinct arc geometry, stamina cost, reach, armor-penetration, and anatomical hit-zone bias.
2. **Charged Heavy Attacks & Guard-Break:**
   - Hold LMB to wind up a heavy strike (increasing kinetic impulse & stagger); release to cleave or break enemy shields/parries.
3. **Directional Jumping & Evade Impulse:**
   - Jump/dodge direction and impulse scale with movement vector, agility sliders, and terrain slope/wetness.
4. **Dedicated Physical Kick:**
   - Bindable kick action that applies physics knockback, breaks guard, staggers foes into hazards/cliffs, and bashes doors/crates.
5. **Timed Block & Momentum Parry:**
   - Timed parry deflects incoming strikes, triggers stagger windows, and opens counter-strike finishers.
6. **Sandbox Off-Hand Throwables:**
   - Throw **knives** (steel, fire-runed, frost-runed), **alchemical potions** (shatter on impact for splash fire/acid/frost/smoke/silence), and **single-use spell scrolls/runes** mid-combat.

#### Phase 10B — Elemental Magic Synergy, Traversal Spells & Reactive Enemy AI *(Prerequisite: Phase 10A + `UniversalPhysicsEngine`)*
1. **Traversal & Utility Magic:**
   - **Levitation** (spells & potions) to ascend cliffs, chasms, and reach hidden vertical loot ledges.
   - **Mark & Recall** runic anchor spells for player-earned fast-travel (no cheap map-click teleporting).
   - **Ice Wall / Terrain Conjuration** & **Creature Summoning** (summon familiars/constructs into physical `VoxelWorld` collision).
   - **Potion of Silence / Stealth Magic** for silent takedowns and sneaking past patrols.
2. **Elemental Lattice Coupling:**
   - Arrows/bolts shot through open fire ignite into flaming projectiles.
   - Lightning/storm spells hitting **wet/rain/brine-soaked** targets deal amplified shock + chain conductivity.
   - Fire melts ice bridges; frost freezes water surfaces into walkable paths.
3. **Smart Counter-Play Enemy AI:**
   - Enemy mages cast elemental wards/shields against your active element.
   - Camp sentries run to sound **alarm gongs/horns** to summon reinforcements unless intercepted or silenced.

#### Phase 10C — Causal & Contextual Loot Provenance *(Prerequisite: Phase 10D Modular Structures)*
1. **Effort-Gated Secret Areas:**
   - Hide valuable caches behind levitation cliffs, destructible/secret walls, locked/trapped rooms, and boss/horde chambers.
2. **Causal Loot Matching (Zero Random Junk):**
   - Loot MUST match the obstacle and lore of the room:
     - **Magic-gated rooms / wizard dens:** Spellbooks, staves, arcane scrolls, enchanted chests, or a **dead mage clutching a spellbook / seated by rune-drawers**.
     - **Boss / horde chambers:** High-tier weapons, armor, and plundered chests scaled to enemy threat.
     - **Alchemist / herbalist rooms:** Regional flora, mortar/alembic glassware, and brewed potions.

#### Phase 10D — Diegetic RPG Exploration, Reactive NPCs & Biome Alchemy
1. **No-Handholding Navigation:**
   - Quest journals, spoken NPC directions, physical landmarks, and runic signposts instead of GPS quest markers.
2. **Stat-, Reputation- & Appearance-Reactive Dialogue:**
   - Dialogue options and NPC attitudes react to skill thresholds (Strength, Persuasion, Arcane), faction standing, past deeds, and even how clean/bloodied your clothes are.
3. **Biome-Foraged Alchemy:**
   - Harvest regional alien plants, shrubs, glowing mushrooms, and swamp fungi to brew sandbox potions (speed, levitation, silence, throwable flasks) scaling with Alchemy skill.

---

## 2. Game-Inspired Biome Registry (One Biome Per Copied Game — Split Where Needed)

Every game Project Chimera draws mechanics/worldgen from MUST have its own dedicated biome generating terrain, flora, fauna, weather, and structures **the way that game does**. Games with multiple distinct ecosystems are split into separate biomes so nothing clashes:

| Game Source | Chimera Biome(s) | Signature Worldgen, Flora, Weather & Structures |
|---|---|---|
| **Ardenfall** *(Split: 2 Biomes)* | 1. **Ardenfall Windswept Alien Plains & Ruins**<br>2. **Ardenfall Stormy Flooded Wetlands & Fungal Mire** | **Plains:** windswept alien grass, coastal pines, strange shrubs, winding caves, ancient stone ruins.<br>**Wetlands:** rain-drenched mud, hanging moss, swamp trees, dark water channels, glowing alchemy mushrooms, sunken shrines. |
| **Dwarf Fortress** *(Split: 2 Biomes)* | 1. **DF Mountainhome & Deep Caverns**<br>2. **DF Haunted / Terrifying Tundra & Savanna** | **Mountainhome:** layered geological strata, aquifers, subterranean mushroom caverns, magma sea & adamantine.<br>**Haunted:** cursed mist, reanimating weather, savage megabeasts. |
| **Rain World** *(Split: 2 Biomes)* | 1. **Rain World Cyclopean Aqueducts & Shelters** *(Fantasy-themed)*<br>2. **Rain World Shaded Bioluminescent Sump** | **Aqueducts:** periodic diluvian rain cycles, pole-plants, storm shelters, scavenger/lizard food-web.<br>**Sump:** pitch-dark fungal vaults, lantern fauna, predatory swarms. |
| **RimWorld** | **RimWorld Frontier Scrubland & Ancient Vaults** | Storyteller-paced incidents, berry/healroot/ambrosia flora, rich-soil patches, sealed ancient danger vaults. |
| **Crimson Desert** | **Crimson Desert Pywel Highlands & Sky-Stone Peaks** | Vertical cliffs, thermal updrafts, underground magnetic sky-stone veins, harsh canyons, nomadic camps. |
| **Minecraft** | **Voxel Overworld & Deep-Slate Karst** | Iconic 1m surface/cave transitions, lush mossy caves, dripstone karst, branching ore-vein strata. |
| **Elden Ring** | **Golden Erdtree Canopy & Graveyard Plateau** | Colossal luminous world-tree, golden leaf-fall, catacomb entrances, ancient stone monoliths. |
| **Teardown** | **Quarry & Timber-Frame Stronghold** | Stress-coupled destructible micro-voxel masonry, flammable timber beams, multi-route heist/demolition compounds. |

### 2.1 Biome Rollout Priority & Transition Rules
1. **Tier 1 (Immediate Vertical Slice):** `DF Mountainhome & Deep Caverns` (underground backbone), `Ardenfall Windswept Alien Plains & Ruins`, `Ardenfall Stormy Flooded Wetlands & Fungal Mire`.
2. **Tier 2 (Hazard & Traversal Coupling):** `Rain World Cyclopean Aqueducts & Shelters`, `Rain World Shaded Bioluminescent Sump`, `Crimson Desert Pywel Highlands & Sky-Stone Peaks`.
3. **Tier 3 (Structural & Storyteller Diversity):** `Quarry & Timber-Frame Stronghold` (Teardown stress-coupled masonry), `RimWorld Frontier Scrubland & Ancient Vaults`, `Voxel Overworld & Deep-Slate Karst`, `Golden Erdtree Canopy & Graveyard Plateau`, `DF Haunted / Terrifying Tundra & Savanna`.
- **Anti-Clashing Boundary Law:** Adjacent biomes blend elevation/soil smoothly via continuous noise gradients, but flora, weather cycles, and modular ruin palettes remain strictly biome-locked so alien swamp fungi never bleed into arid highlands.

---

## 3. Seed-Driven Modular Buildings, Dungeons, Ruins & Great Walls

All world structures MUST generate from **combinatorial voxel modules** driven by the world seed so every dungeon, ruin, keep, and wall is unique:

1. **Socketed Voxel Module Library (`Chimera.Core`):**
   - Parametric/voxel modules (halls, corridors, stairwells, ramps, archways, towers, wall segments, gatehouses, bridges, collapsed ruin variants, vertical shafts) with typed **Connection Sockets** (width, height, elevation delta, material palette).
2. **Elevation-Adaptive Stitching:**
   - Modules automatically adapt to terrain slope and Z-level changes (stepped stairs, buttress plinths, retaining walls, arches) so modules clip together cleanly in millions of combinations with zero floating blocks (Law IV).
3. **Strict 4-Pass Generation Pipeline (Priority-Ordered & Budgeted):**
   - **Pass 1 — Macro Placement & Affinity (Priority 1, `<0.4ms`/region):** Structures query `GetSurfaceElevation` + `BiomeId` + Z-level (Great Walls on mountain ridges/chokes; Dwarven/Ruin Dungeons deep underground; Sunken Shrines in Wetlands; Watchtowers on peaks) using deterministic region seed hashes.
   - **Pass 2 — Structural Socket Assembly & Decay (Priority 2, `<0.8ms`/chunk):** Recursive socket clipping + elevation-adaptive stone plinth/buttress grounding (zero floating blocks, Law IV) + weather/erosion decay pass before any entities spawn.
   - **Pass 3 — Enemy & Trap Population (Priority 3, Before Loot):** Spawn biome- and structure-appropriate enemies, patrols, alarm sentries, and mechanical/runic traps first, computing an exact **Threat Score** per room/chamber.
   - **Pass 4 — Causal Loot & Environmental Storytelling (Priority 4):** Loot spawn probability, tier, and storytelling props (e.g., fallen mage + spellbook/arcane chest in magic-gated rooms) scale directly from Pass 3 Threat Score and Pass 1/2 access difficulty—zero unguarded high-tier loot, zero random junk.

---

## 4. Mandatory Movement-Driven Lag & Frame-Budget Testing

- **Rule:** Performance, frame-budget (`<16.66ms`), GC, and meshing tests MUST **never** rely solely on a stationary camera/player.
- **Execution:** Every lag/perf test (including `SimBotPlaytestHarness` and Godot playtests) MUST actively move the player across chunk boundaries, elevation changes, and biome transitions (WASD + sprint + jump + camera rotation), because chunk streaming, LOD transitions, collision queries, and remeshing spikes happen during movement.

---

## 5. Embodied Dwarf Hero: Physical Hands, Hybrid Smooth/Blocky Anatomy & Real 1st-Person Feet

1. **Environment-Aware Physical Hands (1st & 3rd Person):**
   - The Dwarf's hands physically interact with `VoxelWorld`. When walking into a wall or obstacle, the **left hand reaches out to touch/brace against the wall** to shield the face (proximity raycast/spherecast + procedural arm IK + contact pose).
2. **Hybrid Blocky + Smooth 3D Model Fusion:**
   - Combine the crisp blocky voxel rig with the smooth 3D model's organic proportions and silhouette.
   - Implement **articulated fingers and limbs**, **individual bones, tendons, and muscles** (building on `REQ-VEC-04` vector/SDF living anatomy), and **severable body parts** (including **ears**, fingers, and limbs) that detach as real independent physical entities when severed in combat.
3. **Real Visible 1st-Person Feet:**
   - Looking down in 1st person renders the Dwarf's **actual physical feet and legs** (not a fake HUD/overlay), planting on slopes/stairs, deforming mud/snow, and matching 3rd-person locomotion and equipped boots.

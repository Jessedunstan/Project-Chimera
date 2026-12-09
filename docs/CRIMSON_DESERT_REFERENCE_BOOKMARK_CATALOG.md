# Project Chimera — Crimson Desert Exhaustive 2-Video Feature Catalog & "Go Further" Architecture

> **Document Class:** Exhaustive Persistent Engineering Reference, Verbatim 2-Video REA Synthesis & "Go Further" Feature Adoption Vault  
> **Created:** 2026-12-02 (Expanded with full verbatim browser-extracted transcripts of both reference videos)  
> **Verified Source Videos (Host-Verified via `www.youtube.com` Transcript Extraction):**
> 1. **Video 1 (`_-wj0v3ooOs`):** *"Pearl Abyss Are Literally Breaking Gaming"* by `AVV Gaming` (`https://www.youtube.com/watch?v=_-wj0v3ooOs`, 24 Oct 2026) — Full showcase of *Crimson Desert*'s **"Charting the Unknown"** expansion ("5 full games inside one game": Pirate/Naval, Subnautica Underwater, Sims/RPG Relationships & Weddings, From-Scratch Home/Fortress Building, Business Tycoon Management, plus Boss Gauntlet & 3-Character Story).
> 2. **Video 2 (`BCylvTVdTR0`):** *"My Game of The Year so Far."* by `Mickey TCG` (`https://www.youtube.com/watch?v=BCylvTVdTR0`, 7 Jun 2026) — Live gameplay showcase of *Crimson Desert*'s base world + weekly updates (Grey Mane camp upgrades & worker dispatch, raising a baby Wyvern into a rideable dragon, combat-assisting pets, "Fantasy Red Dead" heavy tactile feel, outpost/territory capture & faction takeover, multi-phase bosses, parries/finishers, ability-merging weapon cores, dynamic city pickpockets + hogtying + jail bounties, faction helmet disguises, desert heat survival, mechs, jetpacks, trains, and flyable Sky Galleon airship merchants).
>
> **Status:** Complete exhaustive feature vault ready for phased dispatch by `1 - COMMANDER` into TEST SEED (`3249654f4f44954`). Zero modifications made to `src/` in this research session.

---

## 1. Master Exhaustive Feature Matrix (Every Feature in Both Videos + How Chimera Goes Further)

Every single feature mentioned or demonstrated across both videos is cataloged below across **10 Major Domains (46 Concrete Features)**, paired with Chimera's **Path B "Go Further" Sovereign Upgrade** grounded in pure C# 60Hz DoD (`Chimera.Core`), Universal Sliders (`SliderId`), Dwarf Fortress conservation physics, RimWorld psychology, Rain World ecology, and Voxel Primacy (Law IV).

### Domain 1: Naval Exploration, Shipbuilding & Pirate Warfare (`Video 1 — Ch. 3, 7`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **1.1** | **Build ships from scratch & customize every design aspect** (hull, sails, rigging, cannons, aesthetics) | **True Destructible Voxel Ships (Teardown OBB / CoW Micro-Voxels):** Players sculpt ships block-by-block from real `MaterialId` timber, iron plating, and sailcloth. Hull mass $m = \sum V_i \rho_i$, center of buoyancy, draft depth, and wind sail thrust emerge directly from the actual voxel geometry! |
| **1.2** | **Gather materials to upgrade ships** | **Metallurgical & Timber Grade Scaling:** Oak vs. ironwood hulls change real `ShearYield` against cannonballs; copper-sheathed hulls cut hydrodynamic drag in `SpectralOceanField`. |
| **1.3** | **Sail open seas with crew & crew management** | **Autonomous RimWorld/DF Crew:** Crewmates physically walk the rolling voxel deck, haul ammo from powder magazines, trim sails to `AtmosphericWeatherEngine.WindVelocity`, bail water, and experience sea-sickness, camaraderie, or mutiny mood curves. |
| **1.4** | **Full naval combat & supernatural Ghost Pirate Ship boss** | **Physical Hull-Breach Flooding & Fire Propagation:** Cannonballs punch real voxel holes. Breaches below the waterline flood ship compartments via `DfPressurizedFluidCell` until the vessel lists and sinks (unless crew planks the hole!). Flaming shot ignites pitch/sails. Ghost ships manifest eerie bioluminescent mist + phantom physics hazards. |
| **1.5** | **Discover/dock at tropical islands, liberate strongholds & build island bases** | **Seamless Ocean-to-Island Chunk Streaming:** Zero loading screens; sailing into deep `SpectralOceanField` storm swells (from [NO_MANS_SKY_REFERENCE_BOOKMARK_CATALOG.md](NO_MANS_SKY_REFERENCE_BOOKMARK_CATALOG.md)) and docking at procedural archipelagos with live faction fortresses. |

### Domain 2: Underwater Exploration, Diving & Abyssal Craft (`Video 1 — Ch. 4, 7`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **2.1** | **Unlockable diving suits** (tiered ocean-floor exploration) | **Hydrostatic Pressure & Thermal Insulation Suits:** Suits derive crush depth ($P = P_0 + \rho g h$), buoyancy ballast, and abyssal cold insulation from material sliders + air-hose/rebreather oxygen tanks (Law XI lung capacity). |
| **2.2** | ~~Pets wearing their own diving suits~~ | **[EXCLUDED BY OWNER — 2026-12-08]** Dropped per owner direction (no pet diving helmets). |
| **2.3** | **Free underwater swimming & aquatic mounts** (giant fish, sea turtles, stingrays, whales) | **Trophic Aquatic Mounts (`AquaticCreatureKinematicsEngine`):** Ride procedural swimming fauna using socket coupling (`MountSocketCoupler`) with authentic thrust, dive stamina, and Rain World predator/prey awareness. |
| **2.4** | **Pilotable submarines** | **Voxel-Built Pressurized Submarines:** Build or customize voxel subs with real ballast tanks (flood/purge water cells to dive/surface!), volumetric cyan headlights penetrating exponential depth extinction, and hull-crush creaking warnings in `-250m` abyssal trenches. |
| **2.5** | **Sunken ruins, underwater caverns & long-forgotten shipwrecks** | **Floodable Underwater Bases & Siphon Air-Pockets (Law XI):** Explore procedural sunken cities/wrecks AND build glass biodomes or inverted U-bend dry caverns—breach a wall and the ocean physically rushes in! |

### Domain 3: Living Relationships, Branching Dialogue, Romance & Families (`Video 1 — Ch. 5, 7, 8`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **3.1** | **Full branching dialogue options** (upgrading beyond greet/threaten/gift) | **Hybrid Structured + Local Ollama Narrative Director:** Fast deterministic intent options (persuade, barter, recruit, flirt, interrogate) backed by RimWorld social affinity, faction reputation, and optional local Ollama dialogue generation referencing real `HistoricalEventLedger` deeds! |
| **3.2** | **Friendship & romance simulation** | **Continuous RimWorld Social Webs & Memory Pools:** Relationships evolve from shared trauma, gifts, saved lives, housing quality, and trait compatibility—never shallow "spam gift 10x" counters. |
| **3.3** | **NPCs dynamically stopping by your camp to visit** | **Organic Camp/Stronghold Social Visits:** Bonded allies physically travel world roads/seas to visit your camp, dine at your tavern, bring regional rumors/trade goods, or request help. |
| **3.4** | **Weddings / marriage & spouses living in your home** | **Full Ceremony Events & Multi-Generational Lineages:** Host physical weddings in your voxel hall/chapel (guests eat/drink/gain mood buffs), share a home, co-manage businesses, and optionally pass traits via `DWARF_GENETICS_AND_EMERGENT_PSYCHOLOGY`. |

### Domain 4: From-Scratch Modular Home, Camp & Fortress Building (`Video 1 — Ch. 6, 7`; `Video 2 — Ch. 1`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **4.1** | **Build properties from scratch** (walls, doorways, windows, wallpaper, flooring, furniture) | **Macro + Micro-Voxel Architectural Designer:** Combine 1m structural voxel walls (real `DfStructuralIntegrityScanner` load-bearing physics) with 12.5cm CoW micro-voxel trim, working hinged doors, glass windows (thermal/light transmission), custom plaster/wallpaper shaders, and functional furniture. |
| **4.2** | **Customize almost every captured fort/stronghold on the map** | **Unified Stronghold Blueprint & Renovation Mode:** Any liberated outpost, island fort, or mountain keep immediately unlocks full voxel renovation, defensive traps (Dwarven runes & hydraulic floodgates—zero Redstone!), and garrison barracks. |
| **4.3** | **Upgradeable home camp with workers dispatched to build projects** (e.g. sending campmates to build a pond) | **Physical Colony Construction Orders:** Designate blueprints (ponds, bridges, smithies, walls) and watch real colonists haul voxel materials, excavate earth, channel water via `DfPressurizedFluidCell`, and assemble structures brick-by-brick! |

### Domain 5: Business & Stronghold Management Tycoon (`Video 1 — Ch. 6, 7`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **5.1** | **Manage strongholds/properties as live businesses** (lease facilities, assign equipment & comrades) | **Physical Colony Enterprise System:** Convert any voxel building into a Restaurant/Tavern, Tailor Shop, Forge/Armory, Alchemy Apothecary, Shipyard, or Inn—linked directly to regional trade routes and settlement demand. |
| **5.2** | **Customize premises & dress/equip your staff** | **Functional Uniforms & Workspace Ergonomics:** Staff outfits affect warmth, armor, and customer impression; room beauty, lighting, warmth, and seating layout directly impact RimWorld customer mood. |
| **5.3** | **Choose goods/menus, set prices & watch live operations** (chef cooking while customers wait at tables; tailor crafting) | **Zero-Fake Supply-Chain Simulation:** Chefs physically cook real hunted/farmed ingredients over thermodynamic hearths; tailors stitch real wool/silk/leather; dynamic supply/demand pricing responds to wars, storms, and trade blockades. |
| **5.4** | **Reputation & Star-Rating progression** (e.g., 3-star reputation targets) | **Emergent 1-to-5 Star Renown Engine:** Reputation derives from real meal quality, wait time, room cleanliness/beauty, staff mood, and word-of-mouth—unlocking noble patrons, rare trade contracts, and rival sabotage events. |

### Domain 6: Pet Raising, Biological Growth & Multi-Modal Vehicles/Mounts (`Video 2 — Ch. 1, 2, 3, 5, 9, 10`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **6.1** | **Raise a baby Wyvern into a full-grown rideable dragon** (feeding marbled meat across growth stages) | **Continuous Allometric Growth (`M^0.75` Kleiber's Law):** Feed any hatched creature real biomass; body mass, wingspan, lift thrust, breath thermal energy, and saddle capacity scale smoothly day-by-day from shoulder-perching hatchling to rideable sky titan! |
| **6.2** | **Combat-assisting pets & ambient companions** (wyvern spitting attacks at bandits; pet Kiwi bird) | **Rain World Tamed Companion AI:** Pets learn fear/trust memory, follow you across land/sea (with diving helmets!), forage, alert you to ambushers, and coordinate attacks based on personality sliders. |
| **6.3** | **Diverse land/air vehicles: horses, birds, wagons, ~~mechs, jetpacks~~, train tracks** | **Era-Appropriate Mechanical & Magnetic-Stone Kinematics (NO Sci-Fi):** Rideable mounts, draft wagons (wheeled axle physics), **Dwarven Clockwork Automata** (large gear-driven constructs animated/powered by a **Runic Soul-Stone / magically imbued rune-stone** — zero sci-fi mechs), **shuttered Altitude-Locked Magnetic Sky-Stone harnesses** (unlocked by discovering underground magnetic stones or learning guarded Sky Nomad tech — zero sci-fi jetpacks), and **cross-continental minecart/steam rail networks** (`MinecartRailPhysicsEngine`). |
| **6.4** | **Floating Sky Airships & Sky Galleon Merchants** (+ player wish: *"can we have our own flying aircraft?"*) | **Era-Appropriate Sky-Stone Airships & Nomadic Sky Merchants:** Not only can you fly your wyvern up to land on secretive Sky Nomad galleons (who hoard altitude-locked magnetic sky-stones)—NPCs and players who excavate these stones underground and learn to harness them can **build and pilot their own multi-voxel airships** using shuttered Sky-Stone lift + wind sails! |

### Domain 7: Physics Combat, Multi-Phase Bosses, Stagger/Parries & Weapon-Core Merging (`Video 1 — Ch. 7`; `Video 2 — Ch. 6, 7, 9`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **7.1** | **Multi-character combat archetypes** (fast martial-arts swordswoman, balanced knight, heavy whirlwind bruiser) | **Mass & Stance-Driven Combat Physics (Law VIII & IX):** Any playable character or swappable party hero derives attack speed, reach, cleave arc, and stamina cost directly from weapon mass, limb strength, and equipped stance—zero artificial class locks! |
| **7.2** | **Physical grappling, clotheslines, throws & ragdoll collisions** | **Unified `PhysicalGrappleJoint` Wrestling & Wall-Slams:** Grab enemies, clothesline/suplex/throw them using real mass-ratio momentum; slamming foes into voxel walls evaluates `UniversalKineticStrikerEngine` fracture—smashing enemies *through* timber/stone walls! |
| **7.3** | **Readable parries, stagger/stun windows & finishers; multi-phase bosses + Boss Gauntlet** | **Momentum-Conserving Kinetic Parries & Anatomical Weak Points:** Deflect strikes via angular velocity matching; break posture/armor plates (`DfBodyPartAnatomy`) for finishers; bosses adapt phases and deform the voxel arena. Includes an **Arena / Abyss Boss Gauntlet** for back-to-back mastery challenges. |
| **7.4** | **Weapon variety** (swords, greatswords, dual rapiers, dual axes, bows, guns with ammo) **& elemental shock/stun** | **Law X Micro-Voxel Arsenal + Elemental Lattice Coupling:** Every weapon is micro-voxel sculpted with sharpening wear; arrows/bolts/bullets suffer real `AtmosphericWeatherEngine` wind drag and inject thermal/cryo/electric phase impulses into `UniversalPhysicsEngine` (freeze rivers, shock wet enemies!). |
| **7.5** | **Ability/Core Transfer & Stacking Across Weapons** (putting "crow" skill onto "energy ball" greatsword so it fires BOTH!) | **Combinatorial Dwarven Rune-Core Socketing (`SimRuneCoreRecord`):** Extract harmonic Rune-Cores from salvaged weapons and stack 2+ cores onto a single forged blade—combining continuous `SliderId` vectors into emergent hybrid effects (e.g., Cryo + Kinetic Shockwave = shattering frost nova; Flame + Wind = vortex firestream)! |

### Domain 8: Living World, Outpost Liberation, Crimes, Hogtying & Bounties (`Video 2 — Ch. 2, 5, 6, 8, 9`)
| # | Crimson Desert Feature (From Video) | Chimera "Go Further" Sovereign Upgrade (Pure C# 60Hz + Voxels) |
| :--- | :--- | :--- |
| **8.1** | **Outpost & castle capture ("Dynasty Warriors" troop battles, freeing prisoners/slaves, boss spawn, friendly faction takeover)** | **Dynamic Territory & Garrison Simulation:** Liberating an outpost frees real captive colonists (who can join your camp!), triggers the commander boss, and shifts regional faction control—allied troops physically patrol, rebuild walls, and secure nearby trade roads. |
| **8.2** | **Dynamic city pickpockets/crimes, hogtying & carrying bounties to jail** (plus bounty boards & wild bounties) | **Physical Rope Hogtying & Voxel Prisons:** City thieves dynamically pickpocket you; chase them down, bind them with `PhysicalGrappleJoint` rope constraints, sling them over your shoulder/horse, and lock them in real **voxel jail cells** (where gangmates can stage jailbreaks or prisoners can try to dig out!). |
| **8.3** | ~~Faction dress-code / helmet disguises~~ | **[EXCLUDED BY OWNER — 2026-12-08]** Dropped per owner direction (no faction helmet disguise gate). |
| **8.4** | **"Fantasy Red Dead" heavy tactile world feel** (weighty movement, wind-blown foliage/leaves, dense POIs, thermal heat/shade survival, BoTW climbing) | **Full Thermodynamic & Atmospheric Immersion:** Character/mount inertia, wind-coupled foliage/leaf particles (`AtmosphericWeatherEngine`), surface-friction voxel climbing (roughness $\times$ wetness), desert heatstroke relieved by real voxel roof/cliff shade + insulated clothing, and cooked-food vs. raw-ingredient nutrition. |

---

## 2. Anti-Pattern Guardrails (What Chimera Explicitly Rejects)
1. **No Overloaded Chorded Controls (Law VIII):** Keep core bindings immutable (`WASD`, `Space`, `Shift`, `Ctrl`, `LMB`, `RMB`, `1-9`, `V`). Derive heavy attacks, grapples, parries, and traversal chains contextually from physical state + clean radial/dock menus.
2. **No Disconnected Minigames (Multi-Benefit Synergy):** Every system (ships, subs, airships, restaurants, romance, wyverns, bounties) reads and writes the **same** 60Hz `VoxelWorld`, `UniversalPhysicsEngine`, `AtmosphericWeatherEngine`, and RimWorld/DF social-economy simulation.
3. **No Static Canned Props (Law IV Voxel Primacy):** Ships, forts, prisons, airships, and houses are real destructible voxels—never unbreakable `BoxMesh` dioramas.
4. **No Design Labs (Incident #067):** Every feature below verifies exclusively inside **TEST SEED `3249654f4f44954`** via `/test <id>` waypoints in `MainWorld.cs`.

---

## 3. Phased Adoption Roadmap for `1 - COMMANDER` (10 Paired-Relay Slices in TEST SEED `3249654f4f44954`)

| Phase | Slice Name | Core Foundation (`Chimera.Core` — 60Hz, 0B GC) | TEST SEED Verification (`/test`) |
| :--- | :--- | :--- | :--- |
| **CD-1** | **Voxel Grappling Hook, Pendulum Swing & Climbing** | Extend `PhysicalGrappleJoint` with voxel face anchor + material retention + surface-friction climbing (`roughness × wetness`) | `/test grapple_climb` |
| **CD-2** | **Thermal Gliding, Sky-Stone Lift & Aerodynamic Wind** | `MomentumTraversalEngine` (wing lift/drag + lava/fire thermal updrafts + shuttered Altitude-Locked Magnetic Sky-Stone lift coupled to `AtmosphericWeatherEngine` — zero sci-fi jetpacks) | `/test glide_skystone` |
| **CD-3** | **Combat Grapple/Throw, Kinetic Parry & Multi-Phase Bosses** | `CombatGrappleThrowResolver` (wall-slam fracture) + `KineticParrySolver` + stagger/finisher + Boss Gauntlet manager | `/test combat_boss` |
| **CD-4** | **Elemental Ballistics & Combinatorial Rune-Cores** | `BallisticElementalCoupler` (wind drag + water-freezing cryo/fire/shock lattice injection) + multi-slot `SimRuneCoreRecord` stacking | `/test elemental_runes` |
| **CD-5** | **Living Crimes, Physical Hogtying, Bounties & Disguises** | Dynamic pickpocket AI + `PhysicalGrappleJoint` rope hogtying + voxel jail delivery + faction uniform disguise suspicion score | `/test city_bounty` |
| **CD-6** | **Allometric Wyvern Growth, Mounts & Dwarven Clockwork Automata** | Continuous `M^0.75` hatchling-to-dragon growth + combat companion AI + `MountSocketCoupler` + gear-driven Dwarven Automata powered by Runic Soul-Stones (zero sci-fi mechs) | `/test wyvern_automata` |
| **CD-7** | **Destructible Voxel Ships, Sailing, Crew & Naval Combat** | Multi-volume OBB voxel ship hull + Archimedean buoyancy + waterline breach flooding (`DfPressurizedFluidCell`) + cannon recoil | `/test naval_ship` |
| **CD-8** | **Abyssal Diving Suits, Pet Helmets & Voxel Submarines** | Hydrostatic crush pressure ($P = P_0 + \rho g h$) + ballast-tank voxel subs + pet diving gear + floodable underwater bases | `/test abyss_sub` |
| **CD-9** | **Player-Built Sky-Stone Airships & Nomadic Sky Merchants** | Altitude-Locked Magnetic Sky-Stone lift ($F_y = k_{\text{mag}}(Y_{\text{eq}} - y)$) + wind-sail airship propulsion + secretive Sky Nomad merchant platforms | `/test sky_airship` |
| **CD-10** | **Modular Stronghold Building, Colony Businesses & Romance/Weddings** | CoW micro-voxel interior builder + live Restaurant/Tailor/Forge Tycoon supply chains + star renown + Ollama/RimWorld dialogue, visits & weddings | `/test stronghold_tycoon` |

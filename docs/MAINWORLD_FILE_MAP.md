# MainWorld file map

`MainWorld` is the Godot scene class of the game. It is one C# `partial class` in 62 files in `src/Chimera.Presentation.Godot/Scripts/World/`. Before 2026-12-10 it was one file of 14,161 lines (about 190,000 tokens). Now no file is above 1,200 lines.

Read this map first. Then open only the files that your task needs.

## Rules

1. **File names:** `MainWorld.<Area>.cs` or `MainWorld.<Area>.<Topic>.cs`. Each file declares `public partial class MainWorld`.
2. **Fields:** the fields of the code from before the split are all in `MainWorld.cs`. A new feature keeps its fields in its own file (as `MainWorld.BuildingMode.cs`, `MainWorld.Combat.cs` and `MainWorld.Elves.cs` do).
3. **Line limit:** a file must stay below 1,500 lines. The test `MainWorldStructureTests.EachMainWorldFile_IsBelowTheLineLimit` fails above the limit. If a file gets near the limit, move one topic into a new file.
4. **Source-text tests:** contract tests and audit scripts read all `MainWorld*.cs` files as one text (`MainWorldSource.ReadAll` in `src/Chimera.Tests/`). A test must not read `MainWorld.cs` alone.
5. **Lane:** the lane rule of `AGENTS.md` for `MainWorld.cs` applies to all `MainWorld*.cs` files.

## How to add a feature

1. Make one new file `MainWorld.<Feature>.cs` for the fields and methods of the feature. `MainWorld.Siege.cs` is a small example.
2. If the feature needs objects at game start, add one call in `_Ready` (`MainWorld.Startup.cs`).
3. If the feature needs work in each frame, add one call in `_Process` (`MainWorld.Process.cs`).
4. If the feature needs a simulation step, add one call in the tick loop (`MainWorld.SimulationWorker.cs`).
5. If the feature has chat commands, add a method `TryHandle<Feature>Command(verb, parts)` in the feature file and one line in `HandleChatCommand` (`MainWorld.Commands.cs`).
6. If the feature has input, add a method `TryHandle<Feature>Input(...)` and one line in `_UnhandledInput` (`MainWorld.Input.cs`).

The result: two agents that work on two features edit different files. They share only the one-line calls in the five dispatcher files.

## Files

### Core

| File | Content |
|---|---|
| `MainWorld.cs` | All fields (the state of the world scene), the nested types, the alert banner, `_ExitTree`, and the session save |

### Game start (`_Ready`)

| File | Content |
|---|---|
| `MainWorld.PauseMenu.cs` | Pause menu: setup, refresh, pause and fullscreen |
| `MainWorld.SceneSetup.cs` | Scene node setup: environment, lighting, HUD, audio, particles and the placement preview nodes |
| `MainWorld.Startup.cs` | Start of the scene: _Ready makes the world, the simulation objects and the scene nodes. Also the test scenario spawn points |
| `MainWorld.WorldGeneration.cs` | First world generation: the shelter, the first terrain chunks and the first cavern ecosystem |
| `MainWorld.Startup.Creatures.cs` | The creature agents, the colonist pawn, the troglodytes and the apex cavern ecology |
| `MainWorld.Startup.Environment.cs` | The weather, the sky creatures, the cavern biomes, the colonist logistics and the SimBot scout |
| `MainWorld.Startup.Machinery.cs` | The shelter mechanisms, the machinery, the simulation grids, the shafts and the minecart rail circuit |
| `MainWorld.Startup.Menus.cs` | The hero menus, the command chat and the narrative director |
| `MainWorld.Startup.Presentation.cs` | The hero kinematics, the first render snapshot, the voxel presentation and the camera |
| `MainWorld.Startup.Shelter.cs` | The showcase barn, the shelter crate, the hero backpack, the shelter workstations and the hydrology anchors |
| `MainWorld.Phase5SheathProps.cs` | Phase 5 hybrid AAA sheath + destructible micro-voxel props and `/sheath` Command Chat spawner |
| `MainWorld.Startup.WorldGen.cs` | The world config, the world generators, the voxel world and the player spawn point |

### Each frame (`_Process`, `_PhysicsProcess`)

| File | Content |
|---|---|
| `MainWorld.HeroPhysics.cs` | Hero physics on the main thread (_PhysicsProcess) and teleport with chunk prewarm |
| `MainWorld.Placement.cs` | Block placement preview in the Hero and Commander views |
| `MainWorld.Process.cs` | The frame update (_Process): applies simulation results to the scene, updates the HUD and runs the proof captures |
| `MainWorld.Process.Actors.cs` | Frame hooks for creatures, colonists, SimBots, the spore light, pawn rigs and speech bubbles |
| `MainWorld.Process.Atmosphere.cs` | Frame hooks for the cavern and surface atmosphere, fog and clouds |
| `MainWorld.Process.Audio.cs` | Frame hooks for music and the procedural rumble audio |
| `MainWorld.Process.DebugOverlay.cs` | Frame hooks for the F3 debug overlay text |
| `MainWorld.Process.Hero.cs` | Frame hooks for hero input, minecart riding, fluid and cave-in events, and the cutaway slice |
| `MainWorld.Process.Hud.cs` | Frame hooks for the crosshair, inventory telemetry, hotbar label, compass and minimap |
| `MainWorld.Process.ProofCaptures.cs` | Frame hooks for the automated proof captures and the headless auto-quit |
| `MainWorld.Process.Streaming.cs` | Frame hooks for chunk streaming, waypoint beacons, the Detonate bridge and the chunk mesh handoff |
| `MainWorld.Process.Weather.cs` | Frame hooks for weather particles and the rain hazard cycle |

### Simulation worker (60 Hz)

| File | Content |
|---|---|
| `MainWorld.Colonists.cs` | Colonist and troglodyte simulation steps, dialogue and barter |
| `MainWorld.SimulationWorker.cs` | The simulation worker thread: the 60 Hz tick loop that steps all Core engines and publishes the render snapshot |

### Player input (`_UnhandledInput`)

| File | Content |
|---|---|
| `MainWorld.Input.cs` | Player input: _UnhandledInput (keys, mouse, hotbar, interactions) and the Z-slice controls |
| `MainWorld.Interactions.cs` | Hero interactions with stations and objects: forge, furnace, alembic, trade depot, sluice, crops, ale, gas mask, tincture, containers, gears, hoist, minecart, dark slab |
| `MainWorld.Mining.cs` | Hero mining: the striker, the strike on a voxel, and the effects of a strike (avalanche, sound, cracks, ceiling safety) |
| `MainWorld.Input.Interactions.cs` | Right-click input hooks of _UnhandledInput: spell cast, entities, items, stations |
| `MainWorld.Input.Keyboard.cs` | Keyboard input hooks of _UnhandledInput: modals, pause, global shortcuts, hotbar keys |
| `MainWorld.Input.Mouse.cs` | Mouse input hooks of _UnhandledInput: Commander drag, Hero release and wheel, left click |
| `MainWorld.Input.Placement.cs` | Right-click placement hooks of _UnhandledInput: checks, materials, bucket, crucible, crops, blocks |

### Command Chat (`HandleChatCommand`)

| File | Content |
|---|---|
| `MainWorld.Commands.cs` | HandleChatCommand sends each chat command to its handler |
| `MainWorld.Commands.Audio.cs` | Voice narration, music, master volume and sound effects |
| `MainWorld.Commands.Colony.cs` | Colonist logistics, blueprints, stockpiles and elves |
| `MainWorld.Commands.Creature.cs` | Beasts, lizards, evolution and sky creatures |
| `MainWorld.Commands.Debug.cs` | SimBot playtest reports, frame rate and the pause menu |
| `MainWorld.Commands.Dialogue.cs` | Dialogue, teaching, world history and grimoire lore |
| `MainWorld.Commands.Item.cs` | Brewing, strange moods, Shattered Spire shards and spells |
| `MainWorld.Commands.Machine.cs` | Minecarts, gears, power, hoists and vertical shafts |
| `MainWorld.Commands.Physics.cs` | Physics, geology and kinematics readouts |
| `MainWorld.Commands.Rendering.cs` | The mesher, Z-slice, camera, speed, wireframe and beacons |
| `MainWorld.Commands.Siege.cs` | The drawbridge, siege engines and trade |
| `MainWorld.Commands.Teleport.cs` | Teleport, cavern biome travel and test scenarios |
| `MainWorld.Commands.World.cs` | Weather, chasms, detonation, tornadoes and the plank deck |
| `MainWorld.History.cs` | /history: the chronicle of the realms that rose and fell before play, the eras of one realm line, and the nearest ruins; voxel ruins placed at world start (`PlaceHistoricalRuins`), `--capture-ruins-proof` |

### Features

| File | Content |
|---|---|
| `MainWorld.Beasts.cs` | Forgotten Beasts, Hero syndromes, necromantic thralls and the grimoire |
| `MainWorld.BuildingMode.cs` | Commander Building Mode: blueprints, aether ghost, placement, builder crew |
| `MainWorld.ColonistTalk.cs` | The colonist answers a spoken or typed question from its real state, in a speech bubble |
| `MainWorld.Crab.cs` | Giant crab: worker step of the walker and nomad route, published pose, deck replica, Hero riding, `/crab` commands |
| `MainWorld.Economy.cs` | NPC market economy: start-up build and 2,000-year history run, worker step at 1 Hz, depot market board and Hero sales and purchases, `/market` commands, caravan merchants, air bladder breath bonus |
| `MainWorld.EconomyProof.cs` | Proof capture `--capture-economy-proof`: depot market board, a grain sale lowers the price, a caravan merchant sets out, the sea merchant sells a Diver Air Bladder, a dive with the longer breath, the 2,000-year summary |
| `MainWorld.MerchantStores.cs` | Merchant stores as real voxels: start-up plans the stores of the present-day plots and attaches them to chunk generation, the worker follows the economy each second and builds new or grown stores over ticks, no trees on store land, `/market stores`, `/market store <n>`, `/market expand <n>` |
| `MainWorld.MageMerchant.cs` | Wandering mage merchants and rune enchanting: the mage on the market board, `/market mage`, `/enchant <item>` (the Hero holds still; the worker sets the rune and recounts the air bladder breath), start-up mage log |
| `MainWorld.MageMerchantProof.cs` | Proof capture `--capture-mage-merchant-proof`: find the mage, travel to its market, no stone no enchant, buy a rune stone (coin, stock, price), enchant an air bladder, a dive with the longer breath |
| `MainWorld.MarketBodies.cs` | Bodies of the market model: each frame a storekeeper behind the counter of its store while it is at home, a wandering mage at its market or on the road (humanoid voxel rig, trade tint, label) |
| `MainWorld.EconomyRound4Proof.cs` | Proof capture `--capture-economy-round4-proof`: far-light torch rune (light range), lodestone shard rune (lift and weight), the backpack save format in memory, the storekeeper behind its counter and a trade there, the mage body on the road and at its market |
| `MainWorld.MerchantStoresProof.cs` | Proof capture `--capture-voxel-stores-proof`: a store from the economy state, its voxels against the plan, door and headroom, a purchase at the counter inside, an expansion that grows the store |
| `MainWorld.CrabProof.cs` | Proof capture `--capture-crab-proof`: the crab walks on real terrain, the Hero rides the deck, a block is built on the deck |
| `MainWorld.Possession.cs` | Creature possession: `/possess`, `/adapt`, `/offspring`, `/cling on\|off\|status` (wall and ceiling walking); worker step of the controlled creature instead of its AI, key routing (the Hero stands idle), third-person follow camera and HUD strip |
| `MainWorld.PressurizedHydrology.cs` | Unified `DfPressurizedHydrologyEngine` 24x20x24 worker step, `VoxelWorld` mining/placement coupling, `WorldRenderSnapshot.PressurizedHydrology` telemetry, blowout splash VFX, and `/pressurized`, `/surge`, `/breach` commands |
| `MainWorld.RadialHollowEarth.cs` | Playable 360-degree Radial Hollow Earth mode (`--radial-hollow-earth`), `HollowEarthSimulationLoop` + `RadialGravityCollider` worker/render bridge, 2-block radial inward clearance spawn, and `--capture-radial-hollow-earth-proof` |
| `MainWorld.PossessionProof.cs` | Proof capture `--capture-possession-proof` (possess, measured run, eat, adapt, offspring, release) and the self-test checks `possession_roundtrip*` |
| `MainWorld.CreatureFlight.cs` | Creature flight: `/adapt wings` (worker), `/fly status\|on\|off`, the flight HUD part, the wing micro-voxels on the possessed creature model, the chunk streaming anchor and the pawn draw range on the possessed body, and the idle Hero wait while its ground chunk is not loaded |
| `MainWorld.CreatureFlightProof.cs` | Proof capture `--capture-creature-flight-proof` (too heavy Red Apex, White Lizard buys wings, take-off, climb, set distance, glide, landing, streaming, energy) |
| `MainWorld.CreaturesRound5Proof.cs` | Proof capture `--capture-creatures-round5-proof` (Hero and White Lizard chunks unload and the bodies hold, fly back, same place; AI Cyan brakes a fall with genome wings; White buys wings, offspring keeps them by genome; Red Apex climbs with wings as legs) |
| `MainWorld.WallWalkingProof.cs` | Proof capture `--capture-wall-walking-proof` (a wall with a roof found near the White Lizard, walk there, floor to wall, wall to ceiling, hang, Space lets go, land, step cost) |
| `MainWorld.SkyIsland.cs` | Sailing sky island: worker step of the free Shattered Spire island, published pose, replica grid, Hero riding and helm, `/island` commands |
| `MainWorld.SkyIslandProof.cs` | Proof capture `--capture-sailing-island-proof`: board, sail, turn, build under way, jump off and land |
| `MainWorld.TreeFelling.cs` | Tree felling: worker chop queue and fall step (`TreeFellingEngine`), crab push, Hero hit, falling-body presenter, splash on landing |
| `MainWorld.TreeFellProof.cs` | Proof capture `--capture-tree-fall-proof`: chop a real tree until it falls, crab push, a fall into water |
| `MainWorld.TreeLeavesProof.cs` | Proof capture `--capture-tree-leaves-proof`: leaf materials of 2 surface tree species, mine a leaf (no mushroom), fell a tree (the crown comes down) |
| `MainWorld.FoveaProof.cs` | Proof capture `--capture-fovea-proof`: triangle counts and pictures with foveated mesh detail on and off |
| `MainWorld.ColonistHauling.cs` | Colonist haul and harvest results for the player: deliveries, loads put down, refusals |
| `MainWorld.Combat.cs` | Anatomical combat damage on the Hero, bleeding, and the respawn |
| `MainWorld.Afterlife.cs` | The fate of the Hero: dying, the Earth Forge encounter, the Ember-Heart Amulet, the spirit and a companion host, the healing touch, amulet theft, `/fate` |
| `MainWorld.AfterlifeProof.cs` | Proof capture `--capture-afterlife-proof`: mortal wounds, both fate paths, pause, healing touch, true death, backup offer |
| `MainWorld.AfterlifeHost.cs` | The host body of the spirit path: strikes reach the Hero, the host or nobody; companion wounds bleed and heal; host health copies; `/fate host` |
| `MainWorld.AfterlifeHostProof.cs` | Proof capture `--capture-afterlife-host-proof`: a free spirit has no tools, a host digs, a strike hurts the host, the wound stays, a downed host throws the spirit out |
| `MainWorld.AutoSave.cs` | Auto-save only: interval and event saves, the backup ring, the offer after quick deaths or a sealed-in Hero |
| `MainWorld.Companions.cs` | The 7 pledged companions: roster, oath, habitation, `/companions` and `/pledge` |
| `MainWorld.Creatures.cs` | Sky creatures, lizards and the evolution test creatures |
| `MainWorld.Ecology.cs` | Cavern ecology: the hazard cycle, lizard den trips, camouflage, and the proof capture `--capture-cavern-ecology-proof` |
| `MainWorld.Elves.cs` | The Elves of the giant redwoods: settlement plan, growth, presenter |
| `MainWorld.Evolution.cs` | Lineage evolution at start-up (dwarf holds, elf grove) and the `/evolution` command |
| `MainWorld.Faith.cs` | Faith power: prayer at the altar, sacrifice, blessings, and the ritual |
| `MainWorld.FlumeVoxels.cs` | Sluice flume voxels: the main thread sends the flume state, the worker writes the voxels |
| `MainWorld.Fovea.cs` | Foveated mesh detail: the observer state from the camera, chunk level selection, `/fovea` |
| `MainWorld.Grapple.cs` | Grappling hook, rope swing and reel, and surface-friction climbing: `/grapple`, `/climb` |
| `MainWorld.HeroInventory.cs` | Hero backpack and shelter crate commands: the worker applies them, the main thread reads the published copies |
| `MainWorld.Castle.cs` | The Human castle: site and plan on a background task, builders on the simulation worker, `/castle` |
| `MainWorld.HaulHarvestProof.cs` | Proof capture `--capture-haul-harvest-proof`: a colonist hauls a block and harvests a crop into the stockpile |
| `MainWorld.HeroFlora.cs` | Hero crop harvest and planting: main thread -> worker request queue, result back to the main thread |
| `MainWorld.Narrative.cs` | Narrative director, speech audio and the storyteller |
| `MainWorld.Siege.cs` | Drawbridge and siege engines |
| `MainWorld.Trade.cs` | Trade and diplomacy |
| `MainWorld.Voice.cs` | Voice and plain-sentence input: intent to Command Chat command, and spoken answers |
| `MainWorld.Workshops.cs` | Brewing and artifact workshops, and the mood command |
| `MainWorld.Phase4RefinedMarkets.cs` | Phase 4 refined material pipeline, minimal workstations, Golden-Angle spiral market bubbles, and grounded Legendary Master rumors (`/refine`, `/bubbles`, `/rumor`, `/masters`, `/master learn`) |
| `MainWorld.ProjectGodSites.cs` | PROJECT GOD test seed sites (`nature_foundry`, `bot_neuro_arena`, `snow_test`, `geothermal_geyser`, `creature_bestiary`), `TestSeedSiteRegistry`, [F6] `TestSeedNavigatorOverlay`, `InitProjectGodSites`, `StepProjectGodSites`, `RenderProjectGodSites`, `TryHandleProjectGodSitesCommand` (`/follow_bot`, `/erupt`, `/snowman_test`, `/sites`, `/chop`, `/spawn_bot`, etc.) |
| `MainWorld.Cd5To10AndOcean.cs` | CD-5..CD-10 (`PickpocketAndJailEngine`, `AllometricWyvernState`, `BrassBathysphereState`, `SkyStoneAirshipState`) & `SpectralOceanField.SampleShoalingAndSolitonWave` 60Hz worker/snapshot bridge, procedural CW `CullModeEnum.Back` rendering, and `/pickpocket`, `/jail`, `/wyvern`, `/bathysphere`, `/divingbell`, `/skyship`, `/ocean_soliton` commands |
| `MainWorld.AssetStudioGraduated.cs` | Phase B Cluster 5 Graduation: `HumanoidAnatomy` (wearable pockets, dental arcade, craniofacial morphs, hand rigs, 2-bone IK, severed gibs), `ContinuousVoxelSliders` terrain + 0..255 hydrology, Dwarven `SplattingAvatar` turntable, and presentation node setup |
| `MainWorld.AssetStudioCatalogs.cs` | Graduated AssetStudio P1/CD (25 models) and Stage 5 creature rig (16 species) catalog caches, mesh/node spawners, full-catalog gallery, Blockbench `.bbmodel` export, showcase presentation rebuilders, and `/assetstudio` + `/bbmodel` Command Chat handlers |

### Proof captures

| File | Content |
|---|---|
| `MainWorld.CombatProof.cs` | Proof capture `--capture-combat-proof` |
| `MainWorld.ScaffoldProof.cs` | Proof capture `--capture-scaffold-proof`: builders build higher than their reach with a scaffold, and quarry a short material |
| `MainWorld.ElvesProof.cs` | Proof capture `--capture-elven-canopy-proof` |
| `MainWorld.CompanionsProof.cs` | Proof capture `--capture-companions-proof` |
| `MainWorld.FaithProof.cs` | Proof capture `--capture-faith-proof` |
| `MainWorld.VoiceProof.cs` | Proof capture `--capture-voice-proof` |
| `MainWorld.TeleportStreaming.cs` | Chunk streaming priority (surface band first), the teleport streaming watch (log of the seconds until each ring is complete) and proof capture `--capture-teleport-streaming-proof` |
| `MainWorld.ProofArgs.cs` | Command line arguments for automated proof captures, and the helpers that all proof captures share |
| `MainWorld.RemeshDiagnostics.cs` | One counter for each system that asks for a chunk remesh; `--log-remesh-writers` logs the counts and the chunk meshes per second every 10 s |
| `MainWorld.FrameProfiler.cs` | Frame profiler for capture runs; `--log-frame-sections` logs the mean and worst time of each top-level `_Process` and `_PhysicsProcess` section, the voxel presentation, and the render time every 10 s, plus frames over budget, main thread allocation by section, GC counts and the slowest frame split |
| `MainWorld.SliderArgs.cs` | `--slider=<SliderIdName>=<value>` command line overrides, read at the start of `_Ready`; the chunk streaming settings (sliders 701-707) read them |
| `MainWorld.VisualParity.cs` | Proof capture `--capture-visual-parity-proof` (three fixed views) |
| `MainWorld.VisualAuditProof.cs` | Proof capture `--capture-visual-audit-proof`: views of a tree, a sky island, the summit, the shelter, the castle keep, the barn, a shore and a cavern, found from the world; then a frame time hold |
| `MainWorld.Proofs.Systems.cs` | Drainage, colonist thought, lizard, framing, mechanisms, spore light, runesmithing, minecart switch, cable hoist, gear assembly, steam vent, acoustics |
| `MainWorld.Proofs.Workshops.cs` | Matrix relay, hotbar, minimap, container, forge, smelting, alembic, pharmacokinetics, spore mask, sunken sea, trade depot, thermocouple, crossbow |
| `MainWorld.Proofs.World.cs` | Weather, clouds, sim bots, landscape, detonate, tornado, slurry, cavern reverb, geyser, talus avalanche, dual contour, magic sliders, history tour, micro voxels, atmosphere, horizon, fog of war |
| `MainWorld.SelfTest.cs` | In-game self-test `--self-test`: runtime checks on live objects (ground, ticks, chunk meshes, shelter voxels, colonist, chat commands, pause), exit code 0 or 1 |
| `MainWorld.SelfTest.Fate.cs` | Self-test check `mortal_wound_offers_fate`: a mortal wound, the encounter, [P] pause, the amulet, no write to the player's session |

## How the split was checked

- **Stage 1 (methods moved into files):** a script moved each method with its comments. The set of class members before and after was identical (755 members, 569,544 non-space characters).
- **Stage 2 (four methods of about 1,000 lines split into hooks):** `_Ready`, `_Process`, `_UnhandledInput` and `HandleChatCommand`. For each, a script put the hook bodies back in place of the calls and compared the tokens with the original. `_Ready` and `_Process`: no difference. `_UnhandledInput`: the only difference is `return true;` for each original `return;` and `return false;` at the end of each hook. `HandleChatCommand`: all 69 switch sections (192 labels) are identical.
- **Not done:** fields were not moved to the feature files, because the order of field initializers across files could change.

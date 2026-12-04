# Welcome to Project Chimera, Shaun! — Master Vision & Engineer's Field Guide

> **The Pitch:** *Dwarf Fortress* × *Minecraft* × *Crimson Desert* × *Rain World* × *RimWorld* — a pure C# 60Hz deterministic simulation (`Chimera.Core`) paired with a Godot 4.7.2 (Vulkan Forward+) presentation layer.
>
> **Your Creative Mandate:** You have **full creative freedom** here. Propose ideas, invent a race and its society, design new creatures, add whole systems, or improve anything you touch.

---

## 0. What to Download & How to Set It Up (Step-by-Step)

### Prerequisites to Install on Your PC
1. **Git:** https://git-scm.com/downloads
2. **.NET 8 SDK (x64):** https://dotnet.microsoft.com/download/dotnet/8.0 (required to compile `Chimera.Core` and run `dotnet test Chimera.sln`).
3. **Godot Engine (.NET / Mono Edition — v4.x, project targets Godot 4.7.2 Mono):** https://godotengine.org/download/ (make sure you download the **.NET** build, not standard GDScript-only).
4. **Antigravity IDE** (if using AI-assisted coding with our `.agents/skills/` and optional `GEMINI.md` config pack).
5. *(Optional, for local AI NPC/Narrator testing)* **Ollama:** https://ollama.com/download — then run `ollama pull llama3` so `http://localhost:11434` serves the Narrative Director.

### Clone, Branch & First Boot
```powershell
# 1. Clone the repository (after Jesse adds your GitHub username as a Collaborator)
git clone https://github.com/Jessedunstan/Project-Chimera.git
cd "Project-Chimera"

# 2. Create an isolated worktree/branch for your work so you never clash with main
git worktree add ..\Chimera-weekend -b weekend/guest
cd ..\Chimera-weekend

# 3. Restore, build, and verify all tests pass
dotnet restore Chimera.sln
dotnet test Chimera.sln

# 4. Boot the game in Godot (or verify headless first)
cd src\Chimera.Presentation.Godot
godot --headless --quit --verbose
# Or open src\Chimera.Presentation.Godot\project.godot in the Godot .NET editor and press F5!
# Live testing always uses TEST SEED: 3249654f4f44954

# 5. (Optional) Launch the headless 60Hz Observatory dashboard (http://localhost:7777)
dotnet run --project tools\Chimera.Observatory\Chimera.Observatory.csproj
```

---

## 1. Immediate Short-Term Goals (What We Are Pushing For Right Now)

If you want to jump straight into what matters **right now**, here are our immediate short-term targets (full dependency breakdown in `docs/PROJECT_GOALS_AND_TODO.md`):

1. **Honest Gap Manifest & Stronger Tests:** Upgrade `FEATURE_GAP_MANIFEST.json` so `LIVE` requires real Godot Presentation wiring + tests, and convert the 44 static-scan tests in `src/Chimera.Tests` into real runtime behavioral tests + 10,000-tick chaos fuzzing.
2. **Commander Building Mode (`[V]` Key):** Wire blueprint stamping (`BlueprintCatalog` + `ColonyDesignationRegistry`) and AI companion hauling/building (`PawnJobDriver3D` + `ColonistLogisticsEngine`) so your 7 pledged companions actually build and inhabit your settlement.
3. **Voice-to-Sim & NPC LLM Humanizer:** Build the Semantic Synonym & Entity Resolver (so saying *"hat"* resolves to `"cap"` or referencing any ground item like a *"severed ear"* works), wire `VoiceCommandParser` into `MainWorld.cs`, and humanize NPC speech via Ollama weighted by personality trait sliders.
4. **Turn On Unwired Core Systems:** Wire `DfAnatomicalDamageEvaluator` into live combat, Rain World `VoxelChromaticCamouflageEngine` / `AntiDenDisasterBehavior` into creatures, and `CavernFlora` harvesting.
5. **History & Religion Scaling:** Scale pre-play history from ~250 years toward 2,000+ years and add prayer/sacrifice power scaling to `IdeoligionDogmaAndRituals`.

---

## 2. The Vision & Direction (Where We Are Going)

1. **Simulation First (`Chimera.Core`), Presentation Second (`Chimera.Presentation.Godot`):**
   - Everything real happens in pure C# (`Chimera.Core`) with **zero references to Godot**. Godot is strictly a visual/audio presenter reading immutable lock-free snapshots (`DoubleBufferedSnapshot<T>`).
   - Fixed discrete ticks (`60Hz` micro-ticks, `1Hz` sim ticks, macro ticks; variable `delta` is banned in Core) and **0-byte steady-state GC allocation** using unmanaged structs and `Span<T>`.
2. **Total Emergence, Zero Hardcoding:**
   - Almost every system—materials, evolution, magic, weather, psychology, personality—is driven by **connected continuous sliders** (`SliderId : ushort` `1..556`) with weights like a neural net. Adjusting one slider ripples naturally through connected systems.
   - **No magical spawning:** Things and events do not pop out of thin air unless a character actually casts a conjuring spell.
3. **Quantum States & Predictive-Brain Rendering:**
   - Ground and terrain are stored as **continuous percentage blends** (rock + dirt + gravel + moisture + temperature via `VoxelSliderVector`) and only **quantize into discrete 12.5cm micro-voxels** (`MicroVoxelBrick8x8x8`) when fractured, mined, or inspected up close.
   - The presentation layer is designed to mimic the human brain: coarse predictive approximations in the periphery, collapsing into full micro-voxel detail under foveal focus.
4. **2,000+ Years of Living History, Evolution & Belief-Powered Religion:**
   - Before you spawn, the world runs a deep historical timeline where creatures evolve and adapt, civilizations rise and fall, and people form **religions**.
   - Faiths generate real power through belief, prayer, commitment, and sacrifice, bestowing unique faith-specific powers.
5. **Dual-Mode Gameplay (Hero Mode ↔ `V` Commander Mode):**
   - **First-Person Hero Mode:** Start as a random, custom, or historical character from the timeline. Travel, take quests, fight, trade, and gather **7 pledged companions**.
   - **Commander Mode (Press `V`):** Switch to an isometric tactical/building view (*Dwarf Fortress* / *RimWorld* / roaming-beast nomad style) where your pledged companions build from blueprints, inhabit your settlement, and fight with DF-level anatomical brutality (e.g., ripping out eyes and eating them to terrify enemies).
6. **Diverse Races, Societies & Ecosystem Loops:**
   - **Dwarves** (deep fortresses, magma, forging, hydrology), **Elves** (colossal living giant-tree societies), **Humans** (grand castles), **Nomad Beast-Tamers** (living and building on **giant roaming crabs** and flying creatures that migrate and raid), **Goblins & Giants**, plus **your own custom race/society** if you want to build one from scratch.
   - Full ecosystem food webs, trade, romance, and predator/prey/mount loops.

---

## 3. Complete Map of What Is Already Built vs. What Needs Building

*(Verified directly from `src/`, `tools/`, and `docs/` on disk.)*

### A. Built & Wired into Live Gameplay (`Chimera.Core` + `Chimera.Presentation.Godot`)
- **WorldGen & Infinite Voxels:** 16×16×16 chunk streaming, 36 biomes (incl. Pandora sky islands, 110m Redwoods, 3 DF cavern tiers), Quilez domain-warped terrain, hydrostatic rivers/floodplains, Dual Contouring + `AdaptiveOctreeQefCollapser` (Level-2 4×4×4 LOD), and 12.5cm `MicroVoxelBrick8x8x8` CoW carving.
- **Hybrid Detonate × Teardown Destruction:** Load-bearing joint graphs (hinges, nails, steel bolts, mortise-tenon), blast shockwaves, Rankine vortex tornadoes with aerodynamic canopy-sail bending, and connected-component tree/canopy collapse.
- **Materials & Magic (`[Q]` / `[M]`):** `MaterialRegistry` (85+ materials with density, specific heat, melting/boiling points, and mechanical yield tensors in **kPa**), `SpellcraftingMatrixModal` (10 continuous sliders + live 3D preview), and `ArcaneHotbarController`.
- **Weather, Hydrology, Thermal & Acoustics:** 2D/3D barometric & orographic weather, pressurized hydrology & mud-silt deposition, magma-obsidian quenching + geothermal geysers, 3D FDTD volumetric acoustics & binaural raytracing, Mohr-Coulomb granular landslides, and procedural C418/Rain World modal synth music.
- **Narrative Director & TTS:** Local Ollama `DirectorOrchestrator` (async JSON beats + Cassandra/Randy/Phoebe tension curves) and Godot OS SAPI TTS (`/voice`).
- **Developer Tools (`tools/`):** `Chimera.Observatory` (`localhost:7777` live 60Hz headless world + 1x–1000x tick warp + 64 SimBots + heatmap), `ChimeraCartographer` (seed/formation finder), and `Chimera.SimRunner`.

### B. Built in Core / Staging — Ready to Wire into Gameplay
- **DF Anatomical Combat:** `DfBodyPartAnatomy`, `DfTissueLayer`, `DfAnatomicalDamageEvaluator`, `DfTwistingBiteEvaluator` (0 references in Presentation yet!).
- **Rain World Creature Behaviors:** `VoxelChromaticCamouflageEngine`, `AntiDenDisasterBehavior`, `DynamicCreatureStateMachine`, `InvertedUBendBurrow`.
- **Emergent Genetics, Cognition & Folklore:** `DwarfGenome` (52B), `AtavisticJunkDnaEngine` (dormant gills/tapetum lucidum/echolocation un-silencing under stress), `TriadicInnerSenate` (Pioneer/Guardian/Arbiter + "Hangry" skew), `ActiveInferenceCuriosityEngine` (Friston Free Energy), `ColonyWisdomLedger` (forgetting curve + tavern story spread), `AffordanceConceptClassifier` (`ProtoLexeme` emergent proto-language), `MultiSpeciesGenome`, and `MutagenRadiationField`.
- **Dwarven Industry, Minecarts & Hazards:** `DfBrewingEngine`, `DfArtifactWorkshopEngine` (`DfStrangeMoodState`), `MinecartRailPhysicsEngine`, `MinecartCableHoistPhysicsEngine`, `OvershotWaterwheelKineticsEngine`, `DfNecromancyEngine` (reanimated severed heads/hands), `ThermalStackAirwaySolver` (CO2 choke damp + canary/torch), `DfBeastGenerator`, `DfSyndromeEngine`, and `SynopticStreamgraphSampler`.

### C. Major Open Systems & Priority Build Targets
1. **Voice-to-Sim, DF Semantic Synonym Translator & Local LLM NPC Humanizer** *(currently partial/unwired)*:
   - **What exists:** `VoiceCommandParser.cs` (13 keyword actions, **not wired** to `MainWorld.cs`), `SpeechNarrationFormatter.cs`, `OllamaClient.cs` (used only by the narrator director, not NPCs), and `AdventureSocialDialogueEngine.cs` (13 hardcoded templates).
   - **What to build from scratch:**
     - Live mic/Whisper STT input wired into `MainWorld.cs`.
     - **DF Speech & Semantic Synonym Hook Engine:** Translates natural player speech into sim-authoritative entities/items/materials (e.g., if you say *"hat"* and the game registers *"cap"*, or if you reference any ground item like a *"severed ear"*, it resolves via synonyms to `SimItemArchetypeRegistry` / `DfBodyPartAnatomy` / `MaterialRegistry` and sends a clean directive to `Chimera.Core`).
     - **LLM NPC Speech Humanizer:** Uses local Ollama to turn raw deterministic DF/sim dialogue tokens into natural human-sounding speech, **weighted by each NPC's personality trait sliders** (`TraitPsychologyProfile`, `TriadicInnerSenate`, `ContinuousMoodModel`).
     - Upgrade OS SAPI TTS to Piper ONNX / XTTS v2 + 3D spatial voice (`SpatialVoiceManager`).
2. **Commander Building Mode (`[V]` key):** Wire blueprint placement + having your 7 pledged AI companions build and inhabit fortresses, elven trees, castles, or nomad settlements.
3. **2,000+ Year History Scaling, Belief-Powered Religions & Nomad Giant Crabs:** Scale `ProceduralHistoricalChronicleGenerator` from ~250 years to 2,000+, wire prayer/sacrifice power scaling into `IdeoligionDogmaAndRituals`, and build giant buildable roaming crabs, flying mounts, and custom race societies.
4. **Hardening (`WEEKEND_MISSION_PACK.md`):** Convert the 44 static source-scan tests in `src/Chimera.Tests` into runtime behavioral tests, run 10,000-tick chaos fuzzing, and make `FEATURE_GAP_MANIFEST.json` check real Presentation wiring (currently it reports `36/36 live` by checking file presence only).

---

## 4. What You Need to Know to Do Great Work Here (The 5 Unbreakable Rules)

1. **Zero `Godot` references inside `Chimera.Core`.**
2. **Zero heap allocations** inside 60Hz `StepMicroTick` loops (pre-allocate buffers).
3. **Use `MaterialRegistry` & `VoxelColorPalette.GetBaseColor`**—never hardcode yields or RGBs. Note: `RawMaterialProperties` yields are in **kPa** (multiply by `1000f` when comparing to `Pa`).
4. **Sim-thread-only `VoxelWorld` mutations:** Never call `SetVoxel` from `_PhysicsProcess` or the main thread—run it on `StartSimulationWorker` and set `_needsRemesh = true`.
5. **No fake primitives (`BoxMesh`, `SphereMesh`, `CylinderMesh`)** in presenters—build procedural `ArrayMesh` / micro-voxel meshes.
6. **Workflow & Verification:** Work in a separate git worktree (`git worktree add ..\Chimera-weekend -b weekend/guest`), file `MainWorld.cs` changes as Hook Requests in `docs/HOOK_REQUESTS_WEEKEND.md`, test live in **TEST SEED `3249654f4f44954`**, and verify with `dotnet test Chimera.sln` + `antigravity_oracle_auditor.ps1 -StrictMode`.

---

## 5. The 3-Chat Studio Prompts (Copy-Paste to Start)

### Chat 1: `1 - COMMANDER` (Mainline & Gameplay)
```text
You are 1 - COMMANDER (Mainline & Gameplay) for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/SHAUN_MASTER_ONBOARDING.md and docs/WEEKEND_MISSION_PACK.md first.
All testing runs in TEST SEED 3249654f4f44954.
Current priority: Design and implement Commander Building Mode (pressing V, placing blueprints, and having pledged AI companions build and inhabit the settlement).
Follow Path B craftsmanship, 0-alloc Core, and verify with dotnet test + antigravity_oracle_auditor.ps1 -StrictMode.
```

### Chat 2: `2 - TEST SEED & R&D` (Voice-to-Sim, Creatures, Races & Fuzzing)
```text
You are 2 - TEST SEED & R&D for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/SHAUN_MASTER_ONBOARDING.md and docs/WEEKEND_MISSION_PACK.md first.
Pick a high-impact R&D track: (A) Voice-to-Sim DF Synonym Translator + Ollama NPC Personality Humanizer, (B) Giant roaming crab / flying nomad creature ecosystem loops & custom race, or (C) converting the 44 static-scan tests in src/Chimera.Tests + 10,000-tick chaos fuzzing.
Never edit MainWorld.cs directly; file hook requests in docs/HOOK_REQUESTS_WEEKEND.md.
```

### Chat 3: `3 - SKILL UP & WATCHDOG` (Audit, Gap Analysis & Wiki)
```text
You are 3 - SKILL UP & WATCHDOG for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (branch weekend/guest).
Read docs/SHAUN_MASTER_ONBOARDING.md and docs/WEEKEND_MISSION_PACK.md first.
Audit FEATURE_GAP_MANIFEST.json against actual Presentation wiring, run antigravity_oracle_auditor.ps1 -StrictMode across src/Chimera.Tests, and keep docs/ and wiki/ in sync with code.
```

# Category 6 Research: Technology, Design Lessons, modbot.gg and the Cobra Effect

**Date:** 2026-12-11
**For:** the repository owner
**Scope:** research only. This document does not change code, sliders, tests or other documents.
**Input:** the text of category 6 of the owner's wish list. Nobody watched the linked videos.
**Engine:** Godot 4.7.2 with C# and the pure C# `Chimera.Core`. This document does not recommend an engine change.

## Summary

The project can adopt most of this technology in Godot today, but almost all of it needs custom work in `Chimera.Core`.
Two techniques do not fit: machine-learned body deformation and Nanite-style virtual geometry.
modbot.gg is a closed, Minecraft-only app. A modified version is not possible, but three of its patterns are useful.
Top 5 recommendations, in ranked order:

1. **Cobra effect (adopt, hours to days):** section 8 finds 16 bad incentives. Fix the 4 smallest first (cases 8.1, 8.2, 8.4, 8.6), then add an exploit bot to `SimBotPlaytestHarness`.
2. **Procedural creature animation (prototype, days):** step each leg to a target found by a voxel ray, with the existing `ProceduralContactIkSolver`. This serves "creatures first" and wall walking.
3. **Crowds with individual behaviour (prototype, days to weeks):** use three simulation detail tiers, ORCA avoidance in Core and `MultiMesh` drawing.
4. **Dense foliage (prototype, days):** draw seed-derived micro-voxel tufts as one `MultiMesh` per chunk, in the near rings only.
5. **Geometry streaming (adopt, days):** fix the chunk reuse read race so that slider 707 can default to the thread pool. Then prototype coarse far chunks.

---

## 0. Project facts used in this document

I read these files in the worktree at commit `c893e63` (latest `main` on 2026-12-11):
`AGENTS.md`, `HANDOFF_STATE.md`, `docs/PRD_MASTER.md`, `docs/PROJECT_GOALS_AND_TODO.md`, `wiki/README.md`, `docs/MAINWORLD_FILE_MAP.md`, and the code that the sections name.

- **Laws that limit each technique:**
  - Law I: pure C# Core, fixed 60 Hz ticks, 0 B steady-state allocation.
  - Law IV and Law X: real voxels and a micro-voxel look.
  - Law V: no hardcoded values.
  - Law XII: TEST SEED `3249654f4f44954`.
- **Frame budget:** less than 16.66 ms for each frame and less than 2.0 ms for each sub-simulation (`AGENTS.md` section 4).
- **Quantum Observer Perception:** detail appears only in the observer's foveal cone. `src/Chimera.Core/Presentation/Foveation/` does this for terrain mesh detail (off by default, slider 910).
- **ROUNDS:** I did not find "ROUNDS" as a project name in the repository. The only match is "TEST GROUNDS HUB". The handoff uses "rounds" for repair passes of a feature ("rounds 1-5"). Section 7.4 gives my assumptions.

---

## 1. Dense foliage

### What it is
Dense foliage is grass, bushes and small plants in very large numbers near the camera.
Games draw it with GPU instancing: one mesh, many copies, each copy with its own position and data.
Placement comes from rules (soil, slope, climate), not from hand placement.

### What the sources say
- Godot `MultiMesh` draws many copies in one call. It has no frustum culling for single instances: the whole `MultiMesh` is drawn or not drawn ([S1]).
- The Godot workaround is one `MultiMesh` for each area of the world, plus `visible_instance_count` to draw fewer copies ([S1]).
- The vertex shader can read per-instance data through `INSTANCE_ID` and `INSTANCE_CUSTOM` ([S1]).
- Godot mesh LOD works with `MultiMeshInstance3D`. All copies in one node share one LOD level, chosen by the nearest point of the node's bounding box ([S2]).
- Godot visibility ranges hide or fade a node by distance and work with `MultiMeshInstance3D`. Fade modes "Self" and "Dependencies" force transparent rendering during the fade, which costs time. Mode "Disabled" is the fastest ([S3]).
- Godot compute shaders run GLSL on the GPU through a `RenderingDevice`. They need the Forward+ or Mobile renderer ([S4]).
- Sucker Punch generated each grass blade on the GPU with its own procedural shape and motion, inside fixed memory and time budgets ([S5]).
- Guerrilla placed vegetation on the GPU at run time from layered 2D density maps that stream in sections (from a search summary of the slides: unverified) ([S6]).
- Unreal Engine 5.7 has "Nanite Foliage". Epic marks it experimental and it exists only in Unreal ([S7]).

### Fit with Chimera's laws and budgets
- **Available in Godot today:** `MultiMeshInstance3D`, visibility ranges, mesh LOD, `INSTANCE_CUSTOM` wind phase in a shader.
- **Custom work:** the placement rule in Core (seed, soil climate slider 700, slope, light) and one `MultiMesh` for each chunk.
- **Does not fit:** Nanite Foliage (Unreal only).
- **Law IV and Law X:** a tuft must look like micro-voxels. Build the tuft mesh once from micro-voxel cells, the same way `BuilderCrewPresenter` builds its "procedural voxel prism mesh" for its `MultiMesh`.
- **Open law question:** a tuft is decoration, not a structure and not simulation state. Section 10 asks the owner to confirm that decoration tufts may be non-`VoxelWorld` meshes.
- **Law V:** density, height and colour must come from the seed, the soil climate and new sliders.
- **Budget:** the main risk is GPU fill rate, not CPU. Keep the tufts in the near rings (for example 32 m to 48 m), where the handoff lists the open item "no grass blades or stones in the foreground".
- **Quantum Observer Perception:** use `FoveatedChunkSelector` scores to set `visible_instance_count` lower outside the foveal cone.

### Recommended first step (small)
1. Add a Core function `FoliageTuftPlacement.Fill(chunk, seed, Span<TuftInstance>)` that reads only the top grass and soil voxels of a chunk. It allocates 0 B.
2. Add one Godot presenter that makes one `MultiMeshInstance3D` for each chunk in the near rings, with visibility range fade mode "Disabled".
3. Feed the presenter from the chunk mesh handoff in `MainWorld.Process.Streaming.cs`.
4. Check: a screenshot at 1440 px of the TEST SEED landmark, and `--log-frame-sections` before and after.

### Cost class and risk
- **Cost:** days.
- **Risk:** GPU overdraw on the owner's RTX 3060 Ti. Too many chunks make too many draw calls.
- **Risk:** tufts must disappear when the player digs or a tree falls. Rebuild the chunk's tuft list when the chunk remeshes.

### What NOT to do
- Do not make each grass blade a `VoxelWorld` voxel. That multiplies chunk data and meshing time.
- Do not put tuft data in the simulation snapshot. Tufts are presentation only.
- Do not use alpha fade for thousands of instances.

---

## 2. Mass crowds with individual behaviour

### What it is
A crowd is hundreds to thousands of agents. Each agent has its own goal and state, and the crowd still runs inside the frame budget.
The usual answer is "simulation level of detail": full detail near the player, cheaper rules far away.

### What the sources say
- Unreal's MassEntity stores agent data in "Fragments" and runs logic in stateless "Processors". It lists "LOD Index" as a fragment and computes LOD per chunk of entities ([S12]).
- ORCA (the RVO2 library) gives each agent a collision-free velocity by solving "a low-dimensional linear program", with no communication between agents. The application gives each agent a preferred velocity ([S10]).
- Godot `NavigationAgent3D` has RVO avoidance. Godot warns that "Avoidance processing with many registered agents has a significant performance cost" ([S13]).
- Flow field tiles move "hundreds to thousands" of agents to shared goals. They use one field for each goal, not one path for each agent (unverified: book abstract in a search summary) ([S11]).
- Sony Bend's GDC 2018 talk covered the AI units of the Days Gone world, how they interact, and how the game spawns them ([S14]).
- Press coverage says that each horde member switches between solo and horde behaviour, and that hordes are persistent (unverified: press coverage seen only in a search summary) ([S14b]).
- In Rain World, creatures "exist in their own right" and continue to live outside the player's view. The designers used soft "room attractiveness" values, not patrol scripts ([S15]).

### Fit with Chimera's laws and budgets
- **Available in Godot today:** `MultiMeshInstance3D` for drawing many bodies with one call. `ColonistLogisticsPresenter` and `BuilderCrewPresenter` already do this.
- **Does not fit Law I:** Godot `NavigationServer3D` avoidance. It is engine state, not deterministic Core state.
- **Custom work in Core:** ORCA avoidance, flow fields on the voxel navigation grid, and detail tiers. The SoA layout in `SimdEcosystemKernels` and the 0 B pathfinder `ZeroAllocPathfinderSteering` are the right base.
- **Detail tiers that already exist in parts:**
  - Tier A, near (individual agents with rigs): `HumanoidVoxelRigNode`, elves, companions.
  - Tier B, middle (individual state, no rig, `MultiMesh` body): colonist logistics.
  - Tier C, far (counts and averages only): `LineagePopulationHistory`, `AutonomousOffscreenEcosystem`, and the castle people that are "simulated but not drawn".
- **Missing:** one rule that moves an agent between tiers and keeps its identity. Tier C keeps a seed and an index, so that the same individual comes back when the player returns.
- **Budget:** the 2.0 ms limit applies to each sub-simulation. Give the crowd step a fixed budget of agents for each tick and spread the rest over ticks.

### Recommended first step (small)
1. Write `CrowdDetailTier` in Core: tier from distance and foveation score, with hysteresis like `ObserverDetailScorer`.
2. Port ORCA for 2D (the x and z axes) into Core as a fixed-step solver over `Span<T>`. RVO2 is Apache 2.0, so a port is legal with attribution ([S10]).
3. Test: 1,000 agents in a ring swap sides with no overlap, 0 B allocation, deterministic for a seed, step time under 2.0 ms.
4. Use it first for one horde of one existing creature kind in the TEST SEED.

### Cost class and risk
- **Cost:** days for ORCA and tiers. Weeks for flow fields on 3D voxel terrain with caves.
- **Risk:** agents that change tier can pop or jump. Fade the rig in and keep the position continuous.
- **Risk:** flow fields must update when voxels change. Rebuild only the tiles that a remesh touches.

### What NOT to do
- Do not give every agent a full A* path each tick.
- Do not run far agents at 60 Hz. Step Tier C on the 1 Hz simulation tick.
- Do not invent agents at random when the player arrives. Rebuild them from the seed and the tier C record.

---

## 3. Machine-learned body deformation

### What it is
A small neural network learns how a high-quality skin deforms (muscle bulge, skin slide) from many example poses.
At run time it predicts that deformation from bone rotations, much faster than the original rig or simulation.
It needs a skinned triangle mesh, training data and a neural network runtime.

### What the sources say
- Unreal's ML Deformer trains on an Alembic file of target deformations and approximates them at run time ([S17]).
- The Unreal Neural Morph model produces compressed morph targets from bone rotations or curves ([S17]).
- Epic expects about 15,000 frames of animation data for the default training settings (from a search summary of the Epic page: unverified) ([S17]).
- Bailey and others (SIGGRAPH 2018) split deformation into a linear part from the skeleton and a nonlinear part that deep learning approximates ([S18]).

### Fit with Chimera's laws and budgets
- **Does not fit now.** Chimera bodies are rigid voxel parts on voxel rigs (`HumanoidVoxelRigNode`), not skinned meshes. No `Skeleton3D` is used in the repository.
- Godot has no ML deformer. A port would need a neural network runtime in C#, a training pipeline in a modelling tool, and skinned characters.
- Law X asks for discrete micro-voxels. Smooth skin deformation goes against that look.
- Law XI (authentic anatomy) is already served by tissue layers in Core (`AnatomicalCombatResolver`). That is simulation, not skin deformation.

### Recommended first step (small)
1. Do nothing in code now.
2. If bodies must look alive, try a procedural alternative. Scale each voxel body part slightly from a "muscle effort" value in the snapshot (a breath, a flex). This is a vertex shader and a few lines in the rig node.

### Cost class and risk
- **Cost of the full technique:** weeks to months, plus a new art pipeline.
- **Risk:** high. It changes the art style and adds a large dependency.

### What NOT to do
- Do not add a neural network runtime for looks only.
- Do not move characters to skinned meshes for this feature.

---

## 4. Fast geometry streaming

### What it is
Streaming loads, generates and meshes the world around the player while the player moves, without stalls.
For distance it uses coarser versions of far geometry (level of detail, LOD).
The goal is no empty terrain and no frame spikes after a teleport or at high speed.

### What the sources say
- Nanite draws "trillion triangle scenes" by streaming clusters of triangles on demand ([S8]). It exists only in Unreal.
- Godot generates mesh LODs automatically on import with meshoptimizer. The documentation describes import only, not meshes made at run time ([S2]).
- Godot visibility ranges support hierarchical LOD: a parent group mesh replaces many child meshes at a distance and cuts draw calls ([S3]).
- Godot servers can be used from threads. Rendering and physics servers need thread-safe mode in project settings. Scene tree changes from other threads are not safe ([S9]).
- `WorkerThreadPool` runs tasks and group tasks on worker threads ([S20]).
- The Godot Voxel Tools module uses Transvoxel for smooth LOD terrain with seams between levels. It is a C++ module and must be compiled into Godot ([S21], [S22]).
- Distant Horizons draws far Minecraft chunks as simplified LOD models, and only for chunks that the player has explored (unverified: search summary only) ([S23]).
- Teardown sends destruction as small deterministic commands, not voxel data, because voxel data needs too much bandwidth ([S31]).

### Fit with Chimera's laws and budgets
- **What exists:**
  - Rings to 128 m are complete 2.2 s after a teleport.
  - The mesh upload budget is 32 for each frame, with upload from spans.
  - The skirt rebuilds off-thread.
  - `HorizonTerrainSkirtRenderer` and `HorizonMountainImpostorRenderer` draw the far view.
- **Known blocker:** the chunk generation thread pool is opt-in (slider 707 `StreamingGenerationThreads`, default 1) because of "a chunk reuse read race and load-order structure differences" (`HANDOFF_STATE.md`).
- **Available in Godot today:** visibility ranges, `WorkerThreadPool`, server calls from threads with thread-safe mode.
- **Custom work:** coarse far chunks. Godot's automatic LOD does not apply to meshes that `DualContourMesher` makes at run time (the documentation describes import only, [S2]).
- **Does not fit:** Nanite (Unreal only), and the Voxel Tools C++ module (a second voxel engine beside `Chimera.Core`).
- **Fit with the 2,000-year world and multiplayer:** Teardown's command stream is the right model for the sailing island's future join-in play ([S31]).

### Recommended first step (small)
1. Write a determinism test that generates the same 64 chunks with 1 and 4 threads in random order and compares the voxels and structures.
2. Fix the chunk reuse read race and the load-order differences until that test passes.
3. Change the default of slider 707 to 0 (auto). Check with `--capture-teleport-streaming-proof` and `--log-frame-sections`.
4. Later (prototype): make coarse chunks for rings beyond 128 m, with 2x2x2 voxels in one cell. Mesh them with the same mesher and put them between the near rings and the skirt.

### Cost class and risk
- **Cost:** days for steps 1 to 3. Weeks for coarse far chunks with seams.
- **Risk:** cracks between a fine chunk and a coarse chunk. Put a skirt on coarse chunks first; Transvoxel seams later if necessary ([S22]).
- **Risk:** more threads compete with the simulation worker. Keep one core free for the 60 Hz worker.

### What NOT to do
- Do not replace `Chimera.Core` voxels with the Voxel Tools module.
- Do not raise the mesh upload budget to hide slow generation. That brings back frame spikes.
- Do not stream far LOD from data that the seed cannot rebuild.

---

## 5. Modern animation frameworks

### What it is
Animation frameworks choose and blend body poses each frame.
Three families exist:
- (a) state machines and blend trees of hand-made clips;
- (b) motion matching over a large motion-capture database;
- (c) procedural animation from physics and inverse kinematics (IK).

### What the sources say
- Godot `AnimationTree` blends clips with state machines and blend spaces ([S24]).
- Godot 4.6 brought IK back as `SkeletonModifier3D` nodes: `TwoBoneIK3D`, `ChainIK3D`, `SplineIK3D`, `FABRIK3D`, `CCDIK3D`, `JacobianIK3D` and others ([S25]).
- The Godot article says that "TwoBoneIK3D and SplineIK3D are always deterministic" ([S25]).
- These modifiers act on a `Skeleton3D` ([S26]).
- Godot 4.7 lists no new skeleton or IK features. It lists collapsible animation editor tracks and `Tween.tween_await()` ([S27]).
- Motion matching selects the best pose from a large library each frame by comparing trajectory and pose features ([S28]).
- Unreal ships motion matching in its Pose Search plugin, with a schema asset and a database asset ([S29]).
- Learned Motion Matching replaces parts of motion matching with neural networks to cut memory ([S30]).
- Rain World builds creatures from connected points and drives limbs with code, not drawn frames ([S15], [S16]).
- Overgrowth's GDC 2014 talk shows "simple procedural techniques" that give fluid motion "using very few keyframes" ([S19]).

### Fit with Chimera's laws and budgets
- **What exists:** `ProceduralContactIkSolver` (two-bone IK, FABRIK and a jaw aim solver, 0 B, deterministic) drives `HumanoidVoxelRigNode`.
- **Available in Godot today:** `AnimationTree` and the 4.6 IK modifiers. They need `Skeleton3D`, and Chimera rigs do not use it. A move to `Skeleton3D` with `BoneAttachment3D` voxel parts is possible but is custom work.
- **Best fit:** procedural animation. Creatures change body size and limbs (adaptation points, evolution), so hand-made clips and motion-capture data do not scale. Procedural legs adapt to any body that Core gives them.
- **Law IX** asks for physical contact and animation for each interaction. Foot targets from voxel ray casts give real contact.
- **Owner category 1** asks for wall and ceiling walking. Foot targets on any voxel face, with the body up-vector from the average foot normal, give that.
- **Does not fit now:** motion matching. It needs a large motion-capture database for each body shape. Chimera's bodies change shape at run time.

### Recommended first step (small)
1. Add a "step planner" for creature legs. Each foot keeps its world position until it is too far from its rest point. Then it steps to a new target from a voxel ray cast.
2. Put the step planner in Core, because it reads voxels and must be deterministic. Put the leg pose (IK) in the presenter with `ProceduralContactIkSolver.SolveTwoBoneIk`.
3. Test it first on one many-legged creature on the TEST SEED: a flat floor, a step, a wall.
4. Check: a proof capture with the foot positions written to a log, and a 1440 px screenshot.

### Cost class and risk
- **Cost:** days for one creature kind. Weeks for all body plans and ceiling walking.
- **Risk:** foot sliding and jitter at low frame rates. Interpolate foot targets on the presentation side only.

### What NOT to do
- Do not buy or record motion-capture libraries for creatures that change shape.
- Do not run Godot IK modifiers inside Core logic. Core needs its own deterministic data.

---

## 6. Creature and environment design lessons from open-world and survival games

### What it is
These are design patterns, not content. Each lesson names a game only as the source of a technique.
Do not copy any named game's characters, names, levels or look.

### What the sources say, and how each lesson lands in Chimera

**Lesson 6.1: rules that multiply, not content that adds.**
- At GDC 2017, the Breath of the Wild team described a "chemistry engine" next to the physics engine. It holds the rules for how elements and materials change each other's state ([S32]).
- Press coverage of the talk says the team moved from "additive" to "multiplicative" design (unverified: secondary coverage seen only in a search summary) ([S32b]).
- **Chimera landing:** this matches the slider paradigm and the owner's "Apple Incident" chain reactions. Add state-change rules between `MaterialId` kinds (wet, burning, frozen, rotting) as one Core table, not per-feature code. `EmergentChainReactionFuzzTests` is the right test home.

**Lesson 6.2: creatures that live for themselves, steered softly.**
- Rain World's creatures hunt, fight for territory and move homes when the player cannot see them ([S15]).
- The team biased creature movement with "room attractiveness" values. Too much restriction "turned into a basic platformer" ([S15]).
- The developers admit that a self-caring enemy can be "super difficult and frustrating" ([S15]).
- **Chimera landing:** `AutonomousOffscreenEcosystem` and the cavern ecology already do this. Add soft attractiveness fields (food, shelter, light) as sliders, not fixed patrols.

**Lesson 6.3: hordes as a tool and as a persistent threat.**
- Press coverage says each horde member switches between solo and horde behaviour, and that killed members stay dead (unverified: press coverage seen only in a search summary) ([S14b]).
- **Chimera landing:** a horde is one Tier B or Tier C group (section 2) with a persistent count in Core. Losses stay. The player can lure a horde into other creatures, which fits Lesson 6.1.

**Lesson 6.4: free destruction removes the usual level design tools.**
- Teardown's designer writes that when "any wall can be torn down", the only real obstacles are elevation, distance, water and unbreakable objects ([S30b]).
- Teardown uses a time limit (an alarm), not resource limits, because resource limits did "not make the game fun" in a destruction sandbox ([S30b]).
- **Chimera landing:** survival pressure in Chimera should come from time, weather, hunger and creatures, not from scarce digging tools. Big creatures that dig (owner category 2) give pressure through the world.

**Lesson 6.5: structure should matter.**
- Coverage of Teardown says its destruction ignores structural stability, so a building can stand on one voxel (unverified: search summary of press) ([S30c]).
- **Chimera landing:** `DetonateStructuralJointEngine` and the tree "section rule fall" already go further. Keep structural rules in Core so that base building and raids reward good structure.

**Lesson 6.6: base building needs a reason to defend.**
- Guides say that one survival game starts raids only near a player base and only after some days (unverified: player guide, not a developer source) ([S33]).
- **Chimera landing:** raid pressure should follow what the base holds (stockpile, faith, people), not only its value. Section 8.5 explains why value alone is a bad incentive.

**Lesson 6.7: designers cannot plan every event.**
- The Habitat team wrote "Detailed central planning is impossible; don't even try" ([S37]).
- A hand-made treasure hunt took weeks to build, and one player solved it in about 8 hours ([S37]).
- **Chimera landing:** prefer quests and events that come from simulation state (section 7.3) over hand-scripted ones.

### Fit with Chimera's laws and budgets
- All seven lessons are design rules, so they fit Law V (sliders) and Law II (tactile play first).
- Lessons 6.1 and 6.5 cost Core time. Each new rule table needs a 0 B step and a place in a sub-simulation budget.

### Recommended first step (small)
1. Write a one-page table of material state changes (input state, contact, output state, slider) from the existing `MaterialId` list.
2. Implement 3 rules (wet soil, burning wood, freezing water) in one Core engine with tests.

### Cost class and risk
- **Cost:** days for the first rule table. Weeks for a full chemistry layer.
- **Risk:** chain reactions can run away (a whole forest burns). Add a per-tick budget and a test for each rule.

### What NOT to do
- Do not copy named creatures, names, levels or art from these games.
- Do not add a separate scripted event system beside the simulation.

---

## 7. modbot.gg evaluation

### What it is
modbot is "a desktop app for Minecraft modpacks, mods, shaders, and resource packs, from Modrinth and CurseForge" ([S34]).
The user types a request in plain English. modbot "searches Modrinth and CurseForge, resolves dependencies, picks the right versions" and installs the result ([S34]).
It can also "make questlines for your modpacks by describing what you want", with FTB Quests, and it shows "how everything connects" ([S34]).

### What the sources say
- **Platforms:** Windows 10 and 11 (64-bit) and a Linux AppImage. The site lists no macOS build ([S34]).
- **Price:** 10 free credits, then $4.99 each month or $19.99 each year ([S34]).
- **Source code:** closed. The public GitHub repository holds only release files and says "App code is in a private repo" ([S35]).
- **Activity:** release 0.3.39 on 2026-12-09 ([S35]).
- **Terms:** you agree "not to reverse engineer or decompile it except where the law allows" and "not to resell or commercially redistribute it" ([S36]).
- **AI provider:** the terms say "modbot relies on third-party services, including Modrinth, DeepSeek, and Stripe" ([S36]).
- **Gallery:** the modpack gallery lists 10 packs with 69 to 108 mods and 181 to 333 quests each, all credited to modbot ([S37m]).
- **Not on the site:** no documentation, no API, no description of how the AI makes quests, and no word about engines other than Minecraft ([S34], [S37m]).

### Answer to the owner's main question
A modified version of modbot cannot help directly, for four reasons:
1. The code is private. Nobody outside the company can modify it ([S35]).
2. The terms forbid reverse engineering and redistribution ([S36]).
3. It works only with Minecraft mods from Modrinth and CurseForge. Chimera is not a Minecraft mod, so none of its catalogue applies ([S34]).
4. It sends requests to an outside AI provider ([S36]). The project rules ask to treat model output as untrusted and to check it in code.

The patterns behind modbot are useful. The sections below answer the 4 questions with those patterns.

### 7.1 Seed creation
- **modbot:** does not make worlds or seeds. It picks and configures existing mods ([S34]).
- **Pattern to adopt:** "describe, then choose from a checked catalogue, then validate".
- **Chimera design:** a Command Chat line such as "a cold coast with a redwood grove near a cave" becomes a list of requirements. Core then tests candidate seeds with the real generators (`GiantRedwoodLocator`, `AlpineSurfaceClimate`, the shore rule) and returns the first seeds that pass.
- **Law V fit:** the seed and sliders still make the world. The text only chooses among seeds. An AI model may turn the sentence into requirements, but code checks the requirements against a fixed schema.
- **Law XII:** the TEST SEED `3249654f4f44954` stays the only test seed. Seed search is a player feature, not a test tool.
- **Cost:** days for a seed-search command with 3 requirement kinds. Recommendation: prototype.

### 7.2 Link assets before creating them, and use existing assets first
- **modbot:** resolves dependencies between mods and shows a visual map of how they connect ([S34]).
- **Pattern to adopt:** a "reuse-first lookup" that runs before an AI chat creates a new item, material, slider or creature part.
- **Chimera design:**
  1. One script lists existing matches by keyword from `MicroVoxelItemCatalog`, `docs/MASTER_ITEM_REGISTRY.md`, `docs/ANATOMICAL_ASSET_REGISTRY.md`, `SliderId` and `MaterialId`.
  2. An AI chat must paste that list before it adds a new entry, and must say why no existing entry fits.
  3. `docs/NEURAL_HYPERGRAPH_TOPOLOGY.json` already links systems. A dependency view of items and materials can use the same format.
- **Existing tools:** `scripts/chimera_symbol_map.ps1` already maps code symbols. Extend it; do not make a second tool.
- **Cost:** hours to days. Recommendation: adopt.

### 7.3 Auto quests
- **modbot:** makes FTB Quests questlines for a modpack ([S34]). The site does not explain how ([S37m]).
- **Research base:** Doran and Parberry studied more than 750 quests from four online role-playing games and found a common structure. They built a prototype generator from it ([S38]).
- **Lesson from Habitat:** hand-made quests are used up fast. One hunt took weeks to build and was solved in about 8 hours ([S37]).
- **Chimera design:** a quest is a request that comes from real simulation state, so the world can check it:
  - a market with a scarce good (`MarketEconomy.Price` above its cost) asks for delivery;
  - a ruin from the 2,000-year history (`/history near`) asks for exploration;
  - a lizard den near the shelter asks for a safe path;
  - a companion with a low need asks for food.
- **Checks in code:** the quest is complete when Core state changes (stock arrives, a cell is reached). An AI model may only write the wording, as the colonist talk already does with `ColonistDialogueHumanizer`.
- **Cobra effect link:** a quest reward is a reward. Section 8 rules apply (pay for outcomes, not for proxies).
- **Cost:** days for 3 quest kinds. Recommendation: prototype.

### 7.4 Help with the project ROUNDS
- **Fact:** "ROUNDS" is not found in the repository as a project name.
- **Assumption A:** "rounds" means the repair rounds of each feature in this project (the handoff says "rounds 1-5", "rounds 2-7"). Then modbot cannot help. The reuse-first lookup (7.2) can cut rounds, because fewer duplicates mean fewer repair passes.
- **Assumption B:** ROUNDS is a separate project or game of the owner. Then I have no information, and I cannot evaluate it.
- **Open question:** section 10 asks the owner which one he means.

### Recommendation
- **Reject** a modified modbot.
- **Adopt** the reuse-first lookup (7.2).
- **Prototype** seed search (7.1) and state-driven quests (7.3).

---

## 8. Cobra effect: preventing unintended results of mechanics and rewards

### What it is
The "cobra effect" is a reward that makes the problem worse: a bounty on dead cobras made people breed cobras ([S39]).
The source says the historical evidence for the cobra story is weak. A better-documented example is the 1902 Hanoi rat bounty, where people cut off tails and let the rats go ([S39]).
In games and AI the same failure is "specification gaming": behaviour that "satisfies the literal specification of an objective without achieving the intended outcome" ([S40]).

### What the sources say
- A boat-race AI circled the same reward blocks and never finished the race ([S40]).
- In an early online world, two items sold for less than a pawn machine paid for them. Players repeated the trade for hours, and the money supply "quintupled overnight" ([S37]).
- An early online role-playing game's ecology failed because of "a closed economy loop" and "player hoarding": "the central bank ran out of wool, and then couldn't spawn more sheep" ([S41]).
- Blizzard removed the Diablo III auction houses because they "ultimately undermine" the core loop "kill monsters to get cool loot" ([S42]).
  The quote is from press coverage of the announcement. I did not read the Blizzard page itself.

### General rules (from the sources above)
- Reward the outcome you want, not a proxy that is easy to count ([S39], [S40]).
- Make every buy and sell go through the same stock, so that no loop makes free money ([S37]).
- Track every faucet (where value enters) and every sink (where value leaves) ([S41]).
- Test each reward with a bot that tries to maximise it ([S40]).

### Sixteen concrete cases in Chimera

Each case names a system that exists, the bad incentive, and the countermeasure. "Code fact" lines are from the code at `c893e63`.

**8.1 Adaptation points for survived time (possession).**
- **Code fact:** `CreaturePossession` adds `PointsPerSurvivedMinute` for each minute alive.
- **Bad incentive:** the player hides the creature in a safe den and waits. Points grow with no play.
- **Countermeasure:** scale time points by exposure (predators in range, hunger, distance from the den). Pay zero points while the creature sleeps in a den.

**8.2 Adaptation points for each meal (possession).**
- **Code fact:** each meal adds a flat `PointsPerMeal`.
- **Bad incentive:** the player eats many of the smallest prey, which is the safest and fastest way to points.
- **Countermeasure:** scale meal points by meal mass relative to body mass (the slider `PossessionMealSatiationPerMassRatio` already exists). Pay no points when the creature is full.

**8.3 Body size always bigger (adaptation and evolution).**
- **Code fact:** `/adapt` spends points on one step of the lineage body size gene.
- **Bad incentive:** if bigger always wins fights, every player buys only size.
- **Countermeasure:** let food need and stamina scale with mass (Law X: mass from voxels). Bigger bodies then need more food and fit fewer tunnels, so size is a trade-off.

**8.4 Sacrifice value by mass (faith).**
- **Code fact:** `FaithPowerReservoir.SacrificePower` adds `massKg * SacrificeValuePerKg` (slider 745, default 2 coins/kg) to the coin value.
- **Bad incentive:** the player sacrifices heavy, cheap stone or soil. One tonne of dirt counts as 2,000 coins.
- **Countermeasure:** value an offering at its market price from `MarketEconomy`. Use mass only for organic or rare goods, and lower the value of repeated offerings of the same good.

**8.5 Raid size from wealth (storyteller).**
- **Code fact:** `StorytellerTensionEngine.ComputeThreatPoints` uses `pawnCount * 40 + wealth * 0.005`.
- **Bad incentive:** players keep wealth low on purpose (destroy or hide goods) to get smaller raids.
- **Countermeasure:** base threat on time and defensive strength, with wealth as a small part. Also move the two fixed numbers into sliders (Law V).

**8.6 Backup offer after quick deaths (afterlife and auto-save).**
- **Code fact:** `AutoSaveBackupRing` offers a backup "when the Hero died for good several times in a short window".
- **Bad incentive:** after one bad event, the player dies on purpose several times to unlock a rewind. Permadeath stops being real.
- **Countermeasure:** count only deaths with an outside cause. Do not count "let go" in the deity encounter, falls the player caused, or self-harm. Mark a restored save in the life history.

**8.7 Spirit possession of a host (afterlife).**
- **Code fact:** the spirit path lets the dead Hero control a living humanoid (`HeroFate`, `HeroHostRules`).
- **Bad incentive:** death becomes a way to swap into a stronger body or to travel fast.
- **Countermeasure:** let the spirit take only hosts within a short range. Give a cost for each host change (deity favour or time as a spirit). A strong-willed host can resist.

**8.8 The amulet path (afterlife).**
- **Code fact:** a worn amulet mends a later mortal wound. Death without the amulet after the choice is true death.
- **Bad incentive:** with an amulet, the player stops caring about fights.
- **Countermeasure:** the amulet loses charge with each use and recharges slowly from faith. The owner's amulet theft idea adds risk.

**8.9 Merchants that expand when full (economy).**
- **Code fact:** a merchant whose last load "was as large as the store allows" has "a reason to buy a plot and expand".
- **Bad incentive:** one rich merchant buys all plots near the trade depot and blocks other merchants and the player.
- **Countermeasure:** raise the plot price with the number of plots that the merchant already owns, and charge upkeep for each plot. Keep-out zones (`PlotKeepOut`) already protect ruins and the shelter.

**8.10 Player trade loops (economy and trade depot).**
- **Code fact:** prices come from stock: scarcity raises the price and a glut lowers it. Merchants move goods but "not nearer than the carriage cost".
- **Bad incentive:** the player carries goods with no carriage cost (debug teleport, the sailing island, a possessed flying creature) and trades between markets without end. This is the pawn-machine loop of [S37].
- **Countermeasure:** let every player buy and sell change the same market stock, so that prices close the gap after a few trades. Run an economy proof that fails if player coin grows faster than a set rate.
- **Note:** the depot margin `BaseDwarfProfitMargin = 1.15f` is a fixed constant. Law V asks for a slider.

**8.11 Coin minted from population (economy).**
- **Code fact:** coin is minted "only for people above" the highest population so far, and "the sum of all coin always equals `TotalMinted`".
- **Bad incentive (already prevented):** without the high-water mark, a population that falls and grows again would mint coin each cycle.
- **Countermeasure:** keep this rule. Add the same audit for every new faucet. This is the faucet-and-sink rule of [S41].

**8.12 Builders quarry missing material (building mode).**
- **Code fact:** builders quarry a missing material "near the stockpile through `MineVoxelWithStriker`". They never cut flora, player-built, architectural, scaffold or blueprint cells.
- **Bad incentive:** the nearest stone can be under the shelter or in a slope above the stockpile, so the crew digs holes that cause collapse.
- **Countermeasure:** score quarry cells by structural risk (`DetonateStructuralJointEngine`) and distance from built cells, not by distance only.

**8.13 Tree felling for wood (flora and elves).**
- **Code fact:** felled trees land as voxels and chips keep mass. Harm to a grove tree raises `_elvenDiplomaticFriction`.
- **Bad incentive:** wood is free and fast, so players clear-cut forests, also near the elves.
- **Countermeasure:** the market glut already lowers the wood price. Add regrowth from the seed rule and soil loss on bare slopes, so a clear-cut has a cost in the world.

**8.14 Companion opinion from events (society).**
- **Code fact:** blessings, talk and beast kills change a companion's opinion. An oath starts at a trait threshold.
- **Bad incentive:** the player repeats the cheapest positive event (for example a blessing) to buy loyalty.
- **Countermeasure:** lower the effect of a repeated event of the same kind (habituation), and let opinion decay without contact.

**8.15 Future kill bounties (combat and ecology).**
- **Bad incentive:** a bounty for each killed beast makes players lure or farm beasts, as in the rat-tail case ([S39]).
- **Countermeasure:** pay for the outcome that Core can measure: the den is empty and the local population in `AutonomousOffscreenEcosystem` falls. Never pay for body parts.

**8.16 AI agents and project metrics (development process).**
- **Code fact:** `FeatureGapHonestAudit` marks a feature LIVE only with a key type, a Godot use and a runtime test. Seven text checks became behaviour tests.
- **Bad incentive:** AI chats optimise "tests green" and "proof PASS", which is specification gaming of the process ([S40]).
- **Countermeasure:** keep behaviour tests over text checks, and keep eye checks of screenshots (Law XII).

### Recommended first step (small)
1. Fix cases 8.1, 8.2, 8.4 and 8.6. Each is a few lines in one Core class plus one test.
2. Add an "exploit bot" mode to `SimBotPlaytestHarness`: for each reward, a bot that maximises only that reward for 10,000 ticks. The test fails if the reward grows faster than a slider limit.
3. Add one log line for each faucet and sink of coin and points, so that a proof run shows where value enters and leaves.

### Cost class and risk
- **Cost:** hours for each case. Days for the exploit bot.
- **Risk:** too many limits make rewards feel stingy. Prefer cost from the world (mass, time, risk) over hard caps.

### What NOT to do
- Do not fix an exploit with a hidden fixed cap. Use sliders and world costs.
- Do not pay for a proxy (kills, mass, time) when Core can measure the real outcome.

---

## 9. Final table

| Topic | Recommendation | First step | Cost class |
|---|---|---|---|
| 1. Dense foliage | Prototype | Core tuft placement for each chunk + one `MultiMeshInstance3D` for each near chunk | Days |
| 2. Mass crowds | Prototype | `CrowdDetailTier` + ORCA in Core, 1,000-agent determinism test | Days to weeks |
| 3. ML body deformation | Reject (now) | None; optional "muscle effort" scale in the rig shader | Weeks to months |
| 4. Geometry streaming | Adopt | Fix the chunk reuse read race, then slider 707 default auto | Days (far LOD: weeks) |
| 5. Animation frameworks | Prototype procedural; watch motion matching | Leg step planner in Core + existing two-bone IK | Days |
| 6. Open-world and survival lessons | Adopt as design rules | Material state-change table + 3 rules | Days |
| 7. modbot.gg | Reject the app; adopt reuse-first lookup; prototype seed search and quests | Extend `chimera_symbol_map.ps1` to list items, materials and sliders | Hours to days |
| 8. Cobra effect | Adopt | Fix cases 8.1, 8.2, 8.4, 8.6; add the exploit bot | Hours to days |

---

## 10. Open questions for the owner

1. **ROUNDS:** do you mean the repair rounds of features in this project, or a separate project called ROUNDS? If it is a separate project, where can I read about it?
2. **Foliage and Law IV:** may decoration tufts be instanced meshes with a micro-voxel look, or must every plant be a `VoxelWorld` voxel?
3. **Crowd size:** how many agents must be on screen at one time (100, 1,000, 10,000)? The answer decides between ORCA only and ORCA plus flow fields.
4. **Animation:** must creatures keep node-based voxel rigs, or may they move to `Skeleton3D` to use the Godot 4.6 IK modifiers?
5. **Permadeath:** may the backup offer (case 8.6) stay at all in a permadeath game, or only for crashes?
6. **Seed search:** should seed search be a player feature at the start of a new game, or a developer tool?

---

## 11. Sources

Pages marked "unverified" were seen only through a search summary, or the claim is from secondary coverage.

| Id | Source | Used for | Status |
|---|---|---|---|
| S1 | [Godot 4.7: Using MultiMesh](https://docs.godotengine.org/en/4.7/tutorials/performance/using_multimesh.html) | MultiMesh culling, `visible_instance_count`, `INSTANCE_CUSTOM` | Read |
| S2 | [Godot 4.7: Mesh level of detail](https://docs.godotengine.org/en/4.7/tutorials/3d/mesh_lod.html) | Automatic LOD on import, MultiMesh LOD | Read |
| S3 | [Godot 4.7: Visibility ranges (HLOD)](https://docs.godotengine.org/en/4.7/tutorials/3d/visibility_ranges.html) | Fade modes, HLOD, MultiMesh support | Read |
| S4 | [Godot 4.7: Using compute shaders](https://docs.godotengine.org/en/4.7/tutorials/shaders/compute_shaders.html) | Compute shaders need `RenderingDevice` | Search summary of the page |
| S5 | [GDC 2021: Procedural Grass in Ghost of Tsushima](https://gdcvault.com/play/1027214/Advanced-Graphics-Summit-Procedural-Grass) | Grass blades generated on the GPU | Read (session text) |
| S6 | [GDC 2017: GPU-Based Procedural Placement in Horizon Zero Dawn (slides PDF)](https://www.guerrilla-games.com/media/News/Files/GDC2017_VanMuijden_GPUBasedProceduralPlacementInHorizonZeroDawn.pdf) | Run-time placement from density maps | Unverified (PDF too large to read) |
| S7 | [Unreal: Nanite Foliage](https://dev.epicgames.com/documentation/en-us/unreal-engine/nanite-foliage) | Experimental, Unreal only | Search summary of the page |
| S8 | [SIGGRAPH 2021: A Deep Dive into Nanite (slides PDF)](https://advances.realtimerendering.com/s2021/Karis_Nanite_SIGGRAPH_Advances_2021_final.pdf) | Nanite scale | Unverified (search summary of the course page) |
| S9 | [Godot 4.7: Thread-safe APIs](https://docs.godotengine.org/en/4.7/tutorials/performance/thread_safe_apis.html) | Servers from threads, scene tree not safe | Search summary of the page |
| S10 | [RVO2 library (ORCA)](https://github.com/snape/rvo2) | ORCA method, Apache 2.0, preferred velocities | Read |
| S11 | [Game AI Pro: Crowd Pathfinding and Steering Using Flow Field Tiles](https://www.taylorfrancis.com/books/9780429100277/chapters/10.1201/b16725-29) | Flow fields for large crowds | Unverified (abstract in search summary) |
| S12 | [Unreal: MassEntity overview](https://dev.epicgames.com/documentation/en-us/unreal-engine/overview-of-mass-entity-in-unreal-engine) | Fragments, processors, LOD fragment | Read |
| S13 | [Godot 4.7: NavigationAgent3D](https://docs.godotengine.org/en/4.7/classes/class_navigationagent3d.html) | RVO avoidance cost | Read |
| S14 | [GDC 2018 news: the Freak-O-System of Days Gone](https://gdconf.com/news/study-ai-freak-o-system-sonys-days-gone-gdc-2018) | AI units, spawning | Read |
| S14b | [Press: Days Gone horde behaviour](https://www.gamesradar.com/sony-explain-days-gones-freaker-horde-theyre-alive-have-needs-and-behave-differently) | Solo and horde behaviour, persistence | Unverified (search summary of press) |
| S15 | [Game Developer: Crafting the complex, chaotic ecosystem of Rain World (2017)](https://gamedeveloper.com/design/crafting-the-complex-chaotic-ecosystem-of-i-rain-world-i-) | Off-screen life, room attractiveness | Read |
| S16 | [Game Developer: Animating Rain World](https://www.gamedeveloper.com/art/video-animating-i-rain-world-i-and-its-many-squishy-stretchy-creatures) | Point-based procedural animation | Search summary of the page |
| S17 | [Unreal: ML Deformer framework](https://dev.epicgames.com/documentation/en-us/unreal-engine/ml-deformer-framework-in-unreal-engine) | ML deformation workflow | Search summary of the page; frame count unverified |
| S18 | [Bailey et al., Fast and Deep Deformation Approximations, SIGGRAPH 2018 (DOI)](https://doi.org/10.1145/3197517.3201300) | Linear plus learned nonlinear deformation | Search summary of the record |
| S19 | [GDC 2014: An Indie Approach to Procedural Animation](https://gdcvault.com/play/1020049/Animation-Bootcamp-An-Indie-Approach) | Procedural animation with few keyframes | Search summary of the session page |
| S20 | [Godot 4.7: WorkerThreadPool](https://docs.godotengine.org/en/4.7/classes/class_workerthreadpool.html) | Task and group tasks | Search summary of the page |
| S21 | [Voxel Tools: Smooth terrains](https://voxel-tools.readthedocs.io/en/latest/smooth_terrain/) | Transvoxel LOD in a C++ module | Search summary of the page |
| S22 | [Transvoxel algorithm](https://transvoxel.org/) | Seams between voxel LOD levels | Page loads; not read in detail |
| S23 | [Distant Horizons (CurseForge)](https://www.curseforge.com/minecraft/mc-mods/distant-horizons) | Far LOD for explored chunks | Unverified (search summary) |
| S24 | [Godot 4.7: AnimationTree](https://docs.godotengine.org/en/4.7/classes/class_animationtree.html) | Blend trees and state machines | Page loads; general knowledge |
| S25 | [Godot blog: Inverse kinematics returns to Godot 4.6 (2025-12-16)](https://godotengine.org/article/inverse-kinematics-returns-to-godot-4-6/) | IK modifier classes, determinism | Read |
| S26 | [Godot 4.7: SkeletonModifier3D](https://docs.godotengine.org/en/4.7/classes/class_skeletonmodifier3d.html) | Modifiers act on `Skeleton3D` | Page loads; general knowledge |
| S27 | [Godot 4.7 release page](https://godotengine.org/releases/4.7/) | No new IK, LOD or MultiMesh features | Read |
| S28 | [GDC 2016: Motion Matching and The Road to Next-Gen Animation](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road) | Motion matching method | Search summary (session page and press) |
| S29 | [Unreal: Motion Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine) | Pose Search schema and database | Read |
| S30 | [Holden et al., Learned Motion Matching (PDF)](https://www.theorangeduck.com/media/uploads/other_stuff/Learned_Motion_Matching.pdf) | Less memory with neural networks | Search summary |
| S30b | [Voxagon blog: Teardown design notes (2020-11-05)](https://blog.voxagon.se/2020/11/05/teardown-design-notes.html) | Destruction removes level design tools; time limit | Read |
| S30c | [80.lv: Teardown destruction tech](https://80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech) | No structural stability | Unverified (search summary) |
| S31 | [Voxagon blog: The unlikely story of Teardown Multiplayer (2026-03-13)](https://blog.voxagon.se/2026/03/13/teardown-multiplayer.html) | Deterministic destruction commands | Read |
| S32 | [GDC 2017: Breaking Conventions with Breath of the Wild](https://gdcvault.com/play/1024562/Change-and-Constant-Breaking-Conventions) | Chemistry engine | Search summary of the session page |
| S32b | [Game Developer: Breath of the Wild's unconventional mechanics](https://www.gamedeveloper.com/design/video-designing-i-zelda-breath-of-the-wild-i-s-unconventional-mechanics) | Multiplicative design | Unverified (secondary) |
| S33 | [Windows Central: survival game raid guide](https://windowscentral.com/valheim-raids-all-raid-types-and-how-survive-them) | Raids near a base after some days | Unverified (player guide) |
| S34 | [modbot.gg home page](https://www.modbot.gg/) | Features, platforms, prices | Read |
| S35 | [modbot release repository on GitHub](https://github.com/modbot-gg/modbot-releases) | Closed source, release 0.3.39 | Read (GitHub API) |
| S36 | [modbot.gg terms](https://www.modbot.gg/terms) | No reverse engineering; DeepSeek | Read |
| S37m | [modbot.gg modpack gallery](https://www.modbot.gg/modpacks) | 10 packs, quest counts | Read |
| S37 | [Morningstar and Farmer, The Lessons of Lucasfilm's Habitat (1990)](https://www.fudco.com/chip/lessons.html) | Pawn-machine loop; central planning; treasure hunt | Read |
| S38 | [Doran and Parberry, A Prototype Quest Generator (PCG 2011, PDF)](https://ianparberry.com/pubs/pcg2011.pdf) | Quest structure from 750+ quests | Search summary |
| S39 | [Wikipedia: Perverse incentive](https://en.wikipedia.org/wiki/Perverse_incentive) | Cobra story, weak evidence, Hanoi rats | Read |
| S40 | [DeepMind: Specification gaming (2020)](https://deepmind.google/discover/blog/specification-gaming-the-flip-side-of-ai-ingenuity/) | Definition, boat race, mitigations | Read |
| S41 | [Raph Koster: Did players destroy the UO ecology?](https://www.raphkoster.com/?p=46439) | Closed loop and hoarding | Read |
| S42 | [Blizzard: Diablo III auction house update](https://news.blizzard.com/en-us/article/10974978/diablo-iii-auction-house-update) | Auction house removed | Quote from press coverage; page not read |

[S1]: https://docs.godotengine.org/en/4.7/tutorials/performance/using_multimesh.html
[S2]: https://docs.godotengine.org/en/4.7/tutorials/3d/mesh_lod.html
[S3]: https://docs.godotengine.org/en/4.7/tutorials/3d/visibility_ranges.html
[S4]: https://docs.godotengine.org/en/4.7/tutorials/shaders/compute_shaders.html
[S5]: https://gdcvault.com/play/1027214/Advanced-Graphics-Summit-Procedural-Grass
[S6]: https://www.guerrilla-games.com/media/News/Files/GDC2017_VanMuijden_GPUBasedProceduralPlacementInHorizonZeroDawn.pdf
[S7]: https://dev.epicgames.com/documentation/en-us/unreal-engine/nanite-foliage
[S8]: https://advances.realtimerendering.com/s2021/Karis_Nanite_SIGGRAPH_Advances_2021_final.pdf
[S9]: https://docs.godotengine.org/en/4.7/tutorials/performance/thread_safe_apis.html
[S10]: https://github.com/snape/rvo2
[S11]: https://www.taylorfrancis.com/books/9780429100277/chapters/10.1201/b16725-29
[S12]: https://dev.epicgames.com/documentation/en-us/unreal-engine/overview-of-mass-entity-in-unreal-engine
[S13]: https://docs.godotengine.org/en/4.7/classes/class_navigationagent3d.html
[S14]: https://gdconf.com/news/study-ai-freak-o-system-sonys-days-gone-gdc-2018
[S14b]: https://www.gamesradar.com/sony-explain-days-gones-freaker-horde-theyre-alive-have-needs-and-behave-differently
[S15]: https://gamedeveloper.com/design/crafting-the-complex-chaotic-ecosystem-of-i-rain-world-i-
[S16]: https://www.gamedeveloper.com/art/video-animating-i-rain-world-i-and-its-many-squishy-stretchy-creatures
[S17]: https://dev.epicgames.com/documentation/en-us/unreal-engine/ml-deformer-framework-in-unreal-engine
[S18]: https://doi.org/10.1145/3197517.3201300
[S19]: https://gdcvault.com/play/1020049/Animation-Bootcamp-An-Indie-Approach
[S20]: https://docs.godotengine.org/en/4.7/classes/class_workerthreadpool.html
[S21]: https://voxel-tools.readthedocs.io/en/latest/smooth_terrain/
[S22]: https://transvoxel.org/
[S23]: https://www.curseforge.com/minecraft/mc-mods/distant-horizons
[S24]: https://docs.godotengine.org/en/4.7/classes/class_animationtree.html
[S25]: https://godotengine.org/article/inverse-kinematics-returns-to-godot-4-6/
[S26]: https://docs.godotengine.org/en/4.7/classes/class_skeletonmodifier3d.html
[S27]: https://godotengine.org/releases/4.7/
[S28]: https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road
[S29]: https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine
[S30]: https://www.theorangeduck.com/media/uploads/other_stuff/Learned_Motion_Matching.pdf
[S30b]: https://blog.voxagon.se/2020/11/05/teardown-design-notes.html
[S30c]: https://80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech
[S31]: https://blog.voxagon.se/2026/03/13/teardown-multiplayer.html
[S32]: https://gdcvault.com/play/1024562/Change-and-Constant-Breaking-Conventions
[S32b]: https://www.gamedeveloper.com/design/video-designing-i-zelda-breath-of-the-wild-i-s-unconventional-mechanics
[S33]: https://windowscentral.com/valheim-raids-all-raid-types-and-how-survive-them
[S34]: https://www.modbot.gg/
[S35]: https://github.com/modbot-gg/modbot-releases
[S36]: https://www.modbot.gg/terms
[S37m]: https://www.modbot.gg/modpacks
[S37]: https://www.fudco.com/chip/lessons.html
[S38]: https://ianparberry.com/pubs/pcg2011.pdf
[S39]: https://en.wikipedia.org/wiki/Perverse_incentive
[S40]: https://deepmind.google/discover/blog/specification-gaming-the-flip-side-of-ai-ingenuity/
[S41]: https://www.raphkoster.com/?p=46439
[S42]: https://news.blizzard.com/en-us/article/10974978/diablo-iii-auction-house-update

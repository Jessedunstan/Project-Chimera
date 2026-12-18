# Requirement Sheet: 03 — Characters, NPCs & Fantasy Humanoids (`REQ_CHARACTERS_AND_NPCS`)

> **Domain:** `Chimera.Core.Micro`, `Chimera.Core.Macro.Anatomy`, `Chimera.Presentation.Godot`
> **Governing Laws:** Tenet I (Pure C#), Tenet II (Determinism), Tenet IV (Zero Faking), Tenet VII (Don't Reinvent the Wheel)

---

## Architecture Standard (Don't Reinvent the Wheel)
- **3D Mesh & Parametric Morph Pipeline:** Use **Godot 4 `Humanizer` (`NitroxNova/humanizer`)** backed by **MakeHuman / MPFB2** open-source base meshes and `.glb` Shape Keys (Blend Shapes).
- **Simulation Ownership:** All genetics, race traits, anatomical tissues, health, and psychology live in `Chimera.Core`; Godot `Humanizer` / `MeshInstance3D` blend shapes are strictly a **presentation projection** driven deterministically from `Chimera.Core` genome/appearance sliders via `DoubleBufferedSnapshot<T>`.

---

## Checklist

- [x] **[REQ-CHAR-01] Multi-Race & Sex Support (Core + Presentation):** Support **Human, Elf, Dwarf, Goblin, and Giant** (plus custom/hybrid lineages), **both Male and Female**, with race-specific stature, ear/brow/jaw/limb proportions, and tissue/bone scaling derived from `MultiSpeciesGenome` / `DwarfGenome`.
- [x] **[REQ-CHAR-02] Oblivion-Style Full Face & Body Morphing (`Humanizer` / MPFB2):** Import `Humanizer` + MPFB2 `.glb` humanoid models into `src/Chimera.Presentation.Godot/` with runtime **Blend Shapes** for full facial customization (brow ridge, nose bridge/width/tilt, cheekbone height, jaw width/chin, eye spacing/tilt, ear point/length, lip fullness, age wrinkles, muscle/fat mass, skin/hair/eye pigment).
- [x] **[REQ-CHAR-03] Deterministic Seed-to-Face Projection:** An NPC's facial morph weights and body proportions are 100% deterministic functions of `(WorldSeed, LineageId, GenomeSeed)`—zero `System.Random`—so an NPC looks identical across saves, timelines, and replays.
- [x] **[REQ-CHAR-04] Authentic Anatomical Tissue Layers (`DfTissueLayer`):** Every humanoid has authentic layered anatomy (skin, fat, muscle, bone, vital organs, ears/fingers) in `Chimera.Core.Macro.Anatomy` wired to `AnatomicalCombatResolver`.
- [x] **[REQ-CHAR-05] Emergent Psychology & Inner Senate:** NPCs carry `TraitPsychologyProfile`, `TriadicInnerSenate`, `ContinuousMoodModel`, and `TraumaAndCatharsisSystem` sliders that drive autonomous decisions, combat morale, and Ollama dialogue humanization.
- [x] **[REQ-CHAR-06] Player Character Creator & Timeline Possess/Create Flow:** Players can either **customize a new character** (race, sex, full facial/body morph sliders, starting traits) OR **select any historical figure** at a chosen point on the 2,000-year timeline to inhabit.
- [x] **[REQ-CHAR-07] Runtime Behavioral Tests:** Genome inheritance, deterministic appearance hash stability, and anatomical damage tests pass in `src/Chimera.Tests/`.

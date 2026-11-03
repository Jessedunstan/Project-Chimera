# 2 - STAGING R&D (Isolated Deep-Sim) - Handoff
Owns: src/Staging/<Module>/ ONLY. Never edit src/Chimera.Core/ or MainWorld.cs. Open this chat only when prototyping complex new math.
Boot: AGENTS.md (read fully, sections 0, 4, 18, 19, 20), docs/PRD_MASTER.md, wiki/README.md plus the wiki sub-page of your module, this file.
Staging modules that exist: src/Staging/DwarfFortress (+ tests), src/Staging/RainWorldEcology, src/Staging/RimWorldPsychology. Wiki: wiki/dwarf_fortress/, wiki/rain_world/, wiki/rimworld/.

## Status
- Earlier staging chats (Universal Kinetic Striker, Acoustic Impedance/work-hardening, Minecraft Voxel REA) finished; their work graduated into Core (tests pass in Chimera.Tests). Nothing is pending from them as far as HANDOFF_STATE.md shows - verify before assuming.
- Definition of Done for staging: submit a candidate package to COMMANDER inbox: math + unmanaged structs + xUnit tests in the staging project + a one-paragraph presentation plan (what Godot will show). Core integration and Godot work happen under COMMANDER/sprints.

## Next prototype ideas & Locked Design Blueprints (Codified - DO NOT FORGET)
- **Frontier A: Rain World Den/Hibernation & Diluvian Hazard Cycle (`src/Staging/RainWorldEcology`)**
  - *Design:* Autonomous creatures dynamically navigate 3D voxels to locate procedural den cavities when diluvian rain cycles or barometric drops trigger.
  - *Math/Ecology:* Kleiber's metabolic scaling law ($B = M^{3/4}$) slows baseline energy burn during hibernation. Fear-aggression vectors decay/accumulate per tick.
  - *Zero-Alloc Structs:* Unmanaged `EcologyDenState` bitfield, `CreatureDenMemory` unmanaged struct buffer in `Span<T>`.
  - *Presentation Hook:* Godot creature den entry animation, ambient biometric resting sounds, rain threat HUD barometer.

- **Frontier B: RimWorld Need-Decay, Cavern Claustrophobia & Mental Breaks (`src/Staging/RimWorldPsychology`)**
  - *Design:* Continuous need curves (nourishment, rest, outdoor recreation, cavern headroom/claustrophobia) driving unmanaged FSM mental break thresholds.
  - *Math/Psychology:* Poisson hazard rate accumulator for social fights and catharsis. Claustrophobia multiplier derived from open overhead voxel raycast (solid ceiling within 2 voxels over 1,200 ticks = high break risk).
  - *Zero-Alloc Structs:* `ContinuousNeedCurve`, `MentalBreakAccumulator` (pure C# unmanaged memory).
  - *Presentation Hook:* Pawn thought bubble HUD icons, mood breakdown screen vignette, social fight floating kinetic spark particles.

- **Frontier C: Dwarf Fortress Pressurized Hydrology & Structural Erosion (`src/Staging/DwarfFortress`)**
  - *Design:* Dynamic hydrostatic head pressure ($P = \rho g h$) and Bernoulli fluid impact against vertical voxel walls, threatening cantilever overhangs and depositing silt.
  - *Math/Hydrology:* Hydrostatic momentum vectors, shear stress check against `MaterialYieldTensor` (weak dirt dams collapse under 3+ voxels of water head pressure).
  - *Zero-Alloc Structs:* `HydrostaticPressureChunkGrid` packed into fixed $16 \times 16 \times 16$ flat array.
  - *Presentation Hook:* Splashing volumetric fluid impact spray shader, wall cracking decal/stress visualization, dam blowout particulate burst.

## Inbox
(none yet)

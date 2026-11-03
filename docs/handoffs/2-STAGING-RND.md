# 2 - STAGING R&D (Isolated Deep-Sim) - Handoff
Owns: src/Staging/<Module>/ ONLY. Never edit src/Chimera.Core/ or MainWorld.cs. Open this chat only when prototyping complex new math.
Boot: AGENTS.md (read fully, sections 0, 4, 18, 19, 20), docs/PRD_MASTER.md, wiki/README.md plus the wiki sub-page of your module, this file.
Staging modules that exist: src/Staging/DwarfFortress (+ tests), src/Staging/RainWorldEcology, src/Staging/RimWorldPsychology. Wiki: wiki/dwarf_fortress/, wiki/rain_world/, wiki/rimworld/.

## Status
- Earlier staging chats (Universal Kinetic Striker, Acoustic Impedance/work-hardening, Minecraft Voxel REA) finished; their work graduated into Core (tests pass in Chimera.Tests). Nothing is pending from them as far as HANDOFF_STATE.md shows - verify before assuming.
- Definition of Done for staging: submit a candidate package to COMMANDER inbox: math + unmanaged structs + xUnit tests in the staging project + a one-paragraph presentation plan (what Godot will show). Core integration and Godot work happen under COMMANDER/sprints.

## Next prototype ideas (not started)
- Rain World den/hibernation + hunt state machines (RainWorldEcology).
- RimWorld need-decay/mental-break integration with job driver (RimWorldPsychology).
- DF hydrology pressure/flow extensions for the new fluid voxels (DwarfFortress).

## Inbox
(none yet)

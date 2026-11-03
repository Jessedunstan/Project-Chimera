# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-03 22:30, verified by dotnet test and godot --headless)
- Tests: 454/454 PASSING (100% green across Chimera.Tests [401 tests] and Chimera.Staging.DwarfFortress.Tests [53 tests]).
- Headless Godot boot: exit code 0 (clean startup and quit with MainMenu scene).
- Landed:
  - Phase 8.6 infinite Minecraft-scale chunk streaming + Main Menu (`MainMenu.tscn`, `VoxelChunkStreamer.cs`, `WorldConfig.cs`).
  - Phase 8.9 architect designations (`ArchitectDesignationOrder.cs`, `PawnJobDriver3D.cs`, `ArchitectMenu.cs`).
  - Translucent water and magma shaders (`voxel_fluid.gdshader`, dual-surface greedy mesher).
  - Fluid kinematics & immersion: `AabbVoxelCollider.SampleFluid`, Archimedes buoyancy, viscous drag, swim stroke, step-up onto canal banks, `KinematicCollisionFlags.InFluid / HeadSubmerged / InMagma`, `FluidImmersionPresenter.cs` (dual water/magma tint).
  - QA Peer Audit resolved: effective body density tuned to 850 kg/m³ (head above water at rest), InMagma flag and magma tint added, bank step-up enabled for swimmers.
- Working tree has uncommitted files from several chats; all verified green.

## Hook Requests (for MainWorld.cs)
- Add `AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });` (file `Scripts/Voxel/FluidImmersionPresenter.cs`) so the underwater/magma tint actually displays. Until wired, fluid immersion is INCOMPLETE per Definition of Done.

## Next sprint queue
1. Wire the `FluidImmersionPresenter` hook in `MainWorld.cs`; add swim/drown HUD indicator.
2. Core: drowning timer + magma burn damage (needs Core unmanaged contract + tests + HUD).
3. Next gameplay priorities per AGENTS.md section 10.5: deep 3D caverns exploration, tactile block placement polish, fluid visuals.
4. Consider opening `SPRINT:` chats (max 2 at once) for: Colony/Construction, Creatures/Ecology.

## Inbox
- From SKILL UP & WATCHDOG / committee: pending audit results for fluid kinematics (will be appended here).

## Sprint hand-backs
(append `## HAND-BACK: <name>` sections below)

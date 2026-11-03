# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: src/Chimera.Core/, src/Chimera.Presentation.Godot/ (incl. MainWorld.cs), src/Chimera.Tests/, docs/MASTER_PLAN_SYNC.json. Also acts as the former "Hub": priorities, arbitration, spawning sprints.
Boot: AGENTS.md (read fully, sections 0, 18, 19, 20), HANDOFF_PROTOCOL.md, docs/PRD_MASTER.md, wiki/README.md, docs/CHAT_ROSTER.md, this file, then the "Stream 1" block of HANDOFF_STATE.md for history.

## Status (as of 2026-11-04 00:05, verified by dotnet test and godot --headless)
- Tests: 462/462 PASSING (100% green across Chimera.Tests [409 tests] and Chimera.Staging.DwarfFortress.Tests [53 tests]).
- Headless Godot boot: exit code 0 (clean startup and quit with MainMenu scene).
- Landed:
  - Phase 8.6 infinite Minecraft-scale chunk streaming + Main Menu (`MainMenu.tscn`, `VoxelChunkStreamer.cs`, `WorldConfig.cs`).
  - Phase 8.9 architect designations (`ArchitectDesignationOrder.cs`, `PawnJobDriver3D.cs`, `ArchitectMenu.cs`).
  - Translucent water and magma shaders (`voxel_fluid.gdshader`, dual-surface greedy mesher).
  - Fluid kinematics & immersion relay: `AabbVoxelCollider.SampleFluid`, Archimedes buoyancy, viscous drag, swim stroke, step-up onto canal banks, `KinematicCollisionFlags.InFluid / HeadSubmerged / InMagma`, `FluidImmersionPresenter.cs` (dual water/magma tint).
  - Core physiological submersion hazard simulation (`FluidSubmersionState.cs` in `Chimera.Core.Physics`): discrete 60Hz breath depletion, open-air breath recovery, drowning damage accumulator, and magma thermal damage accumulator. Pure C#, zero heap allocations.
  - Presentation Swim/Drown/Magma HUD Indicator: Wired in `FluidImmersionPresenter.cs` and `MainWorld.cs`, showing real-time animated breath bubbles `🫧 Breath: [●●●●●○○○○○] 12.4s`, drowning alert flashing, magma critical heat warnings, and surface swimming status.
  - Deep 3D Cavern Exploration & Streaming Expansion: Expanded chunk generation and streaming bounds down to `cy = -6` (world Y = -96m), enabling exploration through all 3 Dwarf Fortress cavern layers (Cavern 1 Spore Forest: -9..11m, Cavern 2 Sunken Sea: -39..-14m, Cavern 3 Adamantine Abyss: -68..-44m) down to the Magma Sea (-80m). Extended Commander Mode Z-slicing down to -96m and added real-time subterranean zone/stratum HUD telemetry.
  - Ingested Inbox item from SKILL UP & WATCHDOG: Added `RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced` to `src/Chimera.Tests/ContractsAndArchitectureTests.cs`, programmatically enforcing AGENTS.md <= 20 KB and handoffs <= 12 KB budgets.
- Working tree has uncommitted files from several chats; all verified green.

## Hook Requests (for MainWorld.cs)
- None pending (all hooked).

## Next sprint queue
1. Tactile block placement polish: 3D placement raycast orientation, preview wireframe improvements, material-specific placement sounds.
2. Fluid visuals: dynamic surface froth / splash particle effects when entities enter water/magma.
3. Colonist / creature swimming: extend `PawnJobDriver3D` and `EcologyRealizer` to navigate submerged passages with buoyant pathfinding.
4. Consider opening `SPRINT:` side-chats (max 2 at once) for: Colony/Construction, Creatures/Ecology.

## Inbox
- [Processed] From SKILL UP & WATCHDOG: Rules Diet test added to `ContractsAndArchitectureTests.cs`.
- From SKILL UP & WATCHDOG / committee: pending audit results for fluid kinematics (will be appended here).
- From SKILL UP & WATCHDOG: Rules Diet complete! `AGENTS.md` is 17.3 KB (16.9 KB, <= 20 KB budget); full text in `docs/RULES_REFERENCE.md` (37.2 KB). Ready for COMMANDER to add programmatic architecture test to `src/Chimera.Tests/ContractsAndArchitectureTests.cs`:
  ```csharp
  [Fact]
  public void RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced()
  {
      string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
      string agentsPath = System.IO.Path.Combine(solutionDir, "AGENTS.md");
      Assert.True(System.IO.File.Exists(agentsPath), "AGENTS.md must exist.");
      var fi = new System.IO.FileInfo(agentsPath);
      Assert.True(fi.Length <= 20480, $"AGENTS.md must be <= 20 KB (currently {fi.Length} bytes).");
      string content = System.IO.File.ReadAllText(agentsPath);
      Assert.Contains("## 0. CRITICAL CORE", content);
      Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "docs", "STUDIO_MASTER_PLAN.md")), "docs/STUDIO_MASTER_PLAN.md must not exist.");
      string handoffsDir = System.IO.Path.Combine(solutionDir, "docs", "handoffs");
      if (System.IO.Directory.Exists(handoffsDir))
      {
          foreach (var hf in System.IO.Directory.EnumerateFiles(handoffsDir, "*.md"))
          {
              var hfi = new System.IO.FileInfo(hf);
              Assert.True(hfi.Length <= 12288, $"{System.IO.Path.GetFileName(hf)} exceeds 12 KB limit ({hfi.Length} bytes).");
          }
      }
  }
  ```

## Sprint hand-backs
(append `## HAND-BACK: <name>` sections below)

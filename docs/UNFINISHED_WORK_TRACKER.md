# Project Chimera - Unfinished & Forgotten Work Tracker

> **Generated:** 2026-12-26 23:19 | **Generator:** `scripts/audit_unfinished_work.ps1`
> **Method:** Parses `Chimera.Presentation.Godot.csproj` `<ProjectReference>` / `<Compile Include>` targets and computes a fixed-point transitive type-reference closure over comment/string-stripped C# sources into `src/Chimera.Core/` and `src/Staging/`.
> **Honest Limit:** Static text-token type-reference closure (not a Roslyn semantic call-graph); dead-method references still count as reachable.

## 1. Summary Counts

| Bucket | Count | Meaning |
|---|---:|---|
| **Godot-Reachable Core Type Files** | 595 | Referenced by Godot/Narrative/Voice or transitively via live Core |
| **Tool / Runner-Only Core Type Files** | 3 | Referenced by `tools/` only, not Godot-reachable |
| **Core-Orphaned (Unwired in Game)** | 0 | Built in `src/Chimera.Core/` with 0 Godot-reachable type refs |
| **Staging Linked Into Godot (0 Live/Godot Refs)** | 0 | In `Chimera.Presentation.Godot.csproj` (may have internal Staging refs) with 0 Godot/Live-Core refs |
| **Staging-Only (Never Graduated)** | 0 | Not linked in Godot `.csproj` and 0 Godot/Live-Core refs |

## 2. Core-Orphaned Systems (Built in Core, Not Wired Into the Game)


## 3. Tool / Runner-Only Core Type Files

- `src/Chimera.Core/Ecology/CreatureEmbodimentProfile.cs`
- `src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs`
- `src/Chimera.Core/Simulation/LatentBotHarness.cs`

## 4. Staging Linked Into Godot With 0 Godot/Live-Core Refs


## 5. Staging-Only Systems (Not Linked in Godot, 0 Godot/Live-Core Refs)


## 6. How to Use This Tracker
- Re-run `powershell -ExecutionPolicy Bypass -File scripts/audit_unfinished_work.ps1` after any sprint.
- Pick items from Section 2, 4, or 5 and hand them to `1 - COMMANDER` to wire into `MainWorld.cs` / `WorldRenderSnapshot.cs` (or delete if superseded).

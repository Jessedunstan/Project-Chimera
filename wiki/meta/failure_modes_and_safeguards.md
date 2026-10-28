# Project Chimera — Failure Modes, Defect Memory & Quality Safeguards

This living register records every failure mode, architectural drift, and environmental bug encountered during the development of Project Chimera. Each entry links directly to the automated regression test and architectural rule that prevents its recurrence.

---

## Registry of Lessons & Active Safeguards

### FM-001: Windows PowerShell 5.1 ANSI Code Page Fallback (Mojibake)
- **Subsystem:** Tooling & Web Documentation (`wiki/index.html`, `wiki/build_viewer.ps1`)
- **Root Cause:** A generator script containing UTF-8 emojis was written without a UTF-8 BOM. When executed under Windows PowerShell 5.1 (`powershell.exe`), the shell interpreted the multi-byte sequences as individual Windows-1252 ANSI characters, baking Mojibake character sequences into `index.html`.
- **Permanent Prevention:**
  1. `wiki/build_viewer.ps1` now uses pure 7-bit ASCII HTML entities (`&#x1F3AE;`) and JavaScript unicode escapes (`\u{1F3AE}`), making it 100% immune to any code page.
  2. Mandated UTF-8 console output in `AGENTS.md §3` (`[Console]::OutputEncoding = [System.Text.Encoding]::UTF8`).
  3. Added automated regression test `RepositoryIntegrity_NoMojibakeOrCorruptedEncodingInDocsOrWeb` in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
- **Status:** Immunized. Verified by continuous test gate.

### FM-002: Model-View Boundary Drift (Accidental Engine Imports)
- **Subsystem:** Architecture Core (`src/Chimera.Core/`)
- **Root Cause:** Risk of developers or subagents importing `Godot` namespaces into pure simulation assemblies.
- **Permanent Prevention:**
  1. Automated reflection test `ModelViewIsolation_CoreAssemblyHasZeroGodotReferences` in `ContractsAndArchitectureTests.cs` scans `Chimera.Core.dll` and asserts zero references to `GodotSharp`.
- **Status:** Immunized. Verified by continuous test gate.

### FM-003: Subsystem Namespace Collisions on Core Merge
- **Subsystem:** Core Micro-Simulation (`Chimera.Core.Micro`)
- **Root Cause:** Merging staging candidates that share type names with existing Core types (e.g. `SocialRelationshipRecord`).
- **Permanent Prevention:**
  1. Staged subsystem types are partitioned into dedicated sub-namespaces (e.g. `Chimera.Core.Micro.SocialWeb`) or unified via shared interface contracts.
  2. Audited by `chimera-core-integrator` prior to deleting staging references.
- **Status:** Immunized. Verified by continuous test gate.

### FM-004: Sensory Blindness in Creature Threat Perception
- **Subsystem:** Dynamic Ecology AI (`SliderDrivenCreatureAI.cs`)
- **Root Cause:** AI evaluation only checked visual FOV angles. Targets at 90° or behind the observer on flat ground were completely invisible despite being 2 units away.
- **Permanent Prevention:**
  1. Integrated dual-modal perception checking visual cone line-of-sight OR acoustic tremor sensing (`CanHearSound`).
  2. Verified by unit test `SliderDrivenCreatureAI_Steps60HzKinematicsAndDynamicThreatTransitions`.
- **Status:** Immunized. Verified by continuous test gate.

---

## Operating Protocol for New Defects
Whenever an unexpected error occurs:
1. Log root cause and affected files above.
2. Add an explicit assertion to `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
3. Re-run `dotnet test Chimera.sln` to prove the guardrail catches the issue.

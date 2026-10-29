---
name: chimera-bridge-sentinel
description: >-
  The Contract Bridge Guardian and Feature Actualization Sentinel for Project Chimera. Continuously audits
  Chimera.Core against Chimera.Presentation.Godot, validates naming and interface compliance with
  docs/NAMING_AND_CONTRACT_DICTIONARY.md, guarantees zero Godot references leak into Core, tracks
  un-rendered Core capabilities in wiki/presentation/presentation_coverage_matrix.md, and enforces
  the FLOW Uncompromising Depth Gate (no mockups, no placeholders).
---

# Chimera Bridge Sentinel Skill (`chimera-bridge-sentinel`)

The **Bridge Sentinel** is the automated architectural gatekeeper governing communication between **`Chimera.Core` (.NET 8 Pure C#)** and **`Chimera.Presentation.Godot` (Godot 4.7.2 Mono)**.

It ensures that:
1. **Model-View Decoupling is Absolute:** Zero references to `Godot`, `GodotSharp`, or scene nodes exist in `Chimera.Core`.
2. **Naming & Unit Conventions are Strictly Harmonized:** All code complies with [`docs/NAMING_AND_CONTRACT_DICTIONARY.md`](../../docs/NAMING_AND_CONTRACT_DICTIONARY.md).
3. **No Simulation Feature Remains Invisible:** Every capability developed in `Chimera.Core` (hydrology, stress tensors, creature mood, weather hazards, and structural cave-ins) is systematically tracked and projected into Godot presentation via [`DoubleBufferedSnapshot<T>`](../../src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs).
4. **FLOW-Quality & Anti-Shortcut Enforcement:** Agents are strictly prevented from implementing fake viewmodels, mock timers, or superficial client-authoritative hacks.

```mermaid
flowchart TD
    Prompt[Incoming Prompt / Code Modification] --> ScanPurity[1. Purity Scan: Zero Godot in Core]
    ScanPurity --> ScanNaming[2. Naming & Units Audit: Dictionary Alignment]
    ScanNaming --> ScanCoverage[3. Coverage Audit: Unprojected Sim State Discovery]
    ScanCoverage --> CheckDepth[4. Quality Check: Anti-Shortcut & Real Systems]
    
    CheckDepth -->|Compliant| SyncMatrix[5. Update Living Wiki: presentation_coverage_matrix.md]
    CheckDepth -->|Drift / Mock Detected| Reject[6. Reject & Enforce Real Core Contract First]
```

---

## 1. The 4 Non-Negotiable Bridge Invariants

| Invariant | Specification | Enforcement Mechanism |
|---|---|---|
| **Zero Godot in Core** | `Chimera.Core` references only `System.*`, `System.Numerics`, and standard .NET 8. | Tested by `ContractsAndArchitectureTests.Core_HasZeroReferencesToGodot`. |
| **Simulation Authority** | Presentation captures player *intent* (`KinematicInput`), while Core resolves *physics* (`AabbVoxelCollider.Step`). | Verified by `AabbVoxelWorldIntegrationTests`. |
| **Lock-Free Snapshots** | Communication across threads occurs strictly through `DoubleBufferedSnapshot<T>` using `Interlocked.Exchange`. | Verified by `AllocationInvariantTests`. |
| **Uncompromising Depth** | No placeholders or fake viewmodels. Weapons, tools, and actions exist only when backed by Core item registries and material tensors. | Monitored by `chimera-bridge-sentinel`. |

---

## 2. Universal Dictionary & Unit Alignment Rules

Bridge Sentinel validates that all shared types adhere to [`docs/NAMING_AND_CONTRACT_DICTIONARY.md`](../../docs/NAMING_AND_CONTRACT_DICTIONARY.md):

1. **Spatial Units:** 1 voxel = $1.0\text{ meter}$.
2. **Mass:** Kilograms ($kg$).
3. **Timesteps:** Fixed $60\text{ Hz}$ micro-ticks ($dt = 1/60\text{ s} \approx 0.016667\text{ s}$). Variable delta time is forbidden in simulation updates.
4. **Temperature:** Internally in Kelvin ($K$), converted to Celsius for HUD telemetry.
5. **Continuous Sliders:** Normalized $[0.0, 1.0]$ for dimensionless factors; strongly typed `SliderId : ushort`.
6. **Vectors:** `System.Numerics.Vector3` in Core; converted to `Godot.Vector3` exclusively inside presentation scripts.

---

## 3. Presentation Coverage Matrix Protocol

Whenever an agent adds, refactors, or promotes a feature in `Chimera.Core`:
1. Inspect [`wiki/presentation/presentation_coverage_matrix.md`](../../wiki/presentation/presentation_coverage_matrix.md).
2. Check if the newly added Core state is represented in [`WorldRenderSnapshot.cs`](../../src/Chimera.Core/Presentation/WorldRenderSnapshot.cs).
3. If not yet rendered, mark the feature as `🟡 Core Ready — Presentation Hook Pending` and record the required presentation node, shader uniform, or HUD element.
4. When presentation hooks are wired in Godot, update the status to `🟢 Fully Rendered & Verified`.

---

## 4. Execution Checklists for Agents

Before completing any task touching Core or Presentation:
- [ ] Run `dotnet test Chimera.sln` to ensure 100% green tests.
- [ ] Verify that no `using Godot;` exists anywhere in `src/Chimera.Core/`.
- [ ] Confirm that player input flows as `KinematicInput` $\to$ `AabbVoxelCollider.Step` $\to$ `WorldRenderSnapshot`.
- [ ] Verify that `wiki/presentation/presentation_coverage_matrix.md` is updated.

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

It eliminates the "Paper Rule Fallacy" by pairing documentation with programmatic audit scripts ([`scripts/audit_bridge_coverage.ps1`](../../scripts/audit_bridge_coverage.ps1)) and xUnit architectural reflection assertions ([`src/Chimera.Tests/Presentation/SpatialAndBridgeSentinelTests.cs`](../../src/Chimera.Tests/Presentation/SpatialAndBridgeSentinelTests.cs)).

It ensures that:
1. **Model-View Decoupling is Absolute:** Zero references to `Godot`, `GodotSharp`, or scene nodes exist in `Chimera.Core`.
2. **Naming & Unit Conventions are Strictly Harmonized:** All code complies with [`docs/NAMING_AND_CONTRACT_DICTIONARY.md`](../../docs/NAMING_AND_CONTRACT_DICTIONARY.md).
3. **No Simulation Feature Remains Invisible:** Every capability developed in `Chimera.Core` (hydrology, mud silt agriculture, stress tensors, creature mood, weather hazards, and structural cave-ins) is systematically tracked and projected into Godot presentation via [`DoubleBufferedSnapshot<T>`](../../src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs).
4. **Voxel Primacy & Anti-Shortcut Enforcement:** Agents are strictly prevented from implementing fake primitive mesh props (`BoxMesh`, `CylinderMesh`), mock timers, or superficial client-authoritative hacks.

```mermaid
flowchart TD
    Prompt[Incoming Prompt / Code Modification] --> ScanPurity[1. Purity Scan: Zero Godot in Core]
    ScanPurity --> ScanNaming[2. Naming & Units Audit: Dictionary Alignment]
    ScanNaming --> ScanCoverage[3. Coverage Audit: scripts/audit_bridge_coverage.ps1]
    ScanCoverage --> CheckDepth[4. Quality Check: Voxel Primacy & Real Systems]
    
    CheckDepth -->|Compliant| SyncMatrix[5. Update Living Wiki: presentation_coverage_matrix.md]
    CheckDepth -->|Drift / Mock Detected| Reject[6. Reject & Enforce Real Core Contract First]
    SyncMatrix --> TestGate[7. Run SpatialAndBridgeSentinelTests in Chimera.Tests]
```

---

## 1. The 5 Non-Negotiable Bridge Invariants

| Invariant | Specification | Programmatic Enforcement Mechanism |
|---|---|---|
| **Zero Godot in Core** | `Chimera.Core` references only `System.*`, `System.Numerics`, and standard .NET 8. | Tested by `ContractsAndArchitectureTests.ModelViewIsolation_CoreAssemblyHasZeroGodotReferences`. |
| **Simulation Authority** | Presentation captures player *intent* (`KinematicInput`), while Core resolves *physics* (`AabbVoxelCollider.Step`). | Verified by `AabbPhysicsTests` and `SpatialAndBridgeSentinelTests`. |
| **Lock-Free Snapshots** | Communication across threads occurs strictly through `DoubleBufferedSnapshot<T>` using `Interlocked.Exchange`. | Verified by `ContractsAndArchitectureTests` and `AllocationInvariantTests`. |
| **Voxel Primacy** | Physical structures exist exclusively as discrete voxels in `VoxelWorld`; floating primitive `BoxMesh` shelters are forbidden. | Verified by `SpatialAndBridgeSentinelTests`. |
| **Presentation Coverage** | Every Core subsystem namespace must be audited and tracked in `wiki/presentation/presentation_coverage_matrix.md`. | Audited by `scripts/audit_bridge_coverage.ps1` and `SpatialAndBridgeSentinelTests`. |
| **Autonomous Readiness Audit** | Design Labs must run automated presentation-simulation parity audits mapping all sim states to visual shaders/meshes/overlays (not just text HUD). | Enforced by `PresentationSimulationParityTests` and in-engine visual audits. |

---

## 2. Universal Dictionary & Unit Alignment Rules

Bridge Sentinel validates that all shared types adhere to [`docs/NAMING_AND_CONTRACT_DICTIONARY.md`](../../docs/NAMING_AND_CONTRACT_DICTIONARY.md):

1. **Spatial Units:** 1 voxel = $1.0\text{ meter}$.
2. **Mass:** Kilograms ($kg$).
3. **Timesteps:** Fixed $60\text{ Hz}$ micro-ticks ($dt = 1/60\text{ s} \approx 0.016667\text{ s}$). Variable delta time is forbidden in simulation updates.
4. **Temperature:** Internally in Kelvin ($K$) or Degrees Urist ($U$), converted for HUD telemetry.
5. **Continuous Sliders:** Normalized $[0.0, 1.0]$ for dimensionless factors; strongly typed `SliderId : ushort`.
6. **Vectors:** `System.Numerics.Vector3` in Core; converted to `Godot.Vector3` exclusively inside presentation scripts.

---

## 3. Automated Presentation Coverage Audit Protocol

Run the programmatic coverage auditor to scan `src/Chimera.Core/` against `src/Chimera.Presentation.Godot/` and `wiki/presentation/presentation_coverage_matrix.md`:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\audit_bridge_coverage.ps1
```

Whenever an agent adds, refactors, or promotes a feature in `Chimera.Core`:
1. Run `.\scripts\audit_bridge_coverage.ps1` and inspect [`wiki/presentation/presentation_coverage_matrix.md`](../../wiki/presentation/presentation_coverage_matrix.md).
2. Check if the newly added Core state is represented in [`WorldRenderSnapshot.cs`](../../src/Chimera.Core/Presentation/WorldRenderSnapshot.cs) or consumed by presentation scripts.
3. If not yet rendered, mark the feature as `🟡 Core Ready — Presentation Hook Pending` and record the required presentation node, shader uniform, or HUD element.
4. When presentation hooks are wired in Godot, update the status to `🟢 Fully Rendered & Verified`.

---

## 4. Execution Checklists for Agents

Before completing any task touching Core or Presentation:
- [ ] Run `dotnet test Chimera.sln` to ensure 100% green tests (including `SpatialAndBridgeSentinelTests`).
- [ ] Verify that no `using Godot;` exists anywhere in `src/Chimera.Core/`.
- [ ] Confirm that player input flows as `KinematicInput` $\to$ `AabbVoxelCollider.Step` $\to$ `WorldRenderSnapshot`.
- [ ] Verify that `wiki/presentation/presentation_coverage_matrix.md` is updated and passes `SpatialAndBridgeSentinelTests`.

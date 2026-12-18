# Requirement Sheet: 05 — Voxels, Fluids & Destruction (`REQ_PHYSICS_VOXELS`)

> **Domain:** `Chimera.Core.Physics`, `Chimera.Core.Voxel`, `Chimera.Presentation.Godot.Voxel`
> **Governing Laws:** Tenet I (Pure C#), Tenet III (Emergence), Tenet IV (Zero Faking), Tenet V (60Hz 0B GC)

---

## Checklist

- [x] **[REQ-PHYS-01] Swept AABB Voxel Collision:** `AabbVoxelCollider` in `src/Chimera.Core/Physics/AabbVoxelCollider.cs` resolves continuous swept collisions against `VoxelWorld` with real gravity ($g \ge 9.81\text{ m/s}^2$) and zero tunneling.
- [x] **[REQ-PHYS-02] Emergent Structural Collapse & Cantilever Stress:** `DetonateStructuralJointEngine` evaluates voxel structural integrity and material yield tensors from `MaterialRegistry` (no floating blocks, no hardcoded yield ternaries).
- [x] **[REQ-PHYS-03] Fluvial Hydrology & Inverted U-Bend Air Traps:** `FluvialHydrologyEngine` simulates pressurized fluid flow and emergent siphon air traps without hardcoded `IsInsideActiveAirPocket` boxes.
- [x] **[REQ-PHYS-04] Kinetic Excavation & Crossbow Ballistics:** Excavation derives from `UniversalKineticStrikerEngine` / `CrossbowBallisticEngine` with continuous wear (`ContinuousStrikerWearModifier`) rather than magical block deletion.
- [x] **[REQ-PHYS-05] Runtime Behavioral & Chaos Fuzz Tests:** Physics, hydrology, and structural collapse pass runtime tests in `src/Chimera.Tests/`.

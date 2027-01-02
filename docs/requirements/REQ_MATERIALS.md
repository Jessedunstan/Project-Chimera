# Requirement Sheet: 02 — Materials & Matter (`REQ_MATERIALS`)

> **Domain:** `Chimera.Core.Macro.Materials`, `Chimera.Presentation.Godot.Voxel`
> **Governing Laws:** Tenet I (Pure C#), Tenet III (Emergence), Tenet IV (Zero Faking), Law X (Mass Conservation)

---

## Checklist

- [x] **[REQ-MAT-01] Complete Material Registry Parity:** Every `MaterialId` enum value (wood, stone, ore, metal, soil, fluid, flesh, bone) has a full `DfMaterialTensor` entry in `src/Chimera.Core/Macro/Materials/MaterialRegistry.cs` with physical density, thermal conductivity, melting/ignition thresholds, and fracture yield.
- [x] **[REQ-MAT-02] Zero Registry Bypass:** No engine in `src/Chimera.Core/` or `src/Staging/` hardcodes material yields, densities, or flammability in `if/else` or ternary expressions (`== MaterialId.* ? ...`). All lookups MUST query `MaterialRegistry`.
- [x] **[REQ-MAT-03] Core ↔ Presentation Item Catalog Parity:** Every `MaterialId` craftable or droppable as a micro-voxel item is mapped in `src/Chimera.Presentation.Godot/Scripts/Voxel/MicroVoxelItemCatalog.cs` with hue-shifted color ramps (3:1 contrast) and zero stretched 8x8x8 proxies.
- [x] **[REQ-MAT-04] Mass Conservation ($m = \sum V_i \rho_i$):** Excavated debris, crafted items, and structural fragments derive mass directly from voxel volume $\times$ `MaterialRegistry` density.
- [x] **[REQ-MAT-05] Emergent Thermodynamics & Phase Change:** `DfThermodynamicsEngine` drives heating, ignition, melting, and obsidian quenching from `MaterialRegistry` thermal tensors without scripted timers.
- [x] **[REQ-MAT-06] Runtime Behavioral Tests:** Material registry completeness, mass conservation, and zero-allocation material queries are covered by passing xUnit tests in `src/Chimera.Tests/`.
- [x] **[REQ-MAT-07] Wood/Structural Tensile Parity & Tree Cross-Section Snapping / Sleep:** Every wood, flora, and structural `MaterialId` in `MaterialRegistry.cs` defines strictly positive `SolidDensity`, `TensileYield`, and `ShearYield` tensors, and `TreeGrowthAndPhenologyEngine` drives multi-segment cross-section tensile snapping at any carved height via `MaterialRegistry` plus idle physics/material sleep (`IsPhysicsSleeping`, `IdleTicks`).

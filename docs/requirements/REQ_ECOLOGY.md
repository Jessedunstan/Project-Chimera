# Requirement Sheet: 06 — Ecology, Flora & Fauna (`REQ_ECOLOGY`)

> **Domain:** `Chimera.Core.Ecology`
> **Governing Laws:** Tenet II (Determinism), Tenet III (Emergence), Tenet XI (The DF Test)

---

## Checklist

- [x] **[REQ-ECO-01] Ecosystem Simulation & Food Webs:** `EcosystemSimulation` in `src/Chimera.Core/Ecology/EcosystemSimulation.cs` models deterministic predator/prey populations and trophic cycles.
- [x] **[REQ-ECO-02] Species Catalog & Procedural Kinematics:** `CreatureSpeciesCatalog` and `Procedural3DLocomotionEngine` drive multi-species movement, aquatic kinematics, and surface clinging without hardcoded scripts.
- [x] **[REQ-ECO-03] Chromatic Camouflage & Natural Hazard Sensing:** `VoxelChromaticCamouflageEngine` and `DiluvianRainHazardEngine` drive emergent adaptation and natural hazard avoidance (no fixed den/rain clocks).
- [x] **[REQ-ECO-04] Runtime Ecology Tests:** Ecology, kinematics, and hazard sensing pass xUnit tests in `src/Chimera.Tests/`.
- [x] **[REQ-ECO-05] Canopy Light-Glyphs & Dappled Flora Shaders:** `MainWorld.RadialHollowEarth.FloraShaders.cs` (`eval_canopy_light_glyph`) and `bump_lod.gdshaderinc` render dappled canopy light-glyphs across flora, bark, and grass without breaking 60Hz budgets.

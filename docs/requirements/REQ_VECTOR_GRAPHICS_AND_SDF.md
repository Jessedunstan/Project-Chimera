# Requirement Specification: Vector Graphics, MSDF & Hidden SDF Primitives

> **Status:** Authoritative Requirement (`Written in Stone`)
> **Primary Goal:** Save VRAM/RAM and achieve crisp, scale-independent visual fidelity wherever practical by using **vector graphics, MSDF, and analytical/low-res SDF primitives** instead of heavy high-res textures or expensive triangle collision.

---

## 1. Hidden SDF Primitives for Cloth, Hair & Snow/Mud Deformation
- **Requirement:** Wrap simple analytical math shapes (spheres, capsules, or low-res local SDFs) inside characters, creatures, and props.
- **Behavior:** Cloth, hair, water ripples, and footsteps in mud or snow must press/deform smoothly against these hidden SDF primitives without running expensive triangle-mesh collision.
- **Invariants:** Zero-allocation per-frame evaluation; deterministic analytical distance + gradient queries.

## 2. SDF Proximity Ground-Contact Blending & Soft Contact Shadows
- **Requirement:** Extend the cavity/curvature shader pipeline (`VoxelSliderVector`) to detect where props, boulders, and creatures meet the ground.
- **Behavior:**
  - Automatically blend dirt, grime, or dampness into the ground-contact seam.
  - Cast cheap, soft SDF contact shadows underneath feet, props, and fallen debris.

## 3. Expand MSDF Beyond Heraldry to Diegetic World Text & UI
- **Requirement:** Reuse the `heraldry.py` multi-channel SDF (MSDF) pipeline across all crisp, zoom-independent 2D/diegetic graphics.
- **Scope:**
  - Shields, banners, and carved runes.
  - All in-world signage and stone inscriptions.
  - Crisp, zoom-independent UI and minimap icons.

## 4. Vector-Graphics Living Anatomy, Muscles, Tendons & Cuts
- **Requirement:** Render muscles, tendons, and cuts into living creatures and trees using **vector graphics / parametric SDFs** rather than static baked bitmaps.
- **Behavior:**
  - **Flex & Stretch:** Muscles and tendons flex, bulge, and stretch dynamically with limb pose, exertion, and `ContinuousParameterBank` / `DfBodyPartAnatomy` state.
  - **Dynamic Cuts & Wounds:** Cuts into living creatures or trees (e.g., axe gouges, combat lacerations) render as crisp vector/SDF incisions that deform with the underlying tissue.
  - **Scale Independence:** Creatures and trees can scale in size (allometric growth, `M^0.75`, giant/dwarf variants) with zero pixelation and minimal memory footprint.

---

## Verification Checklist
- [x] **[REQ-VEC-01]** Analytical/low-res hidden SDF primitives (spheres/capsules/local SDFs) for cloth, hair, mud/snow deformation in Core/Presentation.
- [x] **[REQ-VEC-02]** SDF proximity ground-contact blending and soft contact shadows in terrain/prop shaders.
- [x] **[REQ-VEC-03]** MSDF pipeline (`heraldry.py` / `MsdfDiegeticRenderer.cs` / `msdf_diegetic.gdshader`) wired for diegetic world text, signage, runes, and crisp UI icons.
- [x] **[REQ-VEC-04]** Parametric vector/SDF living anatomy (`VectorAnatomySdfEngine.cs` / `MainWorld.AnatomySdf.cs`), muscle/tendon flex, and dynamic cuts with xUnit coverage.

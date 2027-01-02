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

## 5. Multi-State Light-Glyphs, Parallax Grass, Distance Lattice & Forward Cone Splatting (M2 & M5)
- **5.1 Multi-State 1-Texture Light-Glyphs (M2):** Pack **Dormant**, **Mana-Pulse**, and **Corrupted** states plus a height-parallax mask into **1 RGBA/coefficient texture** evaluated analytically in Godot `.gdshader` (extending `eval_canopy_light_glyph` in `bump_lod.gdshaderinc` and etched Dwarven rune masks). Supports 3-state Dwarven runes, bioluminescent flora/fungi, and waterfall/underwater caustics Light-Glyphs with zero state-mesh duplication (prototype reference: `scratch/wave-compute/web/app.js` Mode 5).
- **5.2 Ground-Projected 14-Shell Parallax Grass (M2):** Evaluate **14 parallax-projected grass shells** (`h = s / 14`) directly inside the ground/terrain `.gdshader` using view-ray parallax offset, wind-phase sway, blade threshold clipping, and rune-mask glow bleed—producing volumetric turf depth and quantized 3-band cel/ink styling with **`0` grass polygons**.
- **5.3 Sphere-Triangulation Distance Lattice (M5):** Pure-C# `Chimera.Core` **Player-Centered Distance Lattice** maintaining a triangulated anchor graph and emitter bounding spheres in `0B` steady-state GC to compute exact camera-to-emitter distances and deterministic far-to-near sort order (complementing `MainWorld.RadialHollowEarth.FarLod.cs` 6-face cube-to-sphere quadtree).
- **5.4 Forward Cone Splatting & Distance-Scaled Splat LODs (M5 & M6):** Cull emitters outside the forward camera frustum cone and scale splat evaluation grid density by lattice distance (`4×4` near, `8×8` mid, `12×12` far), paired with predictive static sun and bioluminescent mushroom pulse splat overlays storing direct color, diffraction, and `sin(ωt)` beat phase (cross-linked to `REQ_PRESENTATION.md` `REQ-PRES-07..10`, `REQ-PRES-14`).

---

## Verification Checklist
- [x] **[REQ-VEC-01]** Analytical/low-res hidden SDF primitives (spheres/capsules/local SDFs) for cloth, hair, mud/snow deformation in Core/Presentation.
- [x] **[REQ-VEC-02]** SDF proximity ground-contact blending and soft contact shadows in terrain/prop shaders.
- [x] **[REQ-VEC-03]** MSDF pipeline (`heraldry.py` / `MsdfDiegeticRenderer.cs` / `msdf_diegetic.gdshader`) wired for diegetic world text, signage, runes, and crisp UI icons (with §5.1–5.2 1-texture multi-state Light-Glyph & 14-shell parallax grass integration).
- [x] **[REQ-VEC-04]** Parametric vector/SDF living anatomy (`VectorAnatomySdfEngine.cs` / `MainWorld.AnatomySdf.cs`), muscle/tendon flex, and dynamic cuts with xUnit coverage (paired with §5.3–5.4 Sphere-Triangulation Distance Lattice & Forward Cone Splatting).

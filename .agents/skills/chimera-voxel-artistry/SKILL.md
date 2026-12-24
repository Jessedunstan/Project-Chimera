---
name: chimera-voxel-artistry
description: Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Standard for Project Chimera. Enforces discrete micro-voxel sculpting, hue-shifted color ramps, DF simulation mass integration, dynamic sharpening wear, and viewmodel ergonomics.
---

# Chimera Voxel Asset Artistry & Pixel-Theory Standard

## 1. Overview & Core Philosophy
Primitive BoxMesh/CylinderMesh mockups are strictly prohibited (**Law IV** & **Law X**). Every tool, weapon, entity, and hand-held item in Project Chimera must be crafted as an authentic discrete micro-voxel model inspired by classical pixel-art theory and grounded in Dwarf Fortress simulation physics.

## 2. The 5 Pillars of Voxel Asset Design

### Pillar I: Discrete Micro-Voxel Topology (Anti-BoxMesh)
- **Granularity:** Standard tools use a 16x16 to 32x32 voxel bounding volume at 1.0cm to 1.5cm per micro-voxel cube.
- **Silhouette Curvature:** Arches, chisel points, and bevels are sculpted through stepped micro-voxel clusters (e.g. downward-curved pick beaks, tapered adze blades, faceted pommels).
- **Stepped Tapering:** Cutting tips taper from 3-voxel width down to a single sharp 1-voxel apex point ($A_{\text{tip}} \approx 10\text{--}15\text{ mm}^2$).

### Pillar II: Classical Pixel-Art & Color Theory Discipline
- **Hue-Shifting (Warm Light / Cool Shadow):**
  - Highlight facets shift toward warm golden/sky hues ($+H$).
  - Ambient shadow crevices shift toward cool slate/purple hues ($-H$).
  - Never shade by blindly interpolating black or white.
- **Value Contrast Ramps:**
  - Minimum 3:1 luminance ratio between raised bevel ridges and recessed faces.
  - Distinct edge highlights make the tool instantly legible against dark subterranean caverns and bright sunlit surfaces.
- **Cluster Discipline:**
  - Shading forms coherent 2x2 or 3x3 pixel clusters.
  - Zero "pillow shading" (no fuzzy rings around edges) and zero isolated 1-pixel noise.
- **Material Palettes:**
  - *Forged High-Carbon Steel:* `#22262E` (shadow) $\rightarrow$ `#3C4452` (body) $\rightarrow$ `#657288` (mid) $\rightarrow$ `#9DAFC7` (bevel) $\rightarrow$ `#D8E6F5` (honed edge).
  - *Ash Wood Haft:* `#382012` (deep shadow) $\rightarrow$ `#6A3E20` (grain) $\rightarrow$ `#9E6338` (body) $\rightarrow$ `#C48754` (top highlight).
  - *Oiled Leather Wrap:* `#2B170B` $\rightarrow$ `#4A2814` $\rightarrow$ `#703E1F`.

### Pillar III: Simulation-Driven Mass Conservation & Dynamic Sharpening
- **Mass Derivation:** Physical mass is not a hardcoded constant. It equals the exact summation of micro-voxel volumes multiplied by their material density:
  $$m = \sum_{i=1}^{N_{\text{voxels}}} V_i \cdot \rho_{\text{material}}$$
- **Sharpening & Attrition Scale Slider:**
  - Whetting a pickaxe or blade physically grinds away outer voxels: $\Delta \text{Volume} < 0 \implies \Delta m < 0$.
  - Tip area $A_{\text{tip}}$ drops from $45\text{ mm}^2$ (blunt, spreading impact) down to $10\text{--}12\text{ mm}^2$ (razor-honed).
- **Kinetic Striker Feedback Loop:**
  - Striker momentum $p = m \cdot v$.
  - Shear stress on voxel plane: $\tau_{\text{shear}} = \frac{F_{\text{impact}}}{A_{\text{tip}}}$.
  - Honed tools exert massive localized shear pressure, exceeding the fracture yield of dense igneous rocks (Basalt, Granite).

### Pillar IV: First-Person Viewmodel Ergonomics & Zero-Clip Rendering
- **45° Canted Grip:** The tool is gripped from the lower-right quadrant, angled at 35°–45° upward and inward toward screen center. The chisel beak faces forward/downward toward the crosshair target.
- **Zero-Clip Depth Isolation:** Viewmodels must use a dedicated depth pass or `render_mode depth_draw_opaque, no_depth_test` / custom projection matrix so the tool never clips through adjacent rock walls when mining up close.

### Pillar V: Local Vision-LLM Gate
- Every candidate asset must be rendered in-engine, captured via automated screenshot, and audited by a local multimodal vision model (`moondream` / `ollama`) to confirm silhouette quality, material readability, and absence of flat placeholder geometry.

## 3. Mandatory 5-Stage Creature Creation Pipeline
Authoritative registry: [docs/CREATURE_REFERENCE_CATALOG.md](../../../docs/CREATURE_REFERENCE_CATALOG.md). Every creature asset **MUST** follow these 5 ordered stages without skipping ahead:
1. **Stage 1 — Skeleton, Tendons, Rigging & Voxel Grid Base:** Every creature MUST start with bones, tendons, and rigging matching its anatomical structure right down to fingers/claws, plus a voxel grid base in place from the start. These anatomical details MUST always be filled out whenever a creature is added to the creature list.
2. **Stage 2 — Body Parts & Locomotion Verification:** Create body parts and verify they work and the creature can walk or fly with its limbs correctly *before* adding sensory details.
3. **Stage 3 — Sensory Details:** Add eyes, ears, nose, gills, etc.
4. **Stage 4 — Limb Joining & Fine Sculpting:** Join the limbs cleanly and sculpt finer anatomical details.
5. **Stage 5 — Iterative Refinement Queue:** Add the creature to the iterative refinement list (`Stage 5 Iterative Refinement Queue` in `docs/CREATURE_REFERENCE_CATALOG.md`) for repeated sculpting, locomotion, and visual passes.

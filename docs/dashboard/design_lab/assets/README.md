# Project Chimera — Asset Studio & Visual Dossier Index
**3D Asset Architect, Anatomical Rigging Specialist & Neural Visual Synthesis Dossiers**

---

## 1. Directory Overview

This repository holds the authoritative visual assets, Blockbench micro-voxel JSON models, color theory palette ramps, and neural splat anchor specifications for Project Chimera:

- `humanoid_anatomical_suite.json`: Micro-voxel Blockbench rig covering head, jaw, eyes, ears, torso, extremities (5 fingers, 5 toes), visceral organs, and rigid container sockets.
- `palette_ramps.json`: Authoritative 5-step hue-shifted color palettes enforcing warm highlights, cool ambient shadows, and $\ge 3:1$ WCAG luminance contrast.
- `gaussian_anchor_schema.json`: Parametric UV quad surface anchoring schema for 300+ FPS real-time Gaussian Splatting avatars without topological tearing.

---

## 2. Invariant Compliance Checklist

- [x] **Law I (Model-View Separation):** Autoritative unmanaged state lives in `Chimera.Core` / `Chimera.Staging.AssetStudio`. Sockets are rigid transforms pinned to skeletal bone hierarchies.
- [x] **Law V (Zero Hardcoding):** Biological variations derive from continuous `SliderId` morph tensors (`EarLength`, `NoseBridgeHeight`, `JawWidth`, `MuscleBulk`, `Adiposity`, `Melanin`).
- [x] **Law X (Voxel Primacy & Pixel Theory):** Discrete micro-voxels sculpted with hue-shifted palettes, zero pillow shading, and causal mass derivation ($m = \sum V_i \rho_i$).
- [x] **Gaussian Splatting Parity:** Every quad face serves as an explicit planar substrate for normal-offset 3D Gaussians.

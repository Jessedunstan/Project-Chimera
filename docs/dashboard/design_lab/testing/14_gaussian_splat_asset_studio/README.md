# Scenario 14: 3D Gaussian Splatting & Micro-Voxel Asset Studio
**Dynamic Rigging, Blockbench Export & Visual Radiance Synthesis**

---

## Overview
Scenario 14 proves the bidirectional 2D-to-3D micro-voxel sculpting, Blockbench `.bbmodel` serialization, and 300+ FPS real-time 3D Gaussian Splatting radiance synthesis for all 53 items in `docs/MASTER_ITEM_REGISTRY.md`.

---

## Core Systems & Innovations
- **2D-to-3D Extruder & Pixel Art Sculptor (`MicroVoxelExtruder.cs`):** Ingests 32x32 pixel art textures and extrudes discrete 3D micro-voxels. Strictly enforces Law X (Pixel-Theory, Hue-Shifted Color Ramps, and $\ge 3:1$ Edge-to-Plane Luminance Contrast).
- **Blockbench Exporter (`BlockbenchModelExporter.cs`):** Serializes models into standard Blockbench 4.8 `.bbmodel` JSON format with standard skeletal bone pivots (`GripSocket`, `SheathSocket`, `PocketSocket`) saved in `docs/dashboard/design_lab/assets/<item_key>.bbmodel`.
- **Gaussian Anchor Table (`GaussianSplatAnchorTable.cs`):** Unmanaged blittable `GaussianSplatPoint` struct array computing covariance ellipsoids (tangent, bitangent, normal radii), normal displacements, spherical harmonic DC albedo, and anisotropic specular sheen with 0-byte steady-state GC allocation.
- **Interactive 3D Turntable & Splat Viewer (`GaussianSplatAssetViewer.cs`):**
  - **[1] Pure Micro-Voxel Mesh:** Classic Dwarf Fortress / Minecraft retro solid voxels with solid backface culling (`cull_back`).
  - **[2] Pure 3D Gaussian Splat Cloud:** Ultra-smooth 300+ FPS point radiance rendered with custom `gaussian_splat.gdshader`.
  - **[3] Hybrid Splat-On-Voxel:** Micro-voxels provide collision and solid shadow casting; splats provide photorealistic organic/metallic surface sheen.
  - Live hot-swapping between all 53 catalog items.

---

## Turntable Controls
- **[Left Mouse Drag]:** 360-degree orbit rotation (Yaw / Pitch)
- **[Mouse Wheel]:** Smooth camera zoom in / out (0.15m to 2.5m)
- **[Right Mouse Drag]:** Camera pan offset
- **[1, 2, 3]:** Switch View Mode ([1] Micro-Voxels, [2] Splat Cloud, [3] Hybrid)
- **[N] / [Right Arrow]:** Hot-swap to Next Item
- **[P] / [Left Arrow]:** Hot-swap to Previous Item
- **[R]:** Toggle continuous turntable auto-rotation
- **[S]:** Toggle bone sockets gizmo visualization
- **[ESC]:** Toggle mouse cursor capture

---

## Automated Proof Screenshots
- `screenshot_01_micro_voxel_mesh.png`: Mode [1] Pure Micro-Voxel Mesh (retro MC/DF).
- `screenshot_02_gaussian_splats_cloud.png`: Mode [2] Pure 3D Gaussian Splat Cloud (point radiance).
- `screenshot_03_hybrid_photoreal_splats.png`: Mode [3] Hybrid Splat-On-Voxel (photorealistic surface sheen).
- `screenshot_exit_proof.png`: Verification exit proof.

---

## Launching
Execute the 1-click batch launcher from the repository root:
```cmd
Launch_DesignLab_Scenario_14_SplattingStudio.bat
```
Or run the automated CI/CD proof harvester:
```powershell
powershell -ExecutionPolicy Bypass -File scripts/run_gaussian_splat_proof.ps1
```

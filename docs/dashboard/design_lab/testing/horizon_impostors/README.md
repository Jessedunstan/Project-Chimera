# Far-LOD Horizon Mountain Impostors & Silhouette Billboard System

## Overview
High-performance Far-LOD horizon mountain rendering architecture for Project Chimera. Solves the 8-chunk (128m) voxel render boundary fog cut-off by projecting low-poly mountain silhouettes and craggy spires on the distant horizon (128m–600m), creating panoramic Skyrim/Valheim-style mountain vistas with zero frame drops.

## Architectural Highlights
- **Cartographer Landmark Consumption**: Powered by `GeologicalFormationScanner` and `HorizonMountainEvaluator`, querying towering mountain spires (`FormationType.Spire`) and high-relief ridges ($Y \ge 72, \Delta Y \ge 14\text{m}$).
- **Single-Draw-Call MultiMesh**: Distant mountain peaks are instanced via `MultiMeshInstance3D` using a shared low-poly octagonal pyramid mesh, costing 1 draw call across the entire world.
- **Bayer-Dithered Cross-Fade**: Seamless cross-fading between active 3D voxel chunks and horizon impostors between 112m and 144m using screen-door 4x4 Bayer dithering (`horizon_mountain.gdshader`).
- **Atmospheric Horizon Haze**: Distance-based Rayleigh/Mie atmospheric scattering blending matching `env.FogLightColor` and high-altitude snow caps ($Y \ge 85\text{m}$).
- **Zero GC Allocations**: All coordinate evaluations, bounding calculations, and shader uniforms run at 60 Hz with 0-byte steady-state heap allocations.

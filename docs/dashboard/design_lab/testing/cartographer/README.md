# Chimera Seed Cartographer & Geological Formation Finder

## Overview
Standalone zero-dependency interactive HTML5/Canvas topographical map generator and CLI for Project Chimera. Delivers Chunkbase / Amidst parity for seed exploration, geological landmark pre-caching, and multi-agent testing coordination.

## Key Capabilities
- **Connected Lake Clustering**: Merges contiguous water chunks into unified lake systems.
- **Landmark Pre-Caching**: Supplies `VoxelChunkStreamer` with high-relief formation targets for background streaming.
- **Cross-Chat Agent Discovery CLI**: Fast command line querying via `scripts/find_formation.ps1`.
- **Interactive Topographical & Subterranean Map**: Dynamic pan/zoom, coordinate clipboard copy, seed randomization, interactive hover tooltip inspection, and subterranean X-ray / 3D Z-slice layer rendering across Dwarf Fortress Cavern strata (Spore Forest, Sunken Sea, Adamantine Abyss).

## Visual Verification Proofs
- Topographical Surface Scan: `cartographer_clean_proof.png`
- Subterranean Cavern X-Ray Mode: `screenshot_cartographer_cavern_xray.png`

## Architecture
- Evaluates procedural geology directly via `GeologicalStratigraphyGenerator` and `CavernRegionCarver`.
- 100% pure C# core logic with zero Godot engine coupling.
- Sub-100ms scan latency for 32x32 chunk regions.

# Scenario 22: Synoptic Histomap & 3D Chronology Engine

## Overview
Interactive proving ground for the Sparks (1931) Synoptic Histomap and multi-tier temporal chronology engine. Features continuous Hermite cubic streamgraph simultaneity, 4-tier semantic LOD zooming (from Millennial epochs down to 60Hz micro-tick kinetic physics replays), dual-modifier opacity faders, and spatial 3D event spotlight camera navigation.

## Architecture & Verified Invariants
- **Sparks (1931) Streamgraph Simultaneity (Law I & Law XI Primacy):** Unmanaged 20-byte `SynopticStreamSample` and high-performance `SynopticStreamgraphSampler.cs` evaluating partition-of-unity conservation ($\sum \text{share} \equiv 1.0$) across civilizational streams.
- **4-Tier Semantic LOD Temporal Hierarchy:**
  - LOD 0: Millennium View ($1.81 \times 10^{11}$ microTicks).
  - LOD 1: Century View (Major wars and empire borders).
  - LOD 2: Annual View (NPC biographical lifelines and dynastic succession).
  - LOD 3: Single-Day 60Hz microTick View (Discrete kinetic duel replay and severed voxel gib trajectories).
- **Dual-Modifier Dynamic Opacity Faders:**
  - `Ctrl + Wheel`: Dynamic NPC Lifeline opacity fader ($\alpha_{\text{lifeline}} \in [0.0, 1.0]$).
  - `Alt + Wheel`: Dynamic Civilizational Stream ribbon opacity fader ($\alpha_{\text{civ}} \in [0.0, 1.0]$).
- **3D Spatial Spotlight ("The Ear Bite"):** Selecting an event dims timeline HUD to 65% alpha and glides camera to exact event coordinates `(142, 24, -58)`, illuminating combatants and severed voxel ear item on real-seed terrain.
- **60Hz Micro-Tick Playback:** Discrete physics scrubbing (ticks 48,120 .. 48,200) allows step-by-step kinetic duel replay with severed ear physics jitter.

## Performance & Memory Guard
- `SynopticStreamSample`: Exactly 20 bytes (`Pack = 4`), unmanaged blittable struct.
- `SynopticStreamgraphSampler`: 0-byte steady-state GC allocation across 10,000 queries.
- Whole-world real-seed terrain compliance using `GeologicalStratigraphyGenerator(seed: 1337UL)`.

---
title: "Model-View Isolation & Lock-Free Threading"
category: "architecture"
status: "stable"
last_updated: "2026-10-27"
owner_role: "qa-peer-auditor"
source_files:
  - "src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs"
  - "src/Chimera.Core/Presentation/WorldRenderSnapshot.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
---

# Model-View Isolation & Lock-Free Threading

[Wiki Home](../README.md) > Architecture > Model-View Isolation

---

## 1. Architectural Philosophy

Project Chimera adheres to an uncompromising **Simulation-First, Model-View Isolation** pattern:
- **`Chimera.Core`** is a 100% pure C# library (.NET 8.0). It knows nothing about Godot, rendering engines, meshes, textures, or audio runtimes. It calculates pure math, physical tensors, ecology, psychology, and voxel state.
- **`Chimera.Presentation.Godot`** is the presentation client. It reads state from the simulation and renders visual geometry, runs shaders, processes user input, and manages camera perspective.

```
       [ Chimera.Core (.NET 8) ]
                  │
                  │  Publishes immutable snapshots via Interlocked.Exchange
                  ▼
   [ DoubleBufferedSnapshot<T> ]
                  ▲
                  │  Reads snapshot lock-free via Volatile.Read
                  │
[ Chimera.Presentation.Godot (Godot 4) ]
```

---

## 2. Unbreakable Invariants

### Invariant 1: Zero Godot References in Core
- `Chimera.Core` must NEVER reference `GodotSharp` or Godot namespaces (`Godot`, `Godot.Collections`, etc.).
- Vector math in Core strictly uses `System.Numerics.Vector2`, `System.Numerics.Vector3`, and `System.Numerics.Vector4`.
- Core never allocates Godot nodes (`Node3D`, `MeshInstance3D`) or resources (`ShaderMaterial`, `ArrayMesh`).

### Invariant 2: Discrete Fixed-Timestep Stepping
- No variable floating-point `deltaTime` is permitted in `Chimera.Core` inner simulation loops.
- All simulation systems step via discrete integer tick counters:
  * **Micro-tick:** `ulong microTickIndex` at fixed 60 Hz ($\Delta t = \frac{1}{60}\text{ s} \approx 0.01667\text{ s}$).
  * **Simulation-tick:** `ulong simulationTickIndex` at fixed 1 Hz (metabolism, weather, needs).
  * **Macro-tick:** `ulong macroTickIndex` (history chronicle, off-screen ecology, geological epochs).

---

## 3. Concurrency Model: `DoubleBufferedSnapshot<T>`

The simulation worker thread runs at a fixed 60 Hz cadence, independent of Godot’s variable display refresh rate (e.g., 60 Hz, 144 Hz, or 240 Hz).

```mermaid
sequenceDiagram
    autonumber
    participant Sim as Sim Worker Thread (60 Hz)
    participant Buffer as DoubleBufferedSnapshot<T>
    participant Godot as Godot Presentation Thread (_Process)

    Sim->>Sim: Compute Micro-Tick (Voxels, Physics, AI)
    Sim->>Sim: Construct WorldRenderSnapshot (Immutable/Pooled)
    Sim->>Buffer: Publish(newSnapshot) [Interlocked.Exchange]
    Note over Buffer: Atomic reference swap (Zero Lock Contention)
    Godot->>Buffer: Read Current [Volatile.Read]
    Godot->>Godot: Re-mesh dirty chunks / Reposition creature nodes
    Godot->>Godot: Render frame
```

### Key Technical Guarantees:
1. **Zero Lock Contention:** `Interlocked.Exchange` and `Volatile.Read` use CPU memory barriers without OS thread locks, eliminating thread stalls.
2. **Tear-Free Rendering:** Godot only ever reads a completely assembled, published snapshot; half-updated tick state is mathematically unreachable.
3. **Zero Steady-State Allocations:** Snapshots recycle internal buffers between ticks to avoid garbage collector latency.

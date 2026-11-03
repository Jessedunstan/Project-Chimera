---
name: chimera-spatial-profiler
description: >-
  60Hz Spatial, Voxel Meshing, and Physics Frame-Budget Profiler for Project Chimera ("Better Minecraft"
  Standard). Enforces sub-millisecond timing budgets, greedy quad reduction ratios, and 0-byte steady-state
  heap allocations across 3D cavern chunk generation, GreedyVoxelMesher, AabbVoxelCollider, VoxelRaycast,
  and VoxelPathfinder.
---

# Chimera 60Hz Spatial & Meshing Profiler (`chimera-spatial-profiler`)

Project Chimera operates under the **"Better Minecraft" Performance Standard** (`AGENTS.md` §15): infinite chunk streaming, multi-tier subterranean caverns, dual-surface fluid shaders, and dozens of autonomous 3D creatures must execute strictly within the **16.66 ms (60 Hz) frame budget** without garbage collection pauses or meshing hitches.

The **Spatial Profiler** provides programmatic timing gates, polygon reduction assertions, and zero-allocation proofs backed by [`src/Chimera.Tests/Presentation/SpatialAndBridgeSentinelTests.cs`](../../src/Chimera.Tests/Presentation/SpatialAndBridgeSentinelTests.cs).

```mermaid
flowchart TD
    FrameBudget["60 Hz Micro-Tick Frame Budget (16.66 ms Total)"]
    
    FrameBudget --> B1["1. Greedy Chunk Meshing\nBudget: < 2.5 ms / chunk\nPolygon Reduction: >= 75%\nSteady-State GC: 0 Bytes"]
    FrameBudget --> B2["2. 3D Stratigraphy & Cavern Carving\nBudget: < 4.0 ms / chunk (4,096 voxels)\nSingle-Pass 3D Density Noise"]
    FrameBudget --> B3["3. Swept AABB Kinematics (1,000 steps)\nBudget: < 5.0 ms (< 5 us / pawn)\nSteady-State GC: 0 Bytes"]
    FrameBudget --> B4["4. 3D DDA Voxel Raycast (1,000 rays)\nBudget: < 5.0 ms (< 5 us / ray)\nSteady-State GC: 0 Bytes"]
    FrameBudget --> B5["5. 3D A* Voxel Pathfinder\nBudget: < 5.0 ms / path query\nSteady-State GC: 0 Bytes"]
```

---

## 1. Non-Negotiable Spatial Performance Budgets

| Subsystem | Workload Unit | Strict Ceiling Budget | Memory Invariant |
|---|---|---|---|
| **`GreedyVoxelMesher.GenerateMesh`** | $16 \times 16 \times 16$ mixed cavern/fluid chunk | $< 2.5\text{ ms}$ (CI gate: $< 15\text{ ms}$) | $0\text{ B}$ steady-state (`ChunkMeshData.Reset`) |
| **Greedy Quad Compression Ratio** | Coplanar face merging vs. naive cuboids | $\ge 75\%$ quad reduction | Dual-surface solid + fluid separation |
| **`GeologicalStratigraphyGenerator`** | $16 \times 16 \times 16$ ($4,096$ voxels) | $< 4.0\text{ ms}$ (CI gate: $< 25\text{ ms}$) | $0\text{ B}$ heap allocation (`StratumSample` struct) |
| **`AabbVoxelCollider.Step`** | $1,000$ continuous 60 Hz swept AABB ticks | $< 5.0\text{ ms}$ ($< 5\ \mu\text{s}$/tick) | $0\text{ B}$ heap allocation |
| **`VoxelRaycast.Cast`** | $1,000$ 32m 3D DDA ray traversals | $< 5.0\text{ ms}$ ($< 5\ \mu\text{s}$/ray) | $0\text{ B}$ heap allocation |
| **`VoxelPathfinder.FindPath`** | 3D stepped terrain route ($20+$ blocks) | $< 5.0\text{ ms}$ | $0\text{ B}$ steady-state (pre-allocated pools) |

---

## 2. Running the Spatial Profiler Suite

Execute the automated spatial and bridge sentinel test suite via `dotnet test`:

```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
dotnet test --filter "FullyQualifiedName~SpatialAndBridgeSentinelTests" Chimera.sln
```

---

## 3. Architectural Optimization Rules for Spatial Systems

1. **Reuse `ChunkMeshData` Buffers in Benchmarks & Streaming Pools:**
   - Calling `outputMesh.Reset(chunk.Coord)` clears internal vertex/index lists without releasing underlying array capacity, achieving **0 bytes allocated** across repeated remeshes.
2. **Bitwise Shift Chunk Coordinate Math:**
   - World-to-chunk conversions must use `worldX >> 4` and `worldX & 15` (`ChunkShift = 4`, `ChunkMask = 15`) rather than division/modulo to guarantee single-cycle execution and correct floor semantics for negative coordinates.
3. **Single-Pass 3D Cavern Density Sampling:**
   - Subterranean caverns in `GeologicalStratigraphyGenerator.SampleVoxel` must evaluate 3D simplex/octave noise only when `depthBelowSurface >= 8 && worldY > 8 && worldY < 52`, preserving the $\ge 8\text{m}$ mountain mantle roof and skipping expensive 3D noise calls in sky/air voxels.

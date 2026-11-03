---
name: chimera-chaos-fuzzer
description: Multi-Pillar Emergent Chain-Reaction Fuzzing Harness for Project Chimera. Stress-tests simultaneous voxel mining, structural cave-ins, pressurized 0-7 water flooding, mud silt deposition, kinetic combat impacts, and extreme SliderId values across 1,000 discrete ticks to guarantee zero NaN propagation, zero index-out-of-bounds, and 0-byte steady-state GC allocation.
---

# Project Chimera — Multi-Pillar Emergent Chain-Reaction Fuzzer (`chimera-chaos-fuzzer`)

## 1. Purpose
Single-system unit tests verify mechanics in isolation, but real gameplay crashes happen at the **seams between systems** (e.g., a pickaxe strike fractures a retaining wall $\rightarrow$ triggers a roof cave-in $\rightarrow$ breaches a 0–7 water basin $\rightarrow$ deposits mud silt $\rightarrow$ modifies rock stress-corrosion cracking $\rightarrow$ fires shrapnel under extreme slider multipliers). `chimera-chaos-fuzzer` runs a deterministic "Chaos Wind-Tunnel" across coupled subsystems to prove numerical and memory stability.

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Automatically during `dotnet test Chimera.sln` via [`src/Chimera.Tests/Integration/EmergentChainReactionFuzzTests.cs`](file:///c:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Tests/Integration/EmergentChainReactionFuzzTests.cs) and before any major milestone checkpoint.
- **User Trigger Keywords:** `"chaos fuzzer"`, `"chain reaction"`, `"stress test"`, `"fuzz"`, `"multi-pillar"`, `"emergent bug"`.

## 3. Non-Negotiable Chaos Stability Invariants
1. **Zero `NaN` / `Infinity` Propagation:**
   - Across 1,000+ ticks of randomized/seeded extreme inputs (mass multipliers $0.05\times \dots 20\times$, velocity $0.1 \dots 150\text{ m/s}$, sharpness $0.001 \dots 5.0$), all output energies, shear stresses, momentum transfers, and tool sharpness values MUST remain finite (`float.IsFinite(x)`).
2. **Bitfield Isolation Under Concurrent Mutation:**
   - Simultaneous `MineVoxelWithStriker` (mutating `bits 0..5` micro-fissure strain) and `DfSubterraneanHydrologyEngine.SynchronizeMudSiltToVoxelWorld` (mutating `bits 6..7` mud silt) must never corrupt each other's bit lanes or throw index exceptions.
3. **Zero Steady-State Heap Allocation Under Coupled Chaos:**
   - Running coupled ticks of mining, structural integrity scanning, hydrology stepping, and projectile impact shrapnel must allocate **0 bytes** on the GC heap after buffer warm-up.

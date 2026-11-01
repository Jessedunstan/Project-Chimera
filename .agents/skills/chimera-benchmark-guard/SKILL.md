---
name: chimera-benchmark-guard
description: >-
  Steady-state heap allocation auditor and benchmark guard for Project Chimera. Automates 0-byte GC delta
  verification across 60Hz discrete tick loops, ensuring strict compliance with Data-Oriented Design (DoD)
  invariants before staging code is merged into Chimera.Core.
---

# Chimera Benchmark & Allocation Guard (`chimera-benchmark-guard`)

Invariant 3 of Project Chimera mandates **zero steady-state heap allocations** during discrete 60Hz micro-ticks. The **Benchmark Guard** automates this verification across all core simulation systems, transforming Invariant 3 from a manual review rule into an automated, mathematically enforceable test gate.

```mermaid
flowchart LR
    CandidateLoop["Candidate 60Hz Loop / Struct Buffer"] --> JITWarmup["Warm-Up Phase (100 Iterations)\nJIT Compilation & Buffer Pre-Allocation"]
    JITWarmup --> ForceGC["Forced Garbage Collection\nGC.Collect() & WaitForPendingFinalizers()"]
    ForceGC --> SampleStart["Sample Start Memory\nGC.GetAllocatedBytesForCurrentThread()"]
    SampleStart --> SteadyStateLoop["Execute 1,000 Steady-State Discrete Ticks"]
    SteadyStateLoop --> SampleEnd["Sample End Memory\nCompute Allocated Delta"]
    SampleEnd --> AssertGate{"Allocated Delta == 0?"}
    AssertGate -->|True (0 Bytes)| PassGate["PASS: 100% Invariant Compliant\nReady for Core Integration"]
    AssertGate -->|False (> 0 Bytes)| FailGate["FAIL: Heap Allocation Detected\nBlock Merge & Inspect Allocating Structs"]
```

---

## 1. Verified Systems (Continuous 0-Byte Proofs)

The benchmark guard continuously verifies:
1. **`ContinuousParameterBank`:** 1,000 slider reads/writes $\rightarrow$ **0 bytes allocated**.
2. **`AabbVoxelCollider.Step`:** 500 swept AABB kinematic physics ticks $\rightarrow$ **0 bytes allocated**.
3. **`VoxelRaycast.Cast`:** 500 3D DDA grid traversals $\rightarrow$ **0 bytes allocated**.
4. **`ZeroAllocPathfinderSteering.StepSteering`:** 500 micro-tick path steering evaluations $\rightarrow$ **0 bytes allocated**.

---

## 2. Running the Allocation Audit

Execute the allocation test suite directly:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
dotnet test --filter "FullyQualifiedName~AllocationInvariantTests" Chimera.sln
```

### Invariant Test Pattern:
```csharp
// 1. Warm-up
for (int i = 0; i < 50; i++) { SystemUnderTest.Tick(); }

// 2. Clear Gen 0/1/2 heap
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();

// 3. Measure delta across 1,000 steady-state ticks
long startAlloc = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 1000; i++) { SystemUnderTest.Tick(); }
long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;

Assert.Equal(0, delta);
```

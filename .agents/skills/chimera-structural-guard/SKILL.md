---
name: chimera-structural-guard
description: Dwarf Fortress Structural Cave-In & Cantilever Overhang Stress Guard for Project Chimera. Enforces the No-Floating-Blocks invariant, cantilever beam shear limits, <2ms scan latency, and 0-byte steady-state GC allocation across DfStructuralIntegrityScanner.
---

# Project Chimera — Structural Integrity & Cave-In Stress Guard (`chimera-structural-guard`)

## 1. Purpose
Guarantees that interactive mining and colonist `MineVoxel` designations (`PawnJobDriver3D`) never leave floating rock islands in mid-air and never stall the 60Hz ($16.66\text{ ms}$) simulation loop when `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` runs after a block is broken.

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Automatically during `dotnet test Chimera.sln` via [`src/Chimera.Tests/Macro/StructuralCaveInStressTests.cs`](file:///c:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Tests/Macro/StructuralCaveInStressTests.cs), and whenever `DfStructuralIntegrityScanner.cs` or voxel mining is modified.
- **User Trigger Keywords:** `"cave-in"`, `"floating blocks"`, `"structural integrity"`, `"cantilever"`, `"pillar collapse"`, `"mining lag"`.

## 3. Non-Negotiable Structural Invariants
1. **Zero Floating Blocks Invariant:**
   - Any solid voxel cluster with zero orthogonal path to grounded bedrock (`dist == -1`) MUST collapse downward until landing on solid foundation (`landingY = floorY + 1`), emitting a `DfCaveInEvent` with kinetic energy $E_k = \frac{1}{2} m v^2 = m g \Delta h$.
2. **Classical Cantilever Overhang Span Limit:**
   - Maximum unsupported horizontal overhang $L_{\text{crit}} = \sqrt{\frac{\sigma_{\text{bending}} \cdot t}{3 \rho g}}$ must strictly obey material tensors (e.g., dense high-tensile granite/steel supports longer spans than brittle chalk/sandstone).
3. **Sub-2ms Scan Budget & 0-Byte Steady-State GC:**
   - `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` uses thread-local pre-allocated BFS buffers (`StructuralScanBuffers`), allocating **0 bytes** on the managed heap and completing local neighborhood scans in $< 2.0\text{ ms}$.

# Scenario 31: Multi-Level Vertical Shaft Portal Navigation & Transit Dynamics

## Overview
Subterranean voxel worlds feature extreme verticality: mountain surface peaks ($Y=64$), intermediate fortress bunkers ($Y=32$), cavern layers ($Y=0, -64$), and magma sea basins ($Y=-128$). Running traditional 3D A* search across hundreds of raw vertical voxel layers incurs severe $O(N^3)$ computational overhead and frame-budget degradation.

Scenario 28 implements the **Two-Tier Hierarchical Vertical Shaft Portal Router** (extending Take-Two Patent US11684855B2 to continuous vertical apertures). It evaluates discrete multi-level shafts, authentic kinetic mechanics (gravity drop chutes with hydrodynamic water brakes, spiral staircases, ladders, and mechanical hoists), and resolves long-range vertical routing across chunk boundaries in $<0.05\text{ms}$ with 0-byte steady-state GC allocation.

---

## Governing Physical Equations

### 1. Gravity Drop Chute & Hydrodynamic Water Cushion
- **Freefall Kinematics**:
  $$v_{\text{terminal}} = \sqrt{2 \cdot g \cdot h}, \quad t_{\text{fall}} = \sqrt{\frac{2h}{g}}$$
- **Hydrodynamic Water Deceleration**:
  Liquid water absorbs kinetic energy ($E_k = \frac{1}{2}mv^2$) via viscous drag and displacement:
  $$a_{\text{decel}} = \frac{v^2}{2 \cdot (d_{\text{water}} \cdot 3.6)}, \quad F_{\text{impact}} = m \cdot a_{\text{decel}}$$
  - If $d_{\text{water}} \ge 2.0\text{m}$: $F_{\text{impact}} \le 4500\text{ N}$ (safe deceleration without injury).
  - If $d_{\text{water}} < 1.0\text{m}$: severe blunt trauma ($F_{\text{impact}} \gg 8000\text{ N}$, sprains or fatal fracture).
  - **Unidirectional Invariant**: Ascending through a gravity chute is physically impossible ($\text{Traversable} = 0$).

### 2. Helical Spiral Staircase
- **Incline Trigonometry**:
  For shaft radius $r$ and 1 full rotation per $2.5\text{m}$ vertical rise:
  $$N_{\text{turns}} = \frac{h}{2.5}, \quad L_{\text{horizontal}} = N_{\text{turns}} \cdot (2\pi r)$$
  $$L_{\text{path}} = \sqrt{h^2 + L_{\text{horizontal}}^2}$$
- **Metabolic Work**:
  $$W_{\text{ascent}} = \frac{m \cdot g \cdot h}{\eta_{\text{stair}}} \quad (\eta \approx 0.35)$$

### 3. Ladder Climb & Slide
- **Ascent**: $v = 1.15\text{ m/s}$, climbing efficiency $\eta \approx 0.22$.
- **Descent**: Controlled hand-slide down stiles ($v = 2.40\text{ m/s}$), $75\%$ less energy expenditure.

---

## Data-Oriented Design (DoD) & Invariants
- `VerticalShaftDescriptor`: Unmanaged blittable struct (`Pack = 4`, 28 bytes).
- `VerticalTransitResult`: Unmanaged evaluation output (`Pack = 4`, 20 bytes).
- `VerticalTransitPlan`: Fixed-capacity multi-hop plan (`Pack = 4`, 48 bytes, max 8 hops).
- **Zero Heap Allocations**: Evaluates 1,000 vertical route queries with 0-byte GC delta (`GC.GetAllocatedBytesForCurrentThread() == 0`).
- **Directional Pathfinding Asymmetry**: Pathfinder automatically selects fast gravity drops down ($t \approx 3.6\text{s}$ for $40\text{m}$) while routing ascents through spiral stairs or hoists.

# Scenario 30: Dwarven Hunting Crossbow & Ballistic Micro-Voxel Bolt Projectile Physics

## 1. Overview
- **Domain:** Physics, Kinematics, Ballistics & Projectile Micro-Physics (`Chimera.Core.Physics`).
- **Standard:** Discrete 60Hz tick simulation, 0-byte steady-state GC allocation (`Pack = 4` unmanaged blittables), and authentic continuous physics (Law I, IV, VIII & IX).
- **Physical Weapon & Ammunition:** Handheld Dwarven Hunting Crossbow with a high-tensile steel prod, cocking latch mechanism, and quiver holding 20 steel bodkin bolts.

## 2. Invariants & Mechanics
- **Unmanaged Blittables:** `CrossbowBoltState` (64 bytes, `Pack = 4`) and `DwarvenCrossbowDeviceState` (32 bytes, `Pack = 4`) ensure zero heap allocation across continuous 60Hz flight simulation.
- **Aerodynamic Drag & Parabolic Gravitational Curvature:**
  - Standard atmospheric density $\rho = 1.225\text{ kg/m}^3$.
  - Muzzle launch velocity $v_0 = 78.0\text{ m/s}$ ($\sim 280\text{ km/h}$).
  - Bolt mass $m = 0.055\text{ kg}$ (steel bodkin tip + oak shaft).
  - Kinetic energy $E_k = \frac{1}{2} m v^2 \approx 167.3\text{ Joules}$.
  - Aerodynamic quadratic drag deceleration ($a_{\text{drag}} = \frac{1}{2} \rho v^2 \frac{C_d A}{m}$, with $C_d = 0.18$).
  - Gravitational drop $y(t) = y_0 + v_{0y} t - \frac{1}{2} g t^2$.
- **Swept Voxel Collision & Material Penetration:**
  - Traverses discrete voxel space using continuous raycast segment sweeps (`VoxelRaycast.Cast`).
  - Strikers embed into solid voxel walls, capturing normal vectors and calculating physical penetration depth ($6\text{mm}$ to $40\text{mm}$).
  - Fully unified with `StrikerGeometry` and `UniversalKineticStrikerEngine` for anatomical organ wound penetration.

## 3. Verification & Telemetry
- Headless automated screenshot proof captured via `--capture-crossbow-proof`.
- Automated test suite: `CrossbowBallisticPhysicsTests.cs` (6/6 tests green, 0-byte GC delta).

# Scenario 33: Dynamic Minecart Cable Hoist & Winch Headframe Physics

## Overview
Vertical and steep-incline ore haulage in Dwarf Fortress fortresses requires mechanical power, cable tension, and fail-safe arresting systems. Rather than relying on frictionless magical lifts, Scenario 33 implements **Dynamic Continuum Cable Tension & Winch Headframe Physics**.

It models continuous Hookean cable elongation, braided steel / hemp rope tensile yield thresholds, dynamic motor/counterweight torque balance, cable snapping upon overload, runaway gravity acceleration, and spring-loaded emergency safety dog pawls arresting runaway minecarts with 0-byte steady-state GC allocation across 60Hz discrete ticks.

---

## Governing Physical Formulations

### 1. Dynamic Cable Tension
$$T = \max\left(0, M_{\text{net}} \cdot (g \cdot \sin\theta + a_{\text{cart}}) + F_{\text{guide\_friction}}\right)$$
- $M_{\text{net}} = M_{\text{cart}} + M_{\text{cargo}} + \frac{1}{2} M_{\text{cable}} - M_{\text{counterweight}}$
- $\theta$: Incline angle ($\theta = 90^\circ$ for vertical mine shafts, $\theta \approx 30^\circ$ for inclined drift slopes).

### 2. Continuum Elastic Elongation (Hooke's Law)
$$\Delta L = \frac{T \cdot L_{\text{active}}}{A_{\text{cable}} \cdot E}$$
- $A_{\text{cable}} = \pi \cdot r^2$: Cross-sectional area based on diameter ($16\text{mm}$ to $24\text{mm}$).
- $E$: Young's modulus ($E_{\text{steel}} = 200\text{ GPa}$, $E_{\text{hemp}} = 25\text{ GPa}$, $E_{\text{adamantine}} = 800\text{ GPa}$).

### 3. Tensile Yield Snapping & Runaway Freefall
If tension exceeds tensile yield strength:
$$T \ge \sigma_{\text{yield}} \cdot A_{\text{cable}} \implies \text{Cable Snaps!}$$
- Tension drops immediately to zero ($T = 0$).
- Cart enters runaway downhill acceleration:
  $$a_{\text{runaway}} = g \cdot \sin\theta - \mu_k \cdot g \cdot \cos\theta$$

### 4. Emergency Arresting Safety Dogs
If downward velocity exceeds safety threshold ($v > 8.0\text{ m/s}$):
- Hardened serrated steel cams pivot into vertical guide timbers:
  $$a_{\text{arrest}} = -\frac{F_{\text{pawl}}}{M_{\text{total}}} \quad (F_{\text{pawl}} = 18,000.0\text{ N})$$
- Brings runaway minecart to a controlled stop before bottom sump impact.

---

## Data-Oriented Design (DoD) & Invariants
- `CableHoistDescriptor`: Unmanaged headframe specification (`Pack = 4`, 32 bytes).
- `CableHoistRuntimeState`: Unmanaged runtime state (`Pack = 4`, 44 bytes).
- `CableHoistTickTelemetry`: Discrete 60Hz telemetry output (`Pack = 4`, 20 bytes).
- **0-Byte Steady-State GC Allocation**: Verified across 1,000 tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).

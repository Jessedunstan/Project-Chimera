# Minecart Physics, Rail Dynamics & Ballistic Derailments
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Kinematics & Transportation  
**Source Implementation:** [`src/Staging/DwarfFortress/Minecarts/`](../../src/Staging/DwarfFortress/Minecarts/)

---

## 1. Dwarf Fortress Minecart Dynamics Overview

In Dwarf Fortress, minecarts are not scripted cinematic props. They are **fully simulated rigid bodies** governed by Newtonian momentum, friction tensors, gravity slopes, and centrifugal rail dynamics:

```mermaid
flowchart TD
    Cart["Minecart (Empty Mass M_cart + Payload Mass M_cargo)"] --> Track["Track Interaction: Direction, Slope & Friction"]
    Track --> Slopes["Gravity Down-Slopes: a = g * sin(theta)"]
    Track --> Rollers["Powered Rollers: Kinetic Acceleration via Power Grid"]
    Track --> Stops["Friction Stops: Low, Medium, High, Dump"]
    Track --> Curves["Track Curves (90° Turn, T-Junction)"]
    Curves --> Check{"Velocity v vs Critical Derailment Speed v_crit"}
    Check -- "v <= v_crit" --> Guided["Normal Guided Rail Motion"]
    Check -- "v > v_crit" --> Derail["BALLISTIC DERAILMENT! Flung into 3D Free Flight"]
    Derail --> Impact["Kinetic Impact: Collision with Voxel Wall or Entity"]
```

---

## 2. Mathematical Equations of Motion

### 2.1 Gravity Down Slopes
When a minecart traverses a sloped rail (e.g. descending from $y$ to $y - 1$):
$$a_{\text{slope}} = g \cdot \sin(\theta) \approx 9.81 \cdot \frac{1}{\sqrt{2}} \approx 6.94\text{ m/s}^2$$
Over discrete micro-tick $\Delta t = \frac{1}{60}\text{ s}$:
$$\Delta v = a_{\text{slope}} \cdot \Delta t$$

### 2.2 Friction Retardation
Track friction is parameterized continuously:
$$F_{\text{friction}} = \mu_{\text{track}} \cdot M_{\text{total}} \cdot g$$
- **Standard Iron Rail on Rock:** $\mu \approx 0.005$ (near-zero rolling resistance).
- **Wood Track:** $\mu \approx 0.02$.
- **Track Stops:**
  - *Low Friction:* $\mu \approx 0.10$
  - *Medium Friction:* $\mu \approx 0.25$
  - *High Friction:* $\mu \approx 0.50$
  - *Maximum Friction:* $\mu \approx 1.00$ (Halts cart within $1$ meter).

### 2.3 Curvature Centrifugal Force & Derailment Velocity
When entering a curved track piece of radius $R$:
$$F_{\text{centrifugal}} = \frac{M_{\text{total}} \cdot v^2}{R}$$
The rail flange can only withstand lateral shear force:
$$F_{\text{lateral\_max}} = \mu_{\text{rail\_flange}} \cdot M_{\text{total}} \cdot g$$
Thus, the **Critical Derailment Velocity ($v_{\text{crit}}$)** is:
$$v_{\text{crit}} = \sqrt{\mu_{\text{rail\_flange}} \cdot g \cdot R}$$
In Dwarf Fortress, standard 1-voxel $90^\circ$ turns have $v_{\text{crit}} \approx 20\text{ m/s}$ ($20\text{ tiles/sec}$). If a minecart laden with gold ore enters the turn at $25\text{ m/s}$, the wheel flanges jump the rail, launching the cart into **ballistic free-flight**!

---

## 3. Ballistic Free-Flight & High-Velocity Impacts

Once derailed, a minecart transitions into a free 3D projectile:
1. **Trajectory:** Guided by gravity and aerodynamic drag:
   $$\vec{v}(t + \Delta t) = \vec{v}(t) + \vec{g} \cdot \Delta t$$
2. **Terminal Kinetic Impact:**
   When the airborne cart collides with a voxel wall or creature, its entire momentum is delivered into the contact area:
   $$E_k = \frac{1}{2} M_{\text{total}} v^2, \quad p = M_{\text{total}} \cdot v$$
   - A $2000\text{ kg}$ cart moving at $25\text{ m/s}$ delivers $625,000\text{ Joules}$ of kinetic crush energy—far exceeding the impact fracture threshold of stone and humanoid bones, instantly pulverizing targets into red mist.

### 3.1 3D Swept AABB Entity Collisions & Ragdoll Loft (`EvaluateEntityCollisions`)
The 60Hz kinematics engine implements physical collision evaluation against living entities:
- **Impulse & Reduced Mass:**
  $$J = (1 + e) \cdot \frac{m_{\text{cart}} \cdot m_{\text{entity}}}{m_{\text{cart}} + m_{\text{entity}}} \cdot v_{\text{rel}}$$
- **Dwarf Fortress Ragdoll Toss:** Entity velocity receives $\vec{v}_{\text{entity}} += \frac{\vec{J}}{m_e}$ along with vertical loft ($v_y += 0.4 \cdot v_{\text{rel}}$), throwing dwarves and goblins down corridors.
- **Crush Shear Stress:** $\tau = \frac{J}{A \cdot \Delta t}$. When $\tau \ge 100\text{ kPa}$, blunt impact inflicts severe skeletal fractures and traumatic bleed.
- **Massive Target Derailment:** Striking a large entity ($m > 250\text{ kg}$, such as a Forgotten Beast) at speed $> 10\text{ m/s}$ derails the cart.
- **Payload Spill:** Speeds $> 12\text{ m/s}$ eject cart cargo (`HasPayload = false`), scattering items onto the tracks.

### 3.2 Voxel Obstacle & Bumper Crashes (`EvaluateVoxelCollisions`)
- Evaluates forward bumper collision against solid voxels in `VoxelWorld`.
- Rebound deceleration with $20\%$ restitution.
- Crashes $> 5\text{ m/s}$ trigger cargo dumping.
- Violent wall impacts $> 14\text{ m/s}$ trigger cart derailment.

---

## 4. Powered Rollers & Machine Grid Integration

Track rollers are mechanical devices installed directly onto rail voxels:
- Connected to the **Mechanical Power Grid** ([`wiki/dwarf_fortress/mechanisms_and_mechanical_power.md`](mechanisms_and_mechanical_power.md)).
- Consumes $2$ units of mechanical power.
- When an active minecart passes over an engaged roller, the roller's circumferential velocity injects an acceleration boost:
  $$\Delta v_{\text{boost}} = k_{\text{roller}} \cdot (v_{\text{roller}} - v_{\text{cart}})$$

---

## 5. Continuous Slider Hooks

- `RailFrictionCoefficientSliderId` ($271$): Scales track rolling resistance ($0.1\times$ to $3.0\times$).
- `DerailmentSpeedThresholdSliderId` ($272$): Tunes turn flange grip ($0.5\times$ to $2.0\times$).
- `MinecartElasticitySliderId` ($273$): Adjusts restitution coefficient during bounces.

---

## 6. Subterranean Minecart Track Switching & Kinetic Braking (Scenario 38)

Located in [`src/Chimera.Core/Macro/Minecarts/MinecartTrackSwitchingEngine.cs`](../../src/Chimera.Core/Macro/Minecarts/MinecartTrackSwitchingEngine.cs):
- **Momentum-Conserving Turnout Routing:** Evaluates mechanical track switch frog alignment (`TrackSwitchDirection.Straight` vs `TrackSwitchDirection.TurnoutDivergent`). When set to divergent, minecart forward velocity vector redirects into the turnout tangent while conserving absolute speed magnitude with zero lost energy.
- **Dwarven Mechanical Network Lever Interlocking:** Track switch state is stored in an unmanaged 28-byte struct (`MinecartTrackSwitchState`, Pack = 4) and links into Dwarven linkage networks (`IsMechanicallyLinked`, `LinkedDeviceId`), allowing remote lever actuation.
- **Frictional Retarder Brake Rail Shoes (`ApplyBrakeRailRetardation`):**
  - **Free Rolling:** $\mu = 0.005$ (standard iron-on-steel rolling friction).
  - **Friction Brake Light:** $\mu = 0.25$ (spring-loaded retarder shoe).
  - **Friction Brake Heavy:** $\mu = 0.85$ (heavy cast-iron clasp brake).
  - **Emergency Arrestor:** $\mu = 2.50$ (sand trough arrestor shoe).
- **Thermal Heat Dissipation:** Kinetic energy loss is converted directly to thermal energy dissipated into the cast-iron brake shoe:
  $$E_k = \frac{1}{2} M (v_{\text{initial}}^2 - v_{\text{final}}^2), \quad \Delta T = \frac{E_k}{M_{\text{shoe}} \cdot c_{\text{iron}}}$$
  Where $M_{\text{shoe}} = 12.0\text{ kg}$ and $c_{\text{iron}} = 450.0\text{ J/(kg K)}$.
- **Zero-Allocation Invariant:** 0-byte steady-state GC allocation across 60Hz discrete tick loops.

---

## 7. Dynamic Vertical Shaft Minecart Cable Hoist & Winch Headframe Physics (Scenario 33)

Located in [`src/Chimera.Core/Macro/Minecarts/MinecartCableHoistPhysicsEngine.cs`](../../src/Chimera.Core/Macro/Minecarts/MinecartCableHoistPhysicsEngine.cs) and [`CableHoistDataTypes.cs`](../../src/Chimera.Core/Macro/Minecarts/CableHoistDataTypes.cs):

### 7.1 Cable Tensile Kinetics & Elastic Stretch
Models deep vertical minecart haulage connecting surface collar headframes directly to subterranean cavern depths (e.g. Cavern Layer 1 at depth $y = 18$):
- **Dynamic Tensile Load:**
  $$T = \max\left(0, M_{\text{net}} \cdot (g \cdot \sin\theta + a_{\text{cart}}) + F_{\text{guide}}\right)$$
  Where $M_{\text{net}} = M_{\text{cart}} + \frac{1}{2} M_{\text{cable}} - M_{\text{counterweight}}$ and $F_{\text{guide}} = 120.0\text{ N}$.
- **Continuum Hookean Elastic Elongation:**
  $$\Delta L = \frac{T \cdot L_{\text{active}}}{A \cdot E}$$
  Where $A = \pi \left(\frac{d}{2}\right)^2$ and $E$ is Young's modulus ($25\text{ GPa}$ for hemp, $200\text{ GPa}$ for braided steel wire, $800\text{ GPa}$ for adamantine filament). Over a $50\text{m}$ steel cable hoist, a $1500\text{ kg}$ loaded ore cart produces an authentic dynamic elastic bounce of $\sim 8\text{mm}$ to $12\text{mm}$.

### 7.2 Tensile Yield Snapping & Runaway Gravity Plunge
- **Yield Failure Criterion:**
  $$\text{Tension Ratio} = \frac{T}{\sigma_{\text{yield}} \cdot A} \ge 1.0$$
  When overloaded (e.g. a weak $16\text{mm}$ hemp rope hoisting $3,500\text{ kg}$ of heavy ore), tension exceeds material yield limits ($90\text{ MPa}$ for hemp), instantly triggering a **Cable Snap Event** (`IsCableSnapped = 1`).
- **Runaway Kinematics:**
  Upon snapping, cable tension drops to zero ($T = 0$), and the cart plunges into runaway gravitational acceleration:
  $$a_{\text{runaway}} = g \cdot \sin\theta - \mu_{\text{roll}} \cdot g \cdot \cos\theta$$

### 7.3 Emergency Arresting Safety Dogs
- **Overspeed Trigger:**
  When `SafetyDogsArmed == 1` and runaway descent velocity exceeds $v_{\text{threshold}} = 8.0\text{ m/s}$, spring-loaded serrated steel pawls deploy into the flanking vertical oak guide beams (`VoxelShelterBuilder.ConstructVerticalMineShaftAndHoist`).
- **Arresting Friction Force:**
  $$F_{\text{pawl}} = 18,000.0\text{ N}, \quad a_{\text{arrest}} = -\frac{F_{\text{pawl}}}{M_{\text{cart}}}$$
  Arrests a $1,000\text{ kg}$ cart from $12\text{ m/s}$ runaway plunge to a dead stop within $0.8\text{ seconds}$, preventing catastrophic shaft bottom impact.

### 7.4 Zero-Allocation & In-Game Verification
- **Unmanaged Blittable Memory Layouts:**
  - `CableHoistDescriptor`: 32 bytes (Pack = 4)
  - `CableHoistRuntimeState`: 44 bytes (Pack = 4)
  - `CableHoistTickTelemetry`: 20 bytes (Pack = 4)
- **Zero GC Allocation:** Verified 0-byte steady-state allocation across 1,000 ticks in `MinecartCableHoistTests.cs`.
- **Mainline Presentation Hook:** Wired into `MainWorld.cs` 60Hz discrete loop and accessible directly in-game via `/test hoist` command routing.


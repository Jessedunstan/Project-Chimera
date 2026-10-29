# Dropbug Ambush Dynamics & Centipede Electrocution Kinematics
**Project Chimera — Rain World Sub-Wiki**  
**Directory:** `wiki/rain_world/`  
**System Owner:** `rainworld-ecosystem`  
**Maintained For:** `Chimera.Core.Ecology.Behavior`, `Chimera.Core.Ecology.Kinematics`, and `Chimera.Staging.RainWorldEcology`

---

## 1. Executive Summary & Design Vision

In Rain World, two creatures define the terror of subterranean tunnels and cavern environments:
1. **Dropbugs (Dropwigs):** Masters of static stealth that cling upside-down to cavern ceilings, wait for unsuspecting prey to pass underneath, and drop with gravitational acceleration into an instantaneous neck-clamp grapple.
2. **Centipedes (Centiwings, Aquapedes, Red Centipedes):** Multi-segmented arthropods with reversible bi-directional locomotion, protective chitin carapace armor, and high-voltage bio-electric shock discharges that stun or kill on dual-contact grasp.

In Project Chimera, both creature paradigms are translated into pure unmanaged C# (.NET 8.0) operating at discrete 60Hz micro-ticks with zero heap allocations.

---

## 2. Dropbug 3D Parabolic Intercept & Ambush Engine (`DropbugAmbushEngine.cs`)

### 2.1 The 3D Downward Detection Cone
A Dropbug clings motionless to solid cavern ceiling blocks with $\text{GripFactor} = 1.0$ and $\vec{N} = (0, -1, 0)$. It projects a downward right-circular cone:
- **Half-Angle:** $\theta_{\text{cone}} \approx 35^\circ$ ($0.61\text{ rad}$).
- **Maximum Drop Reach:** $H_{\max} \approx 16.0\text{ m}$.

```mermaid
flowchart TD
    Ceiling["Ceiling Stalking (GripFactor = 1.0, SurfaceNormal = -Y)"]
    ConeCheck["Downward Cone Raycast & Target Intercept Check"]
    Predict["Parabolic Lead Trajectory (t_fall = sqrt(2*dY / g))"]
    Drop["Ambush Descent (Grip = 0.0, Free Fall a = -g)"]
    HitCheck{"Swept Collision Connected?"}
    Clamp["Mandibular Clamp (Grapple + Shear Stress Tau)"]
    FloorHit["Cavern Floor Impact (FloorStunned 1.5s)"]
    Ascent["Wall Ascent (Grip = 0.85, Climb +Y to Ceiling)"]

    Ceiling --> ConeCheck
    ConeCheck --> Predict
    Predict --> Drop
    Drop --> HitCheck
    HitCheck -- "Prey Hit" --> Clamp
    HitCheck -- "Miss / Hit Rock" --> FloorHit
    Clamp --> Ascent
    FloorHit --> Ascent
    Ascent --> Ceiling
```

### 2.2 Mathematical Intercept Trajectory
Because targets move dynamically on the floor, the Dropbug calculates a lead intercept:
$$t_{\text{fall}} = \sqrt{\frac{2(Y_{\text{ceiling}} - Y_{\text{target}})}{g}}$$
$$\vec{X}_{\text{predicted}} = \vec{X}_{\text{target}} + \vec{V}_{\text{target}} \cdot t_{\text{fall}}$$
If the horizontal offset $\|\vec{X}_{\text{predicted}} - \vec{X}_{\text{dropbug.XZ}}\| \le \text{AmbushRadius}$, the Dropbug releases its ceiling grip ($\text{GripFactor} = 0.0$) and accelerates under gravity.

### 2.3 Kinetic Shear Impact
Upon connecting with the target's bounding volume, the drop impact delivers shear stress via the [UniversalKineticStrikerEngine](file:///c:/Users/para-/Documents/antigravity/Project Chimera/src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs) formulation:
$$\tau = \frac{M_{\text{bug}} \cdot v_{\text{impact}} \cdot \text{Sharpness}}{A_{\text{mandibles}} \cdot \Delta t}$$
where $A_{\text{mandibles}} = 12\text{ mm}^2$, $\text{Sharpness} = 1.6$, and $\Delta t = 1\text{ ms}$. This delivers $> 30\text{ MPa}$ of localized piercing stress, latching the bug into `MandibularClamp`.

---

## 3. Centipede Bi-Directional Locomotion & Electrocution (`CentipedeKinematicsEngine.cs`)

### 3.1 Reversible Locomotive Kinematics
Unlike quadrupedal creatures whose movement is locked to an anterior head, centipedes are bi-directional:
- Both **Head (Segment 0)** and **Tail (Segment $N-1$)** can function as the active locomotive driver.
- When an obstacle is encountered or prey is behind, `ReverseLocomotionDirection()` inverts `ActiveLeadSegmentIndex` without rotating the physical body chain, pulling the remaining segments smoothly backward through distance constraints.

### 3.2 Segmented Carapace Plate Armor
Each segment carries an unmanaged `CentipedeCarapacePlate` struct:
$$\text{AbsorbableEnergy} = \text{PlateHealth} \cdot \text{PlateHardness} \cdot 2.0$$
- Strikes below $\text{AbsorbableEnergy}$ are completely deflected ($0\text{ J}$ damage to the centipede body).
- Strikes exceeding $\text{AbsorbableEnergy}$ shatter and dislodge the plate (`HasPlate = false`), exposing vulnerable soft tissue underneath.

### 3.3 Allometric Bio-Electric Discharge
When both ends (or 2+ segments) grasp a target entity, the centipede's bio-capacitor discharges:
$$V_{\text{discharge}} = V_0 \cdot \left(\frac{M_{\text{total}}}{10.0}\right)^{1.2} \cdot \text{Charge}_{01}$$
$$E_{\text{shock}} = \frac{V_{\text{discharge}}^2}{R_{\text{internal}}} \cdot \Delta t_{\text{pulse}}$$
- For a small centipede ($M \approx 4\text{ kg}$), $V \approx 40\text{ V}$ (non-lethal stun).
- For a red centipede ($M \approx 45\text{ kg}$), $V \approx 650\text{ V}$ (massive cardiac electrocution, $E_{\text{shock}} > 4000\text{ J}$).
- **Fluid Short-Circuit:** When submerged in fluid voxels (`IsSubmerged`), $R_{\text{internal}}$ drops to $10\,\Omega$, creating an aquatic radial shockwave.

---

## 4. Universal Continuous Sliders
- `SliderId.EcologyDropbugAmbushRadius = 421` ($1.0\text{ m} .. 6.0\text{ m}$)
- `SliderId.EcologyCentipedeShockVoltage = 422` ($50\text{ V} .. 1000\text{ V}$)
- `SliderId.EcologyCentipedeCarapaceHardness = 423` ($0.5\times .. 3.0\times$)

# Vultures, King Harpoons & Scavenger Tribal Economics
**Project Chimera — Rain World Sub-Wiki**  
**Directory:** `wiki/rain_world/`  
**System Owner:** `rainworld-ecosystem`  
**Maintained For:** `Chimera.Core.Ecology.Behavior`, `Chimera.Core.Ecology.Kinematics`, and `Chimera.Staging.RainWorldEcology`

---

## 1. Executive Summary & Design Vision

Rain World's aerial and tribal ecosystem introduces high-level cognitive and kinetic pressure:
1. **Vultures & King Vultures:** Apex aerial hunters supported by thoracic gas sacs for buoyant levitation, periodic aerodynamic wing flaps, detachable bone masks, and twin pneumatic laser-locked harpoon winches.
2. **Scavengers:** Tool-using, socially cohesive primates operating in mobile squads, trading pearls, defending toll-posts, and launching muscle-driven ballistic spears.

---

## 2. Vulture Winged Aerodynamics & Pneumatic Harpoons (`VultureKinematicsAndHarpoonEngine.cs`)

### 2.1 Gas-Sac Levitation & Flapping Aerodynamics
Vultures combine hydrostatic buoyancy with active flight lift:
$$\vec{F}_{\text{lev}} = M_{\text{total}} \cdot (-\vec{g}) \cdot 0.85$$
$$\vec{F}_{\text{flap}}(t) = M_{\text{total}} \cdot 8.0 \cdot \max(0, \sin(2\pi f_{\text{flap}} t)) \cdot \text{WingFlapMultiplier}$$
where $f_{\text{flap}} = 1.5\text{ Hz}$. This creates authentic rhythmic bobbing flight patterns while maintaining steady cruise velocity.

### 2.2 Detachable Mask Armor & Fracture Mechanics
Vultures possess a protective bone mask:
- Deflects incoming kinetic strikes up to $\tau_{\text{mask}} = 120\text{ MPa}$.
- Strikes exceeding $120\text{ MPa}$ shatter the anchorage cords: the mask flies off (`IsDeMasked = true`).
- **Ecological Fallout:** De-masked vultures suffer extreme social humiliation: other vultures attack them on sight, and their base fear increases by $+0.6$, forcing them into defensive retreats.

### 2.3 King Vulture Pneumatic Harpoons
King Vultures carry two wing-mounted pneumatic harpoon pylons:
- **Laser Aim Warning:** Projects a targeting laser beam for $1.0\text{ s}$ prior to release.
- **Ballistic Launch:** High sectional density harpoon spear launched at $v_0 = 45\text{ m/s}$.
- **Tension Winch:** Upon embedding in prey, a high-torque mechanical tendon winch reels the prey in at $v_{\text{winch}} = 5.5\text{ m/s}$ (max cable reach: $35.0\text{ m}$).

---

## 3. Scavenger Micro-Tribes & Karma Social Web (`ScavengerTribeAndBallisticsEngine.cs`)

### 3.1 Unmanaged Tool Inventory
Each scavenger maintains a 3-slot unmanaged struct inventory:
- **Spears:** Sharp kinetic projectiles ($M = 1.2\text{ kg}$, $\text{Sharpness} = 1.8$, contact area $3.5\text{ mm}^2$).
- **Pearls:** Rare circular mineral currency used for peaceful toll negotiation.
- **Explosives:** Volatile cherry bombs and grenade projectiles.

### 3.2 Muscle-Driven Ballistic Spear Launching
Spear velocity is computed directly from physical muscle strength:
$$v_{\text{throw}} = 24.0\text{ m/s} \cdot \text{MuscleStrengthMultiplier}$$
Estimated impact shear stress:
$$\tau = \frac{M_{\text{spear}} \cdot v_{\text{throw}} \cdot \text{Sharpness}}{A_{\text{tip}} \cdot \Delta t}$$
yielding $> 14\text{ MPa}$ of piercing shear, sufficient to penetrate light hide and flesh.

### 3.3 Dynamic Tribal Karma & Social Stance
Tribal reputation is tracked on a continuous scale: $[-100.0 .. +100.0]$:

```mermaid
stateDiagram-v2
    [*] --> Neutral : Spawn (Karma 0)
    Neutral --> Hostile : Attack / Theft (-30 / -60)
    Neutral --> Friendly : Gift Pearl (+25)
    Hostile --> KillSquads : Karma < -30 (Attack on Sight)
    Friendly --> TollPassage : Karma > +20 (Toll Open / Trade)
    TollPassage --> ChieftainEscort : Karma > +70 (Guard Escort Squad)
    KillSquads --> Neutral : Exponential Decay (t_half = 1hr)
    ChieftainEscort --> Neutral : Exponential Decay
```

---

## 4. Universal Continuous Sliders
- `SliderId.EcologyVultureWingFlapLift = 424` ($0.5\times .. 2.5\times$)
- `SliderId.EcologyVultureHarpoonWinchSpeed = 425` ($2.0\text{ m/s} .. 12.0\text{ m/s}$)
- `SliderId.EcologyScavengerKarmaScore = 426` ($-100.0 .. +100.0$)
- `SliderId.EcologySpearThrowVelocity = 427` ($12.0\text{ m/s} .. 40.0\text{ m/s}$)

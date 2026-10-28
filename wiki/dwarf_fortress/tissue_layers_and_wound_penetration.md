# Creature Tissue Layers, Multi-Layer Wound Penetration & Severing
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Anatomy & Wounds  
**Source Implementation:** [`src/Staging/DwarfFortress/Anatomy/`](../../src/Staging/DwarfFortress/Anatomy/)

---

## 1. Dwarf Fortress Multi-Layer Anatomical Hierarchy

In Dwarf Fortress, creatures are not single-hitpoint sponges. Every creature anatomy is constructed from a tree of body parts (Torso, Head, Neck, Arms, Hands, Legs, Feet), and each body part is composed of concentric, heterogeneous **tissue layers** defined by `BODY_DETAIL_PLAN`:

```mermaid
flowchart TD
    subgraph BodyPart ["Body Part (e.g. Upper Arm)"]
        L0["Layer 0: SKIN (Outer protective envelope, flexible, high strain)"]
        L1["Layer 1: FAT (Subcutaneous cushion, absorbs blunt shock, low melting point)"]
        L2["Layer 2: MUSCLE (Contractile motor layer, dense vascular network, high tensile strength)"]
        L3["Layer 3: BONE (Rigid structural armature, high compressive/bending yield, brittle)"]
        L4["Internal: ARTERY & NERVE (High-pressure blood circulation & motor control)"]
        L0 --> L1
        L1 --> L2
        L2 --> L3
        L3 --> L4
    end

    Strike["Weapon Strike (Edged or Blunt)"] --> L0
```

---

## 2. Layer-by-Layer Wound Penetration Physics

When a weapon impacts a body part, the strike momentum and kinetic energy must penetrate each consecutive layer sequentially:

```mermaid
flowchart TD
    In["Incoming Strike: Momentum p, Sharpness S, Energy E"] --> Layer0["Test Layer 0 (Skin)"]
    Layer0 --> Check0{"tau >= ShearFracture?"}
    Check0 -- No --> Deflect["Deflected / Glanced at Skin. Kinetic shock passed inward as Bruise."]
    Check0 -- Yes --> Cut0["Skin Cut / Lacerated! Momentum reduced by absorbed strain energy."]
    Cut0 --> Layer1["Test Layer 1 (Fat)"]
    Layer1 --> Cut1["Fat Cut! Momentum further reduced."]
    Cut1 --> Layer2["Test Layer 2 (Muscle)"]
    Layer2 --> Cut2["Muscle Severed! Arterial bleeding triggered."]
    Cut2 --> Layer3["Test Layer 3 (Bone)"]
    Layer3 --> BoneCheck{"Edged Cut or Blunt Crush?"}
    BoneCheck -- "tau >= Bone ShearFracture" --> Sever["LIMB SEVERED! Entire downstream limb detached."]
    BoneCheck -- "sigma >= Bone ImpactFracture" --> Compound["COMPOUND FRACTURE! Bone shattered, motor function disabled."]
    BoneCheck -- Below Fracture --> Chip["Chipped / Dented Bone. Strike halted."]
```

### 2.1 Energy Absorption per Layer
As a blade or hammer cuts through layer $i$, it expends kinetic energy equal to the plastic deformation and fracture energy of that tissue:
$$\Delta E_i = \sigma_{f, i} \cdot A_{\text{wound}} \cdot t_i$$
where:
- $\sigma_{f, i}$ is the tissue's fracture stress (Shear or Compressive).
- $A_{\text{wound}}$ is the cutting cross-section ($10 - 50\text{ mm}^2$).
- $t_i$ is the continuous thickness of the tissue layer ($1 - 15\text{ mm}$).

The remaining momentum entering layer $i + 1$ is:
$$p_{i+1} = \sqrt{2 \cdot m_{\text{weapon}} \cdot \max(0, E_i - \Delta E_i)}$$

### 2.2 Complete Limb Severing Criteria
For an edged weapon (sword, axe) to completely sever a limb:
1. The blade must cut through Skin, Fat, and Muscle.
2. The remaining momentum $p_{\text{bone}}$ must generate shear stress exceeding the **Shear Fracture threshold of Bone** ($\sigma_{\text{shear\_fracture}} \approx 120,000\text{ kPa}$).
3. When bone fractures completely under an edged cut, the body part is tagged `IsAmputated = true`, detaching all child extremities (e.g. severing the Upper Arm also detaches Lower Arm and Hand).

---

## 3. Vascular Hemodynamics & Blood Loss

Dwarf Fortress simulates continuous bleeding from vascular wounds:

### 3.1 Allometric Blood Volume
Creature blood capacity scales with body mass ($M$ in kg):
$$V_{\text{blood\_total}} = 0.07 \cdot M \cdot 1000\text{ mL}$$
*(For an 80 kg dwarf/human: $\approx 5600\text{ mL}$ of blood).*

### 3.2 Bleeding Rate ($mL/\text{tick}$)
Open wounds leak blood at 60 Hz microTicks:
$$\frac{dV_{\text{blood}}}{dt} = -K_{\text{bleed}} \cdot \sum_{\text{wounds}} \left(A_{\text{wound}} \cdot \text{VascularityFactor}\right)$$
- Skin lacerations have low vascularity ($0.1$).
- Muscle tears have moderate vascularity ($0.5$).
- Severed arteries or amputated limbs have extreme vascularity ($2.5$), resulting in fatal exsanguination within seconds if tourniquets or medical cauterization are not applied.

### 3.3 Physiological Shock Stages
| Blood Remaining | Physiological State | Game Mechanical Effects |
|---|---|---|
| **$> 85\%$** | Healthy | Normal combat & movement speed. |
| **$70\% - 85\%$** | Pale / Lightheaded | $-15\%$ movement velocity, slight tremor. |
| **$50\% - 70\%$** | Severe Blood Loss | $-50\%$ speed, vision darkening, high pain. |
| **$35\% - 50\%$** | Hypovolemic Shock | Loss of consciousness; falls prone. |
| **$< 35\%$** | Exsanguination Death | Cardiac arrest; brain death. |

---

## 4. Continuous Slider Scaling for Anatomy

- `TissueThicknessMultiplierSliderId` ($265$): Modulates skin, fat, and muscle layer thicknesses ($0.5\times$ to $2.0\times$).
- `BoneMineralizationSliderId` ($266$): Scales bone hardness and compressive yield ($0.5\times$ to $2.0\times$).
- `BleedingRateMultiplierSliderId` ($267$): Tunes global blood loss rates ($0.1\times$ to $3.0\times$).
- `PainToleranceSliderId` ($268$): Adjusts consciousness threshold under severe wounds.

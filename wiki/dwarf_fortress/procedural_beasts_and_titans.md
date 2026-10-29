# Procedural Forgotten Beasts, Titans & Colossal Monstrosities
**Project Chimera — Dwarf Fortress Macro-Simulation Sub-Wiki**  
**Subsystem:** `DfBeastGenerator`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `src/Staging/DwarfFortress/Beasts/`, `Chimera.Core.Macro` & PRINCIPLE SKINNER

---

## 1. Architectural Overview & Design Philosophy

Dwarf Fortress generates subterranean Forgotten Beasts and surface Titans procedurally during world generation. These creatures are not hand-crafted stat blocks; they are combinatorially assembled from physical material matrices, anatomical body graphs, and chemical attack vectors.

In Project Chimera, we do not treat beasts as scripted monolithic bosses. Instead, **every procedural beast is an unmanaged physical entity composed of continuous material tensors, anatomical hitboxes, and active biochemical syndrome injectors**:

```mermaid
flowchart TD
    Seed["Deterministic Worldgen PRNG Seed"] --> Gen["DfBeastGenerator"]
    
    subgraph Composition ["1. Physical Material Matrix"]
        Gen --> MatType["Material Category:\nOrganic | Mineral | Ephemeral"]
        MatType --> Tens["Assign Physical Yield Tensors\n(Density, Compressive, Shear, Melting Pt)"]
    end

    subgraph Morphology ["2. Anatomical Body Graph"]
        Gen --> Morph["Base Body Plan:\nQuadruped | Serpent | Blob | Arthropod | Humanoid"]
        Morph --> Nodes["Assemble DfBodyPartAnatomy Nodes\n(Head, Torso, Appendages, Tail, Stinger)"]
    end

    subgraph Weaponry ["3. Special Attack Vector"]
        Gen --> Atk["Attack Vector:\nRot Spore Dust | Deadly Web | Fire Breath | Paralytic Sting"]
        Atk --> Synd["Bind DfSyndromeDefinition Envelope\n(Inhalation / Contact / Injection)"]
    end

    Tens --> Beast["Unmanaged DfBeastDescriptor\n(Zero Heap Allocations)"]
    Nodes --> Beast
    Synd --> Beast
```

---

## 2. The "Adopt, Adapt, or Reject" Gate

| DF Mechanic | Verdict | Chimera Engineering Implementation |
|---|---|---|
| **Procedural Material Composition** (Beasts made of steam, salt, basalt, bronze, flesh) | **ADOPT** | Directly mapped to `DfMaterialTensor` and `DfMaterialManifest`. A bronze colossus has true bronze shear modulus ($48\text{ GPa}$) and density ($8250\text{ kg/m}^3$); a flame beast emits radiant degrees Urist and ignites flammable voxels on contact. |
| **Procedural Toxic Attacks** (Dust, web, venom, rot) | **ADOPT** | Bound directly to Chimera's 60Hz `DfSyndromeEngine` via contact, inhalation, or sting injection vectors with continuous metabolic decay. |
| **Randomized Body Part Graph** (Extra eyes, wings, mandibles) | **ADAPT** | Converted into a flat unmanaged array of `DfBodyPartNode` structures compatible with swept AABB collision and procedural contact combat IK. |
| **Hardcoded Discrete Raw Text Files** | **REJECT** | Eliminated text parsing. Replaced by a zero-allocation unmanaged generator executing deterministic XorShift PRNG over continuous parameter banks. |

---

## 3. Physical Material Categories

Procedural beasts are categorized into three physical material regimes:

$$E_k = \frac{1}{2} m v^2 = \frac{1}{2} (\rho V) v^2$$

1. **Organic Flesh/Chitin/Bone ($\rho \approx 1000\text{--}1800\text{ kg/m}^3$):**
   - Standard anatomical tissue layers (Skin $\to$ Fat $\to$ Muscle $\to$ Bone).
   - Susceptible to cutting shears, blunt trauma, hemorrhage, and thermal burns.
2. **Solid Mineral/Metallic ($\rho \approx 2600\text{--}8900\text{ kg/m}^3$):**
   - Solid stone (Basalt, Granite, Obsidian) or metal (Bronze, Iron, Platinum).
   - Immune to blood loss, pain, and rot syndromes.
   - Requires immense shear stress ($\tau \ge \tau_{\text{fracture}}$) or heavy blunt impulse to crack.
3. **Ephemeral / Phase ($\rho \approx 1\text{--}100\text{ kg/m}^3$):**
   - Steam, flame, ash, dust, or shadow.
   - Extremely fragile to physical kinetic weapons, but emits continuous thermal hazard envelopes ($>12000\text{ Urist}$) or toxic gas clouds.

---

## 4. Unmanaged Memory Layout & 60Hz Evaluation

Every generated beast is represented as a blittable unmanaged struct with zero managed references:
- `DfBeastDescriptor`: Fixed unmanaged descriptor containing material category, base morphology, mass ($kg$), tip contact area, temperature ($Urist$), and attack vector.
- Zero heap allocations in generation and combat resolution.

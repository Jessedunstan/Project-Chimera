# Dwarf Fortress Strange Moods & Artifact Crafting
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Overview & Psychological Drive

In Dwarf Fortress, Strange Moods represent overwhelming divine inspiration or obsessive madness seizing a dwarf. The citizen claims a workshop, demands specific raw materials (bars, gems, cloth, bones, stone), and labors until creating a unique named **Masterwork Artifact**—or succumbs to psychological destruction if demands cannot be satisfied before timeout.

```mermaid
stateDiagram-v2
    [*] --> StrangeMoodSeized: Inspiration Trigger
    StrangeMoodSeized --> WorkshopClaimed: Claims Workshop
    WorkshopClaimed --> MaterialGathering: Demands Materials (Gems, Stone, Metal...)
    
    MaterialGathering --> ArtifactCrafting: All Demands Met
    ArtifactCrafting --> ArtifactMasterwork: Success (120x Value, Legendary Skill)
    ArtifactMasterwork --> [*]
    
    MaterialGathering --> TimeoutFailure: Timeout Ticks Exceeded
    TimeoutFailure --> Berserk: Violent Homicidal Rage
    TimeoutFailure --> Melancholy: Despair / Drowning
    TimeoutFailure --> Catatonic: Stark Raving Mad
    Berserk --> [*]
    Melancholy --> [*]
    Catatonic --> [*]
```

---

## 2. Strange Mood Classifications

| Mood Type | Description | Demands & Special Behaviors |
|---|---|---|
| **Fey Mood** | Classical inspiration | Clear demands communicated to fortress. Crafter reaches Legendary skill. |
| **Secretive Mood** | Murmuring secrecy | Crafter hides workshop progress behind cloths. Gains Legendary skill. |
| **Possessed Mood** | Divine puppet | Driven by unknown deity. Creates artifact but gains **0** skill experience. |
| **Fell Mood** | Sinister madness | Murders a fellow fortress citizen, drags them to a butcher's shop, and crafts an artifact from their bones and skin! |
| **Macabre Mood** | Morbid fixation | Demands bones, skulls, and vermin remains. |

---

## 3. Mathematical Sliders & Value Multipliers

The value and psychological outcomes are governed continuously by `SliderId : ushort`:

| Slider ID | Slider Name | Multiplier Range | Effect |
|---|---|---|---|
| `522` | `StrangeMoodFrequencySliderId` | `0.1x .. 3.0x` | Probability scalar of strange mood inception per year. |
| `523` | `ArtifactValueMultiplierSliderId` | `10.0x .. 300.0x` | Masterwork value boost applied to raw material base value ($V = V_{\text{base}} \cdot M_{\text{artifact}}$). |
| `524` | `MoodInsanityBerserkRatioSliderId` | `0.0 .. 1.0` | Probability ratio between violent Berserk rage ($1.0$) and depressive Melancholy ($0.0$) on timeout failure. |

---

## 4. Chronicle Integration

When an artifact is created:
1. An unmanaged `DfArtifactRecord` is registered with a unique ID and `DfFixedString64` UTF-8 name.
2. A permanent historical chronicle event (`DfHistoricalEventType.ArtifactCreated`) is appended to `DfHistoricalLedger` without heap allocations, preserving historical memory for centuries of fortress play.

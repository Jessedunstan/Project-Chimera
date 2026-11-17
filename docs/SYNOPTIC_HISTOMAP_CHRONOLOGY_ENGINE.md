# Synoptic Histomap & Chronology Engine Specification
## Sparks Streamgraph Simultaneity, Semantic LOD Zoom, and 3D Micro-Tick Focus

> **Status:** Specification & Architecture Dossier  
> **Applicable Laws:** Law I (Zero-Alloc Pure C# Core), Law II (Tactile Sandbox Primacy), Law III (Paired Relays), Law VIII (Immutable Controls)  
> **Inspiration:** John B. Sparks (1931) *The Histomap: Four Thousand Years of World History*; Dwarf Fortress *Legends Mode*; Edward Tufte *The Visual Display of Quantitative Information*.

---

### 1. Executive Summary & Design Vision

In classic Dwarf Fortress, **Legends Mode** generates staggering procedural depth—thousands of historical figures, wars, beast slaughters, and artifact creations—yet presents this richness as an impenetrable wall of hyperlinked text lists. Players struggle to answer fundamental questions:
- *What was happening in the Elven forests while our Dwarven fortress was being founded?*
- *Who held the dominant global power during the Golden Age of Bronzemurder?*
- *Can we zoom directly from a 500-year civilizational stream into the exact 60Hz microTicks of an ear being bitten off during a fortress breach?*

The **Synoptic Histomap Engine** resolves this by translating macro historical logs into an interactive, multi-stream continuous flow graph (Sparks 1931 Streamgraph) coupled directly with Chimera's 3D voxel engine.

```
+==================================================================================================+
|  SYNOPTIC HISTOMAP (HUD OVERLAY)                                  [LOD 0: Millennium]           |
|                                                                                                  |
|   WORLD YEAR: 0 ----------------- 125 ----------------- 250 ----------------- 500              |
|  +--------------------------------------------------------------------------------------------+  |
|  | DWARVEN EMPIRE (Deep Vaults)      ~~~~~~~~~~~~~~~~~~~~~~/\~~~~~~~~~~~~~~~~~~~~~~~~         |  |
|  | ELVEN COMMUNE (Sun Canopies)      =====\               /  \==========\                    |  |
|  | GOBLIN HORDE (Ash Wastes)         ......\............./....\..........=============        |  |
|  | HUMAN KINGDOMS (Plains)           -------=============------==========-------------        |  |
|  +--------------------------------------------------------------------------------------------+  |
|   [Ctrl+Wheel: Fade Lifelines]  [Alt+Wheel: Fade Civ Streams]  [Drag: Pan]  [Wheel: Semantic Zoom]   |
+==================================================================================================+
                                    || (Semantic Zoom In)
                                    \/
+==================================================================================================+
|  LOD 3: SINGLE-DAY BATTLE MICRO-VIEW (60Hz microTicks)                                            |
|                                                                                                  |
|  Tick: 48,120 --- 48,150 --- 48,180 (Battle of Granite Gate, Year 142)                         |
|  * Event Pin #84: Urist McDrill strikes Snaga with Iron Pickaxe (Deflected)                     |
|  * Event Pin #85: Snaga bites Urist McDrill's Left Ear [TEAR / SEVER]                            |
|                                                                                                  |
|  [3D SPATIAL SPOTLIGHT ENGAGED]                                                                 |
|  Timeline HUD dims to 35% alpha; 3D Camera glides to (X: 142, Y: 24, Z: -58).                   |
|  Target voxel chunk highlighted under volumetric spotlight; severed ear physical debris renders! |
+==================================================================================================+
```

---

### 2. Multi-Tier Semantic LOD Temporal Hierarchy

The timeline maps the universal 64-bit continuous simulation tick (`ulong microTickIndex`, 60 ticks per in-game second) into discrete historical granularities:

| LOD Level | Name | Temporal Span | Visual Presentation | Primary Elements Rendered |
|---|---|---|---|---|
| **LOD 0** | **Millennium / Epoch View** | 1,000 World Years ($1.81 \times 10^{11}$ microTicks) | Spark Streamgraph Ribbons | Relative civilizational territorial/military share ($\sum = 1.0$), world ages (Age of Myth, Age of Heroes). |
| **LOD 1** | **Century / Decade View** | 100 World Years ($1.81 \times 10^{10}$ microTicks) | Faction Stream Ribbons + Dynastic Markers | Wars, catastrophic sieges, plague sweeps, dynastic successions. |
| **LOD 2** | **Annual / Seasonal View** | 1–10 World Years ($1.81 \times 10^8$ microTicks) | Individual NPC Lifeline Ribbons | Births, marriages, beast slayings, artifact creations, fortress foundings. |
| **LOD 3** | **Single Day Micro-View** | 1 In-Game Day ($51,840$ microTicks) | Discrete 60Hz Physics Action Nodes | Kinetic strikes, combat severed limbs, dam breaches, cave-ins, individual words spoken. |

---

### 3. Mathematical Formulation of the Sparks Streamgraph

For $K$ civilizations/factions at any given historical sample time $t$, the relative influence/population/territorial weight is represented by an unmanaged continuous float $w_k(t) \ge 0$.

1. **Normalized Share:**
   $$S_k(t) = \frac{w_k(t)}{\sum_{j=1}^K w_j(t)}$$
   $$\sum_{k=1}^K S_k(t) \equiv 1.0 \quad \forall t$$

2. **Stream Baseline Centering (Lee et al. Streamgraph Offset):**
   To create organic, non-stacked fluid ribbons that minimize sudden visual slope shifts, the baseline $g(t)$ is evaluated as:
   $$g(t) = -\frac{1}{2} \sum_{k=1}^K S_k(t) = -0.5$$
   The vertical band for faction $k$ spans:
   $$Y_k^{\text{bottom}}(t) = g(t) + \sum_{j=1}^{k-1} S_j(t), \quad Y_k^{\text{top}}(t) = Y_k^{\text{bottom}}(t) + S_k(t)$$

3. **Hermite Cubic Spline Interpolation:**
   Between discrete historical ledger snapshots $(t_0, t_1)$, band heights are interpolated smoothly with zero derivative overshoot:
   $$h(s) = (2s^3 - 3s^2 + 1) h_0 + (s^3 - 2s^2 + s) m_0 + (-2s^3 + 3s^2) h_1 + (s^3 - s^2) m_1$$
   where $s = \frac{t - t_0}{t_1 - t_0} \in [0, 1]$.

---

### 4. Interactive Navigation & Modifier Faders

To prevent visual clutter when thousands of NPC lifelines coincide with civilizational macro bands, the engine employs **Dual-Modifier Opacity Modulation**:

- **Horizontal Pan:** Left-Click and Drag (or Shift + Mouse Wheel) translates the viewport horizontally across historical epochs.
- **Semantic Zoom:** Mouse Wheel Up/Down zooms in/out centered at the mouse cursor, dynamically adjusting the visible time window $\Delta t$ and cross-fading semantic LODs.
- **NPC Lifeline Fader (`Ctrl + Wheel`):**
  - Adjusts $\alpha_{\text{lifeline}} \in [0.0, 1.0]$.
  - At $0.0$, individual character threads vanish, leaving pure civilizational streamgraphs.
  - At $1.0$, character lifelines shine brightly with biographical color ramps.
- **Civilization Ribbon Fader (`Alt + Wheel`):**
  - Adjusts $\alpha_{\text{civ}} \in [0.0, 1.0]$.
  - At $0.0$, the background macro bands fade completely into transparent glass, revealing the 3D voxel world directly behind the character threads.
  - At $1.0$, rich opaque saturated historical ribbons dominate.

---

### 5. 3D Spatial Spotlight Focus ("The Ear Bite")

When the player hovers over or selects any historical event pin (especially in LOD 2 and LOD 3):
1. **HUD Vignette & Darkening:** The Histomap canvas dims its background fill to $20\%\dots 35\%$ opacity and applies a focal radial aperture centered on the clicked event node.
2. **Camera Translation Glide:** The underlying Godot 3D camera smoothly lerps its look-at target and position towards the event's recorded spatial coordinates:
   $$\vec{P}_{\text{cam}}(t) = \text{Lerp}(\vec{P}_{\text{start}}, \vec{P}_{\text{event}} + \vec{O}_{\text{spotlight}}, \text{SmoothStep}(\tau))$$
3. **Volumetric In-World Spotlight:** An in-world spotlight illuminates the exact voxel coordinate where the event occurred (e.g., the fortress entrance tunnel where the duel took place).
4. **Kinematic Ghost Playback:** If 60Hz microTick playback is engaged, the physical combatants re-enact the discrete striker impulses, limb tears, and voxel block damage recorded in the unmanaged historical chronicle!

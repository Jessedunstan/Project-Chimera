# Dwarf Fortress Evil Weather & Atmospheric Precipitation
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Overview & Atmospheric Mechanics

Atmospheric weather in Dwarf Fortress extends beyond cosmetic rainfall: it directly drives subterranean hydrology, causes dynamic mud silt accumulation on stone voxels, modulates creature visibility and mood, and introduces devastating regional hazards through warped evil biomes (Blood Rain, Thrilling Sludge, and Foul Fog).

```mermaid
flowchart TD
    subgraph Natural_Atmosphere ["Natural Weather Cycle"]
        Clouds["Atmospheric Cloud Layer"]
        TempCheck{"Ambient Temp < 10,000 Urist?"}
        Rain["Liquid Rain (5 mm/s)"]
        Snow["Snowdrifts / Freezing Rain"]
        Clouds --> TempCheck
        TempCheck -- No --> Rain
        TempCheck -- Yes --> Snow
    end

    subgraph Evil_Weather ["Evil Biome Precipitation"]
        EvilTaint["Local Evil Taint (> 0.60)"]
        Blood["Blood Rain (Psychological Horror)"]
        Sludge["Thrilling Sludge (Blistering Necrosis)"]
        Fog["Foul Fog (Respiratory Asphyxiation)"]
        EvilTaint --> Blood
        EvilTaint --> Sludge
        EvilTaint --> Fog
    end

    subgraph Surface_Coupling ["Ground & Hydrology Interaction"]
        Mud["Mud Silt Deposition (Farming Medium)"]
        Syndrome["Syndrome Inoculation (Contact/Inhaled)"]
        Ice["Ice Coating on Stone Voxels"]
        Rain --> Mud
        Snow --> Ice
        Sludge --> Syndrome
    end
```

---

## 2. Degrees Urist Phase Coupling

Precipitation states interact directly with the Urist thermodynamic scale ($10,000\text{ Urist} = 0^\circ\text{C}$):
- **$T \ge 10,005\text{ Urist}$:** Rain falls as liquid water. On impact with bare stone voxels, it evaporates or drains into subterranean aquifers, depositing fertile mud silt (`MudSiltLevel = 1..3`).
- **$T < 10,000\text{ Urist}$:** Rain transitions to solid snow or supercooled freezing rain, accumulating slick ice sheets that reduce traction for minecarts and bipeds.

---

## 3. Evil Biome Weather & Syndrome Deposition

When the local `EvilTaint` exceeds continuous threshold $0.60$ (modulated by `EvilWeatherFrequencySliderId`):
1. **Blood Rain:** Deposits sticky blood film, driving creature stress and triggering horrified thought memories in RimWorld psychology.
2. **Thrilling Sludge:** Deposits toxic viscous sludge. Any creature walking through unroofed terrain without full boot/cloak coverage contracts `CreateThrillingSludge()` syndrome (rapid dermal blistering, intense pain, and progressive tissue necrosis).

---

## 4. Continuous Slider Registry

| Slider ID | Slider Name | Physical Range | Behavioral Effect |
|---|---|---|---|
| `527` | `PrecipitationDensitySliderId` | `0.1x .. 3.0x` | Scales rainfall volume and surface accumulation rate per second. |
| `528` | `EvilWeatherFrequencySliderId` | `0.0x .. 2.5x` | Modulates the transmutation chance of normal rain into evil biohazards. |

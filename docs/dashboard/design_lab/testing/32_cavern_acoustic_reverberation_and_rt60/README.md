# Scenario 32: Continuous Cavern Reverberation & RT60 Impulse Profiling

## Overview
Subterranean environments exhibit radically distinct acoustic signatures based on physical boundary materials and volume: cathedral granite vaults produce rich, long-lasting reverberation ($RT_{60} > 8\text{s}$), damp fungal caverns quickly absorb high frequencies ($RT_{60} < 1\text{s}$), and narrow crawlways produce dry, immediate reflections.

Scenario 29 bridges discrete 3D voxel cavern geometry to continuous spatial audio DSP parameters. It derives real-time Sabine and Eyring reverberation decay times ($RT_{60}$), initial time delay gaps (ITDG early reflections), wet/dry mix ratios, and high-frequency damping cutoffs with 0-byte steady-state GC allocation across 60Hz discrete ticks.

---

## Governing Physical Acoustics Formulations

### 1. Sabine Reverberation Model ($\bar{\alpha} < 0.20$)
For highly reflective stone caverns (Granite, Basalt, Limestone):
$$RT_{60} = \frac{0.161 \cdot V}{A \cdot \bar{\alpha}}$$
- $V$: Air volume of cavern chamber in $\text{m}^3$.
- $A$: Total exposed interior surface area in $\text{m}^2$.
- $\bar{\alpha}$: Area-weighted mean acoustic absorption coefficient.

### 2. Eyring-Norris Reverberation Model ($\bar{\alpha} \ge 0.20$)
For highly absorptive or damp fungal chambers (Fungal moss, mud silt, damp soil):
$$RT_{60} = \frac{0.161 \cdot V}{-A \cdot \ln(1 - \bar{\alpha})}$$

### 3. Early Reflection Delay (ITDG)
Initial Time Delay Gap (time between direct sound and first boundary reflection):
$$t_{\text{early}} = \frac{2 \cdot d_{\text{mean}}}{c} \cdot 1000\text{ ms} \quad \left(c = 331.3 \cdot \sqrt{\frac{T}{273.15}}\text{ m/s}\right)$$

### 4. Wet/Dry Ratio & High-Frequency Damping
$$\text{Mix}_{\text{wet}} = \text{Clamp}\left(\frac{\sqrt{V}}{25.0f} \cdot (1.0f - \bar{\alpha} \cdot 0.8f), 0.04f, 0.85f\right)$$
$$f_{\text{cutoff}} = \text{Clamp}(18000.0f \cdot (1.0f - 0.72f \cdot \bar{\alpha}), 1500.0f, 18000.0f)$$

### 5. Clarity Index ($C_{80}$)
$$C_{80} = 14.0f - 3.2f \cdot RT_{60} \quad (\text{dB})$$

---

## Data-Oriented Design (DoD) & Invariants
- `CavernAcousticSampleRecord`: Unmanaged blittable spatial sample (`Pack = 4`, 28 bytes).
- `CavernReverbParameters`: Unmanaged DSP output parameters (`Pack = 4`, 24 bytes).
- **0-Byte Steady-State GC Allocation**: Verified across 1,000 tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).
- **Physical Boundary Invariant**: Speed of sound derives continuously from ambient air temperature $T$ without magic hardcoded constants.

---
title: "RimWorld Sensory Perception Cones & High-Fantasy Ideoligion Dogmas"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-28"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/rimworld/creature_anatomy_and_hediffs.md"
---

# Sensory Perception Cones & High-Fantasy Ideoligion Dogmas

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Perception & Ideoligion

---

## 1. 3D Voxel Sensory Perception (`PawnSensoryPerception.cs`)

Humanoid pawns share the exact same sensory perception architecture as Rain World creatures:
- **Visual Cones:** Baseline $25.0\text{ m}$ vision distance and $110^\circ$ FOV cone, scaled by continuous `Sight` capacity.
- **3D DDA Line-of-Sight Occlusion:** Raycasts through `VoxelWorld` detect solid voxel walls; any solid block between observer eye and target occludes vision.
- **Darkness & Infravision:** When ambient light $< 0.15\text{ lux}$, visual distance drops to $5.0\text{ m}$ unless the pawn is equipped with a `DragonEyeJewel`, which pierces darkness up to full distance ($25.0\text{ m}$).
- **Acoustic Hearing:** Sound decays with distance and is attenuated by solid voxel walls. Pawns with damaged or missing ears have elevated hearing thresholds, failing to detect faint noises.
- **Event Witnessing:** Observing combat victories, ally trauma, or flames in real-time pushes thought memories into `ThoughtMemoryPool` (e.g. Bloodlust thrilling from witnessed deaths; Pyromaniacs gaining joy from fire).

---

## 2. High-Fantasy Ideoligion Dogmas (`IdeoligionDogmaAndRituals.cs`)

Adapting RimWorld's Ideology systems into deep medieval-fantasy faiths:

| Faith Meme | Core Dogmas & Environmental Biases | Behavioral & Mood Effects |
|---|---|---|
| **`SunlightPurity`** | Reveres bright daylight, gold, and white marble. Detests darkness and the undead. | $+6.0$ mood during bright midday sun; $-6.0$ mood in underground darkness. |
| **`EarthForge`** | Dwarven stonelore and smithing. Reveres underground halls, metal veins, and masterwork masonry. | $+5.0$ mood when deep subterranean; $-4.0$ mood in flat barren plains. |
| **`TreeWeaver`** | Elven arboreal reverence. Sacred elder trees, herb cultivation, harmony with beasts. | $+5.0$ mood in lush canopies; $-12.0$ mood penalty if sacred trees are cut down. |
| **`BloodTribe`** | Primal martial prowess. Honor through combat, scarification, battle trophies. | $+8.0$ mood from ritual duels; cannibalism honored; cowardice scorned. |
| **`MoonMystery`** | Arcane lunar mysticism. Nocturnal study, alchemy, spirit dust brewing. | $+8.0$ mood during moonlit nights; accelerated alchemical research. |

---

## 3. Ideological Compatibility & Faith Rituals

1. **Ideological Compatibility:**
   $$\text{Compatibility}(A, B) = \begin{cases} 
   +(A_{\text{devotion}} + B_{\text{devotion}}) \times 0.50 & \text{if identical faith} \\ 
   0.0 & \text{if either secular} \\ 
   -(A_{\text{devotion}} + B_{\text{devotion}}) \times 0.50 & \text{if opposing heresies} 
   \end{cases}$$
2. **Rituals:**
   - **Solstice Festival:** Colony feast and dance granting $+10.0$ average mood for 3 days.
   - **Martial Trial:** Ritual duel between two warriors resolving feuds without lethal murder.
   - **Runic Attunement:** Sacred ceremony bonding runic prosthetics (mythril spines, clockwork arms) without mana rejection.

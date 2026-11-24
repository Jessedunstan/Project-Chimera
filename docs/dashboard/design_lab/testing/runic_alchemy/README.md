# Scenario: Dwarven Runic Alchemy, Subterranean Flora & Respiratory Defense

> **Project Chimera — Design Lab Proving Ground Dossier**  
> **Simulation Domain:** `src/Chimera.Core/Macro/Materials/`, `src/Chimera.Core/Micro/Physiology/`  
> **Status:** Verified Active Runic Alchemy, Brewery & Respiratory Dossier  

---

## 1. Architectural Overview & Breakthroughs
Implements authentic Dwarven rune-carved distillation, fermentation kinetics, and subterranean respiratory biology:

1. **Priority H (Subterranean Cavern Flora & Bronze Runic Alembic Distillation):**
   - Anchored physical Bronze Runic Alembic workstation in Surface Colony Shelter at `(ox + 1, oy + 1, oz + 3)` (`MaterialId.MetalBronze`).
   - Attached Western Brewery & Herbarium Annex with mud silt beds (`MudSiltDepth.ArableSporeSoil`) growing living Plump Helmet mushrooms and Cave Wheat stalks.
   - Authentic 1:1 seed/spore conservation invariant across fermentation into `HeartyDwarvenAle` (~10,040°U) and distillation into `CinderTincture` (~10,400°U).
   - Visual Forward+ Vulkan proof: `screenshot_alembic_brewing.png`.

2. **Priority K (Subterranean Brewery Intoxication & Colonist Pharmacokinetics):**
   - Unmanaged 36-byte blittable `ColonistPharmacokineticsRecord` struct (0-byte steady-state GC alloc).
   - 5 clinical intoxication stages (`Sober`, `Tipsy`, `Inebriated`, `Stupor`, `Blackout`) with ataxia locomotory dampeners.
   - `HeartyDwarvenAle` grants +10 mood and suppresses subterranean claustrophobia; `CinderTincture` eases pain by 40% and accelerates healing.
   - Visual Forward+ Vulkan proof: `screenshot_pharmacokinetics.png`.

3. **Priority L (Subterranean Spore Inhalation & Protective Gas Masks):**
   - Unmanaged 36-byte blittable `ColonistRespiratoryState` struct (0-byte steady-state GC alloc).
   - Cavern Layer 1 atmospheric aerosol spore dispersal engine `SubterraneanSporeInhalationEngine`.
   - Spore Filter Gas Mask with copper respirator snout and active charcoal canister (Slot 6, 95% filtration efficiency).
   - Involuntary coughing fits dampening locomotion at $\ge 0.30$ pulmonary spore load; `CinderTincture` antiseptic bronchial wash.
   - Visual Forward+ Vulkan proof: `screenshot_spore_mask.png`.

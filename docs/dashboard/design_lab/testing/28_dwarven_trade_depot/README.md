# Scenario: Surface Colony Dwarven Trade Depot & Appraisal Barter Economics

> **Project Chimera — Design Lab Proving Ground Dossier**  
> **Simulation Domain:** `src/Chimera.Core/Macro/Economy/`, `src/Chimera.Core/Civilization/`  
> **Status:** Verified Active Dwarven Trade Depot Dossier  

---

## 1. Architectural Overview & Breakthroughs
Implements authentic Dwarf Fortress surface trade depot mechanics:

1. **Trade Depot Physical Structure:**
   - 5x5 discrete workstation footprint built at surface colony entrance.
   - Anchors wooden/stone stalls, wagon parking stalls, and secure ledger chests.

2. **Seasonal Merchant Caravans:**
   - Spring: Elven diplomats & wooden goods.
   - Summer: Human nomadic traders & livestock.
   - Autumn: Mountain dwarven caravans with steel, anvils, and masterwork tools.
   - Winter: Northern fur traders.

3. **Appraisal & Barter Economics:**
   - Broker appraisal skill determines price variance and trade agreement success.
   - Zero-allocation blittable transaction records.

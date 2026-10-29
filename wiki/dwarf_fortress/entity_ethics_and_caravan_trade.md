# Entity Cultural Ethics, Caravan Trade & Diplomatic Friction
**Project Chimera — Dwarf Fortress Macro-Simulation Sub-Wiki**  
**Subsystem:** `DfTradeAndDiplomacyEngine`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `src/Staging/DwarfFortress/Diplomacy/`, `Chimera.Core.Macro` & PRINCIPLE SKINNER

---

## 1. Executive Purpose & Macro-Diplomatic Framework

In Dwarf Fortress, civilizations are defined by their deep ethical codes (`[ETHIC:...]`) and economic exchange networks. Different races possess radically divergent moral imperatives: Elves find wooden crafts appalling and practice ritual cannibalism of fallen enemies; Dwarves abhor slavery and revere masterwork stone and steel; Goblins operate under violent subjugation.

In Project Chimera, we map these ethics into **normalized continuous vector spaces $[-1.0 .. +1.0]$ coupled with dynamic supply-demand caravan trade models**:

```mermaid
flowchart TD
    subgraph Ethics ["Continuous Cultural Ethics Vector [-1.0 .. +1.0]"]
        E1["Sanctity of Nature (-1.0 Exploitation vs +1.0 Worship)"]
        E2["Tolerance of Slavery (-1.0 Appalling vs +1.0 Common)"]
        E3["Sapient Anthropophagy (-1.0 Taboo vs +1.0 Accepted)"]
        E4["Mercantile Honesty (-1.0 Deceitful vs +1.0 Rigid)"]
    end

    subgraph Trade ["Seasonal Merchant Caravan Dispatch"]
        Season["Season Clock (Spring: Elven, Autumn: Dwarven, Winter: Human)"]
        Season --> Caravan["DfCaravanRecord (Wagon Capacity, Guards, Goods)"]
        Agreement["Trade Agreement (Quotas & 150%-200% Multipliers)"] --> Caravan
    end

    subgraph Friction ["Diplomatic Friction & Incident Tensors"]
        TreeHarvest["Felled Trees Count"] --> NatureFriction["Elven Nature Friction Delta"]
        WoodOffering["Offering Wooden Goods to Elves"] --> Insult["Grave Insult Trigger"]
        NatureFriction --> WarFriction{"Friction >= War Threshold?"}
        Insult --> WarFriction
        WarFriction -- Yes --> SiegeState["Declare Diplomatic Siege"]
    end

    Ethics --> Friction
    Caravan --> Agreement
```

---

## 2. The "Adopt, Adapt, or Reject" Gate

| DF Mechanic | Verdict | Chimera Engineering Implementation |
|---|---|---|
| **Canonical Racial Ethics** (Elven tree worship, Goblin slavery, Dwarven honor) | **ADOPT** | Mapped into continuous unmanaged struct `DfEntityEthicProfile` with normalized scalar dimensions $[-1.0..+1.0]$. |
| **Seasonal Caravan Visits** (Spring Elves, Autumn Mountainhome, Winter Humans) | **ADOPT** | Scheduled discrete calendar arrivals bringing specialized raw goods and wagons. |
| **Elven Wood Trade Taboo & Tree Quota Frictions** | **ADOPT** | Strict zero-tolerance for trading clear-cut wood crafts to Elven merchants; logging friction accumulates and triggers war sieges if quotas are breached. |
| **Trade Agreements & Value Multipliers** | **ADAPT** | Converted to continuous quota buffers with $1.0\times\text{--}2.5\times$ valuation scaling for requested commodities. |
| **Wagon Pathfinding Glitches & ASCII Meeting Spam** | **REJECT** | Eliminated. Replaced by direct unmanaged ledger transactions and deterministic capacity math. |

---

## 3. Cultural Ethics Vector Continuum

| Ethic Dimension | Dwarf Fortress Constant | Chimera Scalar ($[-1.0..+1.0]$) | Cultural Expression |
|---|---|---|---|
| **Nature Sanctity** | `[ETHIC:KILL_PLANT:ACCEPTABLE/APPALLING]` | Elves ($+1.0$), Dwarves ($-0.8$), Humans ($0.0$) | Elves enraged by logging; Dwarves clear-cut for forge fuel. |
| **Slavery** | `[ETHIC:SLAVERY:APPALLING/ACCEPTABLE]` | Dwarves ($-1.0$), Elves ($-1.0$), Goblins ($+1.0$) | Goblins capture and enslave; Dwarves reject forced servitude. |
| **Anthropophagy** | `[ETHIC:EAT_SAPIENT_OTHER:APPALLING/ACCEPTABLE]` | Dwarves ($-1.0$), Humans ($-1.0$), Elves ($+0.8$) | Elven ritual funerary consumption of honorable foes. |
| **Mercantile Honor** | `[ETHIC:TREASON/THEFT:PUNISH_CAPITAL]` | Dwarves ($+1.0$), Humans ($+0.5$), Goblins ($-0.9$) | Dwarves enforce binding debt contracts; Goblins raid. |

---

## 4. Caravan Economic Valuation & Diplomatic Friction Formulation

Trade value $V_{\text{trade}}$ for an exported commodity:

$$V_{\text{trade}} = V_{\text{base}} \cdot M_{\text{quality}} \cdot M_{\text{demand}} \cdot S_{\text{tariff}}$$

Where $M_{\text{demand}} \in [1.0..2.5]$ is derived from the active trade agreement quota.

Diplomatic friction accumulation $\Delta \Phi_{\text{diplomacy}}$:

$$\Delta \Phi = \max(0, N_{\text{trees\_felled}} - Q_{\text{allowed}}) \cdot K_{\text{nature\_sanctity}} + I_{\text{wood\_offered}}$$

When cumulative friction exceeds $\Phi_{\text{critical}} \ge 100.0$, diplomatic relations degrade from Peaceful to Open War.

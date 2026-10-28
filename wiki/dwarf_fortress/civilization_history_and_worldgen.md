# Civilization History & Worldgen Chronicle
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | History & Ledgers  
**Source Implementation:** [`src/Staging/DwarfFortress/History/`](../../src/Staging/DwarfFortress/History/)

---

## 1. World History as an Unmanaged Directed Graph

In Dwarf Fortress, world history is not static lore written by authors. It is a **deterministic, procedural event ledger** generated over centuries of simulated time before the player even embarks:

```mermaid
flowchart TD
    Civ["Civilization Entity (Races: Dwarves, Elves, Humans, Goblins)"] --> Sites["Site Holdings (Fortresses, Hillocks, Dark Pits, Vaults)"]
    Civ --> Wars["Wars & Armed Conflicts"]
    Wars --> Battles["Battles & Sieges (Historical Chronicle Entry)"]
    Civ --> Monarchs["Monarchs, Generals & Champions (Historical Figures)"]
    Monarchs --> Slayings["Megabeast Slayings"]
    Monarchs --> Artifacts["Named Legendary Artifacts Created"]

    Battles --> Ledger["Unmanaged Native Memory Chronicle (DfHistoricalLedger)"]
    Slayings --> Ledger
    Artifacts --> Ledger
```

---

## 2. High-Performance Zero-Allocation Ledger Architecture

A major challenge in porting Dwarf Fortress history generation to .NET is avoiding Garbage Collection (GC) pressure when creating hundreds of thousands of historical events.

Project Chimera solves this with a **pure Data-Oriented Design (DoD)**:
1. **Unmanaged Native Memory:** The ledger is allocated in unmanaged memory via `NativeMemory.AllocZeroed`, completely bypassing the .NET GC heap.
2. **Lock-Free Concurrency:** Parallel worldgen threads log events simultaneously using atomic operations:
   ```csharp
   int index = Interlocked.Increment(ref _count) - 1;
   _buffer[index] = new DfHistoricalChronicleEntry(...);
   ```
3. **Fixed-Size Unmanaged Strings:** Descriptions use [`DfFixedString64`](../../src/Staging/DwarfFortress/History/DfHistoricalChronicleTypes.cs), a 64-byte inline UTF-8 byte buffer. Zero managed strings are allocated during worldgen event logging!
4. **Zero-Allocation Queries:** Event spans are returned directly as `ReadOnlySpan<DfHistoricalChronicleEntry>`, enabling zero-allocation inspection and UI filtering.

---

## 3. Chronicle Event Taxonomy

The ledger tracks distinct macro-historical event types:

| Event Type | Numerical Code | Associated Entities | Historical Impact |
|---|---|---|---|
| `CivilizationFounded` | $1$ | EntityId, RaceCode | Establishes diplomatic faction and borders. |
| `SiteFounded` | $2$ | EntityId, SiteCoords | Establishes town, fortress, or dark pit. |
| `WarDeclared` | $3$ | AttackerCiv, DefenderCiv | Initiates hostile troop movements. |
| `BattleFought` | $4$ | AttackerCiv, DefenderCiv | Logs casualties, heroes, and retreat outcomes. |
| `ArtifactCreated` | $5$ | CreatorFigureId, MaterialCode | Creates indestructible named masterwork relic. |
| `MegabeastSlain` | $6$ | SlayerFigureId, BeastId | Eliminates ancient dragon, titan, or forgotten beast. |
| `MonarchCrowned` | $7$ | FigureId, CivId | Updates civilization governance and leadership. |
| `VeinDiscovered` | $8$ | SiteId, MaterialCode | Triggers gold/adamantine rushes and economic booms. |

---

## 4. Continuous Slider Scaling for World History

- `CivilizationDensitySliderId`: Governs initial number of emergent civilizations ($1$ to $50$).
- `HistoricalDepthSliderId`: Scales worldgen years from $5$ years (wild primordial age) to $1050$ years (age of legends / civilization decline).
- `ViolenceFactorSliderId`: Modulates aggression and frequency of diplomatic war declarations.

# Requirement Sheet: 07 — Settlements, Economy & Faith (`REQ_SETTLEMENTS`)

> **Domain:** `Chimera.Core.Macro.Settlements`, `Chimera.Core.Logistics`, `Chimera.Presentation.Godot`
> **Governing Laws:** Tenet IV (Voxel Primacy — zero BoxMesh buildings), Tenet VI (Paired-Relay DoD)

---

## Checklist

- [x] **[REQ-SET-01] Real Voxel Settlements (Human, Elven, Dwarven):** `ElvenSettlementEngine` and `HumanCastleSettlementEngine` construct real `VoxelWorld` settlements (`MaterialId` voxels, zero primitive mesh mockups).
- [x] **[REQ-SET-02] Commander Blueprint Mode (`[V]` Key) & Builder Crew:** Blueprint placement, hauling, and construction are wired through `ColonistLogisticsEngine` and `MainWorld` in `TEST SEED 3249654f4f44954`.
- [x] **[REQ-SET-03] Belief-Powered Faith Reservoir:** `FaithPowerReservoir` / `IdeoligionDogmaAndRituals` accumulates continuous devotion, prayer, and sacrifice power deterministically.
- [x] **[REQ-SET-04] Runtime Settlement & Economy Tests:** Settlement generation, logistics, and faith tests pass in `src/Chimera.Tests/`.

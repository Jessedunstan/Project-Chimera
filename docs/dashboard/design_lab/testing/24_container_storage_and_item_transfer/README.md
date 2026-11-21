# Scenario 24: Bi-directional Item Transfer & Inventory Chest Voxel Containers Proving Ground

## 1. Overview & Mechanical Invariants
- **Domain:** In-World Voxel Storage Containers (`SimItemContainer`), Colony Supply Chests, and Bi-directional Tactile Inventory Transfer (`ContainerStorageMenu`).
- **Law I (Model-View Invariants):** Pure C# `Chimera.Core` simulation (`System.Numerics` only, 0-byte steady-state GC alloc, discrete 60Hz ticks, 100% deterministic).
- **Law IV (Voxel Primacy):** Oak storage chest anchored as authentic `MaterialId.WoodOak` discrete voxel in `VoxelWorld` at southwestern shelter interior `(originX + 1, originY + 1, originZ + 3)`. Zero fake primitive `BoxMesh` mockups.
- **Law IX (Embodied Agency & Tactile Transfer):** Physical inventory transfer with capacity checks (18 slots, 200kg mass limit), item archetypes, quality tints, and mass tracking. Real-time right-click in-world raycast targeting.

## 2. In-Engine Coordinates (Canonical Seed)
- **World Seed:** `1337UL` (Surface Colony Shelter)
- **Container Anchor Location:** `(ox + 1, oy + 1, oz + 3)`
- **Interaction Raycast:** Right-Click within 3.5m range toggles modal `ContainerStorageMenu` with mouse look pause.

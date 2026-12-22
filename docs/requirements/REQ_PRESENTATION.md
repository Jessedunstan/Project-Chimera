# Requirement Sheet: 08 — Presentation, Shaders, Audio & Controls (`REQ_PRESENTATION`)

> **Domain:** `Chimera.Presentation.Godot`
> **Governing Laws:** Tenet I (Snapshot Boundary), Law IV (CW Winding & `cull_back`), Law VIII (Immutable Controls), Law XII (Seed Sovereignty)

---

## Checklist

- [x] **[REQ-PRES-01] Lock-Free Snapshot Boundary:** `Chimera.Presentation.Godot` consumes simulation state exclusively through `DoubleBufferedSnapshot<T>` without mutating `Chimera.Core` directly from render frames.
- [x] **[REQ-PRES-02] Voxel Optical Integrity (`cull_back` & CW Winding):** Solid terrain shaders enforce `cull_back`, `depth_draw_opaque`, Godot CW front-face winding, and `VoxelSliceCapRenderer` solid cut caps.
- [x] **[REQ-PRES-03] Immutable Controls & Camera Modes:** WASD, Space, Shift, Ctrl, LMB, RMB, 1–9, `[V]`/`[F5]` (Hero↔Commander), `[P]` (Pause), and `[T]`/`[/]` (Command Chat) remain intact.
- [x] **[REQ-PRES-04] Godot Audio Playback from Core Acoustic Physics:** Sound and audio playback live in `Chimera.Presentation.Godot` driven by Core acoustic/event snapshots (never inside `Chimera.Core`).
- [x] **[REQ-PRES-05] Single Test Seed Sovereignty (`3249654f4f44954`):** All features verify inside `TEST SEED 3249654f4f44954` with zero Design Lab remnants.
- [x] **[REQ-PRES-06] Non-Interrupting Hero 3rd-Person SimBot Observer Follow:** Allow following the active SimBot in Hero 3rd-person camera mode on load/command without interrupting or overriding autonomous bot control (`7d53368b:106`).

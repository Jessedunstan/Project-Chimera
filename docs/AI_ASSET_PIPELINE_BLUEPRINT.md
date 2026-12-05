# Project Chimera - AI Asset & Character Pipeline Blueprint

> **Question answered:** "Should I use things like Hunyuan3D for all my assets and characters, or is there a better / cheaper way?"
> **Author:** `3 - SKILL UP & WATCHDOG` | **Evidence tags:** `[MEASURED]` checked on this machine/page this turn | `[VENDOR]` figure from a vendor repo or third-party summary - verify on the model card before spending money | `[LAW]` from `AGENTS.md` | `[INFER]` my reasoning, not a fact.

---

## 1. Verdict (short)

**No - not for all assets, and never as a direct in-game import.** Use image-to-3D generators as a *shape/concept source* that feeds the voxel pipeline, for hero props and creature silhouettes only. Terrain, tiles, materials and most items stay procedural / Blockbench.

| # | Reason | Tag |
|---|---|---|
| 1 | Law IV/X require structures and items to be real micro-voxels with a `MaterialId` and hue-shifted ramps. Hunyuan3D 2.1 exports `.glb/.obj/.ply` triangle meshes with PBR texture maps. Dropping those in is the "mesh mockup" category the laws ban. A **mesh -> micro-voxel** conversion step is mandatory. | `[LAW]` `[VENDOR]` |
| 2 | Law XI (DF TEST): creatures need authentic anatomy and tissue layers. A generated skin shell has no skeleton, muscle, fat or nerve layers, so it cannot be a character on its own - only a silhouette reference over an anatomy scaffold. | `[LAW]` |
| 3 | Your GPU is an **RTX 3060 Ti, 8 GB VRAM** with 31 GB RAM. Hunyuan3D 2.1: shape ~10 GB, shape + PBR paint ~29 GB. 2mini shape-only is quoted at 6-8 GB (unverified). So the full pipeline does **not** run locally. | `[MEASURED]` `[VENDOR]` |
| 4 | Licence: Tencent Hunyuan Community License excludes the EU, UK and South Korea as territory. Stable Fast 3D is free only under ~1M USD annual revenue. TripoSR is MIT. Confirm the actual licence text before shipping and keep a copy in the repo. | `[VENDOR]` |

Run `scripts/check_ai_stack.ps1` before recommending or downloading any model - it prints the real fit table for this machine (`FITS / TIGHT / NO`).

## 2. Cheapest-first ranking

1. **$0 - existing pipeline:** procedural C# generation + Blockbench (`blockbench` is in `C:\Users\para-\chimera_tools\`; dozens of `.bbmodel` assets already exist in the repo) `[MEASURED]`.
2. **$0 - local shape-only generator that fits 8 GB:** TripoSR (MIT) or Stable Fast 3D (fits per `check_ai_stack.ps1`); Hunyuan3D-2mini is `TIGHT`. Shape + vertex colour is enough because step 4 below re-colours from your own palette anyway `[INFER]`.
3. **Rented 24 GB GPU hours for hero assets only.** The video `19bPFaUszM0` description says its MMORPG "ran on a cloud PC with 24GB VRAM" `[MEASURED]`. I have **no verified hourly price** - get a live quote before committing.
4. **Paid mesh APIs last** - ongoing cost plus licence terms; not evaluated here.

## 3. Voxel-first pipeline (what to build)

```text
concept image (any source)
  -> shape-only mesh (fits 8 GB)
  -> mesh -> micro-voxel grid (inside/outside test, catalog resolution)
  -> palette quantize onto registered MaterialId ramps (hue-shift, 3:1 contrast, Law X)
  -> Blockbench cleanup
  -> register SimItemArchetypeId + MicroVoxelItemCatalog entry (bidirectional parity test)
  -> verify in TEST SEED 3249654f4f44954, eye-verified via read_file (Law XII)
```

Characters: anatomy scaffold first (skeleton + tissue layers); the generated mesh is only a silhouette reference.

## 4. Work order for `2 - TEST SEED & R&D` (Watchdog cannot write `src/` - Lane Guard)

Module `src/Staging/MeshVoxelizer/` (pure C#, zero Godot, 60 Hz-friendly, 0-byte steady state in the voxel loop). Acceptance tests (all must be real runtime tests, not source scans):
- Watertight sphere/cube/torus meshes voxelize to volumes within a stated tolerance of the analytic volume; result is deterministic for a fixed input.
- Every output voxel colour maps to a registered `MaterialId` (zero unregistered colours).
- A non-watertight input is rejected with a clear error, not silently filled.
- Output round-trips into `MicroVoxelItemCatalog` format and passes the existing Core <-> catalog parity test.

## 5. What the video actually shows (`VI8JvxE0hfk`, read through the on-page transcript panel)

Source: host-verified browser session on youtube.com (transcript panel, spot-checked screenshot at 30:46 showing `3 GAMES: $558 VS $37` and the description line "my setup cost $522 more"). Captions auto-render Hunyuan as "Honeyn 3D".

- `[MEASURED]` **Cheap stack (Max):** Gemini 4 Neon for code, **Tencent Hunyuan3D** for 3D assets ("to generate the assets for free", 0:26), Blender to convert flat assets to 3D, Mixamo for animation, Nano Banana for images. **Paid stack (Stefan):** Claude Fable 5.2, Higgsfield MCP, Tripo (P2), Meshy, plus image/video models.
- `[MEASURED]` **Cost:** Round 3 `$202` vs `$15`; all three games **`$558` vs `$37`** (about 15x; the title says 20x).
- `[MEASURED]` **Hunyuan3D results in the cheap run:** first Test 2 result "was terrible. The character itself lacked any movement"; assets not from Hunyuan "turned out to be 2D flat assets"; Test 3 output looked "very low resolution, extremely blank, and sort of soulless" until animation/iteration was added. Stefan's paid Tripo P2 character was also "a little bit awful" at first and needed iteration.
- `[MEASURED]` **Verdict given:** Fable is "world class polish"; Neon is an option if you want "a little bit of fun" for much less.
- **NOT SEEN in the video:** VRAM needs / local vs hosted, licensing, retopology details, audio tool names, per-tool cost breakdown.

**What this means for Chimera `[INFER]`:** the video's cheap path produced usable *prototype* assets only after Blender conversion, Mixamo animation and iteration - i.e. generators do not remove the cleanup step, they move it. Chimera's cleanup step is voxelization + palette + anatomy scaffold (sections 1-3), which is a better fit for your laws than their mesh-and-rig route.

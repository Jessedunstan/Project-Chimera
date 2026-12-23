---
name: chimera-gap-analysis
description: >-
  Autonomous Iterative Gap Analysis, Visual Synthesis & Refinement Engine for Project Chimera.
  Triggered whenever the user says "GAP ANALYSIS", "/gap-analysis", or requests iterative refinement.
  Operates as an autonomous multi-sprint relay (mirroring chimera-do-all) comparing visual/simulated implementations
  against reference specs/images, calculating deltas, and running automated refinement sprints until parity is achieved.
---

# Chimera Autonomous Gap Analysis & Iterative Refinement Engine ("GAP ANALYSIS")

When the user says **"GAP ANALYSIS"** or invokes `/gap-analysis`, Antigravity initiates an autonomous multi-sprint convergence loop. Rather than stopping after a single pass, it inspects the reference vision (e.g. 2D pixel art, DF mechanics, or PRD spec), audits the current visual or simulation state, measures the delta ("the gap"), and executes sequential refinement sprints until 100% convergence is achieved.

```mermaid
flowchart TD
    Trigger["User: 'GAP ANALYSIS' / '/gap-analysis'"] --> Ingest["1. Reference Vision Ingestion\n(2D Pixel Art / PRD Spec / DF Mechanics)"]
    Ingest --> Inspect["2. Headless Proof Render & State Inspection\n(TESTS/proofs/<feature>/ on TEST SEED 3249654f4f44954)"]
    Inspect --> Measure["3. Gap Delta Calculation\n(Orientation, Scale, Mesh Alignment, Shading, Mechanics)"]
    Measure --> Decision{"Delta == 0% Parity?"}
    Decision -- No --> Sprint["4. Formulate & Execute Scoped Refinement Sprint\n(Adjust Geometry, Winding, Splat Coordinates, Materials)"]
    Sprint --> Rebuild["5. Rebuild & Re-Harvest Headless Proof Capture"]
    Rebuild --> Measure
    Decision -- Yes --> Log["6. Log Final Verified Dossier to docs/GAP_ANALYSIS_LATEST.md\n& Update docs/dashboard/test_grounds.html"]
```

---

## The GAP ANALYSIS Operational Protocol

1. **Reference Vision Ingestion:**
   - Ingest the authoritative source: hand-crafted 32x32 pixel art (`PixelArtToolIconGenerator`), PRD specifications (`docs/PRD_MASTER.md`), or Dwarf Fortress / RimWorld reference tables.

2. **Current State Audit & Mandatory Visual Gate Start Trigger (Law XII):**
   - For **all visual tasks** (including `/gap-analysis`, `/goal`, and `/do-all` visual sprints), **start the Visual Gate process immediately at task onset** before editing presentation/shader code:
     1. Execute Godot headless `--capture-proof-and-exit` on the target scenario in `TEST SEED 3249654f4f44954` to capture a baseline screenshot in `TESTS/proofs/<feature>/`.
     2. Inspect the output proof PNGs directly using `read_file` and explicitly state **(1) depicted pixels** and **(2) validation goal**.
     3. Run `scripts/patrol_moondream_vision_critic.ps1` (fail-closed against `VISION_CRITIC_RUBRIC.json`) on both baseline and post-fix captures.

3. **Visual & Architectural Gap Identification:**
   - Quantify differences in:
     - **Spatial Alignment & Orientation:** e.g., 45° diagonal icon projection vs vertical 3D weapon haft.
     - **Scale & Density:** Micro-step resolution ($4.2\text{mm}$) vs default voxel size ($12.5\text{mm}$).
     - **Optical Radiance:** Covariance ellipsoid scales, spherical harmonics albedo, specular sheen.
     - **Solid Mass Integrity:** Face culling (`CullMode = Disabled` vs `Back`), winding order.

4. **Iterative Refinement Sprints (Autonomous Relay):**
   - Apply targeted code transformations to close the identified gap.
   - Rebuild cleanly via `dotnet build Chimera.sln` and verify inside the real **TEST SEED (`3249654f4f44954`)** world.
   - Re-run automated screenshot captures into `TESTS/proofs/<feature>/` and inspect results directly with `read_file`.
   - Continue autonomously across sprints (capped at 3 refinement sprints per global anti-infinity rule) until visual and functional parity is complete.

5. **Permanent Artifact Archival:**
   - Record final findings, metrics, and before/after comparisons into `docs/GAP_ANALYSIS_LATEST.md`.
   - Update `docs/dashboard/test_grounds.html` and `wiki/presentation/presentation_coverage_matrix.md` as needed.

---

## Identity Resolution Rule
- Specialized sprint chats must strictly declare their canonical identity from `docs/CHAT_ROSTER.md` (legacy `LAB: *` identities are permanently retired per Incident #067).
- Only the root mainline chat pinned as `1 - COMMANDER` possesses Commander status.

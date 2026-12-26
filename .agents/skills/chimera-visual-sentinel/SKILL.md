---
name: chimera-visual-sentinel
description: >-
  Visual Framebuffer, Shader Cull & Optical Integrity Auditor for Project Chimera. Enforces solid voxel
  backface culling (cull_back), depth_draw_opaque, strict Godot clockwise (CW) front-facing polygon winding, and hero-mode
  camera slice isolation. Provides standards for headless SubViewport framebuffer captures, optical integrity
  checks, and multimodal AI verification of uploaded screenshots to prevent see-through terrain, missing top
  surfaces, and inside-out voxel defects.
---

# Visual Framebuffer, Shader Cull & Optical Integrity Auditor (`chimera-visual-sentinel`)

The **Visual Sentinel** is the automated optical integrity and shader rasterization gatekeeper for **Project Chimera**.

Mined directly from **Incident #014** (*See-Through Voxel Terrain, Missing Top Faces, Inverted Interior Rendering & Cull Mode Blind Spot*), this skill bridges the dangerous cognitive chasm between **abstract C# unit tests** (which only verify arrays of numbers in memory) and **actual screen rasterization** (what the human player sees).

```mermaid
flowchart TD
    ShaderChange[Shader or Camera Modification] --> Linter[1. Shader Linter Gate: cull_back & depth_draw_opaque]
    Linter --> MesherWind[2. Mesher Winding Gate: Godot Front Winding Dot < 0]
    MesherWind --> SliceIsolate[3. Slice Isolation Gate: Hero Mode Slice = +256.0m]
    SliceIsolate --> HeadlessBoot[4. Headless Godot Boot & Compilation Check]
    HeadlessBoot --> MultiModalAudit[5. Multimodal Screenshot & Framebuffer Optical Audit]
    MultiModalAudit --> Approved[6. Verified Optical Integrity Release]
```

---

## 1. The 4 Non-Negotiable Optical & Shader Invariants

| Invariant | Specification | Programmatic Enforcement Mechanism |
|---|---|---|
| **Solid Voxel Backface Culling** | Solid terrain shaders (`voxel_terrain.gdshader`) MUST specify `render_mode cull_back`. `cull_disabled` is strictly prohibited on solid geometry. | Verified by `ContractsAndArchitectureTests.VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque`. |
| **Opaque Depth Prepass & Write** | Shaders must declare `depth_draw_opaque` to guarantee complete occlusion culling and prevent Z-buffer punch-through. | Verified by `ContractsAndArchitectureTests.VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque`. |
| **Strict Godot Front-Facing Winding** | Triangle vertices `(v0, v1, v2)` must match Godot's native ArrayMesh front-facing clockwise winding convention (empirically confirmed against Godot BoxMesh: $(\vec{v}_1 - \vec{v}_0) \times (\vec{v}_2 - \vec{v}_0) \cdot \vec{n}_{\text{assigned}} < 0$). This guarantees hardware `cull_back` renders exterior faces and discards interior backfaces. | Verified by `VoxelEngineTests.GreedyMesher_AllFaces_HaveConsistentGodotClockwiseFrontFacingWinding`. |
| **Hero-Mode Z-Slice Isolation** | GPU Z-level slicing (`u_slice_y`) applies EXCLUSIVELY to tactical `CommanderOrbit` mode. In `HeroFirstPerson` and `HeroThirdPerson`, `u_slice_y` is locked to $+256.0\text{m}$. | Enforced in `MainWorld._Process()` and tested in `ContractsAndArchitectureTests`. |

---

## 2. Standards for Godot Spatial Shader Render Modes

### The `cull_disabled` Anti-Pattern on Hollow Meshes
In boundary-surface voxel meshing (such as greedy meshing), chunks are hollow shells; triangles exist only at the boundary between solid and air.
- If `cull_disabled` is configured on solid geometry, hardware rasterization draws backfaces of distant blocks directly through open air or cutaway gaps.
- When the camera looks down onto a clipped hill or open shaft, the viewer sees the *interior bottom and back faces* of the voxels below, producing an inverted "inside-out" hollow room effect.
- **Rule:** Opaque solid geometry shaders MUST ALWAYS use:
  ```glsl
  shader_type spatial;
  render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
  ```
- **Rule:** Inward normal flipping hacks (e.g. `NORMAL = FRONT_FACING ? view_normal : -view_normal;`) are prohibited on solid geometry. Use direct outward view normals:
  ```glsl
  vec3 view_normal = (VIEW_MATRIX * vec4(normalize(v_normal), 0.0)).xyz;
  NORMAL = view_normal;
  ```

---

## 3. Headless SubViewport Framebuffer Snapshot & Optical Verification

To eliminate the verification blind spot where `dotnet test` passes but the game renders transparent or broken geometry:

### Headless Optical Capture Protocol
1. **Instantiate Offscreen SubViewport:**
   - Configure a headless `SubViewport` with 3D world sharing (`own_world_3d = false`).
   - Resolution: Fixed $512 \times 512$ or $1280 \times 720$.
   - Update Mode: `SubViewport.UpdateMode.Once` or `UpdateMode.Always`.
2. **Setup Test Camera Position:**
   - Place `Camera3D` at $(0, 20, 0)$ looking downward at terrain ($Pitch = -45^\circ$ or $-90^\circ$).
   - Point at a solid test platform (e.g. $16 \times 16$ flat granite slab at elevation $Y = 10$).
3. **Advance Frame Timing:**
   - In headless runs, wait minimum 2 frames (`RenderingServer.FramePostDraw`) for GPU pipeline upload and rasterization buffer presentation.
4. **Inspect Framebuffer Pixels:**
   - Extract raw `Image` via `viewport.GetTexture().GetImage()`.
   - Sample center pixels:
     - **Optical Pass Criteria:** Pixel color matches terrain albedo (e.g. granite gray `RGB(0.5, 0.5, 0.5)`), alpha is $1.0$, and depth buffer confirms solid distance.
     - **Optical Fail Criteria:** Pixel color matches background clear color / sky color `RGB(0.2, 0.3, 0.4)` where solid terrain was expected, indicating see-through holes, missing top quads, or discarded fragments.

---

## 4. Multimodal AI Screenshot Verification Procedures

Whenever a user attaches screenshots or the automated test runner captures a frame, agents must execute this 4-step optical audit before declaring visual tasks complete:

### Step 1: Surface Opacity & Top Face Inspection
- Scan horizontal surfaces (hillsides, ceilings, cavern floors).
- **Red Flag:** Can you see cavern interiors, water, or subterranean voids *through* what should be an opaque solid grass or rock surface?
- **Root Cause Check:** Missing top quads in mesher or `u_slice_y` slicing terrain in hero mode.

### Step 2: Interior Polygon & Inverted Geometry Inspection
- Inspect visible block faces for concave / hollow appearances.
- **Red Flag:** Do blocks appear "sunken" or illuminated from behind? Are you seeing backfaces instead of frontfaces?
- **Root Cause Check:** `cull_disabled` in shader or inverted vertex winding in mesher.

### Step 3: Floating Boundary & Quad Seam Inspection
- Inspect chunk borders (every 16 blocks horizontally and vertically).
- **Red Flag:** Are there floating, stair-stepped, single-voxel vertical quads standing isolated in open air?
- **Root Cause Check:** Mesher neighbor chunk evaluation leaking foreign faces (`q < 0` or `q >= dimD - 1`).

### Step 4: Cross-Pillar Validation
- Compare visual evidence with underlying Core simulation state:
  - If the player is in `HeroFirstPerson`, the camera MUST NOT show any sliced geometry.
  - If the player is holding a pickaxe, right-click preview cursor MUST render cyan over valid terrain, amber over bare rock when planting crops, and crimson when obstructed.

---

## 5. Single-Test-Seed Visual Verification & Screenshot Documentation Standard

Mined from **Incident #017 & Incident #067**:
1. **Absolute Path Resolution:** Screenshot captures in Godot must never use relative paths (which fail silently under `--path`). Always resolve into `TESTS/proofs/` via `ProjectSettings.GlobalizePath("res://../../TESTS/proofs/<feature>/screenshot_<feature>.png")`.
2. **Real-World TEST SEED Grounding:** All visual verification runs inside the authentic **TEST SEED (`3249654f4f44954`)** world (`MainWorld*.cs` / `docs/MAINWORLD_FILE_MAP.md` via `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat`) with 100% production shader, lighting, tonemapping, and material fidelity — never isolated lab scenes.
3. **Open-Top Sunken Test Arenas (`7d53368b` Step 590):** Test/bestiary arenas in `TEST SEED 3249654f4f44954` MUST be sunken/open-top with top-rim spawns showing natural TEST SEED terrain and horizon—never build above-ground roof-sealed boxes that occlude the world and look like fake Design Labs.
4. **Multimodal Eye-Verification:** Every proof capture must be directly inspected via `read_file` for clarity, chunk seam integrity, solid backface culling, and absence of optical defects.

---

## 6. Verification Checklist

- [ ] `voxel_terrain.gdshader` uses `cull_back` and `depth_draw_opaque`.
- [ ] `VoxelEngineTests.cs` includes winding order cross-product assertion.
- [ ] `ContractsAndArchitectureTests.cs` includes shader linter and Incident #067 eradication assertions.
- [ ] `MainWorld*.cs` resets `u_slice_y = 256.0f` on hero mode transitions.
- [ ] Proof screenshots are saved under `TESTS/proofs/<feature>/` (zero banned `design_lab/testing/` writes).
- [ ] `scripts/audit_tactile_and_transcript_skills.ps1` verifies `chimera-visual-sentinel`.

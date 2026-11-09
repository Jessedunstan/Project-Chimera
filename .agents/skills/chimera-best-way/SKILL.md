---
name: chimera-best-way
description: >-
  The "Best Way" Industry-Standard Research & Synthesis Engine for Project Chimera. Triggered whenever the user says "BEST WAY", "how other games do it", or requests optimal architecture. Mandates: (1) live web search of AAA/indie state-of-the-art implementations, (2) 5-seat Panel of Experts deliberation, (3) cross-referencing repository research, PRDs, and past chat transcripts, and (4) delivering a synthesized, benchmarked, evidence-backed implementation with zero guesswork.
---

# Project Chimera — "Best Way" Research & Synthesis Engine (`chimera-best-way`)

## 1. Origin & Mandate
Established in Prompt 16 as an unbreakable user mandate:
> *"when i say BEST WAY i want you to always search with a pannel of experts online and through your own research and chats . make this a skill that i can use whenever saying best way."*

Whenever the user uses the words **"BEST WAY"**, the agent must never guess, improvise, or use half-measures. It must rigorously research how benchmark games (Minecraft Java, Dwarf Fortress, RimWorld, Rain World, Valheim, Unreal Engine, Source Engine) solve the problem, convene the Panel of Experts, cross-reference past project chats and PRDs, and implement the optimal solution.

---

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Whenever the user explicitly asks for the "best way", asks "how other games do it", or tasks the assistant with resolving architectural disputes, kinematics, spawning, camera feel, or UI sleekness.
- **Trigger Keywords:** `"best way"`, `"how other games do it"`, `"industry standard"`, `"best practice"`, `"panel of experts online"`, `"state of the art"`.

---

## 3. The 4-Phase "Best Way" Execution Protocol

Every time "BEST WAY" is invoked, execute these four mandatory phases:

```
[Phase 1: Web Search & Industry Recon] ➔ [Phase 2: Transcript & Codebase Cross-Ref] ➔ [Phase 3: Panel of Experts Deliberation] ➔ [Phase 4: Synthesis & Clean Implementation]
```

### Phase 1: Web Search & Industry Recon
1. Call `search_web` to retrieve documented design patterns, post-mortems, GDC talks, and technical papers on how reference games solve the exact issue (e.g., KCC swept-capsule collision, deterministic heightmap spawning, sleek dashboard UX).
2. Extract concrete formulas, constant values, and architectural invariants used by production titles.

### Phase 2: Transcript & Codebase Cross-Referencing
1. Search historical conversation transcripts (`.system_generated/logs/transcript.jsonl`) and `docs/PREEMPTIVE_FORESIGHT_LEDGER.md` for related user feedback, past bugs, or prior experiments.
2. Verify existing contracts in `Chimera.Core` and `Chimera.Presentation.Godot` to guarantee zero invariant violations (Law I: Model-View isolation, 60Hz deterministic ticks, 0-byte steady-state GC).

### Phase 3: Panel of Experts Deliberation (5 Seats)
Convene the dedicated specialist council to evaluate the problem from all angles:
1. **Simulation & Mechanics Lead:** Invariant preservation, discrete ticks, unmanaged structs.
2. **Kinematics & Physics Specialist:** Collision handling, swept AABB/capsule sliding, jump curve, velocity damping.
3. **Graphics & Spatial Profiler:** Viewport culling, open sky line-of-sight, lighting and camera frustum.
4. **UX & Ergonomics Lead:** Sleekness, zero visual clutter, no duplicated options, clean responsive controls.
5. **QA & Robustness Auditor:** Edge cases, void falls, zero-NaN safety, green xUnit tests.

### Phase 4: Definitive Synthesis & Clean Implementation
1. Deliver the unified "Best Way" specification directly in the chat response.
2. Implement the solution in code with zero placeholders or duplicate UI elements.
3. Verify with `dotnet test Chimera.sln` and headless Godot validation.

---

## 4. Canonical "Best Way" Reference Patterns

### Pattern A: Voxel Player Spawn & Sky Line of Sight
- **Deterministic Surface Heightmap Sampling:** Calculate `spawnY = VoxelWorld.GetSurfaceElevation(spawnX, spawnZ) + 2.0f`. Never rely on unmeshed raycasts or spawn inside cavern shadows without open sky clearance.
- **Topmost Sky Vector Clearance:** Ensure no solid blocks exist in the vertical column from `spawnY` to `worldMaxY` ($y \in [spawnY .. 256]$).
- **Kinematic Stepping at 60Hz:** Connect `CameraController.GetHeroInputIntent()` directly to `AabbVoxelCollider.Step` in `_PhysicsProcess` at 60Hz so the player can walk, jump, and sprint with zero latency.

### Pattern B: Sleek UX & Zero Clutter
- **Rule of Single Canonical Action:** Every user action (e.g., launching a scenario, downloading logs) must have exactly ONE prominent, beautifully styled control. Never duplicate launch buttons or instructions on the same page.
- **Progressive Disclosure:** Advanced debug telemetry and secondary command-line snippets must remain collapsed or contextual (toasts/tooltips), keeping the primary viewport uncluttered and high-end.

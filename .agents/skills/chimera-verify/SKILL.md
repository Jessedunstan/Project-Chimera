---
name: chimera-verify
description: >-
  Project Chimera verification, 2-3 seat Read-Only Tribunal, frame-budget,
  chaos-fuzzing, and visual eye-verification pack.
---

# Chimera Verify — Tribunal & Invariant Gate Pack

Use this pack for auditing, testing, benchmarking, or visually verifying Project Chimera sprints.

## 1. Capped 2–3 Seat Read-Only Tribunal (`EnableWriteTools: false`)
1. **BS Prosecutor (`flash_lite`):** Checks for stubs, hardcoded bypasses, isolated-test theater, and Law I–XII violations.
2. **Prerequisite & Gap-Blocker (`flash_lite`):** Runs recursive prerequisite gap-analysis (`R0 -> R1 -> R2...`) and verifies downstream tasks in `docs/PROJECT_GOALS_AND_TODO.md` are properly gated.
3. **Domain / Visual Seat (`flash`, optional):** Verifies `<16.66ms` total / `<2.0ms` per sub-sim / 0B GC, mutual swept `AabbVoxelCollider.Step` ($g \ge 9.81\text{ m/s}^2$), and `read_file` eye-verification inside TEST SEED `3249654f4f44954`.

## 2. Automated Gates
- `powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1`
- `powershell -ExecutionPolicy Bypass -File scripts/audit_full_job_bs_gate.ps1`
- `powershell -ExecutionPolicy Bypass -File scripts/audit_hardcoding_and_randomness.ps1`
- `powershell -ExecutionPolicy Bypass -File scripts/audit_tactile_and_transcript_skills.ps1`
- `powershell -ExecutionPolicy Bypass -File scripts/audit_harness_integrity.ps1`
- **Brain / Hands Conjecture Gate:** Grade against explicit pre-edit falsifiable assertions (`expected >= N tests`, `0B GC`, `TEST SEED 3249654f4f44954` check) rather than exit-code `0` alone.
- **Test Separation (Invariant VI):** Never let the worker that wrote a feature author or run its own acceptance canary.

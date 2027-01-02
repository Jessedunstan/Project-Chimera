# Unified Modular Vision Critique & Image-Gen Protocol

> **Rule:** Every vision critique in Project Chimera—whether from Glitch Patrol Bots, `--capture-*` proof runs, Hub uploads, or local image-generator outputs—MUST execute through `scripts/vision_critic_core.py` using `docs/VISION_CRITIC_MODULES.json` and `docs/VISION_CRITIC_RUBRIC.json`.

## 1. Modular Pipeline (Toggle, Train, or Run Individually)
1. **`optical_pregate` (0 LLM tokens):** Deterministic pixel check (blank frame, solid color, extreme cyan-disc cluster density). Runs first in <50 ms.
2. **`fast_triage` (`qwen2.5vl:3b` / `moondream:latest`):** Fast literal description; skips deep VLM if clearly clean when running in triage mode, or escalates uncertain/flagged frames.
3. **`deep_critic` (`qwen3-vl:4b`):** Loads `docs/VISION_CRITIC_RUBRIC.json` (`hardRejectCriteria` + latest `FAIL` real glitches + latest `PASS` false-positive counter-examples) and outputs structured defect classification.
4. **`image_gen_critic` (`qwen3-vl:4b`):** Evaluates local image-generator outputs against the same shared rubric and emits concrete prompt/negative-prompt adjustments.
5. **`commander_dispatch` (Script):** Packages confirmed glitches into `.agents/inbox/vision_glitches_for_commander.md` (with `5 pics / 30 min` patrol rate-limit enforcement).

## 2. Bidirectional Calibration Law
- **Missed Glitch (`FAIL`):** Appends a `REAL ARTIFACT` example to `docs/VISION_CRITIC_RUBRIC.json` so future runs flag it.
- **False Alarm (`PASS`):** Appends a `FALSE POSITIVE COUNTER-EXAMPLE` so future runs adjust in the opposite direction and stop over-flagging clean scenes.

#!/usr/bin/env python3
"""Modular Unified Vision Critique, Image-Gen Critic & Patrol Rate-Limiter for Project Chimera."""

import argparse
import base64
import json
import os
import sys
import time
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MODULES_PATH = ROOT / "docs" / "VISION_CRITIC_MODULES.json"
RUBRIC_PATH = ROOT / "docs" / "VISION_CRITIC_RUBRIC.json"
PATROL_PENDING = ROOT / "TESTS" / "proofs" / "glitch_patrol" / "pending"
PATROL_CONFIRMED = ROOT / "TESTS" / "proofs" / "glitch_patrol" / "confirmed"
COMMANDER_INBOX = ROOT / ".agents" / "inbox" / "vision_glitches_for_commander.md"
OLLAMA_URL = "http://127.0.0.1:11434/api/generate"


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def optical_pregate(image_path: Path) -> dict:
    """0-token deterministic pixel pre-check using Pillow if available, else file-size/header check."""
    size_bytes = image_path.stat().st_size
    if size_bytes < 2048:
        return {"pass": False, "reason": f"Image too small ({size_bytes} bytes), likely blank/corrupt.", "metrics": {"sizeBytes": size_bytes}}
    try:
        from PIL import Image
        with Image.open(image_path) as im:
            rgb = im.convert("RGB")
            w, h = rgb.size
            small = rgb.resize((96, 54))
            pixels = list(small.getdata())
            n = len(pixels)
            mean_r = sum(p[0] for p in pixels) / n
            mean_g = sum(p[1] for p in pixels) / n
            mean_b = sum(p[2] for p in pixels) / n
            var = sum((p[0] - mean_r) ** 2 + (p[1] - mean_g) ** 2 + (p[2] - mean_b) ** 2 for p in pixels) / n
            cyan_bright = sum(1 for r, g, b in pixels if b > 170 and g > 140 and r < 110) / n
            flags = []
            if var < 25.0:
                flags.append(f"nearly_solid_framebuffer(var={var:.1f})")
            if cyan_bright > 0.42:
                flags.append(f"high_cyan_saturation_cluster({cyan_bright*100:.1f}%)")
            return {
                "pass": var >= 25.0,
                "reason": ", ".join(flags) if flags else "Optical pre-gate clean",
                "metrics": {"width": w, "height": h, "variance": round(var, 2), "cyanRatio": round(cyan_bright, 3)},
            }
    except Exception as ex:
        return {"pass": True, "reason": f"PIL unavailable/skipped ({ex})", "metrics": {"sizeBytes": size_bytes}}


def build_prompt(rubric: dict, mode: str, context: str) -> str:
    criteria = "\n".join(f"- {c}" for c in rubric.get("hardRejectCriteria", []))
    examples = rubric.get("trainingExamples", [])
    fails = [e for e in examples if e.get("expectedVerdict") == "FAIL"][-6:]
    passes = [e for e in examples if e.get("expectedVerdict") == "PASS"][-6:]
    fail_str = "\n".join(f"  * [REAL ARTIFACT / FAIL] {e['id']}: {e['lesson']}" for e in fails)
    pass_str = "\n".join(f"  * [CLEAN / COUNTER-EXAMPLE / PASS] {e['id']}: {e['lesson']}" for e in passes)

    if mode == "image_gen_critic":
        return (
            "You are the Chimera Image-Generator Quality Critic. Inspect this generated image for visual artifacts, "
            "anatomy/geometry distortion, flat plastic shading, or seam breaks.\n"
            f"HARD REJECT CRITERIA:\n{criteria}\n"
            f"LEARNED FAILURES:\n{fail_str}\n"
            f"LEARNED CLEAN EXAMPLES:\n{pass_str}\n"
            f"Context: {context}\n"
            "Output 2 factual sentences, 1 concrete prompt/negative-prompt improvement, and end with 'VERDICT: PASS' or 'VERDICT: FAIL - <reason>'."
        )
    return (
        f"{rubric.get('systemPrompt', '')}\n\n"
        f"HARD REJECT CRITERIA:\n{criteria}\n\n"
        f"LEARNED REAL-ARTIFACT EXAMPLES (flag as VERDICT: FAIL):\n{fail_str}\n\n"
        f"LEARNED CLEAN / FALSE-POSITIVE COUNTER-EXAMPLES (do NOT false-alarm; return VERDICT: PASS):\n{pass_str}\n\n"
        f"Context: {context}\n"
        "Respond in 2 factual sentences, then end with 'VERDICT: PASS' or 'VERDICT: FAIL - <defect class and reason>'."
    )


def call_ollama_vlm(model: str, prompt: str, image_path: Path, timeout: int = 90) -> dict:
    b64 = base64.b64encode(image_path.read_bytes()).decode("ascii")
    payload = json.dumps({"model": model, "prompt": prompt, "images": [b64], "stream": False}).encode("utf-8")
    req = urllib.request.Request(OLLAMA_URL, data=payload, headers={"Content-Type": "application/json"}, method="POST")
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        data = json.loads(resp.read().decode("utf-8"))
    raw = str(data.get("response", "")).strip()
    is_fail = ("VERDICT: FAIL" in raw) or ("VERDICT: PASS" not in raw)
    return {"model": model, "verdict": "ARTIFACT" if is_fail else "CLEAN", "rawResponse": raw}


def enforce_rate_limit(max_per_window: int = 5, window_minutes: int = 30) -> dict:
    """Enforce max 5 captures per 30 minutes in TESTS/proofs/glitch_patrol/pending/ (anti-gaming cap)."""
    if not PATROL_PENDING.exists():
        return {"kept": 0, "pruned": 0}
    cutoff = time.time() - (window_minutes * 60)
    imgs = sorted(
        [p for p in PATROL_PENDING.iterdir() if p.suffix.lower() in {".png", ".jpg", ".jpeg"}],
        key=lambda p: p.stat().st_mtime,
        reverse=True,
    )
    recent = [p for p in imgs if p.stat().st_mtime >= cutoff]
    pruned = 0
    for extra in recent[max_per_window:]:
        meta = extra.with_suffix(".json")
        extra.unlink(missing_ok=True)
        meta.unlink(missing_ok=True)
        pruned += 1
    return {"keptRecent": min(len(recent), max_per_window), "prunedOverflow": pruned}


def dispatch_commander_inbox() -> dict:
    """Package confirmed glitches into .agents/inbox/vision_glitches_for_commander.md."""
    if not PATROL_CONFIRMED.exists():
        return {"dispatched": 0}
    imgs = sorted(
        [p for p in PATROL_CONFIRMED.iterdir() if p.suffix.lower() in {".png", ".jpg", ".jpeg"}],
        key=lambda p: p.stat().st_mtime,
        reverse=True,
    )[:15]
    if not imgs:
        return {"dispatched": 0}
    lines = [
        "# Commander Inbox: Confirmed Visual Glitches from Patrol & Vision Hub",
        "",
        "- **From:** `3 - SKILL UP & WATCHDOG (Vision Critique Pipeline)`",
        "- **Target Chat:** `1 - COMMANDER (Mainline & Gameplay)`",
        "",
        "## Confirmed Artifacts Requiring Root-Cause Fix",
    ]
    for img in imgs:
        meta_path = img.with_suffix(".json")
        meta = load_json(meta_path) if meta_path.exists() else {}
        lines.append(
            f"- `{img.name}` | **{meta.get('dimension', 'Unknown')}** | Pos: `{meta.get('pos', '?')}` | "
            f"Reason: {meta.get('triggerReason', 'Confirmed in Vision Hub')}"
        )
    lines.extend(["", "## Action Required", "Fix the root-cause geometry/shader defects above, verify with `scripts/vision_critic_core.py`, and **delete this inbox file on completion**."])
    COMMANDER_INBOX.parent.mkdir(parents=True, exist_ok=True)
    COMMANDER_INBOX.write_text("\n".join(lines) + "\n", encoding="utf-8")
    return {"dispatched": len(imgs), "inbox": str(COMMANDER_INBOX)}


def main() -> int:
    ap = argparse.ArgumentParser(description="Modular Chimera Vision Critique & Image-Gen Critic")
    ap.add_argument("--image", help="Path to image to critique")
    ap.add_argument("--mode", default="deep_critic", choices=["optical_pregate", "fast_triage", "deep_critic", "image_gen_critic"])
    ap.add_argument("--context", default="Chimera visual artifact & broken geometry audit")
    ap.add_argument("--model", help="Override Ollama model")
    ap.add_argument("--enforce-rate-limit", action="store_true", help="Enforce 5 pics / 30 min patrol cap")
    ap.add_argument("--dispatch-commander", action="store_true", help="Write confirmed glitches to Commander inbox")
    args = ap.parse_args()

    modules_cfg = load_json(MODULES_PATH)
    rubric = load_json(RUBRIC_PATH)
    out = {}

    if args.enforce_rate_limit:
        rl = modules_cfg.get("rateLimit", {})
        out["rateLimit"] = enforce_rate_limit(rl.get("maxCapturesPerWindow", 5), rl.get("windowMinutes", 30))

    if args.dispatch_commander:
        out["commanderDispatch"] = dispatch_commander_inbox()

    if args.image:
        img_path = Path(args.image)
        if not img_path.exists():
            print(json.dumps({"ok": False, "error": f"Image not found: {img_path}"}))
            return 1
        pre = optical_pregate(img_path)
        out["opticalPregate"] = pre
        if args.mode == "optical_pregate" or not pre["pass"]:
            out["ok"] = True
            out["verdict"] = "CLEAN" if pre["pass"] else "ARTIFACT"
            print(json.dumps(out, indent=2))
            return 0
        mod = modules_cfg["modules"].get(args.mode, {})
        model = args.model or mod.get("model", "qwen3-vl:4b")
        prompt = build_prompt(rubric, args.mode, args.context)
        vlm = call_ollama_vlm(model, prompt, img_path)
        out["ok"] = True
        out["vlm"] = vlm
        out["verdict"] = vlm["verdict"]
        print(json.dumps(out, indent=2))
        return 0

    out["ok"] = True
    print(json.dumps(out, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())

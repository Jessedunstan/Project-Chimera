#!/usr/bin/env python3
"""Bot 3-Tier Persistent Memory & Specialized Local-LLM Sidecar for Project Chimera.

Supports:
  - Mode A (`reflect`): Compares 1s / 1m / 1h somatic state deltas + retrieved
    Tier 3 triples/episodes to emit a bounded JSON tactical goal & slider bias.
  - Mode B (`sleep`): Idempotently compacts uncompacted episodic wins/losses into
    semantic triples and prunes low-importance episodes (mirroring agy_memory.json).
  - `--self-test`: Deterministic offline verification of all modes & edge cases.
"""

from __future__ import annotations

import argparse
from datetime import datetime, timezone
import json
import math
import os
from pathlib import Path
import sys
import tempfile
import urllib.error
import urllib.request

OLLAMA_GENERATE_URL = os.environ.get("OLLAMA_GENERATE_URL", "http://localhost:11434/api/generate")
MODEL_CHAIN = ("chimera-bot-mind", "llama3.2:1b", "qwen2.5-coder:7b")
VALID_GOALS = {"explore", "dig_up", "seek_shelter", "retreat", "forage"}


def _now_iso() -> str:
    return datetime.now(timezone.utc).astimezone().isoformat(timespec="seconds")


def _safe_float(val: object, default: float = 0.0) -> float:
    if isinstance(val, bool) or val is None:
        return default
    try:
        f = float(val)
        return f if math.isfinite(f) else default
    except (TypeError, ValueError):
        return default


def _clamp(val: float, lo: float, hi: float) -> float:
    return max(lo, min(hi, val))


def load_memory(path: Path) -> dict:
    default = {
        "bot_id": "simbot_01",
        "seed": "3249654f4f44954",
        "working_horizons": {},
        "episodes": [],
        "triples": [],
        "updated_at": _now_iso(),
    }
    if not path.exists():
        return default
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    except (json.JSONDecodeError, OSError):
        return default
    if not isinstance(data, dict):
        return default
    if not isinstance(data.get("working_horizons"), dict):
        data["working_horizons"] = {}
    if not isinstance(data.get("episodes"), list):
        data["episodes"] = []
    if not isinstance(data.get("triples"), list):
        data["triples"] = []
    return data


def save_memory(path: Path, data: dict) -> None:
    data["updated_at"] = _now_iso()
    path.parent.mkdir(parents=True, exist_ok=True)
    payload = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
    fd, tmp_name = tempfile.mkstemp(prefix=".bot_mem_", suffix=".tmp", dir=str(path.parent))
    try:
        with os.fdopen(fd, "w", encoding="utf-8-sig") as f:
            f.write(payload)
        os.replace(tmp_name, path)
    except BaseException:
        if os.path.exists(tmp_name):
            os.unlink(tmp_name)
        raise


def call_ollama_json(prompt: str) -> tuple[str, dict | None]:
    for model in MODEL_CHAIN:
        payload = json.dumps({
            "model": model,
            "prompt": prompt,
            "stream": False,
            "format": "json",
            "options": {"num_ctx": 4096, "temperature": 0.1, "num_predict": 256},
        }).encode("utf-8")
        req = urllib.request.Request(
            OLLAMA_GENERATE_URL,
            data=payload,
            headers={"Content-Type": "application/json"},
            method="POST",
        )
        try:
            with urllib.request.urlopen(req, timeout=20) as resp:
                outer = json.loads(resp.read().decode("utf-8"))
                raw_resp = outer.get("response")
                if not isinstance(raw_resp, str):
                    continue
                parsed = json.loads(raw_resp.strip())
                if isinstance(parsed, dict):
                    return model, parsed
        except (urllib.error.URLError, TimeoutError, OSError, json.JSONDecodeError):
            continue
    return "deterministic_fallback", None


def _validate_reflect_payload(parsed: dict) -> dict | None:
    goal = parsed.get("goal")
    bias = parsed.get("slider_bias")
    if goal not in VALID_GOALS or not isinstance(bias, dict):
        return None
    clean_bias: dict[str, float] = {}
    for k in ("novelty", "safety", "flow"):
        v = bias.get(k)
        if isinstance(v, bool) or v is None:
            return None
        try:
            fv = float(v)
        except (TypeError, ValueError):
            return None
        if not math.isfinite(fv):
            return None
        clean_bias[k] = round(_clamp(fv, -1.0, 1.0), 3)
    reason_raw = str(parsed.get("reason") or "LLM tactical reflection").strip()
    reason = " ".join(reason_raw.split()[:15])
    return {"goal": goal, "slider_bias": clean_bias, "reason": reason}


def _safe_pos(snap: dict) -> list[float]:
    p = snap.get("pos")
    if isinstance(p, list) and len(p) == 3:
        return [_safe_float(p[0]), _safe_float(p[1]), _safe_float(p[2])]
    return [0.0, 0.0, 0.0]


def deterministic_reflect(horizons: dict, mem: dict) -> dict:
    """Deterministic fallback consulting 1s/1m/1h horizons AND Tier 3 persistent triples."""
    now = horizons.get("now") if isinstance(horizons.get("now"), dict) else {}
    s1 = horizons.get("1s_ago") if isinstance(horizons.get("1s_ago"), dict) else now
    m1 = horizons.get("1m_ago") if isinstance(horizons.get("1m_ago"), dict) else now
    h1 = horizons.get("1h_ago") if isinstance(horizons.get("1h_ago"), dict) else now

    tick_idx = int(_safe_float(now.get("tick_index"), 0.0))
    active_goal_id = int(_safe_float(now.get("active_goal_id"), 1.0))
    material = str(now.get("material", "")).strip()
    safety = _safe_float(now.get("safety"), 0.0)
    openness = _safe_float(now.get("openness"), 0.0)
    energy = _safe_float(now.get("energy"), 0.0)
    disc_now = _safe_float(now.get("discomfort"), 0.0)
    d_disc_1s = disc_now - _safe_float(s1.get("discomfort"), disc_now)
    d_disc_1m = disc_now - _safe_float(m1.get("discomfort"), disc_now)
    d_disc_1h = disc_now - _safe_float(h1.get("discomfort"), disc_now)

    pos_now = _safe_pos(now)
    pos_1m = _safe_pos(m1)
    dist_1m = sum((a - b) ** 2 for a, b in zip(pos_now, pos_1m)) ** 0.5

    # Consult Tier 3 semantic triples for material-specific learned relief/hazard
    if material:
        for t in sorted(
            (x for x in mem.get("triples", []) if isinstance(x, dict)),
            key=lambda x: _safe_float(x.get("confidence"), 0.0),
            reverse=True,
        ):
            if str(t.get("object", "")).lower() == material.lower() and _safe_float(t.get("confidence"), 0.0) >= 0.65:
                subj = str(t.get("subject", ""))
                pred = str(t.get("predicate", ""))
                if pred == "relieves_discomfort_in" and subj in VALID_GOALS and disc_now > 0.3:
                    return {
                        "goal": subj,
                        "slider_bias": {"novelty": 0.4, "safety": 0.5, "flow": 0.7},
                        "reason": f"Tier3 triple: {subj} relieves discomfort in {material}",
                    }
                if pred == "increases_discomfort_in" and safety < 0.0:
                    return {
                        "goal": "retreat",
                        "slider_bias": {"novelty": -0.3, "safety": 0.9, "flow": 0.5},
                        "reason": f"Tier3 hazard triple in {material}; retreating",
                    }

    if (tick_idx >= 60 and d_disc_1s > 0.25) or safety < -0.4 or (tick_idx >= 3600 and d_disc_1m > 0.35):
        goal = "retreat" if openness > -0.3 else "seek_shelter"
        return {"goal": goal, "slider_bias": {"novelty": -0.2, "safety": 0.9, "flow": 0.4}, "reason": "High hazard or 1s/1m discomfort spike"}
    if energy < -0.5:
        return {"goal": "forage", "slider_bias": {"novelty": 0.1, "safety": 0.5, "flow": 0.3}, "reason": "Low metabolic energy"}
    if active_goal_id != 0 and dist_1m < 2.0 and openness < -0.3:
        return {"goal": "dig_up", "slider_bias": {"novelty": 0.7, "safety": 0.2, "flow": 0.8}, "reason": "1m spatial stagnation in confined space"}
    if tick_idx >= 216000 and d_disc_1h > 0.50:
        return {"goal": "seek_shelter", "slider_bias": {"novelty": -0.1, "safety": 0.8, "flow": 0.5}, "reason": "1h cumulative discomfort degradation"}
    return {"goal": "explore", "slider_bias": {"novelty": 0.8, "safety": 0.3, "flow": 0.6}, "reason": "Stable horizons; seek novelty"}


def mode_reflect(mem_path: Path, horizons: dict, offline: bool = False) -> dict:
    mem = load_memory(mem_path)
    if isinstance(horizons, dict) and horizons:
        mem["working_horizons"] = horizons
        save_memory(mem_path, mem)

    top_triples = sorted(
        (t for t in mem["triples"] if isinstance(t, dict)),
        key=lambda t: (_safe_float(t.get("confidence"), 0.0), int(_safe_float(t.get("access_count"), 0))),
        reverse=True,
    )[:5]
    top_eps = sorted(
        (e for e in mem["episodes"] if isinstance(e, dict)),
        key=lambda e: _safe_float(e.get("importance"), 0.0),
        reverse=True,
    )[:5]

    if not offline:
        prompt = (
            "MODE: REFLECT\n"
            f"HORIZONS (now vs 1s/1m/1h): {json.dumps(horizons)}\n"
            f"TOP_TRIPLES: {json.dumps(top_triples)}\n"
            f"TOP_EPISODES: {json.dumps(top_eps)}\n"
            'Return STRICT JSON: {"goal": "explore|dig_up|seek_shelter|retreat|forage", '
            '"slider_bias": {"novelty": float, "safety": float, "flow": float}, "reason": "<=15 words"}'
        )
        model, parsed = call_ollama_json(prompt)
        if parsed:
            clean = _validate_reflect_payload(parsed)
            if clean:
                clean["backend"] = model
                return clean

    res = deterministic_reflect(horizons, mem)
    res["backend"] = "deterministic_fallback"
    return res


def mode_sleep(mem_path: Path, max_episodes: int = 64, offline: bool = False) -> dict:
    """Idempotently condense uncompacted episodes into semantic triples and prune."""
    mem = load_memory(mem_path)
    episodes = [e for e in mem["episodes"] if isinstance(e, dict)]
    triples = [t for t in mem["triples"] if isinstance(t, dict) and all(k in t for k in ("subject", "predicate", "object"))]

    uncompacted = sorted(
        (e for e in episodes if not e.get("compacted", False)),
        key=lambda e: _safe_float(e.get("importance"), 0.0),
        reverse=True,
    )[:20]

    new_triples: list[dict] = []
    llm_handled = False
    if not offline and uncompacted:
        prompt = (
            "MODE: SLEEP\n"
            f"EPISODES: {json.dumps(uncompacted)}\n"
            'Distill reusable rules as STRICT JSON: {"triples": [{"subject": "str", "predicate": "str", "object": "str", "confidence": 0.0}]}'
        )
        _, parsed = call_ollama_json(prompt)
        if parsed and isinstance(parsed.get("triples"), list):
            llm_handled = True
            for t in parsed["triples"]:
                if isinstance(t, dict) and all(str(t.get(k, "")).strip() for k in ("subject", "predicate", "object")):
                    new_triples.append({
                        "subject": str(t["subject"]).strip(),
                        "predicate": str(t["predicate"]).strip(),
                        "object": str(t["object"]).strip(),
                        "confidence": round(_clamp(_safe_float(t.get("confidence"), 0.7), 0.0, 1.0), 2),
                        "access_count": 1,
                        "updated_at": _now_iso(),
                    })

    if not llm_handled:
        for ep in uncompacted:
            d_disc = _safe_float(ep.get("delta_discomfort"), 0.0)
            if abs(d_disc) < 0.2:
                continue
            pred = "relieves_discomfort_in" if d_disc < 0 else "increases_discomfort_in"
            new_triples.append({
                "subject": str(ep.get("action", "unknown_action")),
                "predicate": pred,
                "object": str(ep.get("material", "unknown_material")),
                "confidence": round(min(1.0, 0.5 + abs(d_disc) * 0.5), 2),
                "access_count": 1,
                "updated_at": _now_iso(),
            })

    for ep in uncompacted:
        ep["compacted"] = True

    merged: dict[tuple[str, str, str], dict] = {
        (str(t["subject"]), str(t["predicate"]), str(t["object"])): t for t in triples
    }
    for nt in new_triples:
        key = (nt["subject"], nt["predicate"], nt["object"])
        if key in merged:
            merged[key]["access_count"] = int(_safe_float(merged[key].get("access_count"), 1.0)) + 1
            merged[key]["confidence"] = round(max(_safe_float(merged[key].get("confidence"), 0.5), nt["confidence"]), 2)
            merged[key]["updated_at"] = _now_iso()
        else:
            merged[key] = nt

    mem["triples"] = sorted(
        merged.values(),
        key=lambda t: (_safe_float(t.get("confidence"), 0.0), int(_safe_float(t.get("access_count"), 0))),
        reverse=True,
    )[:128]
    mem["episodes"] = sorted(episodes, key=lambda e: _safe_float(e.get("importance"), 0.0), reverse=True)[:max_episodes]
    save_memory(mem_path, mem)
    return {"triples_total": len(mem["triples"]), "episodes_retained": len(mem["episodes"]), "newly_compacted": len(uncompacted)}


def run_self_test() -> int:
    with tempfile.TemporaryDirectory() as tmp:
        p = Path(tmp) / "bot_mem.json"
        save_memory(p, {
            "bot_id": "test_bot",
            "seed": "3249654f4f44954",
            "episodes": [
                {"action": "dig_up", "material": "SoilSilt", "delta_discomfort": -0.6, "importance": 0.9, "somatic_sig": [0.1, 0.2, 0.3, 0.5, -0.6], "created_at": _now_iso()},
                {"action": "stand_still", "material": "Magma", "delta_discomfort": 0.8, "importance": 0.95, "somatic_sig": [0.0, -0.9, 0.0, 0.2, 0.4], "created_at": _now_iso()},
            ],
            "triples": [],
        })
        s1 = mode_sleep(p, offline=True)
        assert s1["triples_total"] == 2 and s1["newly_compacted"] == 2, s1
        s2 = mode_sleep(p, offline=True)
        assert s2["newly_compacted"] == 0, f"Sleep not idempotent: {s2}"
        mem_after = load_memory(p)
        assert all(t["access_count"] == 1 for t in mem_after["triples"]), "Artificial access_count inflation!"

        # Test Tier 3 triple-guided reflection
        r_triple = mode_reflect(p, {"now": {"pos": [0, 0, 0], "material": "SoilSilt", "discomfort": 0.5, "safety": 0.2, "openness": 0.1, "energy": 0.5}}, offline=True)
        assert r_triple["goal"] == "dig_up" and "Tier3 triple" in r_triple["reason"], r_triple

        # Test all other goals (retreat, forage, dig_up stagnation, seek_shelter 1h, explore)
        assert mode_reflect(p, {"now": {"tick_index": 120, "pos": [0, 0, 0], "discomfort": 0.8, "safety": -0.6, "openness": 0.2, "energy": 0.5}}, offline=True)["goal"] == "retreat"
        assert mode_reflect(p, {"now": {"tick_index": 120, "pos": [0, 0, 0], "discomfort": 0.2, "safety": 0.4, "openness": 0.2, "energy": -0.7}}, offline=True)["goal"] == "forage"
        assert mode_reflect(p, {"now": {"tick_index": 220000, "pos": [0, 0, 0], "discomfort": 0.7, "safety": 0.2, "openness": 0.2, "energy": 0.5}, "1h_ago": {"discomfort": 0.1}}, offline=True)["goal"] == "seek_shelter"
        assert mode_reflect(p, {"now": {"tick_index": 120, "pos": [0, 0, 0], "discomfort": 0.1, "safety": 0.6, "openness": 0.6, "energy": 0.8}}, offline=True)["goal"] == "explore"

        # Test corrupt JSON & null field recovery + LLM payload validation
        p_bad = Path(tmp) / "corrupt.json"
        p_bad.write_text("{corrupt", encoding="utf-8")
        assert load_memory(p_bad)["triples"] == []
        assert _validate_reflect_payload({"goal": "explore", "slider_bias": {"novelty": float("nan"), "safety": 0.1, "flow": 0.1}}) is None
        assert _validate_reflect_payload({"goal": "explore", "slider_bias": {"novelty": True, "safety": 0.1, "flow": 0.1}}) is None
    print("[BOT-SIDECAR] SELF-TEST PASS (idempotent sleep, Tier3 triples, all 5 goals, corrupt/NaN guards)")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="Chimera Bot 3-Tier Memory & Local-LLM Sidecar")
    ap.add_argument("--mode", choices=("reflect", "sleep"), help="Sidecar mode")
    ap.add_argument("--memory", type=Path, help="Path to bot memory JSON")
    ap.add_argument("--horizons", type=Path, help="Path to 1s/1m/1h horizons JSON (for reflect)")
    ap.add_argument("--offline", action="store_true", help="Skip Ollama and use deterministic fallback")
    ap.add_argument("--self-test", action="store_true", help="Run deterministic self-test")
    args = ap.parse_args()

    if args.self_test:
        return run_self_test()
    if not args.mode or not args.memory:
        ap.error("--mode and --memory are required unless --self-test is passed")
    if args.mode == "reflect":
        h: dict = {}
        if args.horizons and args.horizons.exists():
            try:
                loaded = json.loads(args.horizons.read_text(encoding="utf-8-sig"))
                if isinstance(loaded, dict):
                    h = loaded
            except (json.JSONDecodeError, OSError):
                h = {}
        print(json.dumps(mode_reflect(args.memory, h, offline=args.offline)))
    else:
        print(json.dumps(mode_sleep(args.memory, offline=args.offline)))
    return 0


if __name__ == "__main__":
    sys.exit(main())

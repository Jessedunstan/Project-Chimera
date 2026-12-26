#!/usr/bin/env python3
"""Local Ollama Blunder Online-Research & Compaction Pipeline for Project Chimera.

Parses docs/PENDING_BLUNDERS_INGEST.md, extracts +/-2 surrounding turns from
flagged transcript.jsonl files, runs lightweight DuckDuckGo Lite web research
for technical/tool errors, cross-checks docs/PREEMPTIVE_FORESIGHT_LEDGER.md,
and uses local Ollama (qwen2.5-coder:7b -> llama3.2:1b) to emit compact,
token-efficient digests in docs/OLLAMA_COMPACTED_LEARNINGS.{json,md}.
"""

from __future__ import annotations

import argparse
from datetime import datetime, timezone
import html
import json
import os
from pathlib import Path
import re
import sys
import urllib.error
import urllib.parse
import urllib.request

OLLAMA_GENERATE_URL = os.environ.get("OLLAMA_GENERATE_URL", "http://localhost:11434/api/generate")
OLLAMA_MODELS = ("qwen2.5-coder:7b", "llama3.2:1b")

TECH_ERROR_RE = re.compile(
    r"(?i)\b(error|exception|fail|failed|timeout|crash|429|quota|dotnet|godot|"
    r"shader|powershell|git|hook|compile|build|utf-8|bom|json|simd|avx|vulkan|moltenvk)\b"
)
ROUTING_NOISE_RE = re.compile(
    r"(?i)^\s*(you are `[123] -|hand back to|paste this prompt|continue\s*$|/goal\b.*Target Chat:|From:\s*[123]\s*-)"
)

SIGNAL_BUCKETS: tuple[tuple[str, re.Pattern[str]], ...] = (
    ("negation_pivot", re.compile(r"(?i)(\bno,\s|\bnot\s+[^,\n]{1,40},|\bactually,\s|\binstead of\b|\bi meant\b)")),
    ("persistence", re.compile(r"(?i)(\bstill broken\b|\bstill happens\b|\bstill happening\b|\bdidn't fix\b|\bsame issue\b)")),
    ("proxy_hardcode", re.compile(r"(?i)(\bcheat\b|\bfake\b|\bhardcoded\b|\bhard-coded\b|\bproxy\b|\bstub\b|\bnot emerging\b|\bnaturally emerge\b)")),
    ("omission", re.compile(r"(?i)(\byou skipped\b|\byou didn't\b|\bwhy isn't\b|\bshould have been attached\b)")),
    ("scope_constraint", re.compile(r"(?i)(\bdon't touch\b|\bnever\b|\bstop doing\b|\bstop these\b|\byou were supposed to\b)")),
    ("redo_mismatch", re.compile(r"(?i)(\bundo\b|\brevert\b|\bredo\b|\btry again\b|\bstart over\b|\bdon't see\b|\bdoesn't show\b|\bit crashed\b|\bwrong output\b|\byou said you couldnt\b)")),
    ("standing_blunder", re.compile(r"(?i)(\balways\b|\bremember\b|\bmake sure\b|\bfrom now on\b|\bwhy did you\b|\bhow did this happen\b|\bblunder\b|\bwrong\b|\bbroken\b|\bmistake\b|\bfailed\b|\bbullshit\b|\blazy\b|\bdon't\b|\bbug\b|\berror\b)")),
)


def parse_pending_blunders(pending_path: Path) -> list[dict]:
    """Parse ### [ACTIVE|ARCHIVED] conversations, transcript paths, and flagged steps."""
    if not pending_path.exists():
        return []
    text = pending_path.read_text(encoding="utf-8-sig", errors="replace")
    convos: list[dict] = []
    cur: dict | None = None

    for raw_line in text.splitlines():
        line = raw_line.strip()
        m_head = re.match(
            r"^###\s+\[(ACTIVE|ARCHIVED)\]\s+Conversation\s+(\S+).*?\((\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2})\)\s*$",
            line,
        )
        if m_head:
            if cur:
                convos.append(cur)
            cur = {
                "state": m_head.group(1),
                "short_id": m_head.group(2),
                "timestamp": m_head.group(3),
                "full_id": "",
                "transcript_path": "",
                "events": [],
            }
            continue
        if not cur:
            continue
        m_id = re.match(r"^-\s+\*\*Full ID:\*\*\s*(\S+)", line)
        if m_id:
            cur["full_id"] = m_id.group(1)
            continue
        m_tr = re.search(r"\(file:///([^)]+)\)", line)
        if m_tr and "Transcript:" in line:
            cur["transcript_path"] = m_tr.group(1)
            continue
        m_ev = re.match(r"^-\s+\[(USER CORRECTION|FORENSIC AUDIT)\]\s+Step\s+(\d+):\s*(.+)$", line)
        if m_ev:
            cur["events"].append({
                "kind": m_ev.group(1),
                "step_index": int(m_ev.group(2)),
                "snippet": m_ev.group(3),
            })

    if cur:
        convos.append(cur)
    return convos


def extract_surrounding_turns(
    transcript_path: str,
    step_index: int,
    radius: int = 2,
    cache: dict[str, list[tuple[int, str, str]]] | None = None,
) -> str:
    """Read +/-radius turns around step_index from transcript.jsonl (<=500 chars/turn)."""
    if not transcript_path:
        return ""
    all_records: list[tuple[int, str, str]] | None = cache.get(transcript_path) if cache is not None else None
    if all_records is None:
        p = Path(transcript_path)
        if not p.exists():
            return ""
        all_records = []
        try:
            with p.open("r", encoding="utf-8", errors="replace") as f:
                for line in f:
                    line = line.strip()
                    if not line:
                        continue
                    try:
                        obj = json.loads(line)
                    except json.JSONDecodeError:
                        continue
                    idx = obj.get("step_index")
                    if isinstance(idx, int):
                        kind = str(obj.get("type", "UNKNOWN"))
                        content = str(obj.get("content", ""))
                        content = re.sub(r"<ADDITIONAL_METADATA>[\s\S]*?</ADDITIONAL_METADATA>", "", content)
                        content = re.sub(r"</?USER_REQUEST>", "", content)
                        content = re.sub(r"\s+", " ", content).strip()
                        if len(content) > 500:
                            content = content[:497] + "..."
                        if content:
                            all_records.append((idx, kind, content))
        except OSError:
            return ""
        all_records.sort(key=lambda r: r[0])
        if cache is not None:
            cache[transcript_path] = all_records

    records = [r for r in all_records if abs(r[0] - step_index) <= radius]
    return "\n".join(f"[Step {idx} {kind}] {txt}" for idx, kind, txt in records)


def load_existing_incident_titles(ledger_path: Path, limit: int = 15) -> list[str]:
    """Read compact recent ### Incident # titles (<=70 chars) from PREEMPTIVE_FORESIGHT_LEDGER.md."""
    if not ledger_path.exists():
        return []
    titles: list[str] = []
    for line in ledger_path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if line.startswith("### Incident #"):
            t = line.replace("### ", "").strip()
            titles.append(t[:67] + "..." if len(t) > 70 else t)
    return titles[-limit:]


GATE_SUMMARIES: dict[str, str] = {
    "audit_full_job_bs_gate.ps1": "MaterialRegistry completeness, no MaterialId ternaries, no 8x8x8 proxies, no primitive BoxMesh/SphereMesh",
    "audit_physical_collisions.ps1": "Creature/projectile VoxelWorld + Hero collision, no hitscan-on-cast",
    "audit_hardcoding_and_randomness.ps1": "No System.Random/Random.Shared or Guid/wall-clock in Core/Staging",
    "audit_tactile_and_transcript_skills.ps1": "Bans DesignLab/InfiniteSeedLabWorld, requires TEST SEED 3249654f4f44954 runner",
    "audit_requirements_watchdog.ps1": "Core Law Tenets + REQ_*.md verification",
    "audit_harness_integrity.ps1": "Prevents silent timeouts & 0-test exit-0 passes",
    "audit_wiki_integrity.ps1": "Checks wiki/*.md mojibake & broken local links",
}


def build_chimera_grounding(repo: Path) -> str:
    """Load compact Chimera laws, summarized Watchdog gates, CsScanUtils, and Vision Critic rubric."""
    laws = (
        "CHIMERA LAWS: Law I (Pure C# Core, zero Godot.*, 60Hz ticks, 0B GC), "
        "Law III (Physical Collision Compliance: real VoxelWorld+Hero collision, zero hitscan), "
        "Law IV (Voxel Primacy: real VoxelWorld voxels, zero BoxMesh/SphereMesh mockups, cull_back, CW winding), "
        "Law V (Zero Hardcoding: seed/MaterialRegistry/SliderId), Law VIII (Controls/Command Chat), "
        "Law XII (Single TEST SEED 3249654f4f44954 + Eye-Verification), Law XIII (Sim-First)."
    )
    gate_lines = [
        f"- {name}: {GATE_SUMMARIES[name]}"
        for name in sorted(GATE_SUMMARIES)
        if (repo / "scripts" / name).exists()
    ]
    cs_utils_note = "scripts/lib/CsScanUtils.ps1 (Strip-CsCommentsAndStrings)"
    if not (repo / "scripts" / "lib" / "CsScanUtils.ps1").exists():
        cs_utils_note = "(missing)"

    rubric_lines: list[str] = []
    rubric_path = repo / "docs" / "VISION_CRITIC_RUBRIC.json"
    if rubric_path.exists():
        try:
            rubric = json.loads(rubric_path.read_text(encoding="utf-8-sig", errors="replace"))
            for crit in rubric.get("hardRejectCriteria", [])[:5]:
                rubric_lines.append(f"- HardReject: {crit}")
        except (json.JSONDecodeError, OSError):
            pass

    return (
        f"{laws}\n"
        f"KEY WATCHDOG GATES:\n" + ("\n".join(gate_lines) if gate_lines else "(none)") + "\n"
        f"SHARED SCANNER LIB: {cs_utils_note}\n"
        f"VISION CRITIC RUBRIC:\n" + ("\n".join(rubric_lines) if rubric_lines else "(none)")
    )


FEW_SHOT_EXAMPLES = """FEW-SHOT EXAMPLES:
Example 1 (Inbox / Routing prompt, NOT a blunder):
Event: "[USER CORRECTION] Step 0: /goal From: 1 - COMMANDER Target Chat: 1 - COMMANDER Read HANDOFF_STATE.md..."
Output: {"is_real_blunder": false, "topic": "Handoff routing prompt", "root_cause": "Standard cross-chat handoff directive, no mistake", "research_summary": "none", "tier1_gate_proposal": "none", "rule_delta": "none", "already_covered": false}

Example 2 (Real Chimera blunder covered by existing gate):
Event: "[USER CORRECTION] Step 590: test_creature_bestiary.png looks like its in a fake area. pls make sure tests only use Test seed."
Output: {"is_real_blunder": true, "topic": "Test Seed Misuse", "root_cause": "Screenshot captured in fake/lab area instead of TEST SEED 3249654f4f44954", "research_summary": "Enforced by Law XII, audit_tactile_and_transcript_skills.ps1, and VISION_CRITIC_RUBRIC.json", "tier1_gate_proposal": "scripts/audit_tactile_and_transcript_skills.ps1 + VISION_CRITIC_RUBRIC.json", "rule_delta": "none", "already_covered": true}"""


def build_blunder_prompt(
    ev: dict,
    ctx: str,
    web_status: str,
    snippets: list[str],
    existing_block: str,
    grounding_block: str,
) -> str:
    web_block = "\n".join(f"- {s}" for s in snippets) if snippets else "(none)"
    return (
        "You are Watchdog's offline blunder compactor for Project Chimera.\n"
        "Analyze this flagged transcript event and return STRICT JSON ONLY with keys:\n"
        '{"is_real_blunder": bool, "topic": "<=8 words", "root_cause": "<=25 words", '
        '"research_summary": "<=35 words", "tier1_gate_proposal": "<=25 words (cite exact scripts/audit_*.ps1 ONLY if it genuinely checks this failure)", '
        '"rule_delta": "<=25 words or none", "already_covered": bool}\n'
        "Rules: Pure handoff/routing/confirmation prompts with no mistake MUST have is_real_blunder=false, already_covered=false, and rule_delta='none'. "
        "Default already_covered=false unless one of the KEY WATCHDOG GATES above literally verifies that exact failure mode.\n\n"
        f"{grounding_block}\n\n"
        f"{FEW_SHOT_EXAMPLES}\n\n"
        f"Flagged event ({ev['kind']} step {ev['step_index']}): {ev['snippet']}\n"
        f"Surrounding context (+/-2 turns):\n{ctx or '(unavailable)'}\n"
        f"Web research snippets ({web_status}):\n{web_block}\n"
        f"Recent existing ledger incidents:\n{existing_block}\n"
    )


def duckduckgo_lite_search(query: str, max_snippets: int = 3) -> tuple[str, list[str]]:
    """Run lightweight DuckDuckGo Lite lookup (5s timeout); degrade gracefully offline."""
    url = "https://lite.duckduckgo.com/lite/?q=" + urllib.parse.quote_plus(query)
    req = urllib.request.Request(
        url,
        headers={"User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ChimeraWatchdog/1.0"},
        method="GET",
    )
    try:
        with urllib.request.urlopen(req, timeout=5) as resp:
            raw_html = resp.read().decode("utf-8", errors="replace")
    except (urllib.error.URLError, TimeoutError, OSError):
        return "offline", []

    snippets: list[str] = []
    for m in re.finditer(r"class=['\"]result-snippet['\"][^>]*>(.*?)</td>", raw_html, re.S | re.I):
        clean = re.sub(r"<[^>]+>", " ", m.group(1))
        clean = html.unescape(re.sub(r"\s+", " ", clean)).strip()
        if clean:
            snippets.append(clean[:250])
            if len(snippets) >= max_snippets:
                break
    return ("ok" if snippets else "no_results"), snippets


def build_research_query(event_snippet: str, context_block: str) -> str | None:
    """Return a focused search query only for technical/tool/external errors."""
    combined = f"{event_snippet} {context_block}"
    if ROUTING_NOISE_RE.search(event_snippet) and not TECH_ERROR_RE.search(event_snippet):
        return None
    if not TECH_ERROR_RE.search(combined):
        return None
    words = re.sub(r"[^A-Za-z0-9_.\- ]+", " ", event_snippet).split()
    cleaned = [w for w in words if len(w) > 2][:10]
    if not cleaned:
        return None
    return " ".join(cleaned)


def call_ollama_compact(prompt: str) -> tuple[str, dict | None]:
    """Call local Ollama /api/generate with JSON mode across fallback models."""
    last_err = "OLLAMA_OFFLINE"
    for model in OLLAMA_MODELS:
        payload = json.dumps({
            "model": model,
            "prompt": prompt,
            "stream": False,
            "format": "json",
            "options": {"num_ctx": 8192, "temperature": 0.1},
        }).encode("utf-8")
        req = urllib.request.Request(
            OLLAMA_GENERATE_URL,
            data=payload,
            headers={"Content-Type": "application/json"},
            method="POST",
        )
        try:
            with urllib.request.urlopen(req, timeout=90) as resp:
                outer = json.loads(resp.read().decode("utf-8"))
                raw_json = outer.get("response", "").strip()
                parsed = json.loads(raw_json)
                if isinstance(parsed, dict):
                    return model, parsed
        except (urllib.error.URLError, TimeoutError, OSError):
            last_err = "OLLAMA_OFFLINE"
            continue
        except json.JSONDecodeError:
            last_err = "OLLAMA_BAD_JSON"
            continue
    return last_err, None


def clamp_words(val: object, max_words: int, default: str = "") -> str:
    text = re.sub(r"\s+", " ", str(val or default)).strip()
    words = text.split()
    if len(words) > max_words:
        return " ".join(words[:max_words])
    return text


def write_outputs(
    repo: Path,
    ollama_status: str,
    model_used: str,
    scanned_convos: int,
    total_events: int,
    signal_summary: dict[str, int],
    items: list[dict],
) -> None:
    now_iso = datetime.now(timezone.utc).astimezone().isoformat(timespec="seconds")
    json_path = repo / "docs" / "OLLAMA_COMPACTED_LEARNINGS.json"
    md_path = repo / "docs" / "OLLAMA_COMPACTED_LEARNINGS.md"

    doc = {
        "generated_at": now_iso,
        "ollama_status": ollama_status,
        "model": model_used,
        "scanned_conversations": scanned_convos,
        "total_events_parsed": total_events,
        "signal_summary": signal_summary,
        "item_count": len(items),
        "items": items,
    }
    json_path.write_text(json.dumps(doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8-sig")

    sig_line = ", ".join(f"{k}={v}" for k, v in signal_summary.items()) if signal_summary else "none"
    lines = [
        "# Local Ollama Compacted Blunder & Research Digest",
        "",
        f"> **Generated:** {now_iso} | **Status:** `{ollama_status}` | **Model:** `{model_used}` | **Convos:** {scanned_convos} | **Events:** {total_events} | **Compacted:** {len(items)}",
        f"> **8-Signal Totals:** {sig_line}",
        "> **Auto-Ingest Contract:** Next Watchdog/agent run reads this compact digest first instead of raw `transcript.jsonl` files.",
        "",
    ]
    if not items:
        lines.append("_No active blunder items required compaction._")
    else:
        lines.extend([
            "| Convo | Step | Real Blunder | Covered | Topic | Root Cause | Tier-1 Gate / Rule Delta |",
            "|---|---:|:---:|:---:|---|---|---|",
        ])
        for it in items:
            gate = it["tier1_gate_proposal"]
            delta = it["rule_delta"]
            action = gate if delta.lower() in ("none", "", "n/a") else f"{gate} (Rule: {delta})"
            lines.append(
                f"| `{it['conversation']}` | {it['step_index']} | "
                f"{'yes' if it['is_real_blunder'] else 'no'} | "
                f"{'yes' if it['already_covered'] else 'no'} | "
                f"{it['topic']} | {it['root_cause']} | {action} |"
            )
        lines.append("")
        for it in items:
            if it["research_summary"] and it["research_summary"].lower() not in ("none", "n/a"):
                lines.append(
                    f"- **`{it['conversation']}` step {it['step_index']} ({it['web_status']}):** {it['research_summary']}"
                )

    md_path.write_text("\n".join(lines).rstrip() + "\n", encoding="utf-8-sig")


def classify_signals(text: str) -> list[str]:
    return [name for name, pat in SIGNAL_BUCKETS if pat.search(text)]


def main() -> int:
    parser = argparse.ArgumentParser(description="Local Ollama blunder researcher & compactor.")
    parser.add_argument("--repo", default=str(Path(__file__).resolve().parent.parent))
    parser.add_argument("--skip-web", action="store_true", help="Disable DuckDuckGo Lite web lookup.")
    parser.add_argument("--max-items", type=int, default=15, help="Max prioritized events sent to Ollama.")
    parser.add_argument("--dry-run-prompt", action="store_true", help="Print grounded prompt for top candidate and exit without calling Ollama.")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    pending_path = repo / "docs" / "PENDING_BLUNDERS_INGEST.md"
    ledger_path = repo / "docs" / "PREEMPTIVE_FORESIGHT_LEDGER.md"

    convos = parse_pending_blunders(pending_path)
    if not convos:
        write_outputs(repo, "NO_PENDING_BLUNDERS", "none", 0, 0, {}, [])
        print("[OLLAMA-LEARN] status=NO_PENDING_BLUNDERS items=0")
        return 0

    signal_summary: dict[str, int] = {name: 0 for name, _ in SIGNAL_BUCKETS}
    total_events = 0
    candidates: list[tuple[int, dict, dict]] = []
    seen_snippets: set[str] = set()

    for convo in convos:
        for ev in convo["events"]:
            total_events += 1
            hits = classify_signals(ev["snippet"])
            for h in hits:
                signal_summary[h] += 1
            if ROUTING_NOISE_RE.search(ev["snippet"]):
                continue
            norm = re.sub(r"\W+", " ", ev["snippet"].lower()).strip()[:90]
            if norm in seen_snippets:
                continue
            seen_snippets.add(norm)
            score = (
                (3 if ev["kind"] == "USER CORRECTION" else 1)
                + 2 * sum(1 for h in hits if h in ("proxy_hardcode", "persistence", "omission", "redo_mismatch", "negation_pivot"))
                + (2 if TECH_ERROR_RE.search(ev["snippet"]) else 0)
            )
            candidates.append((score, convo, ev))

    candidates.sort(key=lambda x: (x[0], x[1]["timestamp"]), reverse=True)
    selected = candidates[: max(1, args.max_items)]

    existing_titles = load_existing_incident_titles(ledger_path)
    existing_block = "\n".join(f"- {t}" for t in existing_titles)
    grounding_block = build_chimera_grounding(repo)
    items: list[dict] = []
    model_used = "none"
    final_status = "OK"

    transcript_cache: dict[str, list[tuple[int, str, str]]] = {}

    if args.dry_run_prompt and not selected:
        print("[OLLAMA-LEARN] dry-run-prompt: 0 candidate events after filtering.")
        return 0

    for _, convo, ev in selected:
        ctx = extract_surrounding_turns(convo["transcript_path"], ev["step_index"], radius=2, cache=transcript_cache)
        query = None if (args.skip_web or args.dry_run_prompt) else build_research_query(ev["snippet"], ctx)
        web_status = "skipped"
        snippets: list[str] = []
        if query:
            web_status, snippets = duckduckgo_lite_search(query)

        prompt = build_blunder_prompt(ev, ctx, web_status, snippets, existing_block, grounding_block)
        if args.dry_run_prompt:
            print(prompt)
            return 0

        model_or_err, parsed = call_ollama_compact(prompt)
        if parsed is None:
            final_status = model_or_err
            print(f"[WARN] [OLLAMA-LEARN] {model_or_err} on {convo['short_id']} step {ev['step_index']}")
            items.append({
                "conversation": convo["short_id"],
                "step_index": ev["step_index"],
                "is_real_blunder": False,
                "already_covered": False,
                "topic": clamp_words(ev["snippet"], 8, "Pending review"),
                "root_cause": "Ollama unavailable; raw snippet preserved in PENDING_BLUNDERS_INGEST.md",
                "research_summary": "none",
                "tier1_gate_proposal": "Re-run ollama_blunder_researcher.py when Ollama is running",
                "rule_delta": "none",
                "web_status": web_status,
            })
            continue

        model_used = model_or_err
        items.append({
            "conversation": convo["short_id"],
            "step_index": ev["step_index"],
            "is_real_blunder": bool(parsed.get("is_real_blunder", False)),
            "already_covered": bool(parsed.get("already_covered", False)),
            "topic": clamp_words(parsed.get("topic"), 8, "Untagged event"),
            "root_cause": clamp_words(parsed.get("root_cause"), 25, "Unspecified"),
            "research_summary": clamp_words(parsed.get("research_summary"), 35, "none"),
            "tier1_gate_proposal": clamp_words(parsed.get("tier1_gate_proposal"), 25, "none"),
            "rule_delta": clamp_words(parsed.get("rule_delta"), 25, "none"),
            "web_status": web_status,
        })

    if model_used == "none" and (repo / "docs" / "OLLAMA_COMPACTED_LEARNINGS.json").exists():
        print(f"[WARN] [OLLAMA-LEARN] status={final_status} model=none — preserving existing OLLAMA_COMPACTED_LEARNINGS.{{json,md}} instead of overwriting with stubs.")
        return 0

    write_outputs(repo, final_status, model_used, len(convos), total_events, signal_summary, items)
    print(f"[OLLAMA-LEARN] status={final_status} model={model_used} convos={len(convos)} events={total_events} items={len(items)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

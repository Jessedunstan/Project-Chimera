#!/usr/bin/env python3
"""
Local Multi-Model Panel & Antimatter/Ollama Bridge for Project Chimera.
Replicates mumo-style multi-model deliberation (Round 1: independent answers,
Round 2: cross-model reactions) using local Ollama, Antimatter, and optional
cloud APIs (Anthropic/OpenAI) without geo-restrictions.
"""

import argparse
import json
import os
import sys
import urllib.request
import urllib.error


OLLAMA_URL = os.environ.get("OLLAMA_URL", "http://localhost:11434/v1/chat/completions")


def call_openai_compatible(url: str, model: str, messages: list[dict], api_key: str = "ollama") -> str:
    payload = json.dumps({
        "model": model,
        "messages": messages,
        "temperature": 0.4,
    }).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=payload,
        headers={
            "Content-Type": "application/json",
            "Authorization": f"Bearer {api_key}",
        },
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=120) as resp:
            data = json.loads(resp.read().decode("utf-8"))
            return data["choices"][0]["message"]["content"].strip()
    except urllib.error.URLError as e:
        return f"[ERROR calling {model} at {url}: {e}]"


def call_model(spec: str, messages: list[dict]) -> str:
    """
    spec format:
      ollama:<model>   (default if no prefix, e.g. qwen2.5-coder:7b)
      openai:<model>   (uses OPENAI_API_KEY)
    """
    if spec.startswith("openai:"):
        model = spec.split(":", 1)[1]
        key = os.environ.get("OPENAI_API_KEY", "")
        if not key:
            return f"[SKIPPED {spec}: OPENAI_API_KEY not set]"
        return call_openai_compatible("https://api.openai.com/v1/chat/completions", model, messages, key)

    model = spec.split(":", 1)[1] if spec.startswith("ollama:") else spec
    return call_openai_compatible(OLLAMA_URL, model, messages)


def run_panel(prompt: str, models: list[str], system_prompt: str) -> None:
    print(f"=== ROUND 1: Independent Responses ({len(models)} models) ===\n")
    round1: dict[str, str] = {}
    for m in models:
        print(f"--- [{m}] ---")
        ans = call_model(m, [
            {"role": "system", "content": system_prompt},
            {"role": "user", "content": prompt},
        ])
        round1[m] = ans
        print(ans)
        print()

    if len(models) < 2:
        return

    print("=== ROUND 2: Cross-Model Reactions ===\n")
    for m in models:
        others = "\n\n".join(
            f"[{other}]:\n{txt}" for other, txt in round1.items() if other != m
        )
        reaction_prompt = (
            f"Original question:\n{prompt}\n\n"
            f"Other models answered:\n{others}\n\n"
            "Briefly state where you agree, where you disagree, and what they missed."
        )
        print(f"--- [{m} reaction] ---")
        react = call_model(m, [
            {"role": "system", "content": system_prompt},
            {"role": "user", "content": reaction_prompt},
        ])
        print(react)
        print()


def main() -> int:
    parser = argparse.ArgumentParser(description="Local Multi-Model Panel (Ollama / OpenAI / Antimatter bridge)")
    parser.add_argument("prompt", help="Question or design prompt for the panel")
    parser.add_argument(
        "--models",
        nargs="+",
        default=["ollama:qwen2.5-coder:7b", "ollama:llama3.2:1b"],
        help="Model specs (e.g. ollama:qwen2.5-coder:7b openai:gpt-4o)",
    )
    parser.add_argument(
        "--system",
        default="You are a senior software architect reviewing Project Chimera (pure C# Core + Godot 4 Presentation).",
        help="System prompt",
    )
    args = parser.parse_args()
    run_panel(args.prompt, args.models, args.system)
    return 0


if __name__ == "__main__":
    sys.exit(main())

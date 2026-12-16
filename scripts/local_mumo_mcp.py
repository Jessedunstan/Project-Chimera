#!/usr/bin/env python3
"""
Local Multi-Model Panel MCP Server (stdio JSON-RPC 2.0, zero external deps).
Replaces geo-locked remote panel services for NZ/local workflows using
Ollama (http://localhost:11434/v1), Antimatter, and optional OpenAI/Anthropic keys.
"""

import json
import os
import sys
import urllib.error
import urllib.request


OLLAMA_URL = os.environ.get("OLLAMA_URL", "http://localhost:11434/v1/chat/completions")


def _post_json(url: str, payload: dict, headers: dict) -> dict:
    req = urllib.request.Request(
        url,
        data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json", **headers},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=120) as resp:
        return json.loads(resp.read().decode("utf-8"))


def call_model(spec: str, messages: list[dict]) -> str:
    try:
        if spec.startswith("openai:"):
            model = spec.split(":", 1)[1]
            key = os.environ.get("OPENAI_API_KEY", "")
            if not key:
                return f"[SKIPPED {spec}: OPENAI_API_KEY not set]"
            data = _post_json(
                "https://api.openai.com/v1/chat/completions",
                {"model": model, "messages": messages, "temperature": 0.4},
                {"Authorization": f"Bearer {key}"},
            )
            return data["choices"][0]["message"]["content"].strip()

        if spec.startswith("anthropic:"):
            model = spec.split(":", 1)[1]
            key = os.environ.get("ANTHROPIC_API_KEY", "")
            if not key:
                return f"[SKIPPED {spec}: ANTHROPIC_API_KEY not set]"
            sys_msg = "\n".join(m["content"] for m in messages if m["role"] == "system")
            user_msgs = [m for m in messages if m["role"] != "system"]
            data = _post_json(
                "https://api.anthropic.com/v1/messages",
                {"model": model, "max_tokens": 1024, "system": sys_msg, "messages": user_msgs},
                {"x-api-key": key, "anthropic-version": "2023-06-01"},
            )
            return data["content"][0]["text"].strip()

        model = spec.split(":", 1)[1] if spec.startswith("ollama:") else spec
        data = _post_json(
            OLLAMA_URL,
            {"model": model, "messages": messages, "temperature": 0.4},
            {"Authorization": "Bearer ollama"},
        )
        return data["choices"][0]["message"]["content"].strip()
    except (urllib.error.URLError, KeyError, IndexError, TimeoutError) as e:
        return f"[ERROR calling {spec}: {e}]"


def run_panel(prompt: str, models: list[str], system_prompt: str) -> str:
    out = [f"=== ROUND 1: Independent Responses ({len(models)} models) ==="]
    round1: dict[str, str] = {}
    for m in models:
        ans = call_model(m, [
            {"role": "system", "content": system_prompt},
            {"role": "user", "content": prompt},
        ])
        round1[m] = ans
        out.append(f"\n--- [{m}] ---\n{ans}")

    if len(models) >= 2:
        out.append("\n=== ROUND 2: Cross-Model Reactions ===")
        for m in models:
            others = "\n\n".join(f"[{o}]:\n{t}" for o, t in round1.items() if o != m)
            react_prompt = (
                f"Original question:\n{prompt}\n\n"
                f"Other models answered:\n{others}\n\n"
                "Briefly state where you agree, where you disagree, and what they missed."
            )
            react = call_model(m, [
                {"role": "system", "content": system_prompt},
                {"role": "user", "content": react_prompt},
            ])
            out.append(f"\n--- [{m} reaction] ---\n{react}")
    return "\n".join(out)


TOOLS = [
    {
        "name": "local_panel",
        "description": "Run a 2-round multi-model deliberation (Round 1 independent answers, Round 2 cross-model reactions) using local Ollama, Antimatter, or optional OpenAI/Anthropic keys.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "prompt": {"type": "string", "description": "Question or design prompt for the panel"},
                "models": {
                    "type": "array",
                    "items": {"type": "string"},
                    "default": ["ollama:qwen2.5-coder:7b", "ollama:llama3.2:1b"],
                },
                "system_prompt": {
                    "type": "string",
                    "default": "You are a senior software architect reviewing Project Chimera.",
                },
            },
            "required": ["prompt"],
        },
    },
    {
        "name": "local_second_opinion",
        "description": "Ask a single local or cloud model for a second opinion.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "prompt": {"type": "string"},
                "model": {"type": "string", "default": "ollama:qwen2.5-coder:7b"},
                "system_prompt": {
                    "type": "string",
                    "default": "You are a senior software architect reviewing Project Chimera.",
                },
            },
            "required": ["prompt"],
        },
    },
]


def handle_request(req: dict) -> dict | None:
    method = req.get("method")
    req_id = req.get("id")
    params = req.get("params", {})

    if method == "initialize":
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": {
                "protocolVersion": "2024-11-05",
                "capabilities": {"tools": {}},
                "serverInfo": {"name": "local-panel-mcp", "version": "1.0.0"},
            },
        }
    if method == "notifications/initialized":
        return None
    if method == "tools/list":
        return {"jsonrpc": "2.0", "id": req_id, "result": {"tools": TOOLS}}
    if method == "tools/call":
        name = params.get("name")
        args = params.get("arguments", {})
        if name == "local_panel":
            text = run_panel(
                args["prompt"],
                args.get("models", ["ollama:qwen2.5-coder:7b", "ollama:llama3.2:1b"]),
                args.get("system_prompt", "You are a senior software architect reviewing Project Chimera."),
            )
            return {"jsonrpc": "2.0", "id": req_id, "result": {"content": [{"type": "text", "text": text}]}}
        if name == "local_second_opinion":
            text = call_model(
                args.get("model", "ollama:qwen2.5-coder:7b"),
                [
                    {"role": "system", "content": args.get("system_prompt", "You are a senior software architect.")},
                    {"role": "user", "content": args["prompt"]},
                ],
            )
            return {"jsonrpc": "2.0", "id": req_id, "result": {"content": [{"type": "text", "text": text}]}}
        return {"jsonrpc": "2.0", "id": req_id, "error": {"code": -32601, "message": f"Unknown tool: {name}"}}

    if req_id is not None:
        return {"jsonrpc": "2.0", "id": req_id, "error": {"code": -32601, "message": f"Method not found: {method}"}}
    return None


def main() -> int:
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
        except json.JSONDecodeError:
            continue
        resp = handle_request(req)
        if resp is not None:
            sys.stdout.write(json.dumps(resp) + "\n")
            sys.stdout.flush()
    return 0


if __name__ == "__main__":
    sys.exit(main())

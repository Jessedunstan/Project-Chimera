# Antimatter Upgrade Prompt (paste into the Project Antimatter chat)

> Source: `3 - SKILL UP & WATCHDOG` (Project Chimera). Every defect below was **checked on disk this session** (`file:line`). Nothing here is from a web summary. Items marked `[UNVERIFIED]` must be confirmed by you before you rely on them.

```text
You are working in Project Antimatter at C:\Users\para-\Documents\antigravity\Antimatter.
First read README.md and HANDOFF_STATE.md. Machine: RTX 3060 Ti 8 GB VRAM, 31 GB RAM, Ollama models installed:
qwen2.5-coder:7b, llama3.2:1b, moondream. Do the FULL job. No demo-only paths, no claims without evidence:
for every item report (a) the file:line you changed, (b) the test or command you ran, (c) its real output.

PART 1 - FIX VERIFIED DEFECTS (in this order)

1. Context + output limits are wrong.
   antimatter/brain/client.py:194 sends options {"temperature", "num_predict": 1024} only.
   - Add num_ctx and keep_alive to the Ollama payload, both from settings (not literals).
   - Make the new-token cap a setting (1024 truncates real patches); apply the vLLM equivalent in _stream_vllm.
   - Keep num_ctx constant for a session: changing it between requests makes Ollama reload the model [UNVERIFIED - confirm on your Ollama version].
   - Starting point for qwen2.5-coder:7b on this card: num_ctx 16384, raise toward 24576 only after `ollama ps` shows headroom (estimate `[INFER]`: ~56 KB KV per token, ~2.0 GB free after weights).
   - antimatter/agent/loop.py:64 hardcodes ContextCompactor(max_token_budget=8192): derive it from num_ctx (about 75%).

2. HardwareProfile is a dead knob and defaults to the wrong value.
   core/config.py:46 defaults profile=PRO; .env and .env.example lines 6-7 also say pro, but this machine is edge (8 GB).
   profile is only displayed (cli.py:39, api/app.py:147); it selects nothing.
   - Build ONE table HardwareProfile -> {planner_model, autocomplete_model, num_ctx, max_new_tokens, max_vram_mb} in core/config.py and make settings/model hub/arbiter read it.
   - Remove the hardcoded 8192 at brain/model_hub.py:40 and :100, brain/arbiter.py:41, api/app.py:107.
   - Optionally auto-detect VRAM (nvidia-smi) and warn when .env disagrees. Set this machine's .env to edge.

3. README claims a backend that does not work.
   brain/client.py:88 raises NotImplementedError for llama_cpp, yet README "Key Pillars" #2 advertises llama-cpp-python.
   - Fix the README to say what actually works today (Ollama, vLLM). Implement llama_cpp only as a separate, tested item afterwards.

4. Finished-but-unused code. Wire each into the real loop WITH a test that fails if it is unwired, or delete it:
   - DualModelHub.route_model (brain/model_hub.py:128-138) and generate_speculative_patch (:140-190): not referenced from agent/, api/ or tools/.
   - MCPClient (agent/skills/mcp_bridge.py:18): only exported at agent/__init__.py:23,49; never started. Add an `mcp_servers` setting and start/register them in api/app.py.
   - prune_to_token_budget (brain/context_pruner.py:53): unused. It is Python-only (uses the ast module) - say so in its docstring.

5. Misleading TRELLIS label.
   staging/lab_3d_trellis_latents/slat_engine.py:44 uses a seeded numpy RNG; no torch / weights / from_pretrained anywhere in that folder.
   It is a procedural stand-in, not Microsoft TRELLIS. Rename the module/handoff text honestly. Do not implement real TRELLIS on this card (needs ~12-16 GB [UNVERIFIED]).

PART 2 - MEASURE BEFORE OPTIMIZING
6. Log per-turn token telemetry to a JSONL file: model, prompt_eval_count, eval_count, total_duration (Ollama returns these in the final streamed chunk [UNVERIFIED on your version]). Extend the existing evals scoreboard (commit 415b555, 10-task bug-repair suite, 7B vs 1B) to print tokens and seconds per task. Record a BEFORE run first, then re-run after items 1-4. No savings claim without those numbers.

PART 3 - CAPABILITY (only after Parts 1-2 pass)
7. Structured tool calls: if `ollama --version` supports a JSON-schema `format` field, use it for the tool-call turn and compare the malformed-call retry rate (agent/loop.py:160-199 is the existing retry path) on the eval suite before/after. Keep it only if pass rate does not drop.
8. C# support: context/ast_parser.py:31-42 registers python/javascript/typescript/tsx only. Add tree-sitter C# and a file-outline command (class/method declarations with line numbers) so Antimatter can navigate Project Chimera's C# sources (579 files outside src/Staging, counted by chimera_symbol_map.ps1 `[MEASURED]`). Reference behaviour: Project Chimera\scripts\chimera_symbol_map.ps1 -Outline <file>.

OUT OF SCOPE - do NOT do without asking the user
- Cloud/BYOK escalation (contradicts the offline pillar; if ever added: opt-in flag, default OFF).
- 32B-class models or Hunyuan3D / real TRELLIS (do not fit 8 GB).
- Tauri/UI polish.

ACCEPTANCE (run these yourself and paste the output)
A. powershell -ExecutionPolicy Bypass -File "C:\Users\para-\Documents\antigravity\Project Chimera\scripts\check_ai_stack.ps1"
   must print [SUMMARY] warnings=0 (today it prints warnings=4: profile mismatch, no num_ctx, no keep_alive, num_predict capped at 1024).
B. pytest -q fully green, including new tests for items 1, 2, 4.
C. Eval scoreboard BEFORE vs AFTER with tokens and seconds.
Reply only when A, B and C are real. If something cannot be done, say exactly what blocked it - do not substitute a stub.
```

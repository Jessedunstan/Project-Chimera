---
name: chimera-meta
description: >-
  Project Chimera wiki sync, backlog grooming, watchdog audits, and
  structured handoff/reply formatting pack.
---

# Chimera Meta — Wiki, Watchdog & Handoff Pack

Use this pack for Watchdog (`3 - SKILL UP & WATCHDOG`), wiki updates, backlog prioritization, and session handoffs.

## 1. Watchdog & Blunder Harvesting
- Run `scripts/harvest_chat_blunders.ps1`, which automatically invokes `scripts/ollama_blunder_researcher.py` to research technical errors and compact findings via local Ollama into `docs/OLLAMA_COMPACTED_LEARNINGS.md`.
- On the next Watchdog run, auto-ingest `docs/OLLAMA_COMPACTED_LEARNINGS.md` first (avoiding raw transcript/web token burn) and codify permanent Tier-1 fixes into `AGENTS.md`, `scripts/`, or `.agents/skills/`.
- Enforce `scripts/audit_studio_concurrency.ps1` and lane ownership (`1 - COMMANDER`, `2 - TEST SEED & R&D`, `3 - SKILL UP & WATCHDOG`).

## 2. Wiki & Backlog Sync
- Keep `wiki/presentation/presentation_coverage_matrix.md` and `docs/PROJECT_GOALS_AND_TODO.md` in sync with shipped TEST SEED `3249654f4f44954` features.
- Lock downstream tasks behind prerequisites so `1 - COMMANDER` only reads and executes one unblocked task at a time.

## 3. Handoff & Concluding Format
- Side-chats auto-commit verified sprints and write hand-backs to `HANDOFF_STATE.md` (`READY FOR COMMANDER ARCHIVE`); only `1 - COMMANDER` prompts for mainline integration.
- Pulse `docs/STUDIO_RADAR.json` (<50 tokens).

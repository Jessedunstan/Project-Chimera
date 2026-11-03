# 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit) - Handoff
Owns: AGENTS.md, .agents/skills/, docs/, wiki/, scripts/. Does not write game code.
Boot: AGENTS.md (read fully, sections 0, 16-20), HANDOFF_PROTOCOL.md, docs/PREEMPTIVE_FORESIGHT_LEDGER.md, docs/CHAT_ROSTER.md, this file.

## Standing task queue
1. Rules diet (highest priority): AGENTS.md is 34+ KB and gets TRUNCATED when auto-loaded (an agent missed section 18 because of it). Target <= 20 KB: critical rules first, detail moved to docs/RULES_REFERENCE.md. Use the rules-auditor report (see Inbox) as the plan. Review result with a committee (qa-peer-auditor + read-only auditor) before finishing.
2. Add automated checks to src/Chimera.Tests/ContractsAndArchitectureTests.cs for rules that prose cannot enforce (needs COMMANDER inbox request since that file is COMMANDER-owned): AGENTS.md size budget, presence of section 0 core block, docs/STUDIO_MASTER_PLAN.md must not exist, handoff files under 12 KB.
3. Ledger: ingest Incidents #005-#008 in docs/PREEMPTIVE_FORESIGHT_LEDGER.md; turn heuristics into skills/rules.
4. Regenerate docs/dashboard/index.html via docs/dashboard/generate_dashboard.ps1 (the Studio Master Plan card was removed from the generator; the plan file was deleted).
5. Split HANDOFF_STATE.md history into docs/archive/ once docs/handoffs/ is adopted; keep a short index.
6. Update skills/swarm docs for the new topology (3 standing + SPRINT chats); reduce the 8-role subagent bootstrap cost if the committee agrees.

## Inbox
- Rules auditor + code auditor reports from the 2026-11-03 committee (to be appended here by COMMANDER-session or this chat).

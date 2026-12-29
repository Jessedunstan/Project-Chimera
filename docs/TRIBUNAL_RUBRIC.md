# Tribunal & Audit Rubric (Binding, Coordinator-Proof)

**Owner:** `1 - COMMANDER` after owner demand (2026-12-29). **Audience:** every chat, every subagent, every auditor.
A coordinator brief MAY ADD criteria; it may NEVER remove or soften any criterion below.

## 1. What the project is
A **FANTASY realm** (dwarves, elves, goblins, giants, runes, aether, quicksilver, dragons, mythic beasts, hand-forged machinery of wood/stone/iron/water). It is NOT sci-fi. No ion thrusters, plasma, lasers, reactors, circuits, satellites, nano, cyber, drones, or lab-physics jargon on the **player-facing surface** (type/enum/command names, HUD and Label3D text, roadmap titles, docs, handoffs). Real physics math may live inside the simulation, but it must be *presented* as fantasy (a rune, an aether current, quicksilver, a dwarven bellows). If a concept cannot be made fantasy by the agent, **STOP AND ASK THE OWNER** and state exactly what it is. Never guess, never ship it as-is, never silently drop it.

## 2. Independence (Invariant VI, absolute)
- Whoever writes code NEVER writes its tests, never audits it, never grades it, never runs its acceptance check.
- The coordinator who dispatched the builders may not author tests either: tests come from a separate Tester instance that reads the spec, not the author's reasoning.
- An auditor that authored or tested any audited file replies `NOT SATISFIED: INDEPENDENCE VIOLATION`.
- Ledger: every non-trivial commit message body lists `Author: <role/id> | Tester: <role/id> | Auditors: <ids>`; they must be pairwise distinct.

## 3. Verdict protocol
- Default verdict is `NOT SATISFIED`. `SATISFIED` requires a quoted `file:line` proof for EVERY checklist item. A bare "SATISFIED" is invalid and counts as a failed audit.
- Auditors must hunt for defects, not confirm. Zero defects found on non-trivial work requires an explicit explanation of what was attempted.
- Rounds repeat until every seat passes with evidence. Max-round caps never convert a failure into a pass: on cap, escalate to the owner with the open defects.

## 4. Mandatory checklist for every audit
1. **Fantasy surface:** `scripts/audit_fantasy_theme.ps1` exits 0 AND the auditor read the actual player-facing text.
2. **No shortcuts:** no stubs, placeholders, hardcoded coordinates, fake or tautological tests, unwired code, visual-only changes.
3. **Law I:** zero `Godot.*` in `Chimera.Core`; 0-byte steady-state GC; fixed 60Hz ticks.
4. **Law III:** Core + tests + Godot consumer + player control + physical collision + green full `dotnet test Chimera.sln` + headless boot. "Targeted tests only" is not Done.
5. **Law IV:** real voxels, no primitive mesh mockups, CW winding, `cull_back`.
6. **Evidence:** claims backed by commands run this turn (build, tests, scripts) by an instance that did not write the code.
7. **Scope honesty:** anything not run is reported as `NOT RUN`, never implied.

## 5. Mechanical gates (do not depend on any model's judgment)
`scripts/audit_fantasy_theme.ps1` is a `verify_all.ps1` stage and a pre-commit guard stage. New roadmap branches must pass it before they are added. Adding a banned-term exception requires owner approval recorded in `docs/FANTASY_THEME_EXCEPTIONS.md`.

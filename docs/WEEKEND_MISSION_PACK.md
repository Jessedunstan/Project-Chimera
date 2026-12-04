# Project Chimera — Weekend Mission Pack (Guest Operator)

Generated 2026-12-04 from on-disk evidence: `FEATURE_GAP_MANIFEST.json`, a consumer-wiring scan of `src/Chimera.Presentation.Godot`, and `antigravity_oracle_auditor.ps1` across `src/Chimera.Tests` (156 files, 1,080 tests, 0 critical cheats, **44 static source-scan tests**).

> [!WARNING]
> `FEATURE_GAP_MANIFEST.json` reports **36/36 LIVE, 0 gaps** and `GAP_ANALYSIS_LATEST.md` reports **100% parity**. Both measure *file presence*, not *player-reachable wiring*. Today's 7-item Tribunal VETO (Detonate/tornado) passed both of those gates and was still broken. Treat "LIVE" as unverified.

---

## 0. Ground Rules (read before any edit)

1. **Isolate the work.** The main tree has many uncommitted changes. Work only in a separate git worktree on branch `weekend/guest`:
   ```powershell
   git -C "C:\Users\para-\Documents\antigravity\Project Chimera" worktree add ..\Chimera-weekend -b weekend/guest
   ```
   Open `C:\Users\para-\Documents\antigravity\Chimera-weekend` as the workspace. Never edit the main checkout.
2. **`MainWorld.cs` is owner-only.** It is 12k+ lines and edited by the owner's chats. If wiring needs it, write the exact patch into `docs/HOOK_REQUESTS_WEEKEND.md` instead of editing it. Prefer new presenter/controller files that `MainWorld.cs` can attach with a 1–3 line hook.
3. **Every milestone must ship:** Core logic + behavioral xUnit tests + a player-reachable entrypoint (command, key, or hook request) + passing `dotnet test` + `antigravity_oracle_auditor.ps1 -StrictMode` on touched tests. One atomic commit per milestone.
4. **Units and registries.** All material values come from `MaterialRegistry` (`RawMaterialProperties` yields are **kPa**). No magic scale factors, no hardcoded RGB (use `VoxelColorPalette.GetBaseColor`), no hardcoded grid cells.
5. **Sim-thread only.** Any `VoxelWorld.SetVoxel` must run on the simulation worker and set `_needsRemesh = true` (see the Detonate fix pattern in `MainWorld.cs` `StartSimulationWorker`).
6. Use `/do-all` to chain milestones without stopping.

---

## 1. The Top 5 Weekend Milestones (ordered: safest + highest leverage first)

| # | Milestone | Evidence on disk | MainWorld.cs risk |
|---|---|---|---|
| 1 | Test hardening: convert the 44 static source-scan tests into runtime behavioral tests; add a 10,000-tick multi-system chaos fuzz | Oracle auditor: 44 `File.ReadAllText` grep-style tests out of 1,080 | None |
| 2 | Honest gap manifest: rewrite the manifest generator so "LIVE" requires a Presentation consumer + a test that drives it | Manifest says 0 gaps; wiring scan below disagrees | None |
| 3 | DF anatomical damage in real combat | `DfAnatomicalDamageEvaluator`, `DfBodyPartAnatomy`, `DfTissueLayer`: **0 references** in Presentation | Hook request only |
| 4 | Rain World creature behaviors live | `VoxelChromaticCamouflageEngine`, `AntiDenDisasterBehavior`, `DynamicCreatureStateMachine`: 0 references | Hook request only |
| 5 | Cavern farming loop end-to-end | `FungalGrowthStage`, `HarvestYield`: 0 references (CavernFlora 1/3 wired) | Hook request only |

### Consumer-wiring scan (name-reference heuristic, Presentation project)

Unreferenced key components — candidates for ghost features (verify each before building; some are internal data types used indirectly):

- **DwarfFortress** 0/4: DfAnatomicalDamageEvaluator, DfBodyPartAnatomy, DfTissueLayer, DfAtmosphericCell
- **RainWorldEcology** 1/4: VoxelChromaticCamouflageEngine, AntiDenDisasterBehavior, DynamicCreatureStateMachine
- **RimWorldPsychology** 1/4: FantasyProstheticCraftingRecipes, RunicProstheticsAndGrafts, AlchemicalPharmacokineticsEngine
- **HypergraphGenetics** 1/4: AtavisticGenomeState, EpigeneticState, EvolutionaryPhenotypeCreatureAI
- **CavernFlora** 1/3: FungalGrowthStage, HarvestYield
- **DualContouring** 1/4, **ContinuousVoxelSliders** 2/4, **GranularMechanics** 2/4, **UnifiedPhysics** 2/4, **SubterraneanFauna** 2/3, **ProceduralInteriors** 2/3, **WorldGen** 2/3 (ContinentalNoiseEngine), **MagicSliders** 3/4 (SpellMasteryTracker)

Stretch goals after the top 5: RimWorld prosthetics/pharmacokinetics crafting, HypergraphGenetics heredity in creature spawning.

---

## 2. Definition of Done per milestone

- [ ] Behavioral tests that construct real objects and assert outcomes (no source-text grepping)
- [ ] `dotnet test Chimera.sln` green in the worktree
- [ ] `powershell -File C:\Users\para-\.gemini\config\scripts\antigravity_oracle_auditor.ps1 -TargetPath <touched tests> -StrictMode` exits 0
- [ ] Player-reachable entrypoint exists (new command/key) or an exact patch is filed in `docs/HOOK_REQUESTS_WEEKEND.md`
- [ ] A read-only subagent (`EnableWriteTools: false`) audited the diff and returned SATISFIED
- [ ] One atomic commit on `weekend/guest`

---

## 3. Paste-ready kickoff prompt for the guest's Antigravity chat

```
/do-all
You are the weekend Guest Operator for Project Chimera.
Workspace: C:\Users\para-\Documents\antigravity\Chimera-weekend (git worktree, branch weekend/guest).
First read docs/WEEKEND_MISSION_PACK.md and follow its Ground Rules exactly.
Never edit the main checkout or MainWorld.cs; file hook requests in docs/HOOK_REQUESTS_WEEKEND.md.
Execute Milestones 1 through 5 in order. For each: implement, test, run the oracle auditor in -StrictMode,
get a read-only subagent SATISFIED verdict, then commit atomically. Do not stop between milestones.
End with a summary table of commits, test counts, and every hook request filed.
```

---

## 4. Owner merge-back (Sunday night / Monday)

```powershell
cd "C:\Users\para-\Documents\antigravity\Project Chimera"
git log --oneline main..weekend/guest
git diff --stat main...weekend/guest
# Review docs/HOOK_REQUESTS_WEEKEND.md, apply hooks to MainWorld.cs yourself, then:
git merge --no-ff weekend/guest
git worktree remove ..\Chimera-weekend
```

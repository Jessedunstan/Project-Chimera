# Bot Somatic Motivation, 1s/1m/1h Horizon Ring Buffers & 3-Tier Persistent Memory Spec

> **Owner:** `3 - SKILL UP & WATCHDOG` | **Target Implementer:** `1 - COMMANDER` (`Chimera.Core` + `Chimera.Presentation.Godot`)
> **Cross-References:** `docs/SOMATIC_SLIDER_REWARD_ARCHITECTURE.md`, `C:\Users\para-\.gemini\config\memory\agy_memory.json`, `scripts/ollama_bot_mind.Modelfile`, `scripts/bot_memory_llm_sidecar.py`

---

## 1. Intrinsic Somatic Motivation (Zero External Carrot/Stick)
Bots compute homeostatic discomfort across 5 bipolar sliders in `[-1.0, +1.0]` (`BotSomaticSliders`, unmanaged struct):
1. `Flow` ($S_{\text{flow}}$): kinetic momentum vs trapped/stuck
2. `Safety` ($S_{\text{danger}}$): sanctuary vs terminal hazard
3. `Novelty` ($S_{\text{curiosity}}$): unexplored frontier vs repetitive loop
4. `Energy` ($S_{\text{metabolic}}$): peak vigor vs exhaustion
5. `Openness` ($S_{\text{spatial}}$): open expanse vs constricted crevice

$$\text{Discomfort}(t) = \sum_{i=1}^{5} w_i \cdot |S_i(t) - S_i^*|^p$$

- **Distress ($\Delta \text{Discomfort} > 0$)** and **Relief ($\Delta \text{Discomfort} < 0$)** drive behavior intrinsically.
- Under evolutionary population flooding (`C(t) = max(0, C0 * exp(-lambda * t))`), fast problem-solvers pass mutated weights $w_i$ to offspring.

---

## 2. Multi-Horizon Temporal Comparison (`1s` / `1m` / `1h` in Pure C# Core, 0B GC)
At fixed 60Hz (`ulong microTickIndex`), each bot maintains an unmanaged `BotMultiHorizonRingBuffer`:
- **`1s` Horizon (`60` ticks):** 60-slot 60Hz ring buffer $\rightarrow$ immediate impact/stuck detection.
- **`1m` Horizon (`3,600` ticks):** 60-slot 1Hz ring buffer $\rightarrow$ detects local loops ($\Delta \text{Pos}_{1\text{m}} < 2.0\text{m}$, $S_{\text{curiosity}} \to -1.0$).
- **`1h` Horizon (`216,000` ticks):** 60-slot 1-minute ring buffer $\rightarrow$ long-term survival & discomfort trend ($\Delta \text{Discomfort}_{1\text{h}}$).

```csharp
public struct BotSomaticSliders // unmanaged, 0-byte GC
{
    public float Flow, Safety, Novelty, Energy, Openness;
}

public enum BotGoalId : byte { Idle = 0, Explore = 1, DigUp = 2, SeekShelter = 3, Retreat = 4, Forage = 5 }

public enum BotReflectionTrigger : byte { None = 0, Stagnation1m = 1, DiscomfortSpike1s = 2, DiscomfortSpike1m = 3, Degradation1h = 4 }

public struct BotHorizonSnapshot // unmanaged, 0-byte GC
{
    public ulong TickIndex;
    public System.Numerics.Vector3 Position;
    public float Discomfort;
    public BotSomaticSliders Sliders;
    public ushort MaterialUnderFeet;
    public BotGoalId ActiveGoalId;
}
```

### Trigger Conditions for Cognitive Reflection (Never Every Tick)
The Core emits a non-`None` `BotReflectionTrigger` **only** when:
1. `1m` stagnation: `Distance(now.Position, min1Ago.Position) < 2.0f` while `now.ActiveGoalId != BotGoalId.Idle`, OR
2. `1s` discomfort spike: `now.Discomfort - sec1Ago.Discomfort > 0.25f` (when `TickIndex >= 60`), OR
3. `1m` discomfort spike: `now.Discomfort - min1Ago.Discomfort > 0.35f` (when `TickIndex >= 3_600`), OR
4. `1h` degradation: `now.Discomfort - hour1Ago.Discomfort > 0.50f` (when `TickIndex >= 216_000`).

---

## 3. 3-Tier Persistent Memory Schema (`user://bot_memory/<seed>_<bot_id>.json`)
Mirrors `agy_memory.json` & Antimatter `PersistentMemoryStore`:
- **Tier 1 (`working_horizons`):** Latest `now`, `1s_ago`, `1m_ago`, `1h_ago` snapshots exported via `DoubleBufferedSnapshot<T>` and persisted in `bot_memory` JSON.
- **Tier 2 (`episodes`):** Bounded list (max `64`) of significant events (`|delta_discomfort| >= 0.20`) with `somatic_sig`, `action`, `material`, `delta_discomfort`, `importance`, `compacted` (bool), `created_at`.
- **Tier 3 (`triples`):** Distilled semantic knowledge (`subject`, `predicate`, `object`, `confidence`, `access_count`, `updated_at`), loaded on spawn so bots remember what worked in prior play sessions.

---

## 4. Specialized Local-LLM In-Game & Sleep Modes (`chimera-bot-mind`)
Per `scripts/check_ai_stack.ps1` (RTX 3060 Ti 8GB VRAM, 6.5GB usable), `Chimera.Core` stays **100% pure C#** (zero HTTP/Ollama).
- **Model Provisioning:** Register the specialized model once via:
  `ollama create chimera-bot-mind -f scripts/ollama_bot_mind.Modelfile`
- **Presentation Sidecar (`scripts/bot_memory_llm_sidecar.py`):** Runs strictly off-thread:
  1. **Mode A — In-Game Tactical Reflection (`--mode reflect`):** Given `now` vs `1s`/`1m`/`1h` deltas + top 5 retrieved triples/episodes, outputs strict JSON:
     `{"goal": "<explore|dig_up|seek_shelter|retreat|forage>", "slider_bias": {"novelty": float, "safety": float, "flow": float}, "reason": "<=15 words"}`.
     Falls back deterministically in C#/Python (still consulting Tier 3 `triples`) if Ollama is offline.
  2. **Mode B — Post-Session Sleep Compaction (`--mode sleep`):** On save/exit, condenses uncompacted high-signal episodes into semantic triples, marks them `compacted = true` (idempotent), boosts `access_count` only on newly compacted patterns, and prunes low-importance episodes.

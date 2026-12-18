# Requirement Sheet: 09 — Voice-to-Sim & LLM NPC Dialogue (`REQ_VOICE_AI`)

> **Domain:** `Chimera.Voice`, `Chimera.Core.Director`, `Chimera.Presentation.Godot`
> **Governing Laws:** Tenet II (Deterministic Fallback), Tenet VI (Paired-Relay DoD)

---

## Checklist

- [x] **[REQ-VOICE-01] Semantic Synonym & Entity Resolver:** `VoiceEntityIndex` and `VoiceSynonyms.txt` in `src/Chimera.Voice/` resolve natural language synonyms (e.g., `"hat"` -> `cap`) to `Chimera.Core` entities and materials.
- [x] **[REQ-VOICE-02] Voice Intent Parser & Narration Guard:** `VoiceIntentParser` and `NarratorDeduplicationAndSensoryGuard` translate spoken/typed intents cleanly without spamming duplicate narration.
- [x] **[REQ-VOICE-03] Async Ollama NPC Humanizer + Deterministic Fallback:** NPC dialogue uses local Ollama weighted by personality/mood sliders when available and falls back deterministically when offline.
- [x] **[REQ-VOICE-04] Runtime Voice & Dialogue Tests:** Voice parsing and entity index tests pass in `src/Chimera.Tests/`.

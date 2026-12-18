# Requirement Sheet: 04 — Giant Timeline & Synoptic Histomap (`REQ_TIMELINE_AND_HISTOMAP`)

> **Domain:** `Chimera.Core.Macro.History`, `Chimera.Presentation.Godot.UI`
> **Governing Laws:** Tenet II (Strict Determinism), Tenet III (Emergence), Tenet VI (Paired-Relay DoD)
> **Design Spec:** [SYNOPTIC_HISTOMAP_CHRONOLOGY_ENGINE.md](../SYNOPTIC_HISTOMAP_CHRONOLOGY_ENGINE.md)

---

## Checklist

- [x] **[REQ-HIST-01] 2,000+ Year Deterministic Worldgen Chronicle:** `ProceduralHistoricalChronicleGenerator` simulates 2,000+ years of civilization rise/fall, wars, artifacts, spires, and lineages deterministically from `WorldSeed` with zero `System.Random`.
- [x] **[REQ-HIST-02] Zero-Alloc Streamgraph & Event Sampler:** `SynopticStreamgraphSampler` and `SynopticStreamSample` in `Chimera.Core.Macro.History` compute normalized civilization stream ribbons and binary-search event ranges with 0-byte steady-state GC.
- [x] **[REQ-HIST-03] Predictive Lookahead for Streaming & Presentation:** Simulation exposes deterministic lookahead queries so presentation/streaming can pre-load chunks, ruins, and upcoming historical/weather/hazard events before they occur.
- [x] **[REQ-HIST-04] Post-Seed Giant Timeline Popup (Synoptic Histomap UI):** Immediately after generating a world seed and running the 2,000-year history, an interactive **Synoptic Histomap** screen opens (and remains accessible in-game), displaying the Sparks multi-streamgraph across all 2,000 years with **LOD 0 (Millennium) → LOD 1 (Century) → LOD 2 (Annual/Lifelines) → LOD 3 (Single-Day 60Hz Micro-View)** semantic zoom.
- [x] **[REQ-HIST-05] Timeline Person Selection & Custom Character Entry:** From the Giant Timeline, the player can click any historical figure's lifeline at a chosen year/event to **play/possess that character** in the world, OR click **Create Character** to launch the full race/sex/face-morph builder and enter the world at that timeline point.
- [x] **[REQ-HIST-06] In-Game Chronicle & Historical Ruins Parity:** `/history`, `[📰 Chronicle]` (`ArchitectMenu.Chronicle.cs`), and `PlaceHistoricalRuins` (`MainWorld.History.cs`) stay 100% synchronized with the same `ProceduralHistoricalChronicleGenerator` state.
- [x] **[REQ-HIST-07] Runtime Behavioral Tests:** `SynopticHistomapTests` and 2,000-year determinism/snapshot tests pass in `src/Chimera.Tests/`.

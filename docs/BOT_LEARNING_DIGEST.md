# Bot & Test-Seed Proof Learning Digest

> **Generated:** 2026-12-26 23:24:27 | **Generator:** `scripts/distill_bot_test_logs.ps1`

| Metric | Value |
|---|---:|
| **Proof Log Files Scanned** | 3 |
| **Failure / Stuck / No-Path Lines** | 1 |
| **Vision Critic Reports Scanned** | 4 |
| **Vision Critic Entries (PASS / FAIL)** | 16 (0 PASS / 16 FAIL) |
| **Rubric Training Examples Added** | 0 |

## 1. Proof Log Failures & Stuck States
| Kind | File:Line | Snippet |
|---|---|---|
| FAILURE | `TESTS/proofs/53_cavern_ecology/proof_run8.log:41` | [MainWorld] Cavern ecology proof failed: the White Lizard tint follows the home floor did not happen. White Lizard at (501.2, 58.0, -351.2) on Air, tint (0.4... |

## 2. Vision Critic Miss Breakdown
| Failure Reason | Count |
|---|---:|
| FAIL: Blank or near-uniform framebuffer (variance < 0.0005). | 1 |
| FAIL: No -ExpectedValidation criterion provided (cannot pass visual gate without explicit validation target). | 5 |
| FAIL-CLOSED: Local vision model offline; requires multimodal agent/human visual inspection before passing. | 7 |
| Vision (moondream): [TRAIN-001] | 1 |
| Vision (moondream): [TRAIN-001] Expected: Far-LOD golden/emerald Erdtree mega-tree silhouette framed unobstructed over the horizon beyond... | 1 |
| Vision (moondream): Verdict: FAIL | 1 |

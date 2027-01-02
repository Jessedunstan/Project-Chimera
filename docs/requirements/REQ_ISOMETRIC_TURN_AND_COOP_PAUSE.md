# Requirement Specification: Isometric Turn-Mode, BG3 Auto-Approach & Co-op Pause Authority

> **Status:** Authoritative Requirement (`Written in Stone` -- formalized from Owner `/SOC` 2026-12-21)
> **Scope:** `Chimera.Core` (turn/pause state machine, range-approach solver, co-op authority) + `Chimera.Presentation.Godot` (2D-sprite isometric Commander view, spell/attack targeting, hotkey fallback).

---

## 1. Isometric Turn-Mode & Auto-Unpause Loop
- When **Turn Mode** is active in the 2D-sprite isometric Commander view, the simulation pauses (`IsTurnPaused = true`) at the start of the active character's turn.
- While paused, the player may select a spell or attack and aim it over an actionable area or target.
- Clicking to launch the spell/attack on an actionable area **immediately un-pauses** the simulation (`IsTurnPaused = false`) so the character performs the spell/attack in real time.
- **Full Movement Control After Unpause:** Once un-paused by clicking an action (spell, arrow, or melee), the player retains **full movement/repositioning control** (never locking movement during action execution).

## 2. BG3-Style Minimum-Distance Approach
- If the character is outside the effective range of the selected spell/attack when the player clicks an actionable target/area, the character must automatically move the **minimum distance required** to enter effective range, then immediately execute the spell/attack (never failing silently or walking onto the target's exact tile if ranged).

## 3. Public Server vs. Private Co-op Pause Authority
- **Public Servers / Open Worlds:** Manual pause is **disabled**; combat and spellcasting rely on **hotkey systems**.
- **Private Co-op (Friends in Host World):**
  - Manual pause buttons are disabled for both Host and Peers (`CanManualPause = false`).
  - **Host Single Source of Truth:** When Turn Mode is enabled in co-op, the **Host machine** runs all authoritative simulation ticks (`ulong microTickIndex`).
  - **Action-Driven Unpause:** Clicking a selected spell/attack on an actionable area un-pauses the sim for both Host and Peer turns.
  - **Host Failsafe Unpause:** The Host can force-unpause at any time as a safety override if a peer stalls, disconnects, or leaves the simulation stuck on pause.

## 4. Proximity-Gated Co-op Pause Bubble
- **Rule:** Turn-mode pausing is **disabled** for any peer outside the Host's tactical turn-pause radius (`CoopTurnBubbleRadiusMeters`).
- **Behavior:**
  - Peers **inside** the bubble participate in Turn Mode (pause on turn, auto-unpause on action click).
  - Peers **outside** the bubble have `PauseEligible = false` and play in real time using hotkeys (preventing distant players from freezing the Host's simulation).
  - **Bubble-Exit Failsafe:** If a peer holding a turn-pause leaves the bubble (or disconnects), the Host immediately releases the pause.

## 5. Stylized 2.5D Isometric Commander View (DuneCrawler Diorama Spec — M1)
- **Locked Diorama Projection:** When `[V]` Commander Mode enters Isometric Diorama lock (`CameraController.IsometricFocusLock` + `MainWorld.IsometricTurnMode.cs`), lock camera orientation to true isometric **`35.264°` pitch** ($\arctan(1/\sqrt{2}) \approx 35.264^\circ$) and **`45°` yaw**, using orthographic or low-FOV projection with **zero camera swing**.
- **Stylized Ink-Outline & 3-Band Cel Shading:** Render isometric terrain slabs, 1-quad foliage impostors, and diorama props with a quantized 3-band cel illumination ramp and crisp silhouette ink outlines (`DuneCrawler`-inspired aesthetic; prototype reference: `scratch/wave-compute/web/app.js` Mode 5).
- **Lightweight 2.5D Rendering & Hero Mode Preservation:** Commander View prioritizes lightweight 2.5D Light-Glyph, 14-shell parallax grass, and billboard impostor rendering (`eval_canopy_light_glyph`), while `[V]` / `[F5]` preserves instant toggle back to full 3D Hero mode (`Law VIII`).

---

## Verification Checklist
- [x] **[REQ-TURN-01]** Pure C# turn-mode pause/auto-unpause state machine (`IsometricTurnModeController` / `TurnModeState`) in `Chimera.Core` (zero `Godot.*`, deterministic 60Hz tick).
- [x] **[REQ-TURN-02]** BG3-style minimum-distance approach solver (`MinimumAttackRangeApproach` / range-stop pathing) wired before spell/attack execution.
- [x] **[REQ-TURN-03]** Co-op Host-authoritative tick + Host failsafe force-unpause + public-server hotkey-only mode (`CanManualPause = false`).
- [x] **[REQ-TURN-04]** Proximity-gated `CoopTurnBubbleRadius` disabling turn-pause for distant peers + auto-release on bubble exit/disconnect.
- [x] **[REQ-TURN-05]** xUnit behavioral tests in `src/Chimera.Tests/` (with real `Assert.*` checks) + Godot 2D-sprite isometric Commander UI wiring.
- [x] **[REQ-TURN-06]** **Locked 2.5D Isometric Commander View (DuneCrawler Style):** Fixed `35.264°` pitch / `45°` yaw, orthographic/low-FOV, zero camera swing (`CameraController.IsometricFocusLock` + `MainWorld.IsometricTurnMode.cs`) with stylized ink-outline + 3-band cel shading and lightweight 2.5D Light-Glyph / impostor rendering in `[V]` Commander Mode, preserving `[V]`/`[F5]` swap to full 3D Hero mode (see §5).

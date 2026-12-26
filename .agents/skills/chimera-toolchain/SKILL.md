---
name: chimera-toolchain
description: >-
  Operational runbook for the local Project Chimera toolchain (portable .NET 8 SDK, Godot 4.7.2 Mono,
  headless engine verification, and xUnit test runners located in C:\Users\para-\chimera_tools\).
  Use when running builds, tests, Godot headless checks, or diagnosing environment issues.
---

# Project Chimera — Toolchain Runbook

The toolchain for Project Chimera is hosted in portable local directories under `C:\Users\para-\chimera_tools\`.

---

## 1. Environment & PATH Prefix
Dotnet and Godot binaries are registered in the User PATH environment, but new subshell processes may need the environment path prepended.

Always prefix PowerShell commands with:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
```

---

## 2. Standard Commands

### Build & Restore Solution
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
dotnet build Chimera.sln
```

### Run Full Test Suite (Target: 100% Passing, 0 Warnings)
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
dotnet test Chimera.sln
```

### Headless Godot Boot & Proof Capture Verification
Verifies that Godot compiles, loads all C# scripts, loads shaders, initializes the main scene, and boots cleanly without GUI:
```powershell
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose
```
- **Proof Capture CLI Guard (`7d53368b` Step 106):** Never guess `--proof` (nor `PROJECT GOD`'s `--capture-proof` / `--quit-after-proof`); in Project Chimera, always verify exact CLI flags in `MainWorld.ProofArgs.cs`, pass `--capture-<feature>-proof` and `--quit-after=<frames>` (with `=`) or use `scripts/capture_scene_proof.ps1`, and set `NotificationTimeoutSeconds` on backgrounded Godot commands so headless runs never hang indefinitely.

---

## 3. Tool Locations
* **.NET 8.0 SDK:** `C:\Users\para-\chimera_tools\dotnet\dotnet.exe`
* **Godot 4.7.2 Mono:** `C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\`
* **Ollama (Local LLM Director):** `C:\Users\para-\chimera_tools\ollama\`
* **Git:** `C:\Users\para-\chimera_tools\git\`
* **Blockbench:** `C:\Users\para-\chimera_tools\blockbench\`

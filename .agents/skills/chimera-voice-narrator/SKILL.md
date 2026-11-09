---
name: chimera-voice-narrator
description: >-
  Offline audiobook narration and voice adaptation engine for Project Chimera.
  Normalizes markdown, code blocks, and data tables into natural spoken dialogue
  and synthesizes speech via local Ollama rewrites and Windows SAPI / Piper TTS.
---

# Chimera Voice Narrator & Audiobook Engine

This skill governs the conversion of text, session transcripts, telemetry digests, and AI responses into natural, spoken audiobook prose with zero cloud token consumption.

---

## 1. Core Architecture: Two-Stage Pipeline

```
[Raw Markdown / Agent Output]
              │
              ▼
   Stage 1: Normalizer / Rewriter
   ├─ Fast Mode: Smart Regex Normalizer (0 CPU, instant)
   └─ Narrative Mode: Local Ollama (llama3.2:3b / qwen2.5:3b)
              │
              ▼
    [Clean Spoken Prose]
              │
              ▼
   Stage 2: Speech Synthesis Engine
   ├─ Neural (Default): Piper ONNX (Lessac Medium) — 100% Offline, Zero Latency
   └─ Fallback: Windows SAPI (Microsoft Hazel Desktop / Zira)
              │
              ▼
      [Spoken Audio]
```

---

## 2. Text Normalization Rules (Audiobook Formatting)

To prevent robotic reading and gibberish:
- **Code Fences (` ``` `):** Replaced with verbal cues like *"A code snippet is omitted here."*
- **Tables (`|...|`):** Headers and cells converted into narrative descriptive sentences.
- **Dividers (`---`, `===`):** Stripped completely to avoid awkward pauses or dashes.
- **Numbers & Hashes:** Long numeric or hexadecimal identifiers (e.g. `393889...` or Git commit hashes) are condensed to *"reference code"*.
- **Bullets (`-`, `*`):** Converted into continuous prose with natural sentence pauses.

---

## 3. Toolchain & Command Triggers

The narration engine is located in `C:\Users\para-\chimera_tools\`:
- **Piper Neural Binary & Voice Model:** `C:\Users\para-\chimera_tools\piper\`
- **Interactive UI Cockpit:** [`audiobook_hub.html`](file:///C:/Users/para-/chimera_tools/audiobook_hub.html) (one-click browser interface)
- **Background Bridge:** [`chimera_cockpit_bridge.ps1`](file:///C:/Users/para-/chimera_tools/chimera_cockpit_bridge.ps1)
- **Desktop Launcher:** `C:\Users\para-\Desktop\Open Audiobook Cockpit (Edit & Control Voice).bat`

### Running from PowerShell:
```powershell
# Start continuous Clipboard Auto-Reader with local Ollama rewriting:
powershell.exe -ExecutionPolicy Bypass -File "C:\Users\para-\chimera_tools\watch_clipboard.ps1"

# Read clipboard text out loud once:
powershell.exe -ExecutionPolicy Bypass -File "C:\Users\para-\chimera_tools\audiobook_reader.ps1" -FromClipboard

# Read specific text with local Ollama rewording:
powershell.exe -ExecutionPolicy Bypass -File "C:\Users\para-\chimera_tools\audiobook_reader.ps1" -Text "Your text here" -UseOllama
```

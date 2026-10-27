# Chimera Core Staging Sandbox (`src/Staging/`)

This directory is an isolated staging sandbox for deep-dive research and development.

## Staging Rules
1. Subsystems developed in isolated chats (e.g. Dwarf Fortress geology, RimWorld thought trees, Rain World food webs) are authored here first before touching `src/Chimera.Core/`.
2. All experimental structs, math models, research manifests, and local test suites remain in their respective subfolder:
   - `src/Staging/DwarfFortress/`
   - `src/Staging/RimWorldPsychology/`
   - `src/Staging/RainWorldEcology/`
3. Staging code is only migrated into `src/Chimera.Core/` when fully audited and approved by the **`PRINCIPLE SKINNER`** Core Integrator and Committee of Specialists.

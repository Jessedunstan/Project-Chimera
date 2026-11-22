# Isolated Single-Seed Test Game Replicas

This directory houses dedicated one-click launchers for isolated test environments running specific world seeds.

## Seed `3249654f4f44954`
- **Launcher:** `Launch_TestGame_Seed_3249654f4f44954.bat`
- **64-bit Hex Seed:** `0x03249654F4F44954` (Decimal: `226475459341404500`)
- **Mainline Parity:** Executes non-incremental `dotnet build` of `Chimera.sln` on every launch, ensuring it is always an exact replica of the latest local git codebase.
- **Session Isolation:** Player location, camera orientation, and hotbar loadouts are stored in `user://player_session_03249654F4F44954.json`, completely isolated from your default survival worlds.
- **Gameplay Standard:** Full 60Hz discrete tick physics, Dwarven Forge stations, troglodytes, minimap radar, and tactile mining cracking.

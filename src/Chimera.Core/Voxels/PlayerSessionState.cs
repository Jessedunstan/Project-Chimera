using System;

namespace Chimera.Core.Voxels;

/// <summary>
/// Player session state record for world save and resume.
/// Stores exact 3D coordinates, camera view angles, and active hotbar slot.
/// <see cref="HeroBackpackJson"/>: the text of the backpack section of a loaded save (<see cref="PlayerSessionFile"/>); null when
/// the save has none (a version 1 save) or the state was not loaded from a file.
/// </summary>
public readonly record struct PlayerSessionState(
    ulong WorldSeed,
    float PositionX,
    float PositionY,
    float PositionZ,
    float YawRadians,
    float PitchRadians,
    int ActiveHotbarSlot,
    long SavedUnixSeconds,
    string? HeroBackpackJson = null,
    string? OrbName = null)
{
    public static PlayerSessionState CreateNew(ulong seed, float x, float y, float z) =>
        new(seed, x, y, z, 0.0f, 0.0f, 1, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}

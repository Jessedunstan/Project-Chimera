using System;

namespace Chimera.Core.Voxels;

/// <summary>
/// Unmanaged player session state record for world save and resume.
/// Stores exact 3D coordinates, camera view angles, and active hotbar slot.
/// </summary>
public readonly record struct PlayerSessionState(
    ulong WorldSeed,
    float PositionX,
    float PositionY,
    float PositionZ,
    float YawRadians,
    float PitchRadians,
    int ActiveHotbarSlot,
    long SavedUnixSeconds)
{
    public static PlayerSessionState CreateNew(ulong seed, float x, float y, float z) =>
        new(seed, x, y, z, 0.0f, 0.0f, 1, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}

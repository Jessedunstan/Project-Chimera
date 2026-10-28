using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Siege;

/// <summary>
/// Unmanaged projectile state launched by a siege weapon.
/// Carries mass, 3D velocity, and computes total kinetic impact energy deterministically.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfSiegeProjectile
{
    public uint ProjectileId;
    public DfSiegeEngineType Type;
    public ushort MaterialId;
    public float MassKg;
    public Vector3 Position;
    public Vector3 Velocity;
    public bool IsActive;
    public int PenetratedTargetsCount;

    public readonly float Speed => Velocity.Length();
    public readonly float KineticEnergyJoules => 0.5f * MassKg * Velocity.LengthSquared();

    public DfSiegeProjectile(
        uint projectileId,
        DfSiegeEngineType type,
        ushort materialId,
        float massKg,
        Vector3 position,
        Vector3 velocity)
    {
        ProjectileId = projectileId;
        Type = type;
        MaterialId = materialId;
        MassKg = massKg;
        Position = position;
        Velocity = velocity;
        IsActive = true;
        PenetratedTargetsCount = 0;
    }
}

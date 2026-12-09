using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Siege;

/// <summary>
/// Unmanaged projectile state launched by a siege weapon.
/// Carries mass, 3D velocity, and computes total kinetic impact energy deterministically.
/// Unified with UniversalKineticStrikerEngine via ToStrikerGeometry().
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
    public readonly float Momentum => MassKg * Speed;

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

    public static Materials.MaterialId ResolveAuthoritativeMaterialId(ushort rawId)
    {
        if (rawId == DfMaterialManifest.MatGranite) return Materials.MaterialId.RockGranite;
        if (rawId == DfMaterialManifest.MatSteel) return Materials.MaterialId.MetalSteel;
        if (rawId == DfMaterialManifest.MatIron) return Materials.MaterialId.MetalIron;
        var cast = (Materials.MaterialId)rawId;
        return MaterialRegistry.TryGetProperties(cast, out _) ? cast : Materials.MaterialId.RockGranite;
    }

    /// <summary>
    /// Converts this ballistic siege projectile into continuous <see cref="StrikerGeometry"/>
    /// for unified shear stress excavation and anatomical striking.
    /// </summary>
    public readonly StrikerGeometry ToStrikerGeometry()
    {
        var authMat = ResolveAuthoritativeMaterialId(MaterialId);
        return Type switch
        {
            DfSiegeEngineType.Catapult => StrikerGeometry.CreateCatapultBoulder(
                massKg: MassKg,
                velocityMs: Speed,
                contactAreaMm2: 1500.0f,
                sharpnessRatio: 0.02f,
                stoneMaterial: authMat),
            _ => StrikerGeometry.CreateBallistaBolt(
                massKg: MassKg,
                velocityMs: Speed,
                tipAreaMm2: 15.0f,
                sharpnessRatio: 1.15f,
                tipMaterial: authMat)
        };
    }
}

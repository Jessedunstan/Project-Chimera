using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Unmanaged record of a physical collision between a minecart and an entity or terrain obstacle.
/// Zero heap allocations. Pure C# Model-View decoupled kinematics.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfMinecartCollisionEvent
{
    public ushort CartId;
    public int EntityIndex;
    public Vector3 ContactPoint;
    public Vector3 TransferredImpulse;
    public float ImpactSpeed;
    public float ImpactEnergyJoules;
    public float ShearStressKPa;
    public bool CausedDerailment;
    public bool CausedPayloadEjection;

    public DfMinecartCollisionEvent(
        ushort cartId,
        int entityIndex,
        Vector3 contactPoint,
        Vector3 transferredImpulse,
        float impactSpeed,
        float impactEnergyJoules,
        float shearStressKPa,
        bool causedDerailment,
        bool causedPayloadEjection)
    {
        CartId = cartId;
        EntityIndex = entityIndex;
        ContactPoint = contactPoint;
        TransferredImpulse = transferredImpulse;
        ImpactSpeed = impactSpeed;
        ImpactEnergyJoules = impactEnergyJoules;
        ShearStressKPa = shearStressKPa;
        CausedDerailment = causedDerailment;
        CausedPayloadEjection = causedPayloadEjection;
    }
}

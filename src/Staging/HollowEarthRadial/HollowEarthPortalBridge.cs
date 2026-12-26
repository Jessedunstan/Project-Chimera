using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Abyssal;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;

namespace Chimera.Staging.HollowEarthRadial;

/// <summary>
/// Active physical domain for a traveler traversing between the Overworld Test Seed (<c>3249654f4f44954</c>),
/// the Hollow Earth 420m interior cavity, and the 360-degree outer Blue Sea of Mana Lake.
/// </summary>
public enum HollowEarthRealmDomain : byte
{
    Overworld = 0,
    HollowEarthInterior = 1,
    HollowEarthOuterManaSea = 2
}

/// <summary>
/// Crossing event classification returned by <see cref="HollowEarthPortalBridge"/>.
/// </summary>
public enum HollowEarthCrossingKind : byte
{
    None = 0,
    OverworldToHollowPortal = 1,
    HollowToOverworldPortal = 2,
    AbyssalManaLakeToOuterManaSea = 3,
    OuterManaSeaToOverworldExit = 4
}

/// <summary>
/// Unmanaged descriptor for a single massive, high-luminance portal anchor in either the Overworld
/// or the Hollow Earth interior shell.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthPortalAnchor
{
    public readonly Vector3 Position;
    public readonly Vector3 LocalUp;
    public readonly Vector3 Forward;
    public readonly Vector3 Right;
    public readonly float PortalRadiusMeters;
    public readonly float BeaconHeightMeters;
    public readonly float EmissiveIntensity;
    public readonly float GravitySign;

    public HollowEarthPortalAnchor(
        Vector3 position,
        Vector3 localUp,
        Vector3 forward,
        Vector3 right,
        float portalRadiusMeters,
        float beaconHeightMeters,
        float emissiveIntensity,
        float gravitySign = 1.0f)
    {
        Position = position;
        LocalUp = localUp;
        Forward = forward;
        Right = right;
        PortalRadiusMeters = MathF.Max(HollowEarthPortalBeacon.MinPortalRadiusMeters, portalRadiusMeters);
        BeaconHeightMeters = MathF.Max(HollowEarthPortalBeacon.MinBeaconHeightMeters, beaconHeightMeters);
        EmissiveIntensity = MathF.Max(HollowEarthPortalBeacon.MinEmissiveIntensity, emissiveIntensity);
        GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
    }
}

/// <summary>
/// Unmanaged bidirectional portal &amp; abyssal mana-lake crossing beacon linking the Overworld Test Seed
/// (<c>3249654f4f44954</c>) near <c>(0, surfaceY, 0)</c> to its massive twin inside the Hollow Earth
/// inner shell and the surrounding 360-degree outer Blue Sea of Mana Lake.
/// Zero Godot references; 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthPortalBeacon
{
    public const float MinPortalRadiusMeters = 8.0f;
    public const float MinBeaconHeightMeters = 24.0f;
    public const float MinEmissiveIntensity = 12.0f;
    public const float DefaultPortalRadiusMeters = 10.0f;
    public const float DefaultBeaconHeightMeters = 32.0f;
    public const float DefaultEmissiveIntensity = 18.0f;
    public const float DefaultClearanceMeters = 2.0f;
    public const ulong DefaultCooldownTicks = 90UL;

    public readonly ulong Seed;
    public readonly HollowSphereConfig HollowConfig;
    public readonly AbyssalManaLayerSettings AbyssalSettings;
    public readonly HollowEarthPortalAnchor OverworldAnchor;
    public readonly HollowEarthPortalAnchor HollowEarthAnchor;
    public readonly float OverworldSurfaceY;
    public readonly float PortalRadiusMeters;
    public readonly float BeaconHeightMeters;
    public readonly float EmissiveIntensity;
    public readonly ulong CooldownTicks;

    public HollowEarthPortalBeacon(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        HollowSphereConfig? hollowConfig = null,
        AbyssalManaLayerSettings? abyssalSettings = null,
        Vector2 overworldOriginXZ = default,
        Vector3? hollowPortalRadialDir = null,
        float portalRadiusMeters = DefaultPortalRadiusMeters,
        float beaconHeightMeters = DefaultBeaconHeightMeters,
        float emissiveIntensity = DefaultEmissiveIntensity,
        ulong cooldownTicks = DefaultCooldownTicks)
    {
        Seed = seed == 0UL ? HollowEarthSeedMirror.CanonicalTestSeed : seed;
        HollowConfig = hollowConfig ?? HollowSphereConfig.CreateFullScale(Seed);
        AbyssalSettings = abyssalSettings ?? AbyssalManaLayerSettings.Default;
        PortalRadiusMeters = MathF.Max(MinPortalRadiusMeters, portalRadiusMeters);
        BeaconHeightMeters = MathF.Max(MinBeaconHeightMeters, beaconHeightMeters);
        EmissiveIntensity = MathF.Max(MinEmissiveIntensity, emissiveIntensity);
        CooldownTicks = Math.Max(1UL, cooldownTicks);

        OverworldSurfaceY = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(
            Seed,
            overworldOriginXZ.X,
            overworldOriginXZ.Y);

        Vector3 overworldPos = new(overworldOriginXZ.X, OverworldSurfaceY, overworldOriginXZ.Y);
        OverworldAnchor = new HollowEarthPortalAnchor(
            position: overworldPos,
            localUp: Vector3.UnitY,
            forward: Vector3.UnitZ,
            right: Vector3.UnitX,
            portalRadiusMeters: PortalRadiusMeters,
            beaconHeightMeters: BeaconHeightMeters,
            emissiveIntensity: EmissiveIntensity,
            gravitySign: 1.0f);

        Vector3 rawDir = hollowPortalRadialDir ?? -Vector3.UnitY;
        float dirLenSq = rawDir.LengthSquared();
        Vector3 radialDir = (float.IsFinite(dirLenSq) && dirLenSq > 1e-8f)
            ? rawDir / MathF.Sqrt(dirLenSq)
            : -Vector3.UnitY;

        float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in HollowConfig, radialDir);
        float anchorR = MathF.Max(4.0f, MathF.Min(HollowConfig.InnerRadius, localInnerR) - DefaultClearanceMeters);
        Vector3 hollowPos = HollowConfig.SphereCenter + (radialDir * anchorR);

        RadialGravityCollider.ComputeGravityAndUp(
            hollowPos,
            HollowConfig.SphereCenter,
            -Vector3.UnitY,
            out _,
            out Vector3 hollowUp,
            gravitySign: 1.0f);
        RadialGravityCollider.UpdateTangentFrame(
            hollowUp,
            hollowUp,
            Vector3.Zero,
            out Vector3 hollowFwd,
            out Vector3 hollowRight);

        HollowEarthAnchor = new HollowEarthPortalAnchor(
            position: hollowPos,
            localUp: hollowUp,
            forward: hollowFwd,
            right: hollowRight,
            portalRadiusMeters: PortalRadiusMeters,
            beaconHeightMeters: BeaconHeightMeters,
            emissiveIntensity: EmissiveIntensity,
            gravitySign: 1.0f);
    }

    public static HollowEarthPortalBeacon CreateFullScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3? hollowPortalRadialDir = null) =>
        new(
            seed: seed,
            hollowConfig: HollowSphereConfig.CreateFullScale(seed),
            abyssalSettings: AbyssalManaLayerSettings.Default,
            overworldOriginXZ: Vector2.Zero,
            hollowPortalRadialDir: hollowPortalRadialDir);
}

/// <summary>
/// Unmanaged per-traveler portal &amp; mana-lake crossing state for 0-byte steady-state 60Hz ticks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HollowEarthPortalTravelerState
{
    public HollowEarthRealmDomain Domain;
    public HollowEarthCrossingKind LastCrossingKind;
    public float GravitySign;
    public ulong CooldownUntilTick;
    public ulong LastCrossingTick;
    public int TotalCrossings;

    public static HollowEarthPortalTravelerState CreateInOverworld(ulong initialTick = 0UL) => new()
    {
        Domain = HollowEarthRealmDomain.Overworld,
        LastCrossingKind = HollowEarthCrossingKind.None,
        GravitySign = 1.0f,
        CooldownUntilTick = initialTick,
        LastCrossingTick = 0UL,
        TotalCrossings = 0
    };
}

/// <summary>
/// Unmanaged receipt emitted when a traveler crosses a portal or the abyssal mana lake boundary.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowEarthPortalTransition
{
    public readonly bool Teleported;
    public readonly HollowEarthCrossingKind Kind;
    public readonly HollowEarthRealmDomain TargetDomain;
    public readonly Vector3 DestinationPosition;
    public readonly Vector3 DestinationVelocity;
    public readonly Vector3 LocalUp;
    public readonly Vector3 Forward;
    public readonly Vector3 Right;
    public readonly float GravitySign;
    public readonly float ClearanceMeters;

    public HollowEarthPortalTransition(
        bool teleported,
        HollowEarthCrossingKind kind,
        HollowEarthRealmDomain targetDomain,
        Vector3 destinationPosition,
        Vector3 destinationVelocity,
        Vector3 localUp,
        Vector3 forward,
        Vector3 right,
        float gravitySign,
        float clearanceMeters)
    {
        Teleported = teleported;
        Kind = kind;
        TargetDomain = targetDomain;
        DestinationPosition = destinationPosition;
        DestinationVelocity = destinationVelocity;
        LocalUp = localUp;
        Forward = forward;
        Right = right;
        GravitySign = gravitySign;
        ClearanceMeters = clearanceMeters;
    }
}

/// <summary>
/// Pure C# bidirectional portal &amp; abyssal Pure Blue Mana Lake crossing evaluator linking the Overworld
/// Test Seed (<c>3249654f4f44954</c>) and the Hollow Earth 420m sphere + 500m..540m outer Blue Sea of Mana.
/// Zero Godot references; 0-byte steady-state GC allocation.
/// </summary>
public static class HollowEarthPortalBridge
{
    private const float OuterManaSeaInnerMarginMeters = 12.0f;
    private const float OuterManaSeaExitRimThicknessMeters = 4.0f;

    /// <summary>
    /// Returns true if <paramref name="position"/> lies inside the cylindrical beacon trigger volume
    /// of <paramref name="anchor"/> along its <see cref="HollowEarthPortalAnchor.LocalUp"/> axis.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsInsidePortalTrigger(Vector3 position, in HollowEarthPortalAnchor anchor)
    {
        Vector3 delta = position - anchor.Position;
        float axial = Vector3.Dot(delta, anchor.LocalUp);
        if (!float.IsFinite(axial) || axial < -2.0f || axial > anchor.BeaconHeightMeters)
        {
            return false;
        }

        Vector3 radial = delta - (anchor.LocalUp * axial);
        float radialSq = radial.LengthSquared();
        return float.IsFinite(radialSq) && radialSq <= (anchor.PortalRadiusMeters * anchor.PortalRadiusMeters);
    }

    /// <summary>
    /// Evaluates bidirectional portal crossing between the Overworld <c>(0, surfaceY, 0)</c> beacon
    /// and the Hollow Earth twin beacon oriented along <c>localUp = -gDir</c>.
    /// Applies 2-block inward clearance (<c>-gDir</c>) and <c>GravitySign = +1f</c> on Overworld -&gt; Hollow Earth,
    /// and 2-block <c>+Y</c> clearance on Hollow Earth -&gt; Overworld. Allocates 0 bytes.
    /// </summary>
    public static bool TryEvaluatePortalCrossing(
        in HollowEarthPortalBeacon beacon,
        ulong microTickIndex,
        ref HollowEarthPortalTravelerState traveler,
        ref RadialBodyState body,
        out HollowEarthPortalTransition transition)
    {
        if (microTickIndex < traveler.CooldownUntilTick)
        {
            transition = default;
            return false;
        }

        if (traveler.Domain == HollowEarthRealmDomain.Overworld &&
            IsInsidePortalTrigger(body.Position, in beacon.OverworldAnchor))
        {
            Vector3 destPos = beacon.HollowEarthAnchor.Position +
                              (beacon.HollowEarthAnchor.LocalUp * HollowEarthPortalBeacon.DefaultClearanceMeters);

            ApplyTransitionToBody(
                ref body,
                destPos,
                beacon.HollowEarthAnchor.LocalUp,
                beacon.HollowEarthAnchor.Forward,
                beacon.HollowEarthAnchor.Right);

            traveler.Domain = HollowEarthRealmDomain.HollowEarthInterior;
            traveler.LastCrossingKind = HollowEarthCrossingKind.OverworldToHollowPortal;
            traveler.GravitySign = 1.0f;
            traveler.LastCrossingTick = microTickIndex;
            traveler.CooldownUntilTick = microTickIndex + beacon.CooldownTicks;
            traveler.TotalCrossings++;

            transition = new HollowEarthPortalTransition(
                teleported: true,
                kind: HollowEarthCrossingKind.OverworldToHollowPortal,
                targetDomain: HollowEarthRealmDomain.HollowEarthInterior,
                destinationPosition: destPos,
                destinationVelocity: Vector3.Zero,
                localUp: beacon.HollowEarthAnchor.LocalUp,
                forward: beacon.HollowEarthAnchor.Forward,
                right: beacon.HollowEarthAnchor.Right,
                gravitySign: 1.0f,
                clearanceMeters: HollowEarthPortalBeacon.DefaultClearanceMeters);
            return true;
        }

        if ((traveler.Domain == HollowEarthRealmDomain.HollowEarthInterior ||
             traveler.Domain == HollowEarthRealmDomain.HollowEarthOuterManaSea) &&
            IsInsidePortalTrigger(body.Position, in beacon.HollowEarthAnchor))
        {
            Vector3 destPos = beacon.OverworldAnchor.Position +
                              (Vector3.UnitY * HollowEarthPortalBeacon.DefaultClearanceMeters);

            ApplyTransitionToBody(
                ref body,
                destPos,
                beacon.OverworldAnchor.LocalUp,
                beacon.OverworldAnchor.Forward,
                beacon.OverworldAnchor.Right);

            traveler.Domain = HollowEarthRealmDomain.Overworld;
            traveler.LastCrossingKind = HollowEarthCrossingKind.HollowToOverworldPortal;
            traveler.GravitySign = 1.0f;
            traveler.LastCrossingTick = microTickIndex;
            traveler.CooldownUntilTick = microTickIndex + beacon.CooldownTicks;
            traveler.TotalCrossings++;

            transition = new HollowEarthPortalTransition(
                teleported: true,
                kind: HollowEarthCrossingKind.HollowToOverworldPortal,
                targetDomain: HollowEarthRealmDomain.Overworld,
                destinationPosition: destPos,
                destinationVelocity: Vector3.Zero,
                localUp: beacon.OverworldAnchor.LocalUp,
                forward: beacon.OverworldAnchor.Forward,
                right: beacon.OverworldAnchor.Right,
                gravitySign: 1.0f,
                clearanceMeters: HollowEarthPortalBeacon.DefaultClearanceMeters);
            return true;
        }

        transition = default;
        return false;
    }

    /// <summary>
    /// Classifies the Overworld 2+ mile abyssal stratum at <paramref name="(worldX, worldY, worldZ)"/>
    /// using identical deterministic rules to <see cref="AbyssalManaLayerEngine.SampleStratum"/> with 0 heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static AbyssalStratumZone ClassifyOverworldAbyssalZone(
        ulong seed,
        int worldX,
        int worldY,
        int worldZ,
        int surfaceY,
        in AbyssalManaLayerSettings settings)
    {
        float magmaTopY = AbyssalManaLayerEngine.GetAbyssalMagmaHorizonWorldY(surfaceY, in settings);
        float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in settings);
        float barrierTopY = AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in settings);
        float barrierBottomY = barrierTopY - ((settings.BarrierWallCount - 1) * settings.BarrierSpacingMeters);

        if (worldY > magmaTopY + 16.0f)
        {
            return AbyssalStratumZone.AboveAbyss;
        }

        if (worldY <= barrierTopY + 0.5f)
        {
            for (int w = 0; w < settings.BarrierWallCount; w++)
            {
                float wallY = barrierTopY - (w * settings.BarrierSpacingMeters);
                if (MathF.Abs(worldY - wallY) <= 0.5f)
                {
                    return AbyssalStratumZone.TripleBarrier;
                }
            }

            return worldY >= barrierBottomY - 0.5f
                ? AbyssalStratumZone.BarrierInterstice
                : AbyssalStratumZone.BelowMapBottom;
        }

        if (worldY <= lakeTopY)
        {
            return AbyssalStratumZone.PureManaLake;
        }

        if (worldY <= magmaTopY)
        {
            float poolNoise = DeterministicNoise3D.Noise2D(seed ^ 0x41425953UL, worldX * 0.05f, worldZ * 0.05f);
            return poolNoise > -0.28f
                ? AbyssalStratumZone.AbyssalMagma
                : AbyssalStratumZone.AbyssalCrustRock;
        }

        return AbyssalStratumZone.AbyssalCavernAir;
    }

    /// <summary>
    /// Computes the valid radial arrival band <c>[minR, maxR]</c> inside the outer Blue Sea of Mana Lake
    /// (<c>[OuterRadius + 12m, ManaSeaOuterRadius - 12m]</c> = <c>[512m, 528m]</c> in <see cref="HollowSphereConfig.CreateFullScale"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeOuterManaSeaArrivalBand(
        in HollowSphereConfig config,
        out float minRadius,
        out float maxRadius)
    {
        float bandWidth = MathF.Max(0.0f, config.ManaSeaOuterRadius - config.OuterRadius);
        float margin = bandWidth >= (OuterManaSeaInnerMarginMeters * 2.0f)
            ? OuterManaSeaInnerMarginMeters
            : bandWidth * 0.25f;
        minRadius = config.OuterRadius + margin;
        maxRadius = config.ManaSeaOuterRadius - margin;
    }

    /// <summary>
    /// Evaluates Abyssal Pure Blue Mana Lake &lt;-&gt; Outer Hollow Earth Blue Mana Sea crossing.
    /// Swimming in Overworld <see cref="AbyssalStratumZone.PureManaLake"/> (underneath <see cref="AbyssalStratumZone.AbyssalMagma"/>)
    /// teleports the traveler into the outer Blue Sea of Mana (<c>OuterRadius + 12m .. ManaSeaOuterRadius - 12m</c>)
    /// with <c>GravitySign = +1f</c> and radial orientation. Swimming out to the outer rim of the Blue Sea of Mana
    /// after <see cref="HollowEarthPortalBeacon.CooldownTicks"/> exits cleanly back to the Overworld portal.
    /// Allocates 0 bytes.
    /// </summary>
    public static bool TryEvaluateManaLakeCrossing(
        in HollowEarthPortalBeacon beacon,
        ulong microTickIndex,
        ref HollowEarthPortalTravelerState traveler,
        ref RadialBodyState body,
        out HollowEarthPortalTransition transition)
    {
        if (microTickIndex < traveler.CooldownUntilTick || !beacon.HollowConfig.HasManaSea)
        {
            transition = default;
            return false;
        }

        if (traveler.Domain == HollowEarthRealmDomain.Overworld)
        {
            int wx = (int)MathF.Floor(body.Position.X);
            int wy = (int)MathF.Floor(body.Position.Y);
            int wz = (int)MathF.Floor(body.Position.Z);
            int surfaceY = (int)MathF.Round(beacon.OverworldSurfaceY);

            AbyssalStratumZone zone = ClassifyOverworldAbyssalZone(
                beacon.Seed,
                wx,
                wy,
                wz,
                surfaceY,
                in beacon.AbyssalSettings);

            if (zone != AbyssalStratumZone.PureManaLake)
            {
                transition = default;
                return false;
            }

            float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in beacon.AbyssalSettings);
            float barrierTopY = AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in beacon.AbyssalSettings);
            float lakeThickness = MathF.Max(1.0f, lakeTopY - barrierTopY);
            float depthT = Math.Clamp((lakeTopY - body.Position.Y) / lakeThickness, 0.0f, 1.0f);

            ComputeOuterManaSeaArrivalBand(in beacon.HollowConfig, out float minBandR, out float maxBandR);
            float arrivalR = minBandR + ((maxBandR - minBandR) * (0.25f + (0.5f * depthT)));

            // Map Overworld (X, Z) continuously onto the 360-degree Hollow Earth sphere.
            float horizSq = (body.Position.X * body.Position.X) + (body.Position.Z * body.Position.Z);
            float horizDist = horizSq > 1e-6f ? MathF.Sqrt(horizSq) : 0.0f;
            float theta = horizDist > 1e-3f ? MathF.Atan2(body.Position.Z, body.Position.X) : 0.0f;
            float arcAngle = MathF.Min(MathF.PI, horizDist / MathF.Max(1.0f, beacon.HollowConfig.OuterRadius));
            float sinArc = MathF.Sin(arcAngle);

            Vector3 radialDir = new(
                sinArc * MathF.Cos(theta),
                -MathF.Cos(arcAngle),
                sinArc * MathF.Sin(theta));
            float dirLenSq = radialDir.LengthSquared();
            radialDir = dirLenSq > 1e-8f ? radialDir / MathF.Sqrt(dirLenSq) : -Vector3.UnitY;

            Vector3 destPos = beacon.HollowConfig.SphereCenter + (radialDir * arrivalR);

            RadialGravityCollider.ComputeGravityAndUp(
                destPos,
                beacon.HollowConfig.SphereCenter,
                -Vector3.UnitY,
                out _,
                out Vector3 localUp,
                gravitySign: 1.0f);
            RadialGravityCollider.UpdateTangentFrame(
                localUp,
                body.Up,
                body.Forward,
                out Vector3 fwd,
                out Vector3 right);

            ApplyTransitionToBody(ref body, destPos, localUp, fwd, right);

            traveler.Domain = HollowEarthRealmDomain.HollowEarthOuterManaSea;
            traveler.LastCrossingKind = HollowEarthCrossingKind.AbyssalManaLakeToOuterManaSea;
            traveler.GravitySign = 1.0f;
            traveler.LastCrossingTick = microTickIndex;
            traveler.CooldownUntilTick = microTickIndex + beacon.CooldownTicks;
            traveler.TotalCrossings++;

            transition = new HollowEarthPortalTransition(
                teleported: true,
                kind: HollowEarthCrossingKind.AbyssalManaLakeToOuterManaSea,
                targetDomain: HollowEarthRealmDomain.HollowEarthOuterManaSea,
                destinationPosition: destPos,
                destinationVelocity: Vector3.Zero,
                localUp: localUp,
                forward: fwd,
                right: right,
                gravitySign: 1.0f,
                clearanceMeters: arrivalR - beacon.HollowConfig.OuterRadius);
            return true;
        }

        if (traveler.Domain == HollowEarthRealmDomain.HollowEarthOuterManaSea)
        {
            Vector3 offset = body.Position - beacon.HollowConfig.SphereCenter;
            float r = offset.Length();
            float exitRimMinR = beacon.HollowConfig.ManaSeaOuterRadius - OuterManaSeaExitRimThicknessMeters;
            float exitRimMaxR = beacon.HollowConfig.ManaSeaOuterRadius + OuterManaSeaExitRimThicknessMeters;

            if (r >= exitRimMinR && r <= exitRimMaxR)
            {
                Vector3 destPos = beacon.OverworldAnchor.Position +
                                  (Vector3.UnitY * HollowEarthPortalBeacon.DefaultClearanceMeters);

                ApplyTransitionToBody(
                    ref body,
                    destPos,
                    beacon.OverworldAnchor.LocalUp,
                    beacon.OverworldAnchor.Forward,
                    beacon.OverworldAnchor.Right);

                traveler.Domain = HollowEarthRealmDomain.Overworld;
                traveler.LastCrossingKind = HollowEarthCrossingKind.OuterManaSeaToOverworldExit;
                traveler.GravitySign = 1.0f;
                traveler.LastCrossingTick = microTickIndex;
                traveler.CooldownUntilTick = microTickIndex + beacon.CooldownTicks;
                traveler.TotalCrossings++;

                transition = new HollowEarthPortalTransition(
                    teleported: true,
                    kind: HollowEarthCrossingKind.OuterManaSeaToOverworldExit,
                    targetDomain: HollowEarthRealmDomain.Overworld,
                    destinationPosition: destPos,
                    destinationVelocity: Vector3.Zero,
                    localUp: beacon.OverworldAnchor.LocalUp,
                    forward: beacon.OverworldAnchor.Forward,
                    right: beacon.OverworldAnchor.Right,
                    gravitySign: 1.0f,
                    clearanceMeters: HollowEarthPortalBeacon.DefaultClearanceMeters);
                return true;
            }
        }

        transition = default;
        return false;
    }

    /// <summary>
    /// Evaluates both portal beacon crossing and abyssal Pure Blue Mana Lake crossing in a single 0-byte GC call.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryEvaluateCrossing(
        in HollowEarthPortalBeacon beacon,
        ulong microTickIndex,
        ref HollowEarthPortalTravelerState traveler,
        ref RadialBodyState body,
        out HollowEarthPortalTransition transition)
    {
        if (TryEvaluatePortalCrossing(in beacon, microTickIndex, ref traveler, ref body, out transition))
        {
            return true;
        }

        return TryEvaluateManaLakeCrossing(in beacon, microTickIndex, ref traveler, ref body, out transition);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyTransitionToBody(
        ref RadialBodyState body,
        Vector3 destPosition,
        Vector3 localUp,
        Vector3 forward,
        Vector3 right)
    {
        body.Position = destPosition;
        body.Velocity = Vector3.Zero;
        body.Up = localUp;
        body.Forward = forward;
        body.Right = right;
        body.SurfaceNormal = localUp;
        body.Flags = RadialCollisionFlags.None;
    }
}

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Physics;

namespace Chimera.Core.Ecology;

public enum SkyCreatureKind : byte
{
    SoarManta = 0,     // Agile personal air-nomad glider mount
    SkyLeviathan = 1   // Massive Malachor-gland colossus supporting a buildable nomad deck
}

/// <summary>
/// Unmanaged 64-byte state for an autonomous soaring air creature (rideable &amp; buildable mobile sky-base).
/// Uses <see cref="MalachorMagneticBuoyancyEngine"/> for natural altitude equilibrium.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SkyCreatureState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float HeadingRad;
    public float WingPhaseRad;
    public float DryMassKg;
    public float MalachorGlandMassKg;
    public float DeckPayloadMassKg;
    public float TargetCruiseAltitudeM;
    public uint EntityId;
    public SkyCreatureKind Kind;
    public byte IsRiderMounted;
    public byte HasNomadDeckBuilt;
    public byte AddedDeckBlockCount;

    public readonly float TotalMassKg => DryMassKg + MalachorGlandMassKg + DeckPayloadMassKg;

    /// <summary>World-space anchor for riding or building an air-nomad base deck atop the creature's back.</summary>
    public readonly Vector3 DorsalDeckAnchor => Position + new Vector3(0f, Kind == SkyCreatureKind.SkyLeviathan ? 2.6f : 1.1f, 0f);
}

/// <summary>
/// Pure C# Sky Creature Ecology, Thermal Soaring, Mount &amp; Mobile Base Deck Engine (0-byte steady-state GC).
/// </summary>
public sealed class SkyCreatureEcologyEngine
{
    public const float FixedDt = 1.0f / 60.0f;

    private readonly SkyCreatureState[] _creatures;
    private readonly CreatureEcologyVitality[] _vitalities;
    private int _count;

    public int CreatureCount => _count;
    public ReadOnlySpan<SkyCreatureState> Creatures => _creatures.AsSpan(0, _count);
    public ReadOnlySpan<CreatureEcologyVitality> Vitalities => _vitalities.AsSpan(0, _count);

    public SkyCreatureEcologyEngine(int capacity = 32)
    {
        int cap = Math.Max(4, capacity);
        _creatures = new SkyCreatureState[cap];
        _vitalities = new CreatureEcologyVitality[cap];
    }

    public int SpawnCreature(SkyCreatureKind kind, Vector3 startPos, float headingRad = 0f)
    {
        if (_count >= _creatures.Length) return -1;
        float dryMass = kind == SkyCreatureKind.SkyLeviathan ? 18_000f : 320f;
        // Malachor V ballast glands naturally balance the creature in the sky archipelago [145m..175m]
        float glandMass = kind == SkyCreatureKind.SkyLeviathan ? 4_200f : 72f;
        float eqAlt = MalachorMagneticBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(glandMass, dryMass + glandMass);

        int id = _count++;
        _creatures[id] = new SkyCreatureState
        {
            EntityId = (uint)(id + 1),
            Kind = kind,
            Position = startPos,
            Velocity = new Vector3(MathF.Cos(headingRad) * 6f, 0f, MathF.Sin(headingRad) * 6f),
            HeadingRad = headingRad,
            WingPhaseRad = id * 1.1f,
            DryMassKg = dryMass,
            MalachorGlandMassKg = glandMass,
            DeckPayloadMassKg = 0f,
            TargetCruiseAltitudeM = eqAlt,
            IsRiderMounted = 0,
            HasNomadDeckBuilt = (byte)(kind == SkyCreatureKind.SkyLeviathan ? 1 : 0)
        };
        return id;
    }

    public bool TryMountRider(int index, bool mount)
    {
        if ((uint)index >= (uint)_count) return false;
        _creatures[index].IsRiderMounted = (byte)(mount ? 1 : 0);
        return true;
    }

    public bool TeleportCreature(int index, Vector3 pos)
    {
        if ((uint)index >= (uint)_count) return false;
        _creatures[index].Position = pos;
        return true;
    }

    public int FindNearestCreature(Vector3 pos, float maxRadiusM)
    {
        int bestIdx = -1;
        float bestDistSq = maxRadiusM * maxRadiusM;
        for (int i = 0; i < _count; i++)
        {
            float d2 = Vector3.DistanceSquared(_creatures[i].Position, pos);
            if (d2 <= bestDistSq)
            {
                bestDistSq = d2;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    public bool TryExpandNomadDeck(int index, float addedStructureMassKg)
    {
        if ((uint)index >= (uint)_count || addedStructureMassKg <= 0f) return false;
        ref var c = ref _creatures[index];
        c.DeckPayloadMassKg += addedStructureMassKg;
        c.HasNomadDeckBuilt = 1;
        if (c.AddedDeckBlockCount < 24) c.AddedDeckBlockCount++;
        // Adding base structures lowers equilibrium altitude until more Malachor V ballast is added!
        c.TargetCruiseAltitudeM = MalachorMagneticBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(c.MalachorGlandMassKg, c.TotalMassKg);
        return true;
    }

    public void StepMicroTick(ulong microTickIndex, float riderThrottle = 0f, float riderTurnInput = 0f, Chimera.Core.Voxels.VoxelWorld? world = null, float riderClimbInput = 0f)
    {
        for (int i = 0; i < _count; i++)
        {
            ref var c = ref _creatures[i];
            c.WingPhaseRad += (c.Kind == SkyCreatureKind.SkyLeviathan ? 1.8f : 4.2f) * FixedDt;

            // Autonomous gentle thermal-circling OR rider steering
            float turnRate = c.IsRiderMounted != 0 ? riderTurnInput * 1.35f : 0.12f;
            c.HeadingRad += turnRate * FixedDt;

            float cruiseSpeed = c.Kind == SkyCreatureKind.SkyLeviathan ? 4.5f : 11.5f;
            if (c.IsRiderMounted != 0) cruiseSpeed += riderThrottle * 6.0f;

            Vector3 desiredHoriz = new(MathF.Cos(c.HeadingRad) * cruiseSpeed, 0f, MathF.Sin(c.HeadingRad) * cruiseSpeed);
            c.Velocity.X += (desiredHoriz.X - c.Velocity.X) * (2.5f * FixedDt);
            c.Velocity.Z += (desiredHoriz.Z - c.Velocity.Z) * (2.5f * FixedDt);

            // Real Malachor V magnetic gland buoyancy + gentle wing thermal lift
            var mag = MalachorMagneticBuoyancyEngine.EvaluateCarriedBuoyancy(
                c.DryMassKg + c.DeckPayloadMassKg,
                c.MalachorGlandMassKg,
                c.Position.Y);

            float wingThermalLift = MathF.Sin(c.WingPhaseRad) * 1.2f;
            float climbAccel = c.IsRiderMounted != 0 ? riderClimbInput * 14.0f : 0f;
            c.Velocity.Y += (mag.NetVerticalAccelMs2 + wingThermalLift + climbAccel) * FixedDt;
            c.Velocity.Y *= 0.95f;

            // Multi-point AABB voxel terrain collision avoidance against floating Malachor V islands
            if (world != null)
            {
                float halfSpan = c.Kind == SkyCreatureKind.SkyLeviathan ? 4.0f : 1.8f;
                Vector3 fwd = new Vector3(MathF.Cos(c.HeadingRad), 0f, MathF.Sin(c.HeadingRad));
                Vector3 right = new Vector3(-fwd.Z, 0f, fwd.X);
                Vector3 baseProbe = c.Position + c.Velocity * (FixedDt * 8.0f);

                bool blocked =
                    IsVoxelSolidAt(world, baseProbe + fwd * halfSpan) ||
                    IsVoxelSolidAt(world, baseProbe + right * halfSpan) ||
                    IsVoxelSolidAt(world, baseProbe - right * halfSpan);

                if (blocked)
                {
                    c.HeadingRad += 0.65f * FixedDt;
                    c.Velocity.Y = MathF.Max(c.Velocity.Y, 3.8f);
                    c.Velocity.X *= -0.35f;
                    c.Velocity.Z *= -0.35f;
                }
            }

            c.Position += c.Velocity * FixedDt;
        }
    }

    private static bool IsVoxelSolidAt(Chimera.Core.Voxels.VoxelWorld world, Vector3 p)
    {
        return world.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)).IsSolid;
    }
}

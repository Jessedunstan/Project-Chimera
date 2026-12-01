using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Contracts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

public enum StructuralJointType : byte
{
    Hinge = 0,              // Barn doors, shutters, gates (strong shear along pin, weak blast tear-out)
    MortiseTenonTimber = 1, // Wooden beams, trusses, framing (flexes under bending, snaps under high torque)
    MasonryMortar = 2,      // Stone/brick walls (high compression, brittle tension/shear)
    SteelBolt = 3           // High-tensile structural anchor
}

/// <summary>
/// Unmanaged Detonate-style architectural rigid body component (barn door, beam, stone pillar, wall panel)
/// coupled with a Teardown-style 64-byte Copy-on-Write MicroVoxelBrick8x8x8 for local carving and shatter.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct StructuralBody
{
    public int Id;
    public Vector3 Position;
    public Vector3 Velocity;
    public Quaternion Orientation;
    public Vector3 AngularVelocity;
    public Vector3 HalfExtents;
    public Vector3 PrimaryNormal; // Used for blast overpressure surface-area integration (e.g., barn door face)
    public float BaseMassKg;
    public MaterialId Material;
    public bool IsStaticAnchor;
    public bool IsActive;
    public bool IsSupportedByGraph;
    public int MicroVoxelCount;
    public MicroVoxelBrick8x8x8 MicroBrick;

    public readonly float EffectiveMassKg => MathF.Max(0.5f, BaseMassKg * (MicroVoxelCount / 512.0f));

    /// <summary>
    /// Projected panel area facing a blast wave direction for realistic Detonate-style overpressure ripping.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float ComputeExposedAreaM2(Vector3 blastDirectionNormalized)
    {
        float wx = HalfExtents.X * 2.0f;
        float wy = HalfExtents.Y * 2.0f;
        float wz = HalfExtents.Z * 2.0f;
        Vector3 worldNormal = Vector3.Transform(PrimaryNormal, Orientation);
        float faceDot = MathF.Abs(Vector3.Dot(worldNormal, blastDirectionNormalized));
        float mainPanelArea = MathF.Max(wx * wy, MathF.Max(wy * wz, wx * wz));
        float crossSectionFloor = MathF.Min(wx * wy, MathF.Min(wy * wz, wx * wz));
        return crossSectionFloor + (mainPanelArea - crossSectionFloor) * faceDot;
    }
}

/// <summary>
/// Breakable Detonate-style structural joint connecting two bodies with real tension, shear, and bending limits.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct StructuralJoint
{
    public int BodyA;
    public int BodyB;
    public Vector3 AnchorWorldPos;
    public StructuralJointType Type;
    public float MaxTensileForceN;
    public float MaxShearForceN;
    public float MaxBendingTorqueNm;
    public float LastStressRatio;
    public bool IsBroken;
}

/// <summary>
/// Tiered debris particle emitted when micro-voxels shatter on high-energy impact or blast carving.
/// Consumed directly by Godot MultiMeshInstance3D (zero rigid-body solver cost).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct MicroDebrisParticle
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public MaterialId Material;
    public float ScaleMeters;
    public float AgeSeconds;
    public bool IsActive;
}

/// <summary>
/// Hybrid Detonate (Wildebeest Games) x Teardown (Tuxedo Labs) Structural Destruction & Micro-Voxel Physics Engine.
/// - Detonate layer: Real gravity load-bearing stress graph, breakable joints/hinges, and blast shockwave
///   overpressure integration (rips intact barn doors off hinges and snaps overloaded beams under weight).
/// - Teardown layer: 64-byte Copy-on-Write 8x8x8 (12.5cm) micro-voxel carving + bitwise flood-fill shatter
///   when flying bodies slam into terrain or sustain direct explosive trauma.
/// Zero steady-state heap allocations; pure C# Model-View isolated.
/// </summary>
public sealed class DetonateStructuralJointEngine : ISimulationTickable
{
    public const float GravityMs2 = 9.81f;
    public const float FixedDeltaSeconds = 1.0f / 60.0f;

    private readonly StructuralBody[] _bodies;
    private readonly StructuralJoint[] _joints;
    private readonly MicroDebrisParticle[] _debris;
    private readonly int[] _bfsQueue;
    private readonly bool[] _visited;
    private readonly float[] _accumulatedLoadN;

    private int _bodyCount;
    private int _jointCount;
    private int _debrisCursor;
    private float _groundPlaneY;

    public int BodyCount => _bodyCount;
    public int JointCount => _jointCount;
    public int BrokenJointCount { get; private set; }
    public int TotalMicroVoxelsCarved { get; private set; }
    public int ActiveDebrisCount { get; private set; }
    public int MicroMeshRevision { get; private set; }

    public ReadOnlySpan<StructuralBody> Bodies => _bodies.AsSpan(0, _bodyCount);
    public ReadOnlySpan<StructuralJoint> Joints => _joints.AsSpan(0, _jointCount);
    public ReadOnlySpan<MicroDebrisParticle> Debris => _debris.AsSpan();

    public DetonateStructuralJointEngine(
        int maxBodies = 256,
        int maxJoints = 512,
        int maxDebris = 2048,
        float groundPlaneY = 0.0f)
    {
        _bodies = new StructuralBody[maxBodies];
        _joints = new StructuralJoint[maxJoints];
        _debris = new MicroDebrisParticle[maxDebris];
        _bfsQueue = new int[maxBodies];
        _visited = new bool[maxBodies];
        _accumulatedLoadN = new float[maxBodies];
        _groundPlaneY = groundPlaneY;
    }

    public void SetGroundPlaneY(float y) => _groundPlaneY = y;

    public void Clear()
    {
        _bodyCount = 0;
        _jointCount = 0;
        BrokenJointCount = 0;
        TotalMicroVoxelsCarved = 0;
        ActiveDebrisCount = 0;
        MicroMeshRevision++;
        _debrisCursor = 0;
        Array.Clear(_debris);
    }

    public int AddBody(
        Vector3 position,
        Vector3 halfExtents,
        Vector3 primaryNormal,
        float massKg,
        MaterialId material,
        bool isStaticAnchor = false)
    {
        if (_bodyCount >= _bodies.Length) return -1;
        int id = _bodyCount++;
        _bodies[id] = new StructuralBody
        {
            Id = id,
            Position = position,
            Velocity = Vector3.Zero,
            Orientation = Quaternion.Identity,
            AngularVelocity = Vector3.Zero,
            HalfExtents = halfExtents,
            PrimaryNormal = primaryNormal.LengthSquared() > 1e-6f ? Vector3.Normalize(primaryNormal) : Vector3.UnitZ,
            BaseMassKg = MathF.Max(1.0f, massKg),
            Material = material,
            IsStaticAnchor = isStaticAnchor,
            IsActive = true,
            IsSupportedByGraph = isStaticAnchor,
            MicroVoxelCount = MicroVoxelBrick8x8x8.TotalSubVoxels,
            MicroBrick = MicroVoxelBrick8x8x8.Full
        };
        return id;
    }

    public int AddJoint(
        int bodyA,
        int bodyB,
        Vector3 anchorWorldPos,
        StructuralJointType type,
        float maxTensileForceN,
        float maxShearForceN,
        float maxBendingTorqueNm)
    {
        if (_jointCount >= _joints.Length) return -1;
        if ((uint)bodyA >= (uint)_bodyCount || (uint)bodyB >= (uint)_bodyCount) return -1;

        int idx = _jointCount++;
        _joints[idx] = new StructuralJoint
        {
            BodyA = bodyA,
            BodyB = bodyB,
            AnchorWorldPos = anchorWorldPos,
            Type = type,
            MaxTensileForceN = MathF.Max(1.0f, maxTensileForceN),
            MaxShearForceN = MathF.Max(1.0f, maxShearForceN),
            MaxBendingTorqueNm = MathF.Max(1.0f, maxBendingTorqueNm),
            LastStressRatio = 0.0f,
            IsBroken = false
        };
        return idx;
    }

    /// <summary>
    /// Detonate-style Explosive Blast Wave:
    /// 1. Integrates directional shockwave overpressure over each body's exposed surface area.
    /// 2. Transfers force & lever-arm torque into connected joints (ripping hinged barn doors cleanly off!).
    /// 3. Carves Teardown-style 12.5cm micro-voxels on bodies inside the high-energy fireball core.
    /// </summary>
    public int ApplyBlastShockwave(Vector3 blastOrigin, float peakOverpressurePa, float fireballRadiusMeters)
    {
        int newlyBrokenJoints = 0;

        for (int i = 0; i < _bodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive) continue;

            Vector3 toBody = body.Position - blastOrigin;
            float dist = toBody.Length();
            Vector3 dir = dist > 1e-4f ? toBody / dist : Vector3.UnitY;

            // Inverse-square shockwave pressure attenuation (Detonate blast physics)
            float pressurePa = peakOverpressurePa / (1.0f + dist * dist * 0.45f);
            float exposedArea = body.ComputeExposedAreaM2(dir);
            float blastForceN = pressurePa * exposedArea;

            // Check & stress all unbroken joints attached to this body
            for (int j = 0; j < _jointCount; j++)
            {
                ref var joint = ref _joints[j];
                if (joint.IsBroken) continue;
                if (joint.BodyA != i && joint.BodyB != i) continue;

                Vector3 leverArm = body.Position - joint.AnchorWorldPos;
                float torqueNm = Vector3.Cross(leverArm, dir * blastForceN).Length();

                float shearRatio = blastForceN / joint.MaxShearForceN;
                float tensileRatio = (blastForceN * 0.85f) / joint.MaxTensileForceN;
                float torqueRatio = torqueNm / joint.MaxBendingTorqueNm;
                float peakRatio = MathF.Max(shearRatio, MathF.Max(tensileRatio, torqueRatio));
                joint.LastStressRatio = MathF.Max(joint.LastStressRatio, peakRatio);

                if (peakRatio >= 1.0f)
                {
                    joint.IsBroken = true;
                    BrokenJointCount++;
                    newlyBrokenJoints++;
                }
            }

            // Inside fireball core: carve Teardown-style 12.5cm micro-voxels & spawn debris
            if (dist <= fireballRadiusMeters + body.HalfExtents.Length())
            {
                Vector3 localHit = new Vector3(0.5f, 0.5f, 0.5f) - dir * 0.25f;
                float localRadius = Math.Clamp((fireballRadiusMeters - dist * 0.5f) * 0.45f, 0.15f, 0.65f);
                int carved = body.MicroBrick.CarveSphere(localHit, localRadius);
                if (carved > 0)
                {
                    body.MicroVoxelCount = body.MicroBrick.PopCount();
                    TotalMicroVoxelsCarved += carved;
                    MicroMeshRevision++;
                    EmitDebrisBurst(body.Position, dir * (blastForceN / (body.EffectiveMassKg * 45.0f)), body.Material, Math.Min(carved, 18));
                }
            }

            // Apply kinetic impulse to non-static bodies (or newly detached doors/beams!)
            if (!body.IsStaticAnchor)
            {
                // Impulse duration ~0.045s for sharp high-explosive shock front
                float impulseNs = blastForceN * 0.045f;
                Vector3 deltaV = dir * (impulseNs / body.EffectiveMassKg);
                // Add slight upward lift from ground-reflected Mach stem
                deltaV.Y += MathF.Min(6.5f, deltaV.Length() * 0.22f);
                body.Velocity += deltaV;

                // Asymmetric spin torque from offset center-of-mass & hinge tear-off
                Vector3 comOffset = body.MicroBrick.ComputeLocalCenterOfMass() + new Vector3(0.08f, -0.05f, 0.04f);
                Vector3 angularKick = Vector3.Cross(comOffset, deltaV) * 4.5f;
                body.AngularVelocity += angularKick;
            }
        }

        // Immediately propagate structural support & break overloaded cantilevers
        newlyBrokenJoints += EvaluateStructuralIntegrityGraph();
        return newlyBrokenJoints;
    }

    /// <summary>
    /// Detonate Structural Support Solver:
    /// Propagates real gravity weight & cantilever bending torque across unbroken joints.
    /// Eliminates vanilla Teardown's "1-voxel floating skyscraper" flaw!
    /// </summary>
    public int EvaluateStructuralIntegrityGraph()
    {
        int brokenThisPass = 0;

        for (int pass = 0; pass < 3; pass++)
        {
            Array.Clear(_visited, 0, _bodyCount);
            Array.Clear(_accumulatedLoadN, 0, _bodyCount);

            int head = 0, tail = 0;
            for (int i = 0; i < _bodyCount; i++)
            {
                _bodies[i].IsSupportedByGraph = _bodies[i].IsStaticAnchor;
                if (_bodies[i].IsStaticAnchor && _bodies[i].IsActive)
                {
                    _visited[i] = true;
                    _bfsQueue[tail++] = i;
                }
            }

            // BFS reachability from grounded static anchors
            while (head < tail)
            {
                int u = _bfsQueue[head++];
                for (int j = 0; j < _jointCount; j++)
                {
                    ref readonly var joint = ref _joints[j];
                    if (joint.IsBroken) continue;

                    int v = joint.BodyA == u ? joint.BodyB : (joint.BodyB == u ? joint.BodyA : -1);
                    if (v >= 0 && !_visited[v] && _bodies[v].IsActive)
                    {
                        _visited[v] = true;
                        _bodies[v].IsSupportedByGraph = true;
                        _bfsQueue[tail++] = v;
                    }
                }
            }

            // Evaluate cantilevered weight & torque on every surviving joint
            bool snappedAny = false;
            for (int j = 0; j < _jointCount; j++)
            {
                ref var joint = ref _joints[j];
                if (joint.IsBroken) continue;

                ref readonly var a = ref _bodies[joint.BodyA];
                ref readonly var b = ref _bodies[joint.BodyB];

                // Compute gravitational load carried by the non-anchor side
                float supportedWeightN = 0f;
                float leverLengthM = 0f;
                if (a.IsStaticAnchor && !b.IsStaticAnchor)
                {
                    supportedWeightN = b.EffectiveMassKg * GravityMs2;
                    leverLengthM = Vector3.Distance(b.Position, joint.AnchorWorldPos);
                }
                else if (b.IsStaticAnchor && !a.IsStaticAnchor)
                {
                    supportedWeightN = a.EffectiveMassKg * GravityMs2;
                    leverLengthM = Vector3.Distance(a.Position, joint.AnchorWorldPos);
                }
                else if (!a.IsStaticAnchor && !b.IsStaticAnchor)
                {
                    supportedWeightN = (a.EffectiveMassKg + b.EffectiveMassKg) * 0.5f * GravityMs2;
                    leverLengthM = Vector3.Distance(a.Position, b.Position) * 0.5f;
                }

                // Count remaining intact joints supporting the dynamic body to distribute load realistically
                int dynId = !b.IsStaticAnchor ? joint.BodyB : joint.BodyA;
                int supportCount = CountIntactJointsForBody(dynId);
                float loadShareN = supportedWeightN / MathF.Max(1.0f, supportCount);
                float cantileverTorqueNm = loadShareN * leverLengthM;

                float ratio = MathF.Max(loadShareN / joint.MaxShearForceN, cantileverTorqueNm / joint.MaxBendingTorqueNm);
                joint.LastStressRatio = MathF.Max(joint.LastStressRatio, ratio);

                if (ratio >= 1.0f)
                {
                    joint.IsBroken = true;
                    BrokenJointCount++;
                    brokenThisPass++;
                    snappedAny = true;
                }
            }

            if (!snappedAny) break;
        }

        return brokenThisPass;
    }

    /// <summary>
    /// Spawns a classic Detonate Showcase Barn (anchored masonry foundation + timber frame +
    /// roof truss + hinged double barn doors) directly inside the simulation for instant testing!
    /// </summary>
    public (int LeftDoorId, int RightDoorId, int RoofTrussId) SpawnShowcaseBarn(Vector3 baseOrigin)
    {
        // Anchored stone foundation pillars (left & right)
        int leftPillar = AddBody(baseOrigin + new Vector3(-2.0f, 1.5f, 0f), new Vector3(0.45f, 1.5f, 0.45f), Vector3.UnitZ, 1800f, MaterialId.RockGranite, isStaticAnchor: true);
        int rightPillar = AddBody(baseOrigin + new Vector3(2.0f, 1.5f, 0f), new Vector3(0.45f, 1.5f, 0.45f), Vector3.UnitZ, 1800f, MaterialId.RockGranite, isStaticAnchor: true);

        // Timber lintel beam spanning both pillars
        int lintel = AddBody(baseOrigin + new Vector3(0f, 3.3f, 0f), new Vector3(2.4f, 0.3f, 0.35f), Vector3.UnitZ, 320f, MaterialId.WoodOak, isStaticAnchor: false);
        AddJoint(leftPillar, lintel, baseOrigin + new Vector3(-2.0f, 3.0f, 0f), StructuralJointType.MortiseTenonTimber, 18000f, 14000f, 12000f);
        AddJoint(rightPillar, lintel, baseOrigin + new Vector3(2.0f, 3.0f, 0f), StructuralJointType.MortiseTenonTimber, 18000f, 14000f, 12000f);

        // Roof truss resting on lintel (heavier; will collapse if lintel joints snap!)
        int roofTruss = AddBody(baseOrigin + new Vector3(0f, 4.3f, 0f), new Vector3(2.6f, 0.65f, 1.2f), Vector3.UnitY, 650f, MaterialId.WoodPine, isStaticAnchor: false);
        AddJoint(lintel, roofTruss, baseOrigin + new Vector3(-1.2f, 3.65f, 0f), StructuralJointType.MortiseTenonTimber, 15000f, 12000f, 9500f);
        AddJoint(lintel, roofTruss, baseOrigin + new Vector3(1.2f, 3.65f, 0f), StructuralJointType.MortiseTenonTimber, 15000f, 12000f, 9500f);

        // Left & Right Hinged Barn Doors (large exposed area, realistic breakable iron hinges!)
        int leftDoor = AddBody(baseOrigin + new Vector3(-0.95f, 1.45f, 0.1f), new Vector3(0.85f, 1.35f, 0.08f), Vector3.UnitZ, 72f, MaterialId.WoodOak, isStaticAnchor: false);
        AddJoint(leftPillar, leftDoor, baseOrigin + new Vector3(-1.6f, 2.2f, 0.1f), StructuralJointType.Hinge, 4500f, 3800f, 2400f);
        AddJoint(leftPillar, leftDoor, baseOrigin + new Vector3(-1.6f, 0.7f, 0.1f), StructuralJointType.Hinge, 4500f, 3800f, 2400f);

        int rightDoor = AddBody(baseOrigin + new Vector3(0.95f, 1.45f, 0.1f), new Vector3(0.85f, 1.35f, 0.08f), Vector3.UnitZ, 72f, MaterialId.WoodOak, isStaticAnchor: false);
        AddJoint(rightPillar, rightDoor, baseOrigin + new Vector3(1.6f, 2.2f, 0.1f), StructuralJointType.Hinge, 4500f, 3800f, 2400f);
        AddJoint(rightPillar, rightDoor, baseOrigin + new Vector3(1.6f, 0.7f, 0.1f), StructuralJointType.Hinge, 4500f, 3800f, 2400f);

        EvaluateStructuralIntegrityGraph();
        return (leftDoor, rightDoor, roofTruss);
    }

    public void StepMicroTick(ulong microTickIndex)
    {
        for (int i = 0; i < _bodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive || body.IsStaticAnchor) continue;

            // Supported intact structures remain anchored cleanly until joints break
            if (body.IsSupportedByGraph)
            {
                body.Velocity = Vector3.Zero;
                body.AngularVelocity = Vector3.Zero;
                continue;
            }

            // Free-flying detached rigid body (e.g., ripped-off barn door or collapsing truss)
            body.Velocity.Y -= GravityMs2 * FixedDeltaSeconds;
            body.Position += body.Velocity * FixedDeltaSeconds;

            // Integrate quaternion spin
            float angSpeed = body.AngularVelocity.Length();
            if (angSpeed > 1e-4f)
            {
                Quaternion dq = Quaternion.CreateFromAxisAngle(body.AngularVelocity / angSpeed, angSpeed * FixedDeltaSeconds);
                body.Orientation = Quaternion.Normalize(dq * body.Orientation);
            }

            // Ground collision + high-velocity Teardown micro-voxel shatter on impact
            float minY = _groundPlaneY + body.HalfExtents.Y;
            if (body.Position.Y < minY)
            {
                float impactSpeed = MathF.Abs(body.Velocity.Y);
                body.Position.Y = minY;
                body.Velocity.Y = -body.Velocity.Y * 0.25f;
                body.Velocity.X *= 0.72f;
                body.Velocity.Z *= 0.72f;
                body.AngularVelocity *= 0.65f;

                // Impact shatter bridge (Detonate flying body -> Teardown micro-voxel shatter!)
                if (impactSpeed > 4.5f && body.MicroVoxelCount > 24)
                {
                    int carved = body.MicroBrick.CarveAnisotropicFracture(
                        new Vector3(0.5f, 0.15f, 0.5f),
                        Vector3.UnitX,
                        0.32f,
                        anisotropyRatio: 2.2f);
                    if (carved > 0)
                    {
                        body.MicroVoxelCount = body.MicroBrick.PopCount();
                        TotalMicroVoxelsCarved += carved;
                        MicroMeshRevision++;
                        EmitDebrisBurst(body.Position, new Vector3(body.Velocity.X * 0.5f, impactSpeed * 0.35f, body.Velocity.Z * 0.5f), body.Material, Math.Min(carved, 12));
                    }
                }
            }
        }

        // Update GPU-ready ballistic debris particles
        int activeDebris = 0;
        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive) continue;

            p.AgeSeconds += FixedDeltaSeconds;
            if (p.AgeSeconds > 12.0f)
            {
                p.IsActive = false;
                continue;
            }

            p.Velocity.Y -= GravityMs2 * FixedDeltaSeconds;
            p.Position += p.Velocity * FixedDeltaSeconds;
            if (p.Position.Y < _groundPlaneY + p.ScaleMeters * 0.5f)
            {
                p.Position.Y = _groundPlaneY + p.ScaleMeters * 0.5f;
                p.Velocity.Y = -p.Velocity.Y * 0.3f;
                p.Velocity.X *= 0.65f;
                p.Velocity.Z *= 0.65f;
            }
            activeDebris++;
        }
        ActiveDebrisCount = activeDebris;
    }

    public void StepSimulationTick(ulong simulationTickIndex)
    {
        EvaluateStructuralIntegrityGraph();
    }

    public void StepMacroTick(ulong macroTickIndex) { }

    private int CountIntactJointsForBody(int bodyId)
    {
        int count = 0;
        for (int j = 0; j < _jointCount; j++)
        {
            if (!_joints[j].IsBroken && (_joints[j].BodyA == bodyId || _joints[j].BodyB == bodyId))
                count++;
        }
        return count;
    }

    /// <summary>
    /// Emits 12.5cm micro-voxel debris chips from terrain mining or fracture into the zero-alloc ring buffer.
    /// Rendered by Godot's single-draw-call MultiMeshInstance3D.
    /// </summary>
    public void EmitTerrainMicroDebris(Vector3 worldOrigin, Vector3 impulseVelocity, MaterialId material, int count)
    {
        int clamped = Math.Clamp(count, 0, 32);
        if (clamped <= 0) return;
        TotalMicroVoxelsCarved += clamped;
        EmitDebrisBurst(worldOrigin, impulseVelocity, material, clamped);
    }

    /// <summary>
    /// Spawns a detached dynamic OBB rigid body carrying a severed 8x8x8 micro-voxel island (13+ sub-voxels).
    /// Conserves mass via PopCount() and derives spin torque from ComputeLocalCenterOfMass().
    /// </summary>
    public int SpawnDetachedMicroIslandBody(
        Vector3 worldCellCenter,
        in MicroVoxelBrick8x8x8 islandBrick,
        Vector3 initialVelocity,
        MaterialId material)
    {
        int popCount = islandBrick.PopCount();
        if (popCount <= 0) return -1;

        int id;
        if (_bodyCount < _bodies.Length)
        {
            id = _bodyCount++;
        }
        else
        {
            // Ring-recycle the oldest non-static dynamic body to guarantee bounded memory & 0 GC
            id = -1;
            for (int i = 0; i < _bodies.Length; i++)
            {
                if (!_bodies[i].IsStaticAnchor)
                {
                    id = i;
                    break;
                }
            }
            if (id < 0) return -1;
        }

        Vector3 comOffset = islandBrick.ComputeLocalCenterOfMass();
        float baseMassKg = MathF.Max(100.0f, MaterialRegistry.GetProperties(material).SolidDensity);

        _bodies[id] = new StructuralBody
        {
            Id = id,
            Position = worldCellCenter + comOffset,
            Velocity = initialVelocity,
            Orientation = Quaternion.Identity,
            AngularVelocity = Vector3.Cross(comOffset + new Vector3(0.05f, 0.08f, -0.04f), initialVelocity + Vector3.UnitY * 1.5f) * 3.5f,
            HalfExtents = new Vector3(0.5f, 0.5f, 0.5f),
            PrimaryNormal = Vector3.UnitY,
            BaseMassKg = baseMassKg,
            Material = material,
            IsStaticAnchor = false,
            IsActive = true,
            IsSupportedByGraph = false,
            MicroVoxelCount = popCount,
            MicroBrick = islandBrick
        };
        MicroMeshRevision++;
        return id;
    }

    private void EmitDebrisBurst(Vector3 origin, Vector3 baseVelocity, MaterialId material, int count)
    {
        for (int k = 0; k < count; k++)
        {
            int idx = _debrisCursor++ % _debris.Length;
            float angle = k * 2.39996f; // Golden-angle deterministic spread (0 RNG allocs)
            float radial = 1.2f + (k % 5) * 0.65f;
            _debris[idx] = new MicroDebrisParticle
            {
                Position = origin + new Vector3(MathF.Cos(angle) * 0.25f, (k % 3) * 0.15f, MathF.Sin(angle) * 0.25f),
                Velocity = baseVelocity + new Vector3(MathF.Cos(angle) * radial, 1.5f + (k % 4) * 0.75f, MathF.Sin(angle) * radial),
                AngularVelocity = new Vector3(3.0f, 5.0f, -2.5f),
                Material = material,
                ScaleMeters = MicroVoxelBrick8x8x8.SubVoxelSizeMeters,
                AgeSeconds = 0.0f,
                IsActive = true
            };
        }
    }
}

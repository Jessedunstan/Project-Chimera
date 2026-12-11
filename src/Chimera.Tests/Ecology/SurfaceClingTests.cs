using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>Wall and ceiling walking of a possessed lizard (<see cref="SurfaceCling"/> through <see cref="CreaturePossession.Step"/>).</summary>
public class SurfaceClingTests
{
    private const int LizardSlot = 1;
    private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockLimestone);
    private static readonly Voxel Water = Voxel.CreateFluid(MaterialId.LiquidWater);

    private sealed class FuncWorld : IVoxelVolume
    {
        private readonly Func<int, int, int, Voxel> _f;
        public FuncWorld(Func<int, int, int, Voxel> f) => _f = f;
        public Voxel GetVoxel(int x, int y, int z) => _f(x, y, z);
    }

    /// <summary>A long room: floor top y = 1, wall face x = 5 (rock at x &gt;= 5), ceiling face y = 6 (rock at y &gt;= 6).</summary>
    private static readonly FuncWorld Room = new((x, y, z) => y <= 0 || x >= 5 || y >= 6 ? Rock : Voxel.Air);

    private static CreatureAgent[] Agents(Vector3 feet, CreatureSpeciesId species = CreatureSpeciesId.WhiteLizard, float baseMass = 22f, float size = 0.72f) => new[]
    {
        new CreatureAgent { EntityId = 102, SpeciesId = (ushort)CreatureSpeciesId.GreenLizard, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(500f, 1f, 500f), BodySizeSlider = 0.6f, BaseMassKg = 12f, Hunger = 0.4f, IsAlive = true },
        new CreatureAgent { EntityId = 110, SpeciesId = (ushort)species, Trophic = TrophicLevel.ApexPredator, Position = feet, BodySizeSlider = size, BaseMassKg = baseMass, Hunger = 0.4f, IsAlive = true },
    };

    private static (CreaturePossession P, CreatureAgent[] Agents, KinematicBodyState Body) Possess(Vector3 feet, CreatureSpeciesId species = CreatureSpeciesId.WhiteLizard, float baseMass = 22f, float size = 0.72f)
    {
        var agents = Agents(feet, species, baseMass, size);
        var p = new CreaturePossession(CreaturePossessionSettings.Default);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(size, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        var body = new KinematicBodyState(feet, p.Profile.HalfExtents) { Flags = KinematicCollisionFlags.Grounded };
        return (p, agents, body);
    }

    private static readonly PossessionIntent East = new(Vector2.UnitX, false, false, false);

    /// <summary>Steps until <paramref name="until"/> is true (or the tick limit). Returns the ticks used.</summary>
    private static int RunUntil(CreaturePossession p, IVoxelVolume world, ref KinematicBodyState body, CreatureAgent[] agents, PossessionIntent intent, int maxTicks, Func<CreaturePossession, KinematicBodyState, bool> until)
    {
        for (int t = 1; t <= maxTicks; t++)
        {
            p.Step(world, ref body, agents, in intent);
            if (until(p, body)) return t;
        }
        return -1;
    }

    private static (CreaturePossession P, CreatureAgent[] Agents, KinematicBodyState Body) OnTheCeiling()
    {
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        int t = RunUntil(p, Room, ref body, agents, East, 900, (q, _) => q.Grip.Normal == -Vector3.UnitY);
        Assert.True(t > 0, $"no ceiling hold: {body.Position} grip {p.Grip.Normal}");
        return (p, agents, body);
    }

    [Fact]
    public void FloorToWall_AWalkIntoTheWall_TakesHold_AndTheSameKeyClimbs()
    {
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        Vector3 h = body.HalfExtents;
        int t = RunUntil(p, Room, ref body, agents, East, 300, (q, _) => q.Grip.IsHolding);

        Assert.True(t > 0, $"no wall hold: {body.Position}");
        Assert.Equal(-Vector3.UnitX, p.Grip.Normal);
        Assert.Equal(5f, body.Position.X + h.X, 4); // on the face, not in it

        float y0 = body.Position.Y;
        RunUntil(p, Room, ref body, agents, East, 30, (_, _) => false);
        Assert.Equal(-Vector3.UnitX, p.Grip.Normal);
        Assert.Equal(5f, body.Position.X + h.X, 4);
        float speed = p.Profile.TrotSpeed * p.Settings.ClimbSpeedPerGaitSpeed;
        Assert.Equal(y0 + (30 * speed / 60f), body.Position.Y, 3); // up the wall at the climb speed
        Assert.True(body.HitWallX && !body.IsGrounded);
    }

    [Fact]
    public void WallToCeiling_TheClimbTurnsUnderTheCeiling_AndGoesOnAwayFromTheWall()
    {
        var (p, agents, body) = OnTheCeiling();
        Vector3 h = body.HalfExtents;
        Assert.Equal(6f, body.Position.Y + (2f * h.Y), 4); // the box top on the ceiling face
        float x0 = body.Position.X;

        RunUntil(p, Room, ref body, agents, East, 60, (_, _) => false);

        Assert.Equal(-Vector3.UnitY, p.Grip.Normal);
        Assert.True(body.Position.X < x0 - 0.5f, $"the same key goes on along the ceiling, away from the wall: x {x0} -> {body.Position.X}");
        Assert.Equal(6f, body.Position.Y + (2f * h.Y), 4);
        Assert.True(body.HitCeiling);
    }

    [Fact]
    public void Ceiling_TheBodyHangsForManyTicks_MovingAndStill_WithoutAFall()
    {
        var (p, agents, body) = OnTheCeiling();
        float top = body.Position.Y + (2f * body.HalfExtents.Y);
        for (int t = 0; t < 600; t++)
        {
            p.Step(Room, ref body, agents, t < 300 ? East : default);
            Assert.Equal(-Vector3.UnitY, p.Grip.Normal);
            Assert.Equal(top, body.Position.Y + (2f * body.HalfExtents.Y), 4);
        }
    }

    [Fact]
    public void Release_Space_LetsGo_AndTheBodyFallsUnderGravity_ToTheFloor()
    {
        var (p, agents, body) = OnTheCeiling();
        float y0 = body.Position.Y;
        var space = new PossessionIntent(Vector2.Zero, true, false, false);
        p.Step(Room, ref body, agents, in space);
        Assert.False(p.Grip.IsHolding);

        int t = RunUntil(p, Room, ref body, agents, default, 300, (_, b) => b.IsGrounded);
        Assert.True(t > 0, $"no landing: {body.Position}");
        Assert.Equal(1f, body.Position.Y, 4);
        float seconds = (t + 1) / 60f;
        float g = 2f * (y0 - 1f) / (seconds * seconds); // measured mean fall acceleration
        Assert.True(p.Profile.Gravity >= 9.81f);
        Assert.InRange(g, 9.81f, p.Profile.Gravity * 1.1f);
    }

    [Fact]
    public void ClingOff_OnTheWall_LetsGo_AndAtTheWall_TheBodyStaysOnTheFloor()
    {
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        RunUntil(p, Room, ref body, agents, East, 300, (q, b) => q.Grip.IsHolding && b.Position.Y > 2f);
        p.ClingEnabled = false;
        int t = RunUntil(p, Room, ref body, agents, East, 300, (_, b) => b.IsGrounded);
        Assert.True(t > 0);
        Assert.False(p.Grip.IsHolding);
        RunUntil(p, Room, ref body, agents, East, 60, (_, _) => false);
        Assert.Equal(1f, body.Position.Y, 4);
        Assert.False(p.Grip.IsHolding);
    }

    [Fact]
    public void NoGrip_OnAir_AFaceOutOfReach_GivesNoHold()
    {
        var (p, _, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        float reach = p.Profile.BodyHeight * p.Settings.GripReachPerBodyHeight;
        var grip = SurfaceGrip.None;
        var air = new FuncWorld((_, y, _) => y <= 0 ? Rock : Voxel.Air);
        KinematicBodyState b = body;

        Assert.False(SurfaceCling.TryGrab(air, ref b, ref grip, -Vector3.UnitX, reach)); // no wall at all
        Assert.False(SurfaceCling.TryGrab(air, ref b, ref grip, -Vector3.UnitY, reach)); // no ceiling at all
        // The wall face x = 5 is 2.5 m minus the half width away: out of reach.
        Assert.False(SurfaceCling.TryGrab(Room, ref b, ref grip, -Vector3.UnitX, reach));
        Assert.False(grip.IsHolding);
        Assert.Equal(body.Position, b.Position); // no move toward a face out of reach

        // A held face that is mined away: the body lets go.
        var (q, agents, held) = Possess(new Vector3(2.5f, 1f, 0.5f));
        RunUntil(q, Room, ref held, agents, East, 300, (r, bb) => r.Grip.IsHolding && bb.Position.Y > 2f);
        q.Step(air, ref held, agents, default);
        Assert.False(q.Grip.IsHolding);
    }

    [Fact]
    public void NoGrip_OnFluid_AWaterWallGivesNoHold_AndABodyInWaterCannotHold()
    {
        // Water at x >= 5 (no solid wall): the walk goes into the water, no hold.
        var waterWall = new FuncWorld((x, y, _) => y <= 0 ? Rock : x >= 5 && y <= 4 ? Water : Voxel.Air);
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        for (int t = 0; t < 300; t++)
        {
            p.Step(waterWall, ref body, agents, in East);
            Assert.False(p.Grip.IsHolding, $"hold on water at {body.Position}");
        }
        Assert.True(body.Position.X > 5f);

        // A rock wall at x >= 5 with water up to y = 2 in front of it: a body in the water cannot take hold.
        var pool = new FuncWorld((x, y, _) => y <= 0 || x >= 5 ? Rock : y <= 2 ? Water : Voxel.Air);
        var (q, _, inWater) = Possess(new Vector3(5f - 0.26f, 1f, 0.5f));
        inWater.Position = new Vector3(5f - inWater.HalfExtents.X, 1f, 0.5f);
        var grip = SurfaceGrip.None;
        Assert.False(SurfaceCling.TryGrab(pool, ref inWater, ref grip, -Vector3.UnitX, q.Profile.BodyHeight));
        // Out of the water the same wall gives a hold.
        inWater.Position = new Vector3(5f - inWater.HalfExtents.X, 3f, 0.5f);
        Assert.True(SurfaceCling.TryGrab(pool, ref inWater, ref grip, -Vector3.UnitX, q.Profile.BodyHeight));
    }

    [Fact]
    public void OutsideCorner_FloorToDropFace_TheWalkOffACliffHoldsTheFace_ClimbsDown_AndWalksOnBelow()
    {
        // Floor top y = 1 for x < 5; beyond the edge the floor top is y = -4 (a 5 m drop, deeper than the step).
        var cliff = new FuncWorld((x, y, _) => (x < 5 && y <= 0) || y <= -5 ? Rock : Voxel.Air);
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        Vector3 h = body.HalfExtents;
        int t = RunUntil(p, cliff, ref body, agents, East, 300, (q, _) => q.Grip.IsHolding);
        Assert.True(t > 0, $"no hold of the drop face: {body.Position}");
        Assert.Equal(Vector3.UnitX, p.Grip.Normal);
        Assert.Equal(5f, body.Position.X - h.X, 4);
        Assert.True(body.Position.Y < 1f && body.Position.Y > 0f, $"round the edge: y {body.Position.Y}");

        bool climbedDownTheFace = true;
        int down = RunUntil(p, cliff, ref body, agents, East, 900, (q, b) =>
        {
            if (q.Grip.IsHolding) climbedDownTheFace &= MathF.Abs(b.Position.X - h.X - 5f) < 1e-3f;
            return !q.Grip.IsHolding;
        });
        Assert.True(down > 0 && climbedDownTheFace);
        Assert.Equal(-4f, body.Position.Y, 4); // on the floor below, not a fall
        Assert.True(body.IsGrounded);
        float x = body.Position.X;
        RunUntil(p, cliff, ref body, agents, East, 60, (_, _) => false);
        Assert.True(body.Position.X > x + 0.5f, "walks on below");
    }

    [Fact]
    public void OutsideCorner_WallToFloor_TheClimbGoesOverTheTop_AndWalksOn()
    {
        var block = new FuncWorld((x, y, _) => y <= 0 || (x >= 5 && y <= 3) ? Rock : Voxel.Air); // a 3 m wall, top y = 4
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        int t = RunUntil(p, block, ref body, agents, East, 900, (q, b) => !q.Grip.IsHolding && b.IsGrounded && b.Position.Y > 3.9f);
        Assert.True(t > 0, $"not over the top: {body.Position} grip {p.Grip.Normal}");
        RunUntil(p, block, ref body, agents, East, 60, (_, _) => false);
        Assert.Equal(4f, body.Position.Y, 3);
        Assert.True(body.Position.X > 5.5f);
    }

    [Fact]
    public void ABodyTooHeavyForItsToePads_StaysOnTheFloor()
    {
        // The Red Lizard: 85 kg at size 1 on a 1.14 m box; the toe pads do not carry it.
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f), CreatureSpeciesId.RedLizardApex, 85f, 1f);
        RunUntil(p, Room, ref body, agents, East, 300, (_, _) => false);
        Assert.False(p.CanCling);
        Assert.False(p.Grip.IsHolding);
        Assert.True(body.Position.Y < 1.01f);
        Assert.False(SurfaceCling.CanCling(85f, body.HalfExtents, p.Profile.Gravity, p.Settings.ClingAdhesionPascals));
        Assert.True(SurfaceCling.CanCling(85f, body.HalfExtents, p.Profile.Gravity, 2f * p.Settings.ClingAdhesionPascals));
    }

    [Fact]
    public void Determinism_TheSameInputs_GiveTheSamePath()
    {
        static List<Vector3> Path()
        {
            var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
            var path = new List<Vector3>();
            for (int t = 0; t < 900; t++)
            {
                var intent = new PossessionIntent(new Vector2(1f, (t / 120) % 2 == 0 ? 0.3f : -0.3f), t == 800, false, t % 300 > 200);
                p.Step(Room, ref body, agents, in intent);
                path.Add(body.Position);
            }
            return path;
        }

        List<Vector3> a = Path(), b = Path();
        Assert.Equal(a, b);
        Assert.Contains(a, v => v.Y > 4f); // the path went up the wall and onto the ceiling
    }

    [Fact]
    public void Step_OnAWallAndUnderACeiling_AllocatesNothing()
    {
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        for (int t = 0; t < 1200; t++) p.Step(Room, ref body, agents, in East); // warm up (JIT) through every corner
        (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 1200; t++) p.Step(Room, ref body, agents, in East);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(-Vector3.UnitY, p.Grip.Normal);
        Assert.Equal(0, after - before);
    }

    [Theory]
    [InlineData(0f, -1f, 0f, 1f, 0f, 0f)]  // ceiling, head +X
    [InlineData(-1f, 0f, 0f, 0f, 1f, 0f)]  // wall, head up
    [InlineData(0f, 0f, 1f, 0f, -1f, 0f)]  // wall, head down
    [InlineData(1f, 0f, 0f, 0f, 0.6f, 0.8f)] // wall, head up and sideways
    public void ModelRotation_PutsTheFeetOnTheHeldFace_AndTheHeadForward(float nx, float ny, float nz, float fx, float fy, float fz)
    {
        var grip = new SurfaceGrip { Normal = new Vector3(nx, ny, nz), Forward = new Vector3(fx, fy, fz), FrameX = Vector3.UnitX, FrameZ = Vector3.UnitZ };
        Vector3 e = SurfaceCling.ModelEulerYxz(in grip);
        // Godot node rotation order Y, X, Z: R = Ry * Rx * Rz.
        Matrix4x4 r = Matrix4x4.CreateRotationZ(e.Z) * Matrix4x4.CreateRotationX(e.X) * Matrix4x4.CreateRotationY(e.Y);
        Vector3 up = Vector3.TransformNormal(Vector3.UnitY, r);
        Vector3 forward = Vector3.TransformNormal(Vector3.UnitZ, r);
        Assert.True(Vector3.Distance(up, grip.Normal) < 1e-4f, $"up {up}");
        Assert.True(Vector3.Distance(forward, Vector3.Normalize(grip.Forward)) < 1e-4f, $"forward {forward}");
    }
}

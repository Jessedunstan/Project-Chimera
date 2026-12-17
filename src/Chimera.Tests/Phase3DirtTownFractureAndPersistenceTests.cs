using System;
using System.Numerics;
using Chimera.Core.Director;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class Phase3DirtTownFractureAndPersistenceTests
{
    private static void AssertFinite(Vector3 v, string label)
    {
        Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z),
            $"{label} must be finite, got ({v.X}, {v.Y}, {v.Z}).");
    }

    private static void AssertFinite(Quaternion q, string label)
    {
        Assert.True(float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W),
            $"{label} must be finite, got ({q.X}, {q.Y}, {q.Z}, {q.W}).");
    }

    // -------------------------------------------------------------------------
    // Test 1: Material Fracture Classification & Geometry
    // -------------------------------------------------------------------------
    [Fact]
    public void MaterialFractureClassification_AndEmitTerrainMicroDebris_ProduceDistinctShapesAndPlausibleExtents()
    {
        MaterialFractureProfile clay = MaterialFractureProfile.FromMaterial(MaterialId.SoilClay);
        MaterialFractureProfile loam = MaterialFractureProfile.FromMaterial(MaterialId.SoilLoam);
        MaterialFractureProfile oak = MaterialFractureProfile.FromMaterial(MaterialId.WoodOak);
        MaterialFractureProfile granite = MaterialFractureProfile.FromMaterial(MaterialId.RockGranite);
        MaterialFractureProfile ore = MaterialFractureProfile.FromMaterial(MaterialId.OreHematite);
        MaterialFractureProfile ice = MaterialFractureProfile.FromMaterial(MaterialId.SolidIce);
        MaterialFractureProfile obsidian = MaterialFractureProfile.FromMaterial(MaterialId.RockObsidian);
        MaterialFractureProfile slag = MaterialFractureProfile.FromMaterial(MaterialId.MineralSlag);
        MaterialFractureProfile diamond = MaterialFractureProfile.FromMaterial(MaterialId.GemDiamond);

        // Distinct fracture classifications
        Assert.Equal(DebrisFractureShape.PlasticClump, clay.ShapeKind);
        Assert.Equal(DebrisFractureShape.PlasticClump, loam.ShapeKind);
        Assert.Equal(DebrisFractureShape.AnisotropicSplinter, oak.ShapeKind);
        Assert.Equal(DebrisFractureShape.AngularShard, granite.ShapeKind);
        Assert.Equal(DebrisFractureShape.AngularShard, ore.ShapeKind);
        Assert.Equal(DebrisFractureShape.BrittleShatter, ice.ShapeKind);
        Assert.Equal(DebrisFractureShape.BrittleShatter, obsidian.ShapeKind);
        Assert.Equal(DebrisFractureShape.BrittleShatter, slag.ShapeKind);
        Assert.Equal(DebrisFractureShape.BrittleShatter, diamond.ShapeKind);

        // Physically plausible half-extents and distinct geometry per archetype
        Assert.True(clay.BaseHalfExtents.X > clay.BaseHalfExtents.Y && clay.BaseHalfExtents.Z > clay.BaseHalfExtents.Y,
            "PlasticClump must be slightly flattened vertically.");
        Assert.True(oak.BaseHalfExtents.Z > oak.BaseHalfExtents.X * 2.0f && oak.BaseHalfExtents.Z > oak.BaseHalfExtents.Y * 2.0f,
            "AnisotropicSplinter must be elongated along the timber grain Z axis.");
        Assert.True(granite.BaseHalfExtents.X > 0.02f && granite.BaseHalfExtents.Y > 0.02f && granite.BaseHalfExtents.Z > 0.02f);
        Assert.True(obsidian.BaseHalfExtents.Y < obsidian.BaseHalfExtents.X && obsidian.BaseHalfExtents.Y < obsidian.BaseHalfExtents.Z,
            "BrittleShatter must produce thin shard plates.");

        // Distinct contact mechanics derived from material properties
        Assert.True(clay.Friction > obsidian.Friction, "Wet clay clump must have higher friction than brittle obsidian.");
        Assert.True(clay.Restitution < obsidian.Restitution, "Plastic clay must bounce less than brittle obsidian.");

        // EmitTerrainMicroDebris propagates ShapeKind and BaseHalfExtents into live MicroDebrisParticle buffer
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.EmitTerrainMicroDebris(new Vector3(1f, 3f, 1f), Vector3.Zero, MaterialId.SoilClay, 2);
        engine.EmitTerrainMicroDebris(new Vector3(4f, 3f, 1f), Vector3.Zero, MaterialId.WoodOak, 2);
        engine.EmitTerrainMicroDebris(new Vector3(7f, 3f, 1f), Vector3.Zero, MaterialId.RockGranite, 2);
        engine.EmitTerrainMicroDebris(new Vector3(10f, 3f, 1f), Vector3.Zero, MaterialId.RockObsidian, 2);

        int plasticSeen = 0, splinterSeen = 0, shardSeen = 0, brittleSeen = 0;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            MaterialFractureProfile expected = MaterialFractureProfile.FromMaterial(p.Material);
            Assert.Equal(expected.ShapeKind, p.ShapeKind);
            Assert.Equal(expected.BaseHalfExtents, p.HalfExtents);
            Assert.True(p.MassKg > 0.0f);
            Assert.True(p.ScaleMeters > 0.0f);

            switch (p.ShapeKind)
            {
                case DebrisFractureShape.PlasticClump: plasticSeen++; break;
                case DebrisFractureShape.AnisotropicSplinter: splinterSeen++; break;
                case DebrisFractureShape.AngularShard: shardSeen++; break;
                case DebrisFractureShape.BrittleShatter: brittleSeen++; break;
            }
        }

        Assert.Equal(2, plasticSeen);
        Assert.Equal(2, splinterSeen);
        Assert.Equal(2, shardSeen);
        Assert.Equal(2, brittleSeen);
    }

    // -------------------------------------------------------------------------
    // Test 2: SDF Non-Clipping Solver (Stacked Planks + Micro-Debris on VoxelWorld)
    // -------------------------------------------------------------------------
    [Fact]
    public void SdfNonClippingSolver_StackedPlanksAndDebrisOnVoxelWorld_DoNotClipOrInterpenetrate()
    {
        var world = new VoxelWorld();
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                for (int y = 0; y <= 4; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        // Put groundPlaneY far below (-100) so ONLY VoxelWorld SDF prevents clipping
        var engine = new DetonateStructuralJointEngine(groundPlaneY: -100.0f);
        engine.BindVoxelWorld(world);

        Vector3 plankHalf = new Vector3(1.2f, 0.16f, 0.32f);
        int bottomPlank = engine.AddPlankBody(
            position: new Vector3(8.0f, 5.6f, 8.0f),
            halfExtents: plankHalf,
            primaryNormal: Vector3.UnitY,
            grainAxis: Vector3.UnitX,
            massKg: 0.0f,
            material: MaterialId.WoodOak,
            moisture01: 0.0f);

        int topPlank = engine.AddPlankBody(
            position: new Vector3(8.0f, 6.4f, 8.0f),
            halfExtents: plankHalf,
            primaryNormal: Vector3.UnitY,
            grainAxis: Vector3.UnitX,
            massKg: 0.0f,
            material: MaterialId.WoodOak,
            moisture01: 0.0f);

        engine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(8.0f, 7.2f, 8.0f),
            impulseVelocity: new Vector3(0.0f, -0.5f, 0.0f),
            material: MaterialId.RockGranite,
            count: 8);

        for (ulong t = 1; t <= 360; t++)
        {
            engine.StepMicroTick(t, world);
        }

        ref readonly var bot = ref engine.Bodies[bottomPlank];
        ref readonly var top = ref engine.Bodies[topPlank];

        AssertFinite(bot.Position, nameof(bot.Position));
        AssertFinite(bot.Velocity, nameof(bot.Velocity));
        AssertFinite(bot.Orientation, nameof(bot.Orientation));
        AssertFinite(top.Position, nameof(top.Position));
        AssertFinite(top.Velocity, nameof(top.Velocity));
        AssertFinite(top.Orientation, nameof(top.Orientation));

        // Neither plank may clip through the y=0..4 VoxelWorld slab
        Assert.True(bot.Position.Y > 4.6f, $"Bottom plank clipped into terrain: Y={bot.Position.Y:F3}");
        Assert.True(top.Position.Y > 4.8f, $"Top plank clipped into terrain: Y={top.Position.Y:F3}");

        // Stacked planks must not interpenetrate beyond solver slop
        float minCenterSeparation = (bot.HalfExtents.Y + top.HalfExtents.Y) - 0.04f;
        Assert.True(top.Position.Y - bot.Position.Y >= minCenterSeparation,
            $"Top plank ({top.Position.Y:F3}) interpenetrated bottom plank ({bot.Position.Y:F3}); min sep {minCenterSeparation:F3}");

        // Check SmoothVoxelSdfEvaluator at both plank centers and bottom faces (no deep terrain clipping)
        SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, null, bot.Position.X, bot.Position.Y, bot.Position.Z, out float botCenterSdf, out _);
        SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, null, bot.Position.X, bot.Position.Y - bot.HalfExtents.Y, bot.Position.Z, out float botBaseSdf, out _);
        Assert.True(botCenterSdf <= 0.0f, $"Bottom plank center must remain outside solid SDF, got density={botCenterSdf:F3}");
        Assert.True(botBaseSdf <= 0.15f, $"Bottom plank base clipped past SDF tolerance, got density={botBaseSdf:F3}");

        // All active debris particles must remain finite and above terrain without clipping
        int activeDebris = 0;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            activeDebris++;
            AssertFinite(p.Position, "Debris.Position");
            AssertFinite(p.Velocity, "Debris.Velocity");
            AssertFinite(p.Orientation, "Debris.Orientation");
            Assert.True(p.Position.Y > 4.5f, $"Debris clipped through VoxelWorld terrain: Y={p.Position.Y:F3}");
            SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, null, p.Position.X, p.Position.Y, p.Position.Z, out float dSdf, out _);
            Assert.True(dSdf <= 0.10f, $"Debris center clipped into terrain SDF: density={dSdf:F3}");
        }
        Assert.Equal(8, activeDebris);
    }

    // -------------------------------------------------------------------------
    // Test 3: Mud/Clay Compression Re-Clumping
    // -------------------------------------------------------------------------
    [Fact]
    public void PlasticClumpDebris_LowRelativeVelocityCollisions_MergeConservingMassAndExpandingExtents()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);

        // Emit two overlapping PlasticClump bursts with low relative velocity (< PlasticYieldThreshold)
        engine.EmitTerrainMicroDebris(new Vector3(4.00f, 1.50f, 4.00f), new Vector3(0.15f, 0.0f, 0.0f), MaterialId.SoilClay, 6);
        engine.EmitTerrainMicroDebris(new Vector3(4.04f, 1.50f, 4.00f), new Vector3(-0.15f, 0.0f, 0.0f), MaterialId.SoilClay, 6);

        int initialActive = 0;
        float initialTotalMass = 0.0f;
        Vector3 initialHalfExtents = Vector3.Zero;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            initialActive++;
            initialTotalMass += p.MassKg;
            initialHalfExtents = p.HalfExtents;
        }
        Assert.Equal(12, initialActive);

        for (ulong t = 1; t <= 40; t++)
        {
            engine.StepMicroTick(t);
        }

        Assert.True(engine.TotalDebrisMergedCount > 0, "Overlapping low-speed PlasticClump debris must merge.");
        Assert.True(engine.ActiveDebrisCount < initialActive,
            $"Active debris count must drop after merging (was {initialActive}, now {engine.ActiveDebrisCount}).");

        float finalTotalMass = 0.0f;
        bool foundExpandedClump = false;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            finalTotalMass += p.MassKg;
            if (p.CompressionStrain01 > 0.0f &&
                p.HalfExtents.X > initialHalfExtents.X &&
                p.HalfExtents.Y > initialHalfExtents.Y)
            {
                foundExpandedClump = true;
            }
        }

        Assert.True(foundExpandedClump, "Merged clump must expand HalfExtents and accumulate CompressionStrain01 > 0.");
        Assert.InRange(finalTotalMass, initialTotalMass - 0.005f, initialTotalMass + 0.005f);
    }

    // -------------------------------------------------------------------------
    // Test 4: Brittle Shatter
    // -------------------------------------------------------------------------
    [Fact]
    public void BrittleShatterDebris_HighEnergyImpact_ShattersIntoSubVoxelsConservingMass()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);

        // Emit SolidIce (BrittleShatter) downward at high speed onto groundPlaneY=0
        engine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(3.0f, 1.2f, 3.0f),
            impulseVelocity: new Vector3(0.0f, -14.0f, 0.0f),
            material: MaterialId.SolidIce,
            count: 4);

        int initialCount = 0;
        float initialMass = 0.0f;
        Vector3 initialHalf = Vector3.Zero;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            initialCount++;
            initialMass += p.MassKg;
            initialHalf = p.HalfExtents;
        }
        Assert.Equal(4, initialCount);

        for (ulong t = 1; t <= 45; t++)
        {
            engine.StepMicroTick(t);
        }

        Assert.True(engine.TotalBrittleShatters > 0, "High-energy BrittleShatter impact must trigger brittle shattering.");
        Assert.True(engine.ActiveDebrisCount > initialCount,
            $"Shattering must increase active sub-voxel shard count (was {initialCount}, now {engine.ActiveDebrisCount}).");

        float finalMass = 0.0f;
        bool foundSmallerShard = false;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            Assert.Equal(DebrisFractureShape.BrittleShatter, p.ShapeKind);
            finalMass += p.MassKg;
            if (p.HalfExtents.X < initialHalf.X && p.MassKg < initialMass / initialCount)
            {
                foundSmallerShard = true;
            }
        }

        Assert.True(foundSmallerShard, "Shattered sub-voxel fragments must have smaller HalfExtents and MassKg.");
        Assert.InRange(finalMass, initialMass - 0.005f, initialMass + 0.005f);
    }

    // -------------------------------------------------------------------------
    // Test 5: Persistent Continuity, Wake-Up, Terrain Compaction & 0B GC
    // -------------------------------------------------------------------------
    [Fact]
    public void PersistentDebris_SleepsWithoutVanishing_WakesOnImpulse_CompactsToVoxelWorld_AndAllocatesZeroBytes()
    {
        // Part A: Sleep continuity across 1,000+ ticks & WakeDebrisNear
        var sleepEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var center = new Vector3(5.0f, 1.0f, 5.0f);
        sleepEngine.EmitTerrainMicroDebris(center, Vector3.Zero, MaterialId.RockGranite, 10);

        for (ulong t = 1; t <= 1080; t++)
        {
            sleepEngine.StepMicroTick(t);
        }

        Assert.Equal(10, sleepEngine.ActiveDebrisCount);
        Assert.True(sleepEngine.SleepingDebrisCount == 10,
            $"All 10 settled debris must sleep and persist after 1,080 ticks (sleeping={sleepEngine.SleepingDebrisCount}).");

        sleepEngine.WakeDebrisNear(center, radius: 12.0f);
        int awakeCount = 0;
        foreach (ref readonly var p in sleepEngine.Debris)
        {
            if (p.IsActive && !p.IsSleeping) awakeCount++;
        }
        Assert.Equal(10, awakeCount);

        // Part B: Terrain compaction into VoxelWorld + dirty chunk dequeue
        var world = new VoxelWorld();
        for (int z = 4; z <= 12; z++)
        {
            for (int x = 4; x <= 12; x++)
            {
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        // Build a 1x1x1 containment shaft around (8, 5..7, 8) so clay clumps settle in the same 1m cell
        for (int y = 5; y <= 7; y++)
        {
            world.SetVoxel(7, y, 8, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(9, y, 8, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(8, y, 7, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(8, y, 9, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        var compactEngine = new DetonateStructuralJointEngine(groundPlaneY: -50.0f);
        compactEngine.BindVoxelWorld(world);
        compactEngine.EmitTerrainMicroDebris(new Vector3(8.5f, 6.2f, 8.5f), new Vector3(0f, -1.0f, 0f), MaterialId.SoilClay, 12);

        for (ulong t = 1; t <= 240; t++)
        {
            compactEngine.StepMicroTick(t, world);
        }

        Assert.True(compactEngine.TotalDebrisCompactedCount > 0,
            "Settled PlasticClump accumulation in VoxelWorld must compact into terrain.");
        Assert.True(compactEngine.TryDequeueCompactedChunk(out int cx, out int cy, out int cz),
            "Compaction must emit dirty chunk coordinates via TryDequeueCompactedChunk.");
        Assert.Equal((0, 0, 0), (cx, cy, cz));

        // Part C: Steady-state StepSimulationTick + StepMicroTick 0-byte GC allocation verification
        var perfEngine = new DetonateStructuralJointEngine(groundPlaneY: -50.0f);
        perfEngine.BindVoxelWorld(world);
        int anchorId = perfEngine.AddBody(new Vector3(5.5f, 5.5f, 5.5f), new Vector3(0.5f, 0.5f, 0.5f), Vector3.UnitY, 200f, MaterialId.RockGranite, isStaticAnchor: true);
        int plankId = perfEngine.AddPlankBody(new Vector3(5.5f, 6.5f, 5.5f), new Vector3(1.0f, 0.15f, 0.25f), Vector3.UnitY, Vector3.UnitX, 0f, MaterialId.WoodOak, 0.2f);
        perfEngine.AddJoint(anchorId, plankId, new Vector3(5.5f, 6.0f, 5.5f), StructuralJointType.MortiseTenonTimber, 5000f, 5000f, 5000f);
        perfEngine.EmitTerrainMicroDebris(new Vector3(5.5f, 7.2f, 5.5f), Vector3.Zero, MaterialId.RockGranite, 8);

        for (ulong t = 1; t <= 60; t++)
        {
            perfEngine.StepSimulationTick(t);
            perfEngine.StepMicroTick(t, world);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 61; t <= 360; t++)
        {
            perfEngine.StepSimulationTick(t);
            perfEngine.StepMicroTick(t, world);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // -------------------------------------------------------------------------
    // Test 6: Quick-Win 1 — Narrator Cooldown
    // -------------------------------------------------------------------------
    [Fact]
    public void NarratorCooldown_ReservedGreeting_AllowsFirstAndBlocksDuplicatesInsideCooldownWindow()
    {
        var guard = new NarratorDeduplicationAndSensoryGuard();
        const string theme = "ReservedGreeting";
        const string firstLine = "Hail, stranger. Mind your step around the deep mine shafts.";
        const string secondLineSameTheme = "Stay sharp near the cavern ledges.";

        ulong castTick = 120UL;
        Assert.True(guard.IsOffCooldown(theme, firstLine, castTick));
        guard.RecordSpoken(theme, firstLine, castTick);
        Assert.Equal(1, guard.RegisteredThemeCount);

        // Immediately and throughout the 10-minute (36,000 micro-tick) cooldown window, duplicates are blocked
        Assert.False(guard.IsOffCooldown(theme, firstLine, castTick + 1UL));
        Assert.False(guard.IsOffCooldown(theme, secondLineSameTheme, castTick + 6000UL));
        Assert.False(guard.IsOffCooldown(theme, firstLine, castTick + NarratorDeduplicationAndSensoryGuard.MinimumCooldownMicroTicks - 1UL));

        // Exactly at cooldown expiry, ReservedGreeting is allowed again
        Assert.True(guard.IsOffCooldown(theme, firstLine, castTick + NarratorDeduplicationAndSensoryGuard.MinimumCooldownMicroTicks));
    }

    // -------------------------------------------------------------------------
    // Test 7: Quick-Win 2 — CloudburstCall Impact & Pressurized 0-7 Water
    // -------------------------------------------------------------------------
    [Fact]
    public void CloudburstCall_EmitsImpactEvent_AndInjectsPressurized0To7LiquidWaterInVoxelWorld()
    {
        var world = new VoxelWorld();
        // Build a contained 16x16 stone basin (floor at y=4, walls at y=5..8)
        for (int z = 1; z <= 14; z++)
        {
            for (int x = 1; x <= 14; x++)
            {
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
                bool isWall = x == 1 || x == 14 || z == 1 || z == 14;
                if (isWall)
                {
                    for (int y = 5; y <= 8; y++)
                    {
                        world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                    }
                }
            }
        }

        var hydrology = new DfSubterraneanHydrologyEngine(16, 16, 16);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(hydrology, world, 0, 0, 0);

        var spellEngine = new PhysicalSpellEngine();
        Assert.True(spellEngine.CastSpell(SpellCastKind.CloudburstCall, new Vector3(8.5f, 10.0f, 8.5f), new Vector3(0.0f, -1.0f, 0.0f)));

        bool impacted = false;
        for (int step = 0; step < 120; step++)
        {
            int detonated = spellEngine.Step(1.0f / 60.0f, (vx, vy, vz) => world.GetVoxel(vx, vy, vz).IsSolid);
            if (detonated > 0)
            {
                impacted = true;
                break;
            }
        }

        Assert.True(impacted, "CloudburstCall projectile must impact solid terrain within 2 seconds.");
        Assert.True(spellEngine.TryDequeueSpellImpact(out SpellImpactEvent impact));
        Assert.Equal(SpellCastKind.CloudburstCall, impact.Kind);
        Assert.True(impact.HitSolid);
        Assert.True(impact.DeltaWaterH > 0.0f);

        // Mirror MainWorld.Spells.cs InjectCloudburstWaterOnWorker contract into VoxelWorld + DfSubterraneanHydrologyEngine
        int cx = (int)MathF.Floor(impact.Position.X);
        int cy = (int)MathF.Floor(impact.Position.Y);
        int cz = (int)MathF.Floor(impact.Position.Z);
        if (world.GetVoxel(cx, cy, cz).IsSolid && !world.GetVoxel(cx, cy + 1, cz).IsSolid)
        {
            cy += 1;
        }

        int rad = Math.Clamp((int)MathF.Ceiling(impact.RadiusMeters * 0.5f), 1, 3);
        int rSq = rad * rad;
        int injected = 0;

        for (int dy = -1; dy <= 1; dy++)
        {
            int wy = cy + dy;
            for (int dz = -rad; dz <= rad; dz++)
            {
                int wz = cz + dz;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    if (dx * dx + dz * dz > rSq) continue;
                    int wx = cx + dx;
                    var cur = world.GetVoxel(wx, wy, wz);
                    if (cur.IsSolid) continue;

                    var water = Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, fluidDepth: 7);
                    if (world.SetVoxel(wx, wy, wz, water))
                    {
                        injected++;
                        if (hydrology.InBounds(wx, wy, wz))
                        {
                            hydrology.SetSolid(wx, wy, wz, false);
                            hydrology.AddWater(wx, wy, wz, 7);
                        }
                    }
                }
            }
        }

        Assert.True(injected > 0, "CloudburstCall impact must inject pressurized LiquidWater voxels.");

        for (ulong t = 1; t <= 12; t++)
        {
            hydrology.Step(t);
        }
        SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(hydrology, world, 0, 0, 0);

        int waterVoxels = 0;
        byte maxDepth = 0;
        for (int y = 5; y <= 7; y++)
        {
            for (int z = 2; z <= 13; z++)
            {
                for (int x = 2; x <= 13; x++)
                {
                    Voxel v = world.GetVoxel(x, y, z);
                    if (v.IsFluid && v.Material == MaterialId.LiquidWater)
                    {
                        waterVoxels++;
                        Assert.InRange(v.FluidDepth1To7, (byte)1, (byte)7);
                        if (v.FluidDepth1To7 > maxDepth) maxDepth = v.FluidDepth1To7;
                    }
                }
            }
        }

        Assert.True(waterVoxels > 0, "VoxelWorld basin must hold LiquidWater voxels after CloudburstCall.");
        Assert.Equal((byte)7, maxDepth);
        Assert.True(world.GetVoxel(cx, 4, cz).IsSolid, "Solid stone basin floor must remain intact.");
    }
}

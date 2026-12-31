using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Combat;

/// <summary>
/// Independent Invariant VI xUnit test suite for Phase 10B (<see cref="Phase10BElementalMagicEngine"/>).
/// Validates unmanaged snapshot contracts, zero steady-state GC allocation across 1,000 60 Hz ticks,
/// mana-gated Mark/Recall travel, real <see cref="VoxelWorld"/> ice-wall conjuration and thaw restoration,
/// levitation drain shutoff, summoned familiar steering/dismissal, reactive enemy ward counter-play,
/// and adversarial non-finite input guards.
/// </summary>
public sealed class Phase10BElementalMagicTests
{
    private static void AssertVectorFinite(in Vector3 value)
    {
        Assert.True(float.IsFinite(value.X), $"Expected finite X, got {value.X}");
        Assert.True(float.IsFinite(value.Y), $"Expected finite Y, got {value.Y}");
        Assert.True(float.IsFinite(value.Z), $"Expected finite Z, got {value.Z}");
    }

    private static void AssertSnapshotFinite(in ElementalMagicSnapshot snapshot)
    {
        Assert.True(snapshot.IsLevitating is 0 or 1);
        Assert.True(float.IsFinite(snapshot.LevitationVerticalVelocity));
        Assert.True(float.IsFinite(snapshot.Mana));
        Assert.True(float.IsFinite(snapshot.MaxMana));
        Assert.True(snapshot.Mana >= 0.0f && snapshot.Mana <= snapshot.MaxMana);
        Assert.True(snapshot.ActiveIceWallCount >= 0);

        Assert.True(snapshot.Anchor.IsBound is 0 or 1);
        AssertVectorFinite(snapshot.Anchor.WorldPos);

        Assert.True(snapshot.Familiar.Active is 0 or 1);
        AssertVectorFinite(snapshot.Familiar.Position);
        AssertVectorFinite(snapshot.Familiar.Velocity);
        Assert.True(float.IsFinite(snapshot.Familiar.Health));
        Assert.True(float.IsFinite(snapshot.Familiar.MaxHealth));
        Assert.True(float.IsFinite(snapshot.Familiar.ManaUpkeepPerSecond));

        Assert.True(snapshot.NearestEnemyWard.Active is 0 or 1);
        Assert.True(snapshot.NearestEnemyWard.AlarmRaised is 0 or 1);
        Assert.True(float.IsFinite(snapshot.NearestEnemyWard.WardStrength));
        Assert.InRange(snapshot.NearestEnemyWard.WardStrength, 0.0f, 1.0f);
    }

    [Fact]
    public void SnapshotAndStateStructs_AreUnmanagedAndBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElementalMagicSnapshot>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<RunicAnchorState>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<IceWallBlockEntry>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<SummonedFamiliarState>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<EnemyWardReactionState>());

        Assert.True(Marshal.SizeOf<ElementalMagicSnapshot>() > 0);
        Assert.True(Marshal.SizeOf<RunicAnchorState>() > 0);
        Assert.True(Marshal.SizeOf<IceWallBlockEntry>() > 0);
        Assert.True(Marshal.SizeOf<SummonedFamiliarState>() > 0);
        Assert.True(Marshal.SizeOf<EnemyWardReactionState>() > 0);
    }

    [Fact]
    public void Step_SteadyState1000Ticks_WithAllSubsystemsActive_ZeroHeapAllocation()
    {
        var world = new VoxelWorld();
        var engine = new Phase10BElementalMagicEngine(maxMana: 10_000.0f);
        Vector3 heroPos = new(0.5f, 1.0f, 0.5f);

        Assert.True(engine.TryToggleLevitation(true));
        Assert.True(engine.TryBindMarkAnchor(new Vector3(4.0f, 2.0f, -3.0f), world, 1UL));
        Assert.True(engine.TrySummonFamiliar(ElementalAspect.Frost, new Vector3(3.0f, 3.0f, 2.0f), 1UL));

        // Warm up both active ice-wall maintenance and expiry restoration prior to measurement.
        int shortWallPlaced = engine.TryConjureIceWall(world, heroPos, -Vector3.UnitZ, width: 2, height: 1, durationTicks: 10UL, microTickIndex: 1UL);
        Assert.True(shortWallPlaced > 0);

        int steadyWallPlaced = engine.TryConjureIceWall(world, new Vector3(6.5f, 1.0f, 0.5f), -Vector3.UnitZ, width: 3, height: 2, durationTicks: 5_000UL, microTickIndex: 1UL);
        Assert.True(steadyWallPlaced > 0);

        engine.SetPlayerActiveElement(ElementalAspect.Fire);
        engine.RegisterOrUpdateEnemyReaction(ElementalAspect.Fire, 9.0f, threatDetected: true);

        for (ulong tick = 2UL; tick <= 30UL; tick++)
        {
            engine.Step(world, heroPos, tick);
        }

        Assert.Equal(1, engine.Snapshot.IsLevitating);
        Assert.Equal(1, engine.Snapshot.Anchor.IsBound);
        Assert.Equal(1, engine.Snapshot.Familiar.Active);
        Assert.Equal(steadyWallPlaced, engine.Snapshot.ActiveIceWallCount);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.Active);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 31UL; tick <= 1_030UL; tick++)
        {
            float swayX = 0.5f + (0.25f * MathF.Sin(tick * 0.05f));
            engine.Step(world, new Vector3(swayX, 1.0f, 0.5f), tick);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        Assert.Equal(1, engine.Snapshot.IsLevitating);
        Assert.Equal(1, engine.Snapshot.Anchor.IsBound);
        Assert.Equal(1, engine.Snapshot.Familiar.Active);
        Assert.Equal(steadyWallPlaced, engine.Snapshot.ActiveIceWallCount);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.Active);
        AssertSnapshotFinite(engine.Snapshot);
    }

    [Fact]
    public void MarkAndRecallAnchor_EnforcesBindingAndManaGate()
    {
        var world = new VoxelWorld();
        var engine = new Phase10BElementalMagicEngine(maxMana: 100.0f);

        Assert.False(engine.TryRecallToAnchor(out Vector3 unboundPos, 1UL));
        Assert.Equal(default, unboundPos);
        Assert.Equal(0, engine.Snapshot.Anchor.IsBound);

        Vector3 markPos = new(18.25f, 7.5f, -11.75f);
        Assert.True(engine.TryBindMarkAnchor(markPos, world, 10UL));
        Assert.Equal(1, engine.Snapshot.Anchor.IsBound);
        Assert.Equal(markPos, engine.Snapshot.Anchor.WorldPos);
        Assert.Equal(10UL, engine.Snapshot.Anchor.BoundMicroTick);
        Assert.Equal(85.0f, engine.Snapshot.Mana, 3);

        Assert.True(engine.TryRecallToAnchor(out Vector3 recalledPos, 20UL));
        Assert.Equal(markPos, recalledPos);
        Assert.Equal(60.0f, engine.Snapshot.Mana, 3);

        // Drain remaining mana via valid recalls (60 -> 35 -> 10) until below the 25-mana cost.
        Assert.True(engine.TryRecallToAnchor(out recalledPos, 21UL));
        Assert.Equal(markPos, recalledPos);
        Assert.True(engine.TryRecallToAnchor(out recalledPos, 22UL));
        Assert.Equal(markPos, recalledPos);
        Assert.Equal(10.0f, engine.Snapshot.Mana, 3);

        Assert.False(engine.TryRecallToAnchor(out Vector3 failedRecallPos, 23UL));
        Assert.Equal(default, failedRecallPos);
        Assert.Equal(10.0f, engine.Snapshot.Mana, 3);
    }

    [Fact]
    public void IceWall_ConjuresRealSolidIceVoxels_PreservesExistingRock_AndThawsToExactPriorState()
    {
        var world = new VoxelWorld();
        // Hero at (0.5, 1.0, 0.5) facing -Z places a 3x2 wall at X in [-1, 0, 1], Y in [1, 2], Z = -2.
        Vector3 heroPos = new(0.5f, 1.0f, 0.5f);
        Vector3 heroForward = -Vector3.UnitZ;

        Voxel existingRock = Voxel.CreateSolid(MaterialId.RockGranite);
        Assert.True(world.SetVoxel(0, 1, -2, existingRock));

        var engine = new Phase10BElementalMagicEngine(maxMana: 100.0f);
        const ulong conjureTick = 100UL;
        const ulong durationTicks = 60UL;

        int placed = engine.TryConjureIceWall(world, heroPos, heroForward, width: 3, height: 2, durationTicks, conjureTick);
        Assert.Equal(5, placed);
        Assert.Equal(5, engine.Snapshot.ActiveIceWallCount);
        Assert.Equal(85.0f, engine.Snapshot.Mana, 3);

        // Existing solid rock must not be overwritten.
        Voxel rockCell = world.GetVoxel(0, 1, -2);
        Assert.True(rockCell.IsSolid);
        Assert.Equal(MaterialId.RockGranite, rockCell.Material);

        // Remaining 5 cells in the 3x2 footprint must now be SolidIce.
        (int X, int Y, int Z)[] iceCoords =
        [
            (-1, 1, -2),
            (1, 1, -2),
            (-1, 2, -2),
            (0, 2, -2),
            (1, 2, -2)
        ];

        foreach ((int x, int y, int z) in iceCoords)
        {
            Voxel iceCell = world.GetVoxel(x, y, z);
            Assert.True(iceCell.IsSolid);
            Assert.Equal(MaterialId.SolidIce, iceCell.Material);
        }

        // Before expiry, the ice wall stays active and solid.
        for (ulong tick = conjureTick + 1UL; tick < conjureTick + durationTicks; tick++)
        {
            engine.Step(world, heroPos, tick);
        }

        Assert.Equal(5, engine.Snapshot.ActiveIceWallCount);
        foreach ((int x, int y, int z) in iceCoords)
        {
            Assert.Equal(MaterialId.SolidIce, world.GetVoxel(x, y, z).Material);
        }

        // Stepping onto ExpireMicroTick thaws the wall and restores exact prior voxel state.
        engine.Step(world, heroPos, conjureTick + durationTicks);

        Assert.Equal(0, engine.Snapshot.ActiveIceWallCount);
        foreach ((int x, int y, int z) in iceCoords)
        {
            Voxel restored = world.GetVoxel(x, y, z);
            Assert.True(restored.IsAir);
            Assert.Equal(Voxel.Air.Material, restored.Material);
        }

        Voxel rockAfterThaw = world.GetVoxel(0, 1, -2);
        Assert.True(rockAfterThaw.IsSolid);
        Assert.Equal(MaterialId.RockGranite, rockAfterThaw.Material);
    }

    [Fact]
    public void Levitation_DrainsManaAndAutoDisengagesWhenManaDepleted()
    {
        var world = new VoxelWorld();
        var engine = new Phase10BElementalMagicEngine(maxMana: 20.0f);
        Vector3 heroPos = new(0.0f, 2.0f, 0.0f);

        Assert.True(engine.TryToggleLevitation(true));
        Assert.Equal(1, engine.Snapshot.IsLevitating);
        Assert.True(engine.Snapshot.LevitationVerticalVelocity > 0.0f);

        // Step for 1 second (60 ticks): still levitating with positive velocity and reduced mana.
        for (ulong tick = 1UL; tick <= 60UL; tick++)
        {
            engine.Step(world, heroPos, tick);
        }

        Assert.Equal(1, engine.Snapshot.IsLevitating);
        Assert.True(engine.Snapshot.LevitationVerticalVelocity > 0.0f);
        Assert.InRange(engine.Snapshot.Mana, 11.5f, 12.5f);

        // Drain past 0 mana (8 mana/s * 60 ticks = 480 ticks max, 20 mana exhausts at ~150 ticks).
        bool shutOffObserved = false;
        for (ulong tick = 61UL; tick <= 200UL; tick++)
        {
            engine.Step(world, heroPos, tick);
            if (engine.Snapshot.IsLevitating == 0)
            {
                shutOffObserved = true;
                Assert.Equal(0.0f, engine.Snapshot.LevitationVerticalVelocity);
                break;
            }
        }

        Assert.True(shutOffObserved, "Levitation should automatically disengage when mana reaches zero.");
        Assert.Equal(0, engine.Snapshot.IsLevitating);
        Assert.Equal(0.0f, engine.Snapshot.LevitationVerticalVelocity);

        // Cannot re-engage levitation while mana remains below the 5.0 activation threshold.
        Assert.False(engine.TryToggleLevitation(true));
        Assert.Equal(0, engine.Snapshot.IsLevitating);
        Assert.Equal(0.0f, engine.Snapshot.LevitationVerticalVelocity);
    }

    [Fact]
    public void SummonedFamiliar_SteersTowardHeroAndDismissesWhenManaRunsDry()
    {
        var world = new VoxelWorld();
        var engine = new Phase10BElementalMagicEngine(maxMana: 30.0f);
        Vector3 heroPos = new(0.0f, 1.0f, 0.0f);
        Vector3 initialSpawn = new(12.0f, 6.0f, 10.0f);

        Assert.True(engine.TrySummonFamiliar(ElementalAspect.Frost, initialSpawn, 1UL));
        Assert.Equal(1, engine.Snapshot.Familiar.Active);
        Assert.Equal(ElementalAspect.Frost, engine.Snapshot.Familiar.Aspect);
        Assert.Equal(10.0f, engine.Snapshot.Mana, 3);

        float initialDistToHero = Vector3.Distance(engine.Snapshot.Familiar.Position, heroPos);

        // Step 60 ticks (1 second): 2.0 mana upkeep leaves ~8.0 mana and familiar moves closer to hero.
        for (ulong tick = 2UL; tick <= 61UL; tick++)
        {
            engine.Step(world, heroPos, tick);
        }

        Assert.Equal(1, engine.Snapshot.Familiar.Active);
        float movedDistToHero = Vector3.Distance(engine.Snapshot.Familiar.Position, heroPos);
        Assert.True(movedDistToHero < initialDistToHero, $"Expected familiar to steer toward hero ({movedDistToHero} < {initialDistToHero}).");
        Assert.InRange(engine.Snapshot.Mana, 7.5f, 8.5f);

        // Step past 5+ seconds total upkeep (10 mana / 2 mana/s = 300 ticks) until dismissed.
        for (ulong tick = 62UL; tick <= 360UL; tick++)
        {
            engine.Step(world, heroPos, tick);
        }

        Assert.Equal(0, engine.Snapshot.Familiar.Active);
        Assert.Equal(ElementalAspect.None, engine.Snapshot.Familiar.Aspect);
    }

    [Fact]
    public void ReactiveEnemyCounterPlay_RaisesMatchingWardTransitionsStatesAndMitigatesMatchingElement()
    {
        var world = new VoxelWorld();
        var engine = new Phase10BElementalMagicEngine(maxMana: 100.0f);

        engine.SetPlayerActiveElement(ElementalAspect.Fire);
        Assert.Equal(ElementalAspect.Fire, engine.Snapshot.ActivePlayerElement);

        // Idle -> CastingWard
        engine.RegisterOrUpdateEnemyReaction(ElementalAspect.Fire, distanceToHero: 11.0f, threatDetected: true);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.Active);
        Assert.Equal(ElementalAspect.Fire, engine.Snapshot.NearestEnemyWard.WardElement);
        Assert.True(engine.Snapshot.NearestEnemyWard.WardStrength > 0.0f);
        Assert.Equal(CounterPlayState.CastingWard, engine.Snapshot.NearestEnemyWard.State);

        // CastingWard -> RaisingAlarm (distance <= 12)
        engine.RegisterOrUpdateEnemyReaction(ElementalAspect.Fire, distanceToHero: 11.0f, threatDetected: true);
        Assert.Equal(CounterPlayState.RaisingAlarm, engine.Snapshot.NearestEnemyWard.State);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.AlarmRaised);

        // RaisingAlarm -> CounterStrike (distance <= 10)
        engine.RegisterOrUpdateEnemyReaction(ElementalAspect.Fire, distanceToHero: 9.0f, threatDetected: true);
        Assert.Equal(CounterPlayState.CounterStrike, engine.Snapshot.NearestEnemyWard.State);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.AlarmRaised);
        Assert.True(engine.Snapshot.NearestEnemyWard.WardStrength >= 0.65f);

        // Verify matching Fire damage is strongly mitigated while non-matching Frost damage is unmitigated.
        const float incomingDamage = 100.0f;
        float mitigatedFire = engine.ComputeMitigatedDamage(incomingDamage, ElementalAspect.Fire);
        float mitigatedFrost = engine.ComputeMitigatedDamage(incomingDamage, ElementalAspect.Frost);

        Assert.InRange(mitigatedFire, 1.0f, 36.0f);
        Assert.Equal(incomingDamage, mitigatedFrost);

        // Step once to verify finite steady-state tick update on active ward.
        engine.Step(world, Vector3.Zero, 1UL);
        Assert.Equal(1, engine.Snapshot.NearestEnemyWard.Active);
        Assert.Equal(ElementalAspect.Fire, engine.Snapshot.NearestEnemyWard.WardElement);
    }

    [Fact]
    public void AdversarialNonFiniteInputs_NeverPropagateNaNOrInfinityIntoSnapshot()
    {
        var world = new VoxelWorld();

        var badManaEngine = new Phase10BElementalMagicEngine(float.NaN);
        Assert.Equal(100.0f, badManaEngine.Snapshot.MaxMana);
        Assert.Equal(100.0f, badManaEngine.Snapshot.Mana);

        var infManaEngine = new Phase10BElementalMagicEngine(float.PositiveInfinity);
        Assert.Equal(100.0f, infManaEngine.Snapshot.MaxMana);
        AssertSnapshotFinite(infManaEngine.Snapshot);

        var engine = new Phase10BElementalMagicEngine(maxMana: 100.0f);
        Vector3 nanHero = new(float.NaN, float.PositiveInfinity, float.NegativeInfinity);

        Assert.False(engine.TryBindMarkAnchor(nanHero, world, 1UL));
        Assert.Equal(0, engine.Snapshot.Anchor.IsBound);

        Assert.Equal(0, engine.TryConjureIceWall(world, nanHero, Vector3.Zero, width: 3, height: 2, durationTicks: 30UL, microTickIndex: 2UL));
        Assert.Equal(0, engine.TryConjureIceWall(world, new Vector3(0.5f, 1.0f, 0.5f), new Vector3(float.NaN, 0.0f, float.NegativeInfinity), width: 3, height: 2, durationTicks: 30UL, microTickIndex: 3UL));

        // Vector3.Zero forward must fall back cleanly to -Z without creating NaN coordinates.
        int fallbackWall = engine.TryConjureIceWall(world, new Vector3(0.5f, 1.0f, 0.5f), Vector3.Zero, width: 2, height: 1, durationTicks: 30UL, microTickIndex: 4UL);
        Assert.True(fallbackWall > 0);

        Assert.False(engine.TrySummonFamiliar(ElementalAspect.Lightning, nanHero, 5UL));
        Assert.Equal(0, engine.Snapshot.Familiar.Active);

        Assert.True(engine.TrySummonFamiliar(ElementalAspect.Fire, new Vector3(1.0f, 2.0f, 1.0f), 6UL));
        Assert.True(engine.TryToggleLevitation(true));

        engine.SetPlayerActiveElement((ElementalAspect)255);
        Assert.Equal(ElementalAspect.None, engine.Snapshot.ActivePlayerElement);

        engine.RegisterOrUpdateEnemyReaction(ElementalAspect.Fire, float.NaN, threatDetected: true);
        Assert.Equal(0.0f, engine.ComputeMitigatedDamage(float.NaN, ElementalAspect.Fire));
        Assert.Equal(0.0f, engine.ComputeMitigatedDamage(float.PositiveInfinity, ElementalAspect.Fire));
        Assert.Equal(0.0f, engine.ComputeMitigatedDamage(-25.0f, ElementalAspect.Fire));

        engine.Step(world, nanHero, 7UL);
        engine.Step(world, new Vector3(float.PositiveInfinity, 0.0f, float.NaN), 8UL);
        AssertSnapshotFinite(engine.Snapshot);
    }
}

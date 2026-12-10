namespace Chimera.Tests.Integration;

using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Tests.Macro;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// 10,000-tick multi-system chaos fuzz test (docs/PROJECT_GOALS_AND_TODO.md). One voxel world on the TEST SEED
/// redwood grove. Each tick these systems run together and change the same world:
/// 1. Elven canopy settlement (growth, needs, tree warden).
/// 2. Hero body physics (AabbVoxelCollider) with random movement.
/// 3. A Forgotten Beast that hunts the Hero; its attacks go through the anatomical combat resolver.
/// 4. Mining with random extreme striker sliders (also into the redwood trunks) and boulder impacts.
/// 5. Cave-in scans.
/// 6. Pressurized hydrology with mud silt.
/// 7. Random extreme values for the combat and climate sliders.
/// The test fails on an exception, a NaN or infinite value, a value out of its range, or a run that is not
/// the same for the same seed.
/// </summary>
public class TenThousandTickChaosFuzzTests
{
    private const int ChaosTicks = 10_000;
    private const float TickSeconds = 1.0f / 60.0f;

    private static readonly SliderId[] ChaosSliders =
    {
        SliderId.CombatNaturalWeaponMassFraction, SliderId.CombatNaturalStrikeSpeed, SliderId.CombatClottingTime,
        SliderId.CombatBloodVolumePerBodyMass, SliderId.CombatHumanoidBodyMass, SliderId.CombatHeroRespawnDelay,
        SliderId.ClimateAltitudeExaggeration, SliderId.ClimateSnowHoldSlope, SliderId.ClimateSnowShedSlope,
    };

    private readonly ITestOutputHelper _output;

    public TenThousandTickChaosFuzzTests(ITestOutputHelper output) => _output = output;

    private readonly record struct ChaosResult(ulong StateHash, int Strikes, int HeroDeaths, int HeroFalls, int Mined, int TrunkHits, int CaveIns, ElvenSettlementTelemetry Elves);

    private static void AssertFinite(Vector3 v, string what, ulong tick) =>
        Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z), $"{what} is not finite at tick {tick}: {v}");

    private static void Assert01(float value, string what, ulong tick) =>
        Assert.True(value >= 0.0f && value <= 1.0f, $"{what} is out of [0, 1] at tick {tick}: {value}");

    private static ulong Mix(ulong hash, float value) => (hash ^ BitConverter.SingleToUInt32Bits(value)) * 0x100000001B3UL;

    private static ChaosResult RunChaos(int ticks, uint rngSeed)
    {
        // --- One world: the TEST SEED grove on a rock floor, plus a wet chamber at the world origin. ---
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove, preallocateChunks: true);
        ElvenTestGrove.GetBounds(grove, out int minX, out int minY, out int minZ, out int maxX, out int maxY, out int maxZ);
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);
        var limestone = Voxel.CreateSolid(MaterialId.RockLimestone);
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                // The floor reaches the base of the nearest tree.
                int surfaceY = grove[0].SurfaceY;
                int best = int.MaxValue;
                foreach (ref readonly GiantRedwoodSite site in grove.AsSpan())
                {
                    int d = Math.Abs(site.OriginX - x) + Math.Abs(site.OriginZ - z);
                    if (d < best) { best = d; surfaceY = site.SurfaceY; }
                }
                for (int y = minY; y < surfaceY; y++)
                {
                    if (world.GetVoxel(x, y, z).IsAir) world.SetVoxel(x, y, z, granite);
                }
            }
        }

        var hydrology = new DfSubterraneanHydrologyEngine(8, 8, 8);
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                world.SetVoxel(x, 0, z, granite);
                hydrology.SetSolid(x, 0, z, true);
                for (int y = 1; y < 5; y++) world.SetVoxel(x, y, z, limestone);
            }
        }
        hydrology.AddWater(4, 5, 4, 7);
        hydrology.AddWater(3, 5, 4, 7);

        var bank = new ContinuousParameterBank();
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        var elves = new ElvenSettlementEngine(settlement, bank);

        Vector3 heroSpawn = new(grove[0].OriginX + 7.5f, grove[0].SurfaceY + 0.05f, grove[0].OriginZ + 7.5f);
        var hero = new KinematicBodyState(heroSpawn, new Vector3(0.3f, 0.9f, 0.3f));
        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        DfBeastInstance beast = DfBeastSimulationEngine.SpawnBeast(901, 0xB3A57001u, heroSpawn + new Vector3(5f, 0.5f, 5f), cavernLayer: 0, threatMultiplier: 1.1f);
        var combat = AnatomicalCombatSettings.FromBank(bank);
        var climate = AlpineClimateSettings.FromBank(bank);

        Span<DfCaveInEvent> caveInEvents = stackalloc DfCaveInEvent[16];
        Span<ShrapnelFragment> shrapnel = stackalloc ShrapnelFragment[16];
        Span<ElfRenderState> elfStates = stackalloc ElfRenderState[ElvenSettlementEngine.MaxElves];
        StrikerGeometry pickaxe = StrikerGeometry.CreatePickaxe();

        uint rng = rngSeed;
        ulong hash = 0xCBF29CE484222325UL;
        int strikes = 0, deaths = 0, falls = 0, mined = 0, trunkHits = 0, caveIns = 0;

        for (ulong tick = 1; tick <= (ulong)ticks; tick++)
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; // Xorshift32
            float u0 = (rng & 0xFF) / 255.0f, u1 = ((rng >> 8) & 0xFF) / 255.0f, u2 = ((rng >> 16) & 0xFF) / 255.0f;

            // 7. Slider chaos: random values across the full range of each slider (the bank clamps them).
            if (tick % 500 == 0)
            {
                foreach (SliderId id in ChaosSliders)
                {
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def));
                    float span = def.MaxValue - def.MinValue;
                    bank.SetSliderValue(id, def.MinValue - span + (rng / (float)uint.MaxValue) * span * 3.0f); // also out of range
                    Assert.InRange(bank.GetSliderValue(id), def.MinValue, def.MaxValue);
                }
                combat = AnatomicalCombatSettings.FromBank(bank);
                climate = AlpineClimateSettings.FromBank(bank);
            }

            // 2. Hero physics with random input.
            float angle = u0 * MathF.Tau;
            var input = new KinematicInput(new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * u1, jump: (rng & 0x1F) == 0);
            AabbVoxelCollider.Step(world, ref hero, in input);
            AssertFinite(hero.Position, "Hero position", tick);
            AssertFinite(hero.Velocity, "Hero velocity", tick);
            if (hero.Position.Y < minY - 32)
            {
                falls++;
                hero = new KinematicBodyState(heroSpawn, hero.HalfExtents);
            }

            // 3. The beast hunts the Hero. A triggered attack is an anatomical strike.
            Vector3 heroPos = hero.Position;
            DfBeastSimulationEngine.StepMicroTick(ref beast, world, in heroPos, TickSeconds, tick, out BeastAttackOutcome attack);
            AssertFinite(beast.Position, "Beast position", tick);
            if (attack.Triggered == 1)
            {
                StrikerGeometry weapon = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast.Descriptor, in combat);
                AnatomicalStrikeReport report = AnatomicalCombatResolver.ResolveStrike(in weapon, tick, in combat, anatomy, ref health);
                strikes++;
                Assert.True(float.IsFinite(report.DamageApplied) && report.DamageApplied >= 0.0f, $"Strike damage at tick {tick}: {report.DamageApplied}");
                Assert.True(float.IsFinite(report.BleedRateAddedMlPerTick) && report.BleedRateAddedMlPerTick >= 0.0f, $"Bleed rate at tick {tick}: {report.BleedRateAddedMlPerTick}");
                Assert.InRange(report.DeepestLayer, -1, 3);
            }
            AnatomicalCombatResolver.StepBleeding(anatomy, in combat, ref health);
            health.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out _, out _); // blood loss can kill
            Assert01(consciousness, "Hero consciousness", tick);
            Assert.True(float.IsFinite(anatomy.ActiveBleedMlPerTick) && anatomy.ActiveBleedMlPerTick >= 0.0f, $"Open bleed rate at tick {tick}: {anatomy.ActiveBleedMlPerTick}");
            Assert01(health.BloodLoss, "Hero blood loss", tick);
            Assert01(health.Pain, "Hero pain", tick);
            Assert01(health.GetOverallHealthFraction(), "Hero health", tick);
            if (health.IsDead || health.IsDowned)
            {
                deaths++;
                health = PawnHealthSet.CreateFresh(); // the next victim
                anatomy = new HumanoidCombatAnatomy();
            }

            // 4. Mining with extreme sliders. Half of the strikes go into a redwood trunk.
            ref readonly GiantRedwoodSite tree = ref grove[(int)((rng >> 3) % (uint)grove.Length)];
            bool atTrunk = (rng & 0x2) != 0;
            int tx = atTrunk ? tree.OriginX + (int)((rng >> 5) % 7) - 3 : minX + (int)((rng >> 5) % (uint)(maxX - minX + 1));
            int tz = atTrunk ? tree.OriginZ + (int)((rng >> 9) % 7) - 3 : minZ + (int)((rng >> 9) % (uint)(maxZ - minZ + 1));
            int ty = atTrunk ? tree.SurfaceY + (int)((rng >> 13) % (uint)tree.Height) : minY + (int)((rng >> 13) % 8);

            StrikerGeometry striker = pickaxe.WithSliders(0.05f + u0 * 12.0f, 0.05f + u1 * 12.0f, 0.01f + u2 * 5.0f);
            Assert.True(float.IsFinite(striker.Momentum) && float.IsFinite(striker.KineticEnergyJoules));
            if (world.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out VoxelExcavationOutcome outcome, out _))
            {
                mined++;
                if (elves.ReportDisturbance(world, tx, ty, tz)) trunkHits++;
            }
            Assert.True(float.IsFinite(outcome.AppliedShearStressKpa) && float.IsFinite(outcome.ExcavationProgress), $"Mining outcome at tick {tick}");

            if (tick % 20 == 0)
            {
                StrikerGeometry boulder = StrikerGeometry.CreateCatapultBoulder().WithSliders(0.05f + u0 * 12.0f, 0.05f + u1 * 12.0f);
                _ = world.ImpactVoxelWithHighKineticProjectile(tx, ty, tz, in boulder, Vector3.UnitY, shrapnel, out _, out var impact, out int fragments);
                Assert.True(float.IsFinite(impact.KineticEnergyJoules), $"Boulder impact at tick {tick}");
                for (int s = 0; s < fragments; s++) AssertFinite(shrapnel[s].Velocity, "Shrapnel velocity", tick);
            }

            // 5. Cave-in scan.
            if (tick % 25 == 0)
            {
                int collapses = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(world, tx, ty, tz, caveInEvents, scanRadius: 3, scanHeight: 4);
                caveIns += collapses;
                for (int c = 0; c < collapses; c++) Assert.True(float.IsFinite(caveInEvents[c].KineticEnergyJoules), $"Cave-in energy at tick {tick}");
            }

            // 6. Hydrology with mud silt in the chamber at the world origin.
            if (tick % 10 == 0)
            {
                int hx = (int)(rng % 6) + 1, hy = (int)((rng >> 4) % 4) + 1, hz = (int)((rng >> 8) % 6) + 1;
                if (world.MineVoxelWithStriker(hx, hy, hz, in striker, out _, out _, out _))
                {
                    hydrology.SetSolid(hx, hy, hz, false);
                    hydrology.AddWater(hx, hy, hz, 4);
                }
                hydrology.Step(tick);
                _ = hydrology.SynchronizeMudSiltToVoxelWorld(world, 0, 0, 0);
            }

            // 1. Elves.
            elves.StepMicroTick(tick, world);

            if (tick % 60 == 0)
            {
                ElvenSettlementTelemetry t = elves.GetTelemetry();
                Assert01(t.MeanMood01, "Elven mood", tick);
                Assert01(t.Grief01, "Elven grief", tick);
                Assert01(t.MeanTreeHealth01, "Mean tree health", tick);
                Assert01(t.MinTreeHealth01, "Minimum tree health", tick);
                Assert.InRange(t.GrowthJobsDone, 0, t.GrowthJobsTotal);
                Assert.True(float.IsFinite(t.DiplomaticGrievance) && t.DiplomaticGrievance >= 0.0f, $"Grievance at tick {tick}: {t.DiplomaticGrievance}");

                int elfCount = elves.ProjectRenderStates(elfStates);
                Assert.Equal(t.Population, elfCount);
                for (int e = 0; e < elfCount; e++)
                {
                    AssertFinite(elfStates[e].Position, "Elf position", tick);
                    Assert01(elfStates[e].Mood01, "Elf mood", tick);
                    hash = Mix(hash, elfStates[e].Position.X + elfStates[e].Position.Y + elfStates[e].Position.Z);
                }

                // Climate with the chaos sliders, at the Hero.
                float kelvin = AlpineSurfaceClimate.SurfaceTemperatureK(ElvenTestGrove.TestSeed, heroPos.X, heroPos.Y, heroPos.Z, seaLevelY: 64.0f, in climate);
                Assert.True(float.IsFinite(kelvin) && kelvin > 0.0f, $"Surface temperature at tick {tick}: {kelvin}");
                float frost = AlpineSurfaceClimate.FrostIndex01(kelvin, in climate);
                Assert01(frost, "Frost index", tick);
                Assert01(AlpineSurfaceClimate.SnowCover01(frost, normalY: u2, in climate), "Snow cover", tick);

                hash = Mix(Mix(Mix(hash, t.MeanMood01), t.MeanTreeHealth01), kelvin);
            }

            hash = Mix(Mix(Mix(hash, hero.Position.X), hero.Position.Y), hero.Position.Z);
            hash = Mix(Mix(Mix(hash, beast.Position.X), beast.Position.Z), health.BloodLoss);
        }

        return new ChaosResult(hash ^ (ulong)mined ^ ((ulong)strikes << 20), strikes, deaths, falls, mined, trunkHits, caveIns, elves.GetTelemetry());
    }

    [Fact]
    public void Chaos_10000Ticks_SevenSystemsOnOneWorld_NoExceptionNoNaNNoValueOutOfRange()
    {
        ChaosResult r = RunChaos(ChaosTicks, rngSeed: 0xC0FFEE42u);
        _output.WriteLine($"{ChaosTicks} ticks: beast strikes {r.Strikes}, Hero deaths {r.HeroDeaths}, Hero falls {r.HeroFalls}, voxels mined {r.Mined} (trunk {r.TrunkHits}), cave-ins {r.CaveIns}");
        _output.WriteLine($"Elves: population {r.Elves.Population}, grown {r.Elves.GrowthJobsDone}/{r.Elves.GrowthJobsTotal}, voxels grown {r.Elves.VoxelsGrown}, mood {r.Elves.MeanMood01:P0}, tree health {r.Elves.MeanTreeHealth01:P0}, missing voxels known {r.Elves.KnownMissingVoxels}");

        // The systems must touch each other, or the run is not a multi-system test.
        Assert.True(r.Strikes > 0, "The beast must strike the Hero.");
        Assert.True(r.Mined > 0, "Mining must remove voxels.");
        Assert.True(r.TrunkHits > 0, "Mining must hit a redwood of the grove.");
        Assert.True(r.Elves.Population > 0 && r.Elves.VoxelsGrown > 0, "The elves must grow their settlement.");
    }

    [Fact]
    public void Chaos_SameSeed_GivesTheSameRun()
    {
        const int ticks = 2_000;
        ChaosResult a = RunChaos(ticks, rngSeed: 0x5EED1234u);
        ChaosResult b = RunChaos(ticks, rngSeed: 0x5EED1234u);
        Assert.Equal(a.StateHash, b.StateHash);
        Assert.Equal(a, b);

        ChaosResult c = RunChaos(ticks, rngSeed: 0x0BADF00Du);
        Assert.NotEqual(a.StateHash, c.StateHash); // a different seed gives a different run
    }
}

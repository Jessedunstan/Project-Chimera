namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.Abyssal;
using Chimera.Core.Common;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Physics;
using Chimera.Core.Portals;
using Chimera.Core.Voxels;
using Xunit;

/// <summary>
/// Independent runtime behavioral and zero-allocation invariant tests for REQ-PRT-01 through REQ-PRT-09
/// across all 8 Portals, Abyssal, and Hollow Earth Core engines (Invariant VI).
/// </summary>
public class ReqPortalsAndEndgameTests
{
    private const ulong CanonicalSeed = 0x3249654F4F44954UL;

    // -------------------------------------------------------------------------
    // REQ-PRT-01: AlienPhysicsPortalHubEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt01_AlienPhysicsPortalHub_InvertedGravityBounceAndSocialPublishing()
    {
        var hub = new AlienPhysicsPortalHubEngine();
        hub.Reset(CanonicalSeed, Vector3.Zero);

        Span<AlienPhysicsPortal> portals = stackalloc AlienPhysicsPortal[AlienPhysicsPortalHubEngine.MaxPortals];
        int initialCount = hub.CopyActivePortals(portals);
        Assert.True(initialCount >= 3);

        // Portal 1 is the canonical Midnight-Gospel inverted-gravity bouncing-ball universe
        AlienPhysicsPortal gospel = portals[0];
        Assert.Equal(PortalOriginKind.ProceduralWild, gospel.Kind);
        Assert.Equal(AlienBodyForm.BouncingBall, gospel.Physics.BodyForm);
        Assert.True(gospel.Physics.GravityMetersPerSec2 < 0.0f);
        Assert.True(gospel.Physics.Restitution01 > 0.5f);

        // Traverse into Midnight-Gospel universe and step kinematics: negative gravity pulls +Y toward ceiling and bounces!
        Assert.True(hub.TryTraversePortal(gospel.PortalId, travelerId: 42UL, isBondedNpc: false, microTick: 1UL, out AlienPhysicsRules activeRules));
        Assert.True(hub.IsInAlienUniverse);
        Assert.Equal(AlienBodyForm.BouncingBall, activeRules.BodyForm);

        Vector3 pos = new(0.0f, 5.0f, 0.0f);
        Vector3 vel = Vector3.Zero;
        bool grounded = false;
        float ceilingY = 12.0f;
        bool hitCeilingAndBouncedDown = false;

        for (int t = 0; t < 180; t++)
        {
            hub.StepAlienKinematics(ref pos, ref vel, ref grounded, floorY: 0.0f, ceilingY: ceilingY, dt: 1.0f / 60.0f);
            if (pos.Y >= ceilingY - 0.05f && vel.Y < 0.0f)
            {
                hitCeilingAndBouncedDown = true;
                break;
            }
        }
        Assert.True(hitCeilingAndBouncedDown, "Inverted gravity must pull traveler upward and elastically bounce off ceiling.");

        hub.ReturnToHomeUniverse();
        Assert.False(hub.IsInAlienUniverse);
        Assert.Equal(AlienBodyForm.HumanoidDefault, hub.ActivePhysics.BodyForm);

        // Community portal creation, PrivateLocal gate, Friend Invite acceptance, and PublicServer publishing
        var customRules = new AlienPhysicsRules
        {
            GravityMetersPerSec2 = 2.5f,
            Restitution01 = 0.8f,
            AirDragPerSec = 0.04f,
            FrictionCoeff = 0.2f,
            TimeScale = 1.0f,
            BodyForm = AlienBodyForm.ElasticGelCube,
            LawFlags = AlienPhysicsLawFlags.ElasticBounce,
            BiomeSeed = 999UL,
            PrimaryHueR = 0.2f,
            PrimaryHueG = 0.9f,
            PrimaryHueB = 0.5f
        };

        const ulong authorId = 1001UL;
        const ulong friendId = 2002UL;
        const ulong strangerId = 3003UL;

        Assert.True(hub.CreateCommunityPortal(authorId, new FixedString64("Gel Cube Bounce Pit"), in customRules, new Vector3(20f, 0f, 20f), 10UL, out uint commId));
        Assert.False(hub.CanTraversePortal(commId, strangerId, isBondedNpc: false));
        Assert.False(hub.CanTraversePortal(commId, friendId, isBondedNpc: false));
        Assert.True(hub.CanTraversePortal(commId, authorId, isBondedNpc: false));

        Assert.True(hub.SendFriendInvite(commId, authorId, friendId, 11UL, out uint inviteId));
        Assert.True(hub.AcceptFriendInvite(inviteId, friendId));
        Assert.True(hub.CanTraversePortal(commId, friendId, isBondedNpc: false));
        Assert.False(hub.CanTraversePortal(commId, strangerId, isBondedNpc: false));

        // Publishing to PublicServer opens access to all travelers and assigns a slug
        Assert.True(hub.PublishPortal(commId, PortalVisibilityScope.PublicServer));
        Assert.True(hub.CanTraversePortal(commId, strangerId, isBondedNpc: false));
        Assert.True(hub.TryGetPortal(commId, out AlienPhysicsPortal published));
        Assert.True(published.IsPublished);
        Assert.False(published.ServerSlug.Equals(default));

        // Bookshelf hub entries map slots to portals
        Span<BookshelfHubEntry> shelf = stackalloc BookshelfHubEntry[AlienPhysicsPortalHubEngine.MaxPortals];
        hub.CopyBookshelfSlots(shelf);
        Assert.True(shelf[published.BookshelfSlotIndex].IsOccupied);
        Assert.Equal(commId, shelf[published.BookshelfSlotIndex].PortalId);
    }

    [Fact]
    public void ReqPrt01_AlienPhysicsPortalHub_SteadyState_ZeroHeapAllocations()
    {
        var hub = new AlienPhysicsPortalHubEngine();
        hub.Reset(CanonicalSeed, Vector3.Zero);
        hub.TryTraversePortal(1u, 1UL, isBondedNpc: false, 0UL, out _);

        Vector3 pos = new(2f, 4f, 2f);
        Vector3 vel = Vector3.Zero;
        bool grounded = false;
        AlienPhysicsPortalHubSnapshot snap = default;

        for (int i = 0; i < 60; i++)
        {
            hub.StepMicroTick((ulong)i, pos);
            hub.StepAlienKinematics(ref pos, ref vel, ref grounded, 0f, 20f, 1.0f / 60.0f);
            hub.CopySnapshotTo(ref snap, (ulong)i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 1860; t++)
        {
            hub.StepMicroTick(t, pos);
            hub.StepAlienKinematics(ref pos, ref vel, ref grounded, 0f, 20f, 1.0f / 60.0f);
            hub.CopySnapshotTo(ref snap, t);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-02: OriginPortalAndColumnEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt02_OriginPortalAge16QuestTraversalBondsAnd2KmProtectedZone()
    {
        var engine = new OriginPortalAndColumnEngine();
        Vector3 birthplace = new(350f, 64f, -240f);
        Vector3 columnCenter = new(0f, 64f, 0f);
        engine.Reset(CanonicalSeed, localPlayerId: 1UL, birthplace, columnCenter, ageBondThreshold: 16.0f);

        // Day-one OriginPortal opens 8-12m from birthplace and sits in slot 0 of CentralPortalColumn
        float distFromBirth = Vector3.Distance(engine.OriginPortal.BirthplacePosition, engine.OriginPortal.PortalPosition);
        Assert.InRange(distFromBirth, 7.9f, 12.1f);
        Assert.True(engine.OriginPortal.IsOpen);
        Assert.Equal(OriginPortalQuestStage.OpenedNearBirthplace, engine.OriginPortal.QuestStage);
        Assert.Equal(1, engine.Column.HousedPortalCount);

        // House an additional portal in the towering column
        Assert.True(engine.HousePortalInColumn(portalId: 77u, ownerId: 500UL, out int slotIdx));
        Assert.True(slotIdx > 0);
        Assert.Equal(2, engine.Column.HousedPortalCount);

        // Before age 16, relative is not yet awaiting at portal
        engine.StepMicroTick(1UL, currentAgeYears: 15.5f, birthplace);
        Assert.False(engine.NearestRelative.IsPresentAtPortal);

        // At age 16 (AgeBond), relative awaits at the OriginPortal; walking near completes the quest & bonds traversal
        engine.StepMicroTick(2UL, currentAgeYears: 16.0f, birthplace + new Vector3(40f, 0f, 40f));
        Assert.True(engine.NearestRelative.IsPresentAtPortal);
        Assert.Equal(OriginPortalQuestStage.RelativeAwaitingAtAgeBond, engine.OriginPortal.QuestStage);
        Assert.False(engine.NearestRelative.HasMetPlayer);

        Assert.True(engine.TryCompleteRelativeMeeting(engine.OriginPortal.PortalPosition, microTick: 3UL));
        Assert.True(engine.NearestRelative.HasMetPlayer);
        Assert.Equal(OriginPortalQuestStage.RelativeMetQuestComplete, engine.OriginPortal.QuestStage);
        Assert.True(engine.CanTraverseOwnerPortal(engine.NearestRelative.EntityId, 1UL));

        // Bonded NPC & Friended Player traversal rights vs stranger denial
        const ulong bondedNpcId = 9001UL;
        const ulong friendPlayerId = 9002UL;
        const ulong strangerId = 9999UL;
        Assert.True(engine.RegisterBondedNpc(bondedNpcId, 1UL, new FixedString64("Loyal Companion")));
        Assert.True(engine.RegisterFriendedPlayer(friendPlayerId, 1UL, new FixedString64("Guildmate")));

        Assert.True(engine.CanTraverseOwnerPortal(bondedNpcId, 1UL));
        Assert.True(engine.CanTraverseOwnerPortal(1UL, friendPlayerId));
        Assert.False(engine.CanTraverseOwnerPortal(strangerId, 1UL));

        // 2 km (2000m) ProtectedPortalZone: indestructible, non-editable, zero damage inside; allowed outside
        Assert.Equal(2000.0f, engine.ProtectedZone.RadiusMeters);
        Assert.False(engine.TryEditVoxelInWorld(500, 64, 500));
        Assert.Equal(0.0f, engine.EvaluateDamageAtPosition(new Vector3(1200f, 64f, 0f), 85.0f));

        Assert.True(engine.TryEditVoxelInWorld(2100, 64, 0));
        Assert.Equal(85.0f, engine.EvaluateDamageAtPosition(new Vector3(2100f, 64f, 0f), 85.0f));

        OriginPortalAndColumnSnapshot snap = default;
        engine.CopySnapshotTo(ref snap, 3UL);
        Assert.Equal(1UL, snap.BlockedEditAttempts);
        Assert.Equal(85.0f, snap.BlockedDamageTotal);
    }

    [Fact]
    public void ReqPrt02_OriginPortalAndColumn_SteadyState_ZeroHeapAllocations()
    {
        var engine = new OriginPortalAndColumnEngine();
        engine.Reset(CanonicalSeed, 1UL, new Vector3(100f, 64f, 100f), Vector3.Zero, 16.0f);
        OriginPortalAndColumnSnapshot snap = default;

        for (ulong t = 0; t < 60; t++)
        {
            engine.StepMicroTick(t, 16.0f, new Vector3(50f, 64f, 50f));
            engine.TryEditVoxelInWorld(100, 64, 100);
            engine.EvaluateDamageAtPosition(new Vector3(100f, 64f, 100f), 20.0f);
            engine.CopySnapshotTo(ref snap, t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 660; t++)
        {
            engine.StepMicroTick(t, 16.0f, new Vector3(50f, 64f, 50f));
            engine.TryEditVoxelInWorld(100, 64, 100);
            engine.EvaluateDamageAtPosition(new Vector3(100f, 64f, 100f), 20.0f);
            engine.CopySnapshotTo(ref snap, t);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-03: CitizenQuestGuildEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt03_CitizenQuestGuild_LiveNeedsPostFarmPestQuestsAndCompleteOnClear()
    {
        var guild = new CitizenQuestGuildEngine();
        var needs = new SettlementNeedSample
        {
            SettlementId = 1u,
            FoodSaturation01 = 0.35f,
            FarmPestPressure01 = 0.70f,
            WaterSupply01 = 0.30f,
            ShelterIntegrity01 = 0.85f,
            MedicalNeed01 = 0.10f,
            FuelAndOreNeed01 = 0.20f,
            ActiveFarmPlots = 3,
            FarmCenter = new Vector3(24f, 10f, -16f),
            SettlementCenter = Vector3.Zero
        };

        guild.Reset(CanonicalSeed, in needs);

        Span<CitizenQuestEntry> quests = stackalloc CitizenQuestEntry[CitizenQuestGuildEngine.MaxQuests];
        int qCount = guild.CopyQuests(quests);
        Assert.True(qCount >= 3); // ClearFarmPests, HarvestAndRestockFarm, RepairFarmIrrigation

        CitizenQuestEntry pestQuest = default;
        bool foundPestQuest = false;
        for (int i = 0; i < qCount; i++)
        {
            if (quests[i].Kind == GuildQuestKind.ClearFarmPests)
            {
                pestQuest = quests[i];
                foundPestQuest = true;
                break;
            }
        }
        Assert.True(foundPestQuest);
        Assert.True(guild.AcceptQuest(pestQuest.QuestId, assigneeEntityId: 42UL));

        Span<FarmPestTarget> pests = stackalloc FarmPestTarget[CitizenQuestGuildEngine.MaxFarmPests];
        int pestCount = guild.CopyActivePests(pests);
        Assert.Equal(pestQuest.TargetCount, pestCount);

        // Strike and clear every spawned farm pest
        ulong tick = 10UL;
        for (int i = 0; i < pestCount; i++)
        {
            int killed = guild.TryStrikeFarmPestAt(pests[i].Position, radiusMeters: 0.5f, damage01: 1.5f, tick++, out uint affectedQuestId);
            Assert.True(killed >= 1);
            Assert.Equal(pestQuest.QuestId, affectedQuestId);
        }

        Assert.Equal(0, guild.CopyActivePests(pests));
        Assert.True(guild.Guild.CompletedQuestCount >= 1);
        Assert.True(guild.Guild.CumulativeGoldPaid >= pestQuest.RewardGold);
    }

    [Fact]
    public void ReqPrt03_CitizenQuestGuild_SteadyState_ZeroHeapAllocations()
    {
        var guild = new CitizenQuestGuildEngine();
        var needs = new SettlementNeedSample
        {
            SettlementId = 1u,
            FoodSaturation01 = 0.5f,
            FarmPestPressure01 = 0.6f,
            WaterSupply01 = 0.8f,
            ShelterIntegrity01 = 0.9f,
            MedicalNeed01 = 0.1f,
            FuelAndOreNeed01 = 0.1f,
            ActiveFarmPlots = 2,
            FarmCenter = new Vector3(12f, 0f, 12f),
            SettlementCenter = Vector3.Zero
        };
        guild.Reset(CanonicalSeed, in needs);
        CitizenQuestGuildSnapshot snap = default;

        for (ulong t = 0; t < 60; t++)
        {
            guild.StepMicroTick(t, in needs);
            guild.CopySnapshotTo(ref snap, t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 660; t++)
        {
            guild.StepMicroTick(t, in needs);
            guild.CopySnapshotTo(ref snap, t);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-04: RestCampfireEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt04_RestCampfire_HealsRestoresNourishesSleepsAndStacksUniquePartyBuffs()
    {
        var engine = new RestCampfireEngine();
        engine.Reset(CanonicalSeed);
        var settings = RestCampfireSettings.Default;
        var world = new VoxelWorld();

        Vector3 firePos = new(4.5f, 2.0f, 4.5f);
        Assert.True(engine.TryLightCampfire(firePos, ownerEntityId: 1UL, in settings, out uint fireId, voxelWorld: world));

        // Law IV: hearth anchored on solid ground (no floating blocks)
        Assert.True(world.GetVoxel(4, 1, 4).IsSolid);
        Assert.True(world.GetVoxel(4, 2, 4).IsSolid);

        // Injured hero with one damaged part and one destroyed (amputated) part
        PawnHealthSet heroHealth = PawnHealthSet.CreateFresh();
        heroHealth.InflictDamage(PawnBodyPartIndex.Torso, 18.0f);
        heroHealth.AmputatePart(PawnBodyPartIndex.LeftHand);
        heroHealth.BloodLoss = 0.25f;
        float initialTorsoEff = heroHealth.GetPartEfficiency(PawnBodyPartIndex.Torso);
        float initialBloodLoss = heroHealth.BloodLoss;
        float initialPain = heroHealth.Pain;

        var heroNeeds = new PawnNeedTracker(1UL) { FoodSaturation = 0.35f, RestEnergy = 0.25f, PhysicalExertion = 0.7f };

        // Solo resting at fire first to measure baseline buff multiplier
        Span<CampfireRestParticipant> solo = stackalloc CampfireRestParticipant[1];
        solo[0] = new CampfireRestParticipant
        {
            EntityId = 1UL,
            Position = firePos + new Vector3(1.5f, 0f, 0f),
            IsAlive = true,
            IsPlayer = true,
            WantsToRest = true,
            PreferredBuffKind = CampfireBuffKind.HearthWarmth
        };
        Span<CampfireRest> soloOut = stackalloc CampfireRest[1];
        engine.StepMicroTick(1UL, in settings, solo, soloOut);
        float soloMult = soloOut[0].TotalBuffMultiplier;
        Assert.Equal((byte)1, soloOut[0].StackedUniqueBuffCount);
        Assert.True(soloOut[0].IsRestingAtFire);
        Assert.True(soloOut[0].CountsAsSleep);

        // Now 4 party members rest around the fire (even with colliding PreferredBuffKind, engine resolves unique kinds!)
        Span<CampfireRestParticipant> party = stackalloc CampfireRestParticipant[4];
        for (int i = 0; i < 4; i++)
        {
            party[i] = new CampfireRestParticipant
            {
                EntityId = (ulong)(i + 1),
                Position = firePos + new Vector3(1.5f, 0f, i * 0.5f),
                IsAlive = true,
                IsPlayer = i == 0,
                WantsToRest = true,
                PreferredBuffKind = CampfireBuffKind.HearthWarmth
            };
        }
        Span<CampfireRest> partyOut = stackalloc CampfireRest[4];

        for (ulong t = 2UL; t <= 120UL; t++)
        {
            engine.StepMicroTick(t, in settings, party, partyOut);
            RestCampfireEngine.ApplyCampfireHealing(ref heroHealth, partyOut[0].HealFractionDelta, partyOut[0].PainReliefDelta);
            RestCampfireEngine.ApplyCampfireRestToNeeds(heroNeeds, partyOut[0].NourishDelta, partyOut[0].SleepRestDelta, partyOut[0].CountsAsSleep);
        }

        Assert.Equal((byte)4, partyOut[0].StackedUniqueBuffCount);
        Assert.True(partyOut[0].TotalBuffMultiplier > soloMult);
        Assert.True(partyOut[0].ManaDelta > 0.0f);
        Assert.True(partyOut[0].StaminaDelta > 0.0f);
        Assert.True(heroHealth.GetPartEfficiency(PawnBodyPartIndex.Torso) > initialTorsoEff);
        Assert.Equal(0.0f, heroHealth.GetPartEfficiency(PawnBodyPartIndex.LeftHand)); // Severed parts do NOT regrow
        Assert.True(heroHealth.BloodLoss < initialBloodLoss);
        Assert.True(heroHealth.Pain < initialPain);
        Assert.True(heroNeeds.FoodSaturation > 0.35f);
        Assert.True(heroNeeds.RestEnergy > 0.25f);
        Assert.True(heroNeeds.IsSleeping);

        // Moving away preserves lingering stacked party buffs temporarily
        party[0].WantsToRest = false;
        engine.StepMicroTick(121UL, in settings, party.Slice(0, 1), partyOut.Slice(0, 1));
        Assert.False(partyOut[0].IsRestingAtFire);
        Assert.Equal((byte)4, partyOut[0].StackedUniqueBuffCount);

        Assert.True(engine.TryExtinguishCampfire(fireId));
    }

    [Fact]
    public void ReqPrt04_RestCampfire_SteadyState_ZeroHeapAllocations()
    {
        var engine = new RestCampfireEngine();
        engine.Reset(CanonicalSeed);
        var settings = RestCampfireSettings.Default;
        Vector3 firePos = Vector3.Zero;
        engine.TryLightCampfire(firePos, 1UL, in settings, out _);

        Span<CampfireRestParticipant> party = stackalloc CampfireRestParticipant[3];
        for (int i = 0; i < 3; i++)
        {
            party[i] = new CampfireRestParticipant
            {
                EntityId = (ulong)(i + 1),
                Position = new Vector3(1.0f + i, 0f, 0f),
                IsAlive = true,
                IsPlayer = i == 0,
                WantsToRest = true
            };
        }
        Span<CampfireRest> outcomes = stackalloc CampfireRest[3];
        PawnHealthSet health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Torso, 5.0f);

        for (ulong t = 0; t < 60; t++)
        {
            engine.StepMicroTick(t, in settings, party, outcomes);
            RestCampfireEngine.ApplyCampfireHealing(ref health, outcomes[0].HealFractionDelta, outcomes[0].PainReliefDelta);
            _ = engine.BuildSnapshot(t, in settings, in outcomes[0]);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 660; t++)
        {
            engine.StepMicroTick(t, in settings, party, outcomes);
            RestCampfireEngine.ApplyCampfireHealing(ref health, outcomes[0].HealFractionDelta, outcomes[0].PainReliefDelta);
            _ = engine.BuildSnapshot(t, in settings, in outcomes[0]);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-05: AbyssalManaLayerEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt05_AbyssalManaLayer_TwoMilePurpleMagmaPureManaLakeAndTripleBarrierFloor()
    {
        var engine = new AbyssalManaLayerEngine();
        engine.Reset(CanonicalSeed);
        var settings = AbyssalManaLayerSettings.Default;
        const int surfaceY = 64;

        float magmaTopY = AbyssalManaLayerEngine.GetAbyssalMagmaHorizonWorldY(surfaceY, in settings);
        float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in settings);
        float barrierTopY = AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in settings);

        // Verify exact REQ-PRT-05 geometry: 2+ miles depth, 100m below magma -> 3 barrier walls spaced 2m apart
        Assert.True(settings.AbyssalMagmaDepthMeters >= AbyssalManaLayerSettings.TwoMilesMeters);
        Assert.Equal(100.0f, magmaTopY - barrierTopY, precision: 3);

        // Sample wide horizontal area at magma horizon -> finds glowing purple mana-rich magma pools
        bool foundMagmaPool = false;
        for (int x = -32; x <= 32 && !foundMagmaPool; x += 4)
        {
            AbyssalStratumSample s = engine.SampleStratum(x, (int)MathF.Floor(magmaTopY) - 2, 0, surfaceY, in settings);
            if (s.Zone == AbyssalStratumZone.AbyssalMagma)
            {
                foundMagmaPool = true;
                Assert.Equal(MaterialId.LiquidMagma, s.Material);
                Assert.True(s.PurpleGlowIntensity01 >= 0.85f);
                Assert.True(s.ManaConcentration01 >= 0.55f);
                Assert.True(s.IsFluid);
            }
        }
        Assert.True(foundMagmaPool);

        // Pure mana lake sits beneath the magma band
        AbyssalStratumSample lakeSample = engine.SampleStratum(0, (int)MathF.Floor(lakeTopY) - 4, 0, surfaceY, in settings);
        Assert.Equal(AbyssalStratumZone.PureManaLake, lakeSample.Zone);
        Assert.True(lakeSample.ManaConcentration01 >= 0.72f);
        Assert.True(lakeSample.IsFluid);

        // 3 impassable barrier walls spaced 2m apart + sealed interstices
        for (int w = 0; w < 3; w++)
        {
            int wallY = (int)MathF.Round(AbyssalManaLayerEngine.GetTripleBarrierWallWorldY(surfaceY, w, in settings));
            AbyssalStratumSample wall = engine.SampleStratum(0, wallY, 0, surfaceY, in settings);
            Assert.Equal(AbyssalStratumZone.TripleBarrier, wall.Zone);
            Assert.Equal((sbyte)w, wall.TripleBarrierLayerIndex);
            Assert.True(wall.IsImpassable);
        }

        int intersticeY = (int)MathF.Round(AbyssalManaLayerEngine.GetTripleBarrierWallWorldY(surfaceY, 0, in settings) - 1.0f);
        AbyssalStratumSample gap = engine.SampleStratum(0, intersticeY, 0, surfaceY, in settings);
        Assert.Equal(AbyssalStratumZone.BarrierInterstice, gap.Zone);
        Assert.True(gap.IsImpassable);

        // EnforceTripleBarrierFloor clamps entity above barrier floor
        Vector3 pos = new(0f, barrierTopY - 5.0f, 0f);
        Vector3 vel = new(0f, -20.0f, 0f);
        Assert.True(engine.EnforceTripleBarrierFloor(ref pos, ref vel, surfaceY, in settings));
        Assert.True(pos.Y >= barrierTopY + 1.0f);
        Assert.Equal(0.0f, vel.Y);
        Assert.Equal(1, engine.TripleBarrierClampCount);
    }

    [Fact]
    public void ReqPrt05_AbyssalManaLayer_SteadyState_ZeroHeapAllocations()
    {
        var engine = new AbyssalManaLayerEngine();
        engine.Reset(CanonicalSeed);
        var settings = AbyssalManaLayerSettings.Default;
        Vector3 pos = new(0f, 64f - 3225f, 0f);
        Vector3 vel = Vector3.Zero;

        for (ulong t = 0; t < 60; t++)
        {
            _ = engine.StepMicroTick(t, ref pos, ref vel, 64, in settings, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 660; t++)
        {
            _ = engine.StepMicroTick(t, ref pos, ref vel, 64, in settings, out _);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-06: ManaPoisoningAndBossArenaEngine (Depth Mana Poisoning)
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt06_DepthManaPoisoning_KillsUnshieldedHeroAndSpiritBeastUpgradeExtendsSafeDepth()
    {
        var engine = new ManaPoisoningAndBossArenaEngine();
        var abyssSettings = AbyssalManaLayerSettings.Default;
        var poisonSettings = ManaPoisoningSettings.Default;
        var bossSettings = BossArenaSettings.Default;

        engine.Reset(CanonicalSeed, Vector3.Zero, surfaceY: 64, in abyssSettings, in poisonSettings, in bossSettings, initialSpiritBeastLevel: 0);

        var lakeSample = new AbyssalStratumSample
        {
            Zone = AbyssalStratumZone.PureManaLake,
            Material = MaterialId.LiquidWater,
            DepthMeters = 3250.0f,
            ManaConcentration01 = 0.95f,
            IsFluid = true
        };

        // Baseline Level 0 safe depth & dwell time at 3,250m
        float baseSafeDepth = ManaPoisoningAndBossArenaEngine.ComputeSafeDepthMeters(engine.ManaAbsorptionRate, in poisonSettings);
        float mana0 = 200.0f;
        PawnHealthSet health0 = PawnHealthSet.CreateFresh();
        DepthManaDrain drainLvl0 = engine.StepDepthManaPoisoning(3250.0f, in lakeSample, in poisonSettings, ref mana0, 200.0f, ref health0, 1.0f / 60.0f);
        Assert.True(drainLvl0.RawManaDrainPerSec > 0.0f);
        Assert.True(drainLvl0.NetManaDrainPerSec > 0.0f);

        // Prolonged exposure at 2+ miles drains mana to zero and lethally kills even a high-level full-health hero
        for (int t = 0; t < 2400 && !health0.IsDead; t++)
        {
            engine.StepDepthManaPoisoning(3250.0f, in lakeSample, in poisonSettings, ref mana0, 200.0f, ref health0, 1.0f / 60.0f);
        }
        Assert.Equal(0.0f, mana0);
        Assert.True(health0.IsDead, "Extreme 2+ mile depth mana poisoning must kill unshielded players.");

        // Reset and upgrade Spirit Beast's ManaAbsorptionRate multiple times -> safe depth, net drain & dwell time improve
        engine.Reset(CanonicalSeed, Vector3.Zero, surfaceY: 64, in abyssSettings, in poisonSettings, in bossSettings, initialSpiritBeastLevel: 0);
        float currency = 5000.0f;
        for (int u = 0; u < 5; u++)
        {
            Assert.True(engine.TryUpgradeSpiritBeastAbsorption(ref currency, in poisonSettings, out float cost));
            Assert.True(cost > 0.0f);
        }

        float upgradedSafeDepth = ManaPoisoningAndBossArenaEngine.ComputeSafeDepthMeters(engine.ManaAbsorptionRate, in poisonSettings);
        Assert.True(upgradedSafeDepth > baseSafeDepth);

        float manaUp = 200.0f;
        PawnHealthSet healthUp = PawnHealthSet.CreateFresh();
        DepthManaDrain drainUpgraded = engine.StepDepthManaPoisoning(3250.0f, in lakeSample, in poisonSettings, ref manaUp, 200.0f, ref healthUp, 1.0f / 60.0f);
        Assert.True(drainUpgraded.NetManaDrainPerSec < drainLvl0.NetManaDrainPerSec);
        Assert.True(drainUpgraded.SafeDwellTimeRemainingSeconds > drainLvl0.SafeDwellTimeRemainingSeconds);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-07: ManaPoisoningAndBossArenaEngine (Territorial Adolescent Bosses)
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt07_TerritorialAdolescentBosses_MetamorphosisEmergenceRetreatAndOpportunisticRivalInvasion()
    {
        var engine = new ManaPoisoningAndBossArenaEngine();
        var abyssSettings = AbyssalManaLayerSettings.Default;
        var poisonSettings = ManaPoisoningSettings.Default;
        var bossSettings = new BossArenaSettings(
            bossCount: 3,
            arenaRingRadiusMeters: 50.0f,
            arenaRadiusMeters: 30.0f,
            metamorphosisDurationSeconds: 2.0f, // Fast deterministic metamorphosis window for test
            emergenceSpeedMps: 30.0f,
            patrolSpeedMps: 8.0f,
            retreatSpeedMps: 35.0f,
            invasionSpeedMps: 18.0f,
            retreatHpFractionThreshold: 0.50f,
            invasionMinHpFraction: 0.65f,
            recoveryDurationSeconds: 3.0f,
            baseBossMaxHp: 1000.0f,
            baseBossStagger: 120.0f);

        engine.Reset(CanonicalSeed, Vector3.Zero, surfaceY: 64, in abyssSettings, in poisonSettings, in bossSettings, initialSpiritBeastLevel: 10);

        // Every boss begins inside PureManaLake in MetamorphosingInManaLake (Law IX/XI: never spawning out of thin air)
        ReadOnlySpan<AdolescentBoss> initialBosses = engine.GetBosses();
        for (int i = 0; i < initialBosses.Length; i++)
        {
            Assert.Equal(AdolescentBossState.MetamorphosingInManaLake, initialBosses[i].State);
            Assert.True(initialBosses[i].IsInManaLake);
        }

        // Step simulation with NO real player fighting -> bosses emerge and patrol, and ZERO rival invasions occur!
        var cavernSample = new AbyssalStratumSample { Zone = AbyssalStratumZone.AbyssalCavernAir, DepthMeters = 3218.0f, ManaConcentration01 = 0.2f };
        float heroMana = 500.0f;
        PawnHealthSet heroHealth = PawnHealthSet.CreateFresh();
        Vector3 distantHeroPos = new(500f, 64f - 3218f, 500f);

        for (ulong t = 1; t <= 400; t++)
        {
            engine.StepMicroTick(t, distantHeroPos, isRealPlayerHeroActive: false, 64, in abyssSettings, in cavernSample, in poisonSettings, in bossSettings, ref heroMana, 500f, ref heroHealth, out _, out _);
        }

        Assert.False(engine.ActiveInvasion.IsActive, "Rival bosses must NOT invade when no real player is fighting in an arena.");
        ReadOnlySpan<AdolescentBoss> patrollingBosses = engine.GetBosses();
        Assert.Equal(AdolescentBossState.PatrollingArena, patrollingBosses[0].State);
        Assert.Equal(AdolescentBossState.PatrollingArena, patrollingBosses[1].State);

        // Move a real player hero into Arena 0 to fight Boss 0 -> triggers opportunistic RivalArenaInvasion from a patrolling rival!
        Vector3 arena0Pos = engine.GetArenas()[0].CenterPosition;
        ManaPoisoningAndBossArenaSnapshot fightSnap = default;
        for (ulong t = 401; t <= 415; t++)
        {
            fightSnap = engine.StepMicroTick(t, arena0Pos, isRealPlayerHeroActive: true, 64, in abyssSettings, in cavernSample, in poisonSettings, in bossSettings, ref heroMana, 500f, ref heroHealth, out _, out _);
        }

        Assert.True(fightSnap.HeroInCombatWithBoss);
        Assert.Equal(0, fightSnap.HeroCurrentArenaId);
        Assert.True(engine.ActiveInvasion.IsActive);
        Assert.Equal(0, engine.ActiveInvasion.TargetArenaId);
        Assert.NotEqual(0, engine.ActiveInvasion.InvaderBossId);

        // Strike Boss 0 below 50% HP -> triggers RetreatBelowHalfHp back into PureManaLake & RecoveringInManaLake
        float bigHit = engine.GetBosses()[0].Gauntlet.MaxHp * 0.60f;
        Assert.True(engine.TryStrikeBoss(bossIndex: 0, incomingDamage: bigHit, staggerDelta: 50.0f, microTick: 416UL, in bossSettings, out bool triggeredRetreat));
        Assert.True(triggeredRetreat);
        Assert.Equal(AdolescentBossState.RetreatingBelowHalfHp, engine.GetBosses()[0].State);

        for (ulong t = 417; t <= 620; t++)
        {
            engine.StepMicroTick(t, arena0Pos, isRealPlayerHeroActive: true, 64, in abyssSettings, in cavernSample, in poisonSettings, in bossSettings, ref heroMana, 500f, ref heroHealth, out _, out _);
        }
        Assert.True(engine.GetBosses()[0].State is AdolescentBossState.RecoveringInManaLake or AdolescentBossState.EmergingToMagmaArena);
    }

    [Fact]
    public void ReqPrt06And07_ManaPoisoningAndBossArena_SteadyState_ZeroHeapAllocations()
    {
        var engine = new ManaPoisoningAndBossArenaEngine();
        var abyssSettings = AbyssalManaLayerSettings.Default;
        var poisonSettings = ManaPoisoningSettings.Default;
        var bossSettings = BossArenaSettings.Default;
        engine.Reset(CanonicalSeed, Vector3.Zero, 64, in abyssSettings, in poisonSettings, in bossSettings, initialSpiritBeastLevel: 6);

        Vector3 arena0 = engine.GetArenas()[0].CenterPosition;
        var stratum = new AbyssalStratumSample { Zone = AbyssalStratumZone.AbyssalCavernAir, DepthMeters = 3218f, ManaConcentration01 = 0.4f };
        float mana = 500f;
        PawnHealthSet health = PawnHealthSet.CreateFresh();

        for (ulong t = 0; t < 120; t++)
        {
            engine.StepMicroTick(t, arena0, isRealPlayerHeroActive: true, 64, in abyssSettings, in stratum, in poisonSettings, in bossSettings, ref mana, 500f, ref health, out _, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 120; t < 720; t++)
        {
            engine.StepMicroTick(t, arena0, isRealPlayerHeroActive: true, 64, in abyssSettings, in stratum, in poisonSettings, in bossSettings, ref mana, 500f, ref health, out _, out _);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-08: PrimordialDragonAndEcologyEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt08_PrimordialDragonFalseSun_ManaEcologyEvolutionAndPlanetaryConsumption()
    {
        var cfg = new PrimordialDragonConfig(
            seed: CanonicalSeed,
            falseSunCenter: new Vector3(0f, 72f, 0f),
            shellRadiusMeters: 7.5f,
            basePlanetaryManaOutput: 140.0f,
            baseMetamorphosisRatePerSec: 0.002f,
            evolutionAccelerationFactor: 4.5f,
            basinRadiusMeters: 36.0f);

        var engineA = new PrimordialDragonAndEcologyEngine(in cfg);
        var engineB = new PrimordialDragonAndEcologyEngine(in cfg);

        // Initial ecology contains both ManaGrazers and Predators
        PrimordialDragonAndEcologySnapshot snap = default;
        engineA.CopySnapshotTo(ref snap);
        Assert.True(snap.AliveGrazerCount > 0);
        Assert.True(snap.AlivePredatorCount > 0);

        // Spawn a deterministic predator/prey encounter within basin so predation & mana siphoning are exercised
        engineA.SpawnEcologyEntity(HollowEarthEcologyRole.ManaGrazer, new Vector3(4.0f, 15.0f, 4.0f), 777UL);
        engineB.SpawnEcologyEntity(HollowEarthEcologyRole.ManaGrazer, new Vector3(4.0f, 15.0f, 4.0f), 777UL);
        engineA.SpawnEcologyEntity(HollowEarthEcologyRole.Predator, new Vector3(4.8f, 15.0f, 4.0f), 888UL);
        engineB.SpawnEcologyEntity(HollowEarthEcologyRole.Predator, new Vector3(4.8f, 15.0f, 4.0f), 888UL);

        float initialManaOut = engineA.FalseSunEgg.PlanetaryManaOutput;

        // Run 2,400 ticks (40s) so grazers graze False Sun mana, predators hunt, and rapid evolution advances
        for (ulong t = 1; t <= 2400; t++)
        {
            engineA.StepMicroTick(t);
            engineB.StepMicroTick(t);
        }

        // Strict determinism across identical configs
        Assert.Equal(engineA.StateHash, engineB.StateHash);

        engineA.CopySnapshotTo(ref snap);
        Assert.True(snap.TotalManaGrazed > 0.0);
        Assert.True(snap.TotalPredations > 0);
        Assert.True(snap.TotalEvolutions > 0);
        Assert.True(snap.MeanEvolutionGeneration > 1.0f);
        Assert.True(engineA.FalseSunEgg.PlanetaryManaOutput > initialManaOut);
        Assert.True(engineA.FalseSunEgg.TotalManaEmitted > 0.0);

        // Suppression delays hatching and lowers progress
        float preSuppress = engineA.FalseSunEgg.MetamorphosisProgress01;
        engineA.SuppressMetamorphosis(0.15f, durationTicks: 180U);
        Assert.True(engineA.FalseSunEgg.MetamorphosisProgress01 < preSuppress);
        Assert.Equal((byte)0, engineA.FalseSunEgg.IsConsumingPlanet);

        // Reaching 100% metamorphosis triggers PlanetaryConsumption
        engineA.AdjustMetamorphosis(1.0f);
        Assert.Equal(PrimordialDragonEggStage.PlanetaryConsumption, engineA.FalseSunEgg.Stage);
        Assert.Equal((byte)1, engineA.FalseSunEgg.IsConsumingPlanet);
    }

    [Fact]
    public void ReqPrt08_PrimordialDragonAndEcology_SteadyState_ZeroHeapAllocations()
    {
        var engine = new PrimordialDragonAndEcologyEngine(PrimordialDragonConfig.Default);
        PrimordialDragonAndEcologySnapshot snap = default;

        for (ulong t = 0; t < 60; t++)
        {
            engine.StepMicroTick(t);
            engine.CopySnapshotTo(ref snap);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 660; t++)
        {
            engine.StepMicroTick(t);
            engine.CopySnapshotTo(ref snap);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-PRT-09: HollowEarthDimensionEngine (Option A Flat-Grid + AntipodalSky)
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqPrt09_HollowEarthOptionA_IsolatedFlatGridFluidsCaveInsAndInvertedAntipodalSky()
    {
        var dim = new HollowEarthDimensionEngine(HollowEarthDimensionConfig.Default);
        Vector3 overworldOrigin = new(123f, 70f, -456f);
        dim.EnterDimension(overworldOrigin);
        Assert.True(dim.IsPlayerInsideDimension);

        // 2-block +Y-up headroom cleared at spawn
        int spawnFloorY = (int)MathF.Floor(HollowEarthDimensionEngine.EvaluateInteriorFloorHeight(dim.Config.Seed, dim.Config.BaseFloorElevationY, 0.5f, 0.5f));
        Assert.False(dim.DimensionWorld.GetVoxel(0, spawnFloorY + 1, 0).IsSolid);
        Assert.False(dim.DimensionWorld.GetVoxel(0, spawnFloorY + 2, 0).IsSolid);

        // Native 0-7 pressurized fluids + AabbVoxelCollider kinematics
        Assert.True(dim.InjectWater(2, spawnFloorY + 2, 2, depth: 7));
        int waterBefore = dim.FluidSimulator.TotalWaterVolume;
        Assert.True(waterBefore >= 7);

        var dragonCfg = PrimordialDragonConfig.Default;
        var dragonEngine = new PrimordialDragonAndEcologyEngine(in dragonCfg);
        var moveInput = new KinematicInput(new Vector2(0.0f, 1.0f), jump: true);
        float startY = dim.PlayerBody.Position.Y;

        for (ulong t = 1; t <= 45; t++)
        {
            dragonEngine.StepMicroTick(t);
            dim.StepMicroTick(t, in moveInput, in dragonEngine.FalseSunEgg);
        }

        Assert.NotEqual(startY, dim.PlayerBody.Position.Y);

        // Mine middle support of crystal pillar at (10, floorY+3, 10) -> disconnects upper crystal blocks above terrain ridge and triggers DF cave-in
        int pillarFloorY = (int)MathF.Floor(HollowEarthDimensionEngine.EvaluateInteriorFloorHeight(dim.Config.Seed, dim.Config.BaseFloorElevationY, 10.5f, 10.5f));
        var pickaxe = new StrikerGeometry(massKg: 2.5f, velocityMs: 14.0f, contactAreaMm2: 18.0f, sharpnessRatio: 1.2f, MaterialId.MetalSteel);
        Assert.True(dim.TryMineVoxel(10, pillarFloorY + 3, 10, in pickaxe, out MaterialId minedMat));
        Assert.Equal(MaterialId.GemCrystal, minedMat);

        dim.StepMicroTick(46UL, new KinematicInput(Vector2.Zero, false), in dragonEngine.FalseSunEgg);
        Assert.True(dim.TotalCaveInsTriggered > 0, "Mining pillar support inside Hollow Earth Option A must trigger DF cave-in.");

        // Inverted AntipodalSky projection maps opposite XZ coordinates overhead and points toward overhead False Sun
        AntipodalSkyProjectionSummary sky = dim.AntipodalSummary;
        Assert.Equal(HollowEarthDimensionEngine.AntipodalCellCount, sky.SampledCellCount);
        Assert.True(sky.OverheadDragonDir.Y > 0.5f);
        Assert.Equal(-dim.PlayerBody.Position.X, sky.AntipodalCenterXZ.X, precision: 3);
        Assert.Equal(-dim.PlayerBody.Position.Z, sky.AntipodalCenterXZ.Y, precision: 3);

        ReadOnlySpan<AntipodalSkyCell> cells = dim.AntipodalSkyGrid;
        Assert.True(cells[0].SkyWorldPos.Y > dim.PlayerBody.Position.Y);

        // Exit restores exact overworld return position
        dim.ExitDimension(out Vector3 returned);
        Assert.False(dim.IsPlayerInsideDimension);
        Assert.Equal(overworldOrigin, returned);
    }

    [Fact]
    public void ReqPrt09_HollowEarthOptionA_SteadyState_ZeroHeapAllocations()
    {
        var dim = new HollowEarthDimensionEngine(HollowEarthDimensionConfig.Default);
        dim.EnterDimension(new Vector3(10f, 64f, 10f));
        var dragonEgg = new PrimordialDragonAndEcologyEngine(PrimordialDragonConfig.Default).FalseSunEgg;
        var idleInput = new KinematicInput(new Vector2(0.4f, 0.2f), false);
        HollowEarthDimensionSnapshot snap = default;

        for (ulong t = 0; t < 60; t++)
        {
            dim.StepMicroTick(t, in idleInput, in dragonEgg);
            dim.CopySnapshotTo(ref snap, t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 420; t++)
        {
            dim.StepMicroTick(t, in idleInput, in dragonEgg);
            dim.CopySnapshotTo(ref snap, t);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}

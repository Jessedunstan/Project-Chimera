using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Multiplayer;
using Chimera.Core.Physics.Vehicles;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Multiplayer;

public sealed class CoopAirshipAndGateSyncTests
{
    [Fact]
    public void AirshipCrewStationEngine_BoardAndStepDeckCrewCollision_WalksRelativeToTiltedHullAndHandlesBreach()
    {
        var engine = new AirshipCrewStationEngine();
        Vector3 worldCenter = new(12f, 110f, -8f);
        engine.InitializeDefaultStations(worldCenter);

        Vector3 startLocalPos = new(engine.HullGrid.SizeX * 0.5f, 1.5f, engine.HullGrid.SizeZ * 0.5f);
        Assert.True(engine.TryBoardCrew(101UL, startLocalPos, out int crewIndex));
        Assert.Equal(0, crewIndex);

        var deckTransform = AirshipDeckTransform.CreateDefault(worldCenter, engine.HullGrid.SizeX, engine.HullGrid.SizeZ);
        deckTransform.Orientation = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.35f, 0.08f, -0.06f));
        deckTransform.LinearVelocity = new Vector3(4.5f, 0.2f, -2.0f);
        deckTransform.AngularVelocityRadPerSec = new Vector3(0.0f, 0.22f, 0.0f);

        CrewMemberDeckState crew = engine.Crew[crewIndex];
        var walkInput = new CrewDeckControlInput
        {
            LocalMoveDirection = new Vector2(0.0f, 1.0f),
            MoveSpeedMps = 4.5f,
        };

        for (ulong tick = 1; tick <= 90; tick++)
        {
            AirshipCrewStationEngine.StepDeckCrewCollision(
                engine.DeckVolume,
                in deckTransform,
                ref crew,
                in walkInput,
                tick);
        }

        Assert.Equal((byte)1, crew.IsBoarded);
        Assert.True(crew.LocalBody.IsGrounded, "Crew must settle onto the solid y=0 deck hull floor.");
        Assert.InRange(crew.LocalBody.Position.Y, 0.99f, 1.25f);
        Assert.True(crew.LocalBody.Position.Z > startLocalPos.Z + 0.5f, "Crew must walk forward in deck-local Z.");
        Assert.InRange(crew.LocalBody.Position.X, 0.95f, engine.HullGrid.SizeX - 0.95f);
        Assert.InRange(crew.LocalBody.Position.Z, 0.95f, engine.HullGrid.SizeZ - 0.95f);
        Assert.InRange(crew.BoardingStability01, 0.05f, 1.0f);

        Vector3 expectedWorldPos = deckTransform.LocalToWorldPoint(crew.LocalBody.Position);
        Assert.True(Vector3.Distance(expectedWorldPos, crew.WorldPosition) < 1e-4f);

        // Breach the deck directly beneath the crew member and verify real voxel collision drops & disembarks them.
        int bx = Math.Clamp((int)MathF.Floor(crew.LocalBody.Position.X), 1, engine.HullGrid.SizeX - 2);
        int bz = Math.Clamp((int)MathF.Floor(crew.LocalBody.Position.Z), 1, engine.HullGrid.SizeZ - 2);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                int cx = Math.Clamp(bx + dx, 1, engine.HullGrid.SizeX - 2);
                int cz = Math.Clamp(bz + dz, 1, engine.HullGrid.SizeZ - 2);
                engine.HullGrid.DestroyHullVoxel(cx, 0, cz);
            }
        }

        var fallInput = new CrewDeckControlInput { LocalMoveDirection = Vector2.Zero };
        for (ulong tick = 91; tick <= 240; tick++)
        {
            AirshipCrewStationEngine.StepDeckCrewCollision(
                engine.DeckVolume,
                in deckTransform,
                ref crew,
                in fallInput,
                tick);
            if (crew.IsBoarded == 0)
            {
                break;
            }
        }

        Assert.Equal((byte)0, crew.IsBoarded);
        Assert.True(crew.LocalBody.Position.Y < -2.0f, "Crew must fall through the breached deck hull.");
    }

    [Fact]
    public void AirshipCrewStationEngine_StationAssignments_DriveAllFourRolesAndBroadsideCycle()
    {
        var engine = new AirshipCrewStationEngine();
        engine.InitializeDefaultStations(new Vector3(0f, 120f, 0f));

        Assert.True(engine.TryBoardCrew(1UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(2UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(3UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(4UL, new Vector3(3.5f, 1.0f, 7.5f), out _));

        Assert.True(engine.TryMoveAndAssignCrewToStation(1UL, StationRole.Helm, out uint helmStationId));
        Assert.True(engine.TryMoveAndAssignCrewToStation(2UL, StationRole.SailTrim, out uint sailStationId));
        Assert.True(engine.TryMoveAndAssignCrewToStation(3UL, StationRole.Ballast, out uint ballastStationId));
        Assert.True(engine.TryMoveAndAssignCrewToStation(4UL, StationRole.BroadsideReload, out uint broadsideStationId));

        Assert.NotEqual(0U, helmStationId);
        Assert.NotEqual(0U, sailStationId);
        Assert.NotEqual(0U, ballastStationId);
        Assert.NotEqual(0U, broadsideStationId);

        Assert.Equal(StationRole.Helm, engine.Crew[0].ActiveRole);
        Assert.Equal(StationRole.SailTrim, engine.Crew[1].ActiveRole);
        Assert.Equal(StationRole.Ballast, engine.Crew[2].ActiveRole);
        Assert.Equal(StationRole.BroadsideReload, engine.Crew[3].ActiveRole);

        float initialSail = engine.VehicleState.SailTrim01;
        float initialBallast = engine.VehicleState.BallastFlood01;
        float initialSkyStone = engine.VehicleState.SkyStoneBallastKg;
        Vector3 initialCenter = engine.VehicleState.Center;
        Quaternion initialOrientation = engine.VehicleState.Orientation;

        engine.SetCrewInput(1UL, new CrewDeckControlInput { StationControlSigned = 0.85f });
        engine.SetCrewInput(2UL, new CrewDeckControlInput { StationControlSigned = 1.0f });
        engine.SetCrewInput(3UL, new CrewDeckControlInput { StationControlSigned = -1.0f });
        engine.SetCrewInput(4UL, new CrewDeckControlInput { FireOrTrigger = 1 });

        Vector3 wind = new(0f, 0f, 12f);
        AirshipAggregateControlOutput firstOutput = engine.Tick(1UL, wind, seaLevelY: 0f);

        Assert.Equal(4, firstOutput.MannedStationCount);
        Assert.Equal(4, firstOutput.BoardedCrewCount);
        Assert.True(firstOutput.HelmYawTorque01 > 0.5f);
        Assert.Equal(1U, firstOutput.BroadsidesFiredThisTick);
        Assert.True(firstOutput.SailTrim01 > initialSail);
        Assert.True(firstOutput.BallastTarget01 < initialBallast);
        Assert.True(engine.VehicleState.SkyStoneBallastKg > initialSkyStone);
        Assert.NotEqual(initialOrientation, engine.DeckTransform.Orientation);

        // Locate fired broadside station and verify chamber pressure spike + reload reset.
        int firedStationIdx = -1;
        for (int i = 0; i < engine.Stations.Length; i++)
        {
            if (engine.Stations[i].StationId == broadsideStationId)
            {
                firedStationIdx = i;
                break;
            }
        }
        Assert.True(firedStationIdx >= 0);
        Assert.Equal(0.0f, engine.Stations[firedStationIdx].ReloadProgress01);
        Assert.True(engine.Stations[firedStationIdx].ChamberPressure01 > 0.9f);

        // Step 60 more ticks: reload progresses continuously and chamber pressure bleeds down.
        for (ulong t = 2; t <= 61; t++)
        {
            engine.Tick(t, wind, seaLevelY: 0f);
        }

        Assert.True(engine.Stations[firedStationIdx].ReloadProgress01 > 0.1f);
        Assert.True(engine.Stations[firedStationIdx].ChamberPressure01 < 0.9f);
        Assert.True(Vector3.Distance(initialCenter, engine.VehicleState.Center) > 0.1f);
    }

    [Fact]
    public void AirshipCrewStationEngine_ThousandTickChaosStress_ZeroSteadyStateGcAndZeroNaNs()
    {
        var engine = new AirshipCrewStationEngine();
        engine.InitializeDefaultStations(new Vector3(5f, 128f, -10f));

        Assert.True(engine.TryBoardCrew(11UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(12UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(13UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(14UL, new Vector3(3.5f, 1.0f, 7.5f), out _));
        Assert.True(engine.TryBoardCrew(15UL, new Vector3(3.5f, 1.0f, 5.0f), out _)); // Free deck walker

        Assert.True(engine.TryMoveAndAssignCrewToStation(11UL, StationRole.Helm, out _));
        Assert.True(engine.TryMoveAndAssignCrewToStation(12UL, StationRole.SailTrim, out _));
        Assert.True(engine.TryMoveAndAssignCrewToStation(13UL, StationRole.Ballast, out _));
        Assert.True(engine.TryMoveAndAssignCrewToStation(14UL, StationRole.BroadsideReload, out _));

        var helmInput = new CrewDeckControlInput { StationControlSigned = 0.65f };
        var sailInput = new CrewDeckControlInput { StationControlSigned = 0.5f };
        var ballastInput = new CrewDeckControlInput { StationControlSigned = -0.35f };
        var reloadInput = new CrewDeckControlInput { FireOrTrigger = 0 };
        var walkerInput = new CrewDeckControlInput
        {
            LocalMoveDirection = new Vector2(0.7f, 0.7f),
            MoveSpeedMps = 4.2f,
        };

        // Warm up JIT & steady-state buffers (including Jump & Broadside firing paths)
        for (ulong t = 1; t <= 60; t++)
        {
            reloadInput.FireOrTrigger = (t == 1UL) ? (byte)1 : (byte)0;
            walkerInput.Jump = (t == 10UL) ? (byte)1 : (byte)0;
            engine.SetCrewInput(11UL, in helmInput);
            engine.SetCrewInput(12UL, in sailInput);
            engine.SetCrewInput(13UL, in ballastInput);
            engine.SetCrewInput(14UL, in reloadInput);
            engine.SetCrewInput(15UL, in walkerInput);
            _ = engine.Tick(t, new Vector3(8f, 0f, 10f));
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            helmInput.StationControlSigned = MathF.Sin(t * 0.05f);
            sailInput.StationControlSigned = MathF.Cos(t * 0.03f);
            ballastInput.StationControlSigned = MathF.Sin(t * 0.02f) * 0.5f;
            reloadInput.FireOrTrigger = (t % 240UL == 0UL) ? (byte)1 : (byte)0;
            walkerInput.LocalMoveDirection = new Vector2(MathF.Cos(t * 0.07f), MathF.Sin(t * 0.07f));
            walkerInput.Jump = (t % 90UL == 0UL) ? (byte)1 : (byte)0;

            engine.SetCrewInput(11UL, in helmInput);
            engine.SetCrewInput(12UL, in sailInput);
            engine.SetCrewInput(13UL, in ballastInput);
            engine.SetCrewInput(14UL, in reloadInput);
            engine.SetCrewInput(15UL, in walkerInput);

            Vector3 wind = new(MathF.Cos(t * 0.01f) * 10f, 0f, MathF.Sin(t * 0.01f) * 10f + 6f);
            AirshipAggregateControlOutput output = engine.Tick(t, wind);

            AssertFinite(output.HelmYawTorque01);
            AssertFinite(output.SailTrim01);
            AssertFinite(output.BallastTarget01);
            AssertFinite(output.BroadsideReadyRatio01);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        AssertFinite(engine.DeckTransform.WorldCenter);
        AssertFinite(engine.DeckTransform.LinearVelocity);
        AssertFinite(engine.DeckTransform.AngularVelocityRadPerSec);
        AssertFinite(engine.DeckTransform.Orientation);
        AssertFinite(engine.VehicleState.Center);
        AssertFinite(engine.VehicleState.Velocity);
        AssertFinite(engine.VehicleState.Orientation);

        ReadOnlySpan<CrewMemberDeckState> crewSpan = engine.Crew;
        for (int i = 0; i < crewSpan.Length; i++)
        {
            AssertFinite(crewSpan[i].LocalBody.Position);
            AssertFinite(crewSpan[i].LocalBody.Velocity);
            AssertFinite(crewSpan[i].WorldPosition);
            AssertFinite(crewSpan[i].WorldVelocity);
            AssertFinite(crewSpan[i].BoardingStability01);
            AssertFinite(crewSpan[i].Fatigue01);
        }

        ReadOnlySpan<CrewStationState> stationSpan = engine.Stations;
        for (int i = 0; i < stationSpan.Length; i++)
        {
            AssertFinite(stationSpan[i].ControlInputSigned);
            AssertFinite(stationSpan[i].Effort01);
            AssertFinite(stationSpan[i].ReloadProgress01);
            AssertFinite(stationSpan[i].ChamberPressure01);
            AssertFinite(stationSpan[i].CrewFatigue01);
        }
    }

    [Fact]
    public void PortalCaravanSyncEngine_ComputeSeedManifestHash_IsDeterministicAndSensitiveToMutations()
    {
        var manifestA = new PortalCaravanManifest
        {
            SourceSeed = 0x1111222233334444UL,
            DestinationSeed = 0x5555666677778888UL,
            SequenceNumber = 7UL,
            GoodCount = 2,
            ColonistCount = 1,
            TotalGoodsMassKg = 150.0f,
            TotalColonistMassKg = 74.5f,
        };
        manifestA.Goods[0] = new PortalCaravanGoodEntry { Material = MaterialId.MetalIron, QuantityUnits = 10, MassKg = 100.0f };
        manifestA.Goods[1] = new PortalCaravanGoodEntry { Material = MaterialId.WoodOak, QuantityUnits = 5, MassKg = 50.0f };
        manifestA.Colonists[0] = new PortalCaravanColonistEntry
        {
            ColonistId = 9001UL,
            Name = new FixedString64("Urist"),
            BodyMassKg = 74.5f,
            Vitality01 = 0.95f,
            LineageHash = 0xCAFEBABEUL,
        };

        ulong hash1 = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            manifestA.SourceSeed,
            manifestA.DestinationSeed,
            manifestA.SequenceNumber,
            in manifestA);
        ulong hash2 = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            manifestA.SourceSeed,
            manifestA.DestinationSeed,
            manifestA.SequenceNumber,
            in manifestA);

        Assert.NotEqual(0UL, hash1);
        Assert.Equal(hash1, hash2);

        // Mutate sequence number -> distinct hash
        ulong hashSeq = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            manifestA.SourceSeed,
            manifestA.DestinationSeed,
            manifestA.SequenceNumber + 1UL,
            in manifestA);
        Assert.NotEqual(hash1, hashSeq);

        // Mutate good quantity -> distinct hash
        PortalCaravanManifest mutatedGoods = manifestA;
        mutatedGoods.Goods[0].QuantityUnits = 11;
        ulong hashGoods = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            mutatedGoods.SourceSeed,
            mutatedGoods.DestinationSeed,
            mutatedGoods.SequenceNumber,
            in mutatedGoods);
        Assert.NotEqual(hash1, hashGoods);

        // Mutate colonist ID -> distinct hash
        PortalCaravanManifest mutatedColonist = manifestA;
        mutatedColonist.Colonists[0].ColonistId = 9002UL;
        ulong hashColonist = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            mutatedColonist.SourceSeed,
            mutatedColonist.DestinationSeed,
            mutatedColonist.SequenceNumber,
            in mutatedColonist);
        Assert.NotEqual(hash1, hashColonist);
    }

    [Fact]
    public void PortalCaravanSyncEngine_DispatchAndReceive_ConservesMassAndEnforcesIdempotencyAndDuplicateColonistRejection()
    {
        const ulong sourceSeed = 0x3249654F4F44954UL;
        const ulong destSeed = 0x9988776655443322UL;

        var source = new PortalCaravanSyncEngine();
        var dest = new PortalCaravanSyncEngine();
        source.Initialize(sourceSeed);
        dest.Initialize(destSeed);

        Assert.True(source.TrySeedLocalGood(MaterialId.MetalIron, 100, overrideUnitMassKg: 8.0f));
        Assert.True(source.TrySeedLocalGood(MaterialId.MetalGold, 25, overrideUnitMassKg: 12.0f));
        Assert.True(source.TryRegisterLocalColonist(1001UL, new FixedString64("Doran"), 72.5f, 1.0f, 0xA1B2C3D4UL));
        Assert.True(source.TryRegisterLocalColonist(1002UL, new FixedString64("Kelin"), 64.0f, 0.92f, 0xE5F60718UL));

        // Duplicate ColonistId registration is rejected.
        Assert.False(source.TryRegisterLocalColonist(1001UL, new FixedString64("Impostor"), 70.0f, 1.0f, 0x1111UL));

        PortalCaravanSyncSnapshot initialSourceSnap = source.GetTelemetrySnapshot();
        float initialTotalMassKg = initialSourceSnap.TotalLocalMassKg; // 800 + 300 + 72.5 + 64 = 1236.5 kg

        ReadOnlySpan<PortalCaravanGoodEntry> reqGoods = stackalloc PortalCaravanGoodEntry[]
        {
            new() { Material = MaterialId.MetalIron, QuantityUnits = 40 },
            new() { Material = MaterialId.MetalGold, QuantityUnits = 10 },
        };

        // Duplicate ColonistId within dispatch request must fail atomically without modifying source balances.
        ReadOnlySpan<ulong> duplicateColonistReq = stackalloc ulong[] { 1001UL, 1001UL };
        Assert.False(source.TryDispatchCaravan(destSeed, reqGoods, duplicateColonistReq, 10UL, out _));
        Assert.Equal(initialTotalMassKg, source.GetTelemetrySnapshot().TotalLocalMassKg, 3);

        // Valid dispatch
        ReadOnlySpan<ulong> validColonistReq = stackalloc ulong[] { 1001UL };
        Assert.True(source.TryDispatchCaravan(destSeed, reqGoods, validColonistReq, 12UL, out PortalCaravanManifest manifest));
        Assert.Equal(CaravanSyncStatus.InTransit, manifest.Status);
        Assert.Equal(sourceSeed, manifest.SourceSeed);
        Assert.Equal(destSeed, manifest.DestinationSeed);
        Assert.Equal(1UL, manifest.SequenceNumber);
        Assert.Equal(
            PortalCaravanSyncEngine.ComputeSeedManifestHash(sourceSeed, destSeed, 1UL, in manifest),
            manifest.ManifestHash);

        PortalCaravanSyncSnapshot afterDispatchSnap = source.GetTelemetrySnapshot();
        Assert.Equal(
            initialTotalMassKg,
            afterDispatchSnap.TotalLocalMassKg + afterDispatchSnap.TotalInTransitMassKg,
            3);

        // Wrong destination is rejected.
        Assert.False(source.TryReceiveCaravan(in manifest, 13UL, out CaravanSyncStatus wrongDestStatus));
        Assert.Equal(CaravanSyncStatus.RejectedWrongDestination, wrongDestStatus);

        // Tampered manifest hash is rejected.
        PortalCaravanManifest tampered = manifest;
        tampered.Goods[0].MassKg += 50.0f;
        Assert.False(dest.TryReceiveCaravan(in tampered, 14UL, out CaravanSyncStatus hashStatus));
        Assert.Equal(CaravanSyncStatus.RejectedHashMismatch, hashStatus);

        // Valid receive on destination world
        Assert.True(dest.TryReceiveCaravan(in manifest, 15UL, out CaravanSyncStatus settleStatus));
        Assert.Equal(CaravanSyncStatus.Settled, settleStatus);

        PortalCaravanSyncSnapshot destSnap = dest.GetTelemetrySnapshot();
        Assert.Equal(manifest.TotalMassKg, destSnap.TotalLocalMassKg, 3);
        Assert.Equal(manifest.TotalMassKg, destSnap.CumulativeImportedMassKg, 3);
        Assert.Equal(1, destSnap.LocalColonistCount);

        // Exact cross-world mass conservation: remaining source + received dest == initial mass
        Assert.Equal(initialTotalMassKg, afterDispatchSnap.TotalLocalMassKg + destSnap.TotalLocalMassKg, 3);

        // Mark outbound settled on source
        Assert.True(source.TryMarkOutboundSettled(manifest.SequenceNumber, manifest.ManifestHash, 16UL));
        Assert.False(source.TryMarkOutboundSettled(manifest.SequenceNumber, manifest.ManifestHash, 17UL));
        PortalCaravanSyncSnapshot settledSourceSnap = source.GetTelemetrySnapshot();
        Assert.Equal(0.0f, settledSourceSnap.TotalInTransitMassKg, 3);
        Assert.Equal(manifest.TotalMassKg, settledSourceSnap.CumulativeExportedMassKg, 3);

        // Duplicate (SourceSeed, SequenceNumber) replay is rejected idempotently
        Assert.False(dest.TryReceiveCaravan(in manifest, 18UL, out CaravanSyncStatus dupSeqStatus));
        Assert.Equal(CaravanSyncStatus.RejectedDuplicate, dupSeqStatus);
        Assert.Equal(destSnap.TotalLocalMassKg, dest.GetTelemetrySnapshot().TotalLocalMassKg, 3);
        Assert.Equal(1, dest.GetTelemetrySnapshot().RejectedDuplicateCount);

        // New sequence number from another seed carrying duplicate ColonistId (1001UL) must be rejected.
        var rogueManifest = new PortalCaravanManifest
        {
            SourceSeed = 0x7777666655554444UL,
            DestinationSeed = destSeed,
            SequenceNumber = 1UL,
            GoodCount = 0,
            ColonistCount = 1,
            TotalGoodsMassKg = 0.0f,
            TotalColonistMassKg = 72.5f,
            Status = CaravanSyncStatus.InTransit,
        };
        rogueManifest.Colonists[0] = new PortalCaravanColonistEntry
        {
            ColonistId = 1001UL,
            Name = new FixedString64("CloneDoran"),
            BodyMassKg = 72.5f,
            Vitality01 = 1.0f,
            LineageHash = 0xA1B2C3D4UL,
        };
        rogueManifest.ManifestHash = PortalCaravanSyncEngine.ComputeSeedManifestHash(
            rogueManifest.SourceSeed,
            rogueManifest.DestinationSeed,
            rogueManifest.SequenceNumber,
            in rogueManifest);

        Assert.False(dest.TryReceiveCaravan(in rogueManifest, 19UL, out CaravanSyncStatus dupColonistStatus));
        Assert.Equal(CaravanSyncStatus.RejectedDuplicate, dupColonistStatus);
        Assert.Equal(1, dest.GetTelemetrySnapshot().LocalColonistCount);
        Assert.Equal(destSnap.TotalLocalMassKg, dest.GetTelemetrySnapshot().TotalLocalMassKg, 3);
    }

    [Fact]
    public void PortalCaravanSyncEngine_ThousandTickSteadyState_ZeroHeapAllocations()
    {
        var source = new PortalCaravanSyncEngine();
        var dest = new PortalCaravanSyncEngine();
        source.Initialize(0x123456789ABCDEF0UL);
        dest.Initialize(0x0FEDCBA987654321UL);

        Assert.True(source.TrySeedLocalGood(MaterialId.MetalIron, 200, overrideUnitMassKg: 5.0f));
        Assert.True(source.TryRegisterLocalColonist(501UL, new FixedString64("Bram"), 80.0f, 1.0f, 0xBEEFUL));

        ReadOnlySpan<PortalCaravanGoodEntry> reqGoods = stackalloc PortalCaravanGoodEntry[]
        {
            new() { Material = MaterialId.MetalIron, QuantityUnits = 20 },
        };
        ReadOnlySpan<ulong> reqCols = stackalloc ulong[] { 501UL };

        Assert.True(source.TryDispatchCaravan(dest.LocalWorldSeed, reqGoods, reqCols, 1UL, out PortalCaravanManifest manifest));
        Assert.True(dest.TryReceiveCaravan(in manifest, 2UL, out _));

        // Warm up steady-state paths
        for (ulong t = 3; t <= 60; t++)
        {
            source.Tick(t);
            dest.Tick(t);
            _ = source.GetTelemetrySnapshot();
            _ = dest.GetTelemetrySnapshot();
            _ = source.ComputeSeedManifestHash(in manifest);
            _ = dest.TryReceiveCaravan(in manifest, t, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            source.Tick(t);
            dest.Tick(t);
            PortalCaravanSyncSnapshot sSnap = source.GetTelemetrySnapshot();
            PortalCaravanSyncSnapshot dSnap = dest.GetTelemetrySnapshot();
            ulong h = source.ComputeSeedManifestHash(in manifest);
            bool dupAccepted = dest.TryReceiveCaravan(in manifest, t, out CaravanSyncStatus status);

            if (dupAccepted || status != CaravanSyncStatus.RejectedDuplicate || h == 0UL || sSnap.LocalWorldSeed == 0UL || dSnap.LocalWorldSeed == 0UL)
            {
                throw new InvalidOperationException("Unexpected caravan sync invariant failure during steady-state stress.");
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    private static void AssertFinite(float value)
    {
        if (!float.IsFinite(value))
        {
            Assert.Fail($"Expected finite float but got {value}.");
        }
    }

    private static void AssertFinite(Vector3 v)
    {
        AssertFinite(v.X);
        AssertFinite(v.Y);
        AssertFinite(v.Z);
    }

    private static void AssertFinite(Quaternion q)
    {
        AssertFinite(q.X);
        AssertFinite(q.Y);
        AssertFinite(q.Z);
        AssertFinite(q.W);
    }
}

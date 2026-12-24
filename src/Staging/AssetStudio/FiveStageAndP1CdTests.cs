using System;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Chimera.Core.Presentation.AssetStudio;
using Xunit;

namespace Chimera.Staging.AssetStudio;

public class FiveStageAndP1CdTests
{
    [Fact]
    public void All16Stage5QueueSpecies_CompleteFiveStagePipeline_WithDistalDigitsAndChecklistPass()
    {
        var allSpecies = Enum.GetValues<Stage5QueueSpecies>();
        Assert.Equal(16, allSpecies.Length);

        foreach (var species in allSpecies)
        {
            var specimen = FiveStageCreaturePipeline.BuildStage1SkeletonAndVoxelBase(species);
            Assert.True(specimen.Bones.Length >= 13);
            Assert.True(specimen.Tendons.Length >= 8);
            Assert.NotEmpty(specimen.Voxels);

            // Verify Stage 2 locomotion BEFORE sensory details
            var gait = FiveStageCreaturePipeline.VerifyStage2BodyPartsAndLocomotion(specimen, 0.25f);
            Assert.True(gait.IsVerified);
            Assert.True(gait.StrideDisplacementMeters > 0.05f);
            Assert.False(specimen.ChecklistSpec.HasSensoryDetails);

            FiveStageCreaturePipeline.AddStage3SensoryDetails(specimen);
            Assert.True(specimen.ChecklistSpec.HasSensoryDetails);

            FiveStageCreaturePipeline.JoinLimbsAndFineSculptStage4(specimen);
            Assert.True(specimen.ChecklistSpec.HasLimbJoiningAndFineSculpting);

            var report = FiveStageCreaturePipeline.RunStage5RefinementPass(specimen, targetPass: 2);
            Assert.True(report.PassedChecklist, $"Species {species} failed RaceAndMaterialChecklistValidator");
            Assert.True(report.DistalDigitBoneCount >= 6, $"Species {species} missing distal finger/claw bones");
            Assert.True(report.LocomotionVerifiedBeforeSensory);
            Assert.True(report.DerivedMassKg > 0f);
            Assert.Equal(2, report.RefinementPass);
        }
    }

    [Fact]
    public void FiveStagePipeline_RejectsSensoryDetailsBeforeLocomotionVerification()
    {
        var specimen = FiveStageCreaturePipeline.BuildStage1SkeletonAndVoxelBase(Stage5QueueSpecies.FireDrake);
        Assert.Throws<InvalidOperationException>(() => FiveStageCreaturePipeline.AddStage3SensoryDetails(specimen));
    }

    [Fact]
    public void LocomotionAndGaussianSplatting_ZeroSteadyStateHeapAllocation()
    {
        var wyvern = FiveStageCreaturePipeline.BuildCompleteStage5Specimen(Stage5QueueSpecies.AllometricWyvern, 2);
        var voxels = wyvern.Voxels.ToArray();
        var tendons = wyvern.Tendons;
        var table = new GaussianSplatAnchorTable(2048);

        // Warm JIT
        for (int i = 0; i < 10; i++)
        {
            _ = FiveStageCreaturePipeline.EvaluateLocomotionStep0Alloc(
                LocomotionMode.WingedFlight, 2.1f, 410f, tendons, 0.1f * i);
            table.GenerateFromVoxels(voxels);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        float acc = 0f;
        for (int tick = 0; tick < 1000; tick++)
        {
            var m = FiveStageCreaturePipeline.EvaluateLocomotionStep0Alloc(
                LocomotionMode.WingedFlight, 2.1f, 410f, tendons, tick * (1f / 60f));
            acc += m.StrideDisplacementMeters;
            table.GenerateFromVoxels(voxels);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(float.IsNaN(acc));
        Assert.Equal(0L, alloc);
    }

    [Fact]
    public void P1AndCdAssets_ExportValidLawIVBbmodels_InStagingExports()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../"));
        string exportDir = Path.Combine(projectRoot, "src", "Staging", "AssetStudio", "Exports");

        int exported = P1AndCdAssetSculptor.ExportAllBbmodels(exportDir);
        Assert.Equal(P1AndCdAssetSculptor.AllAssets.Length, exported);
        Assert.True(exported >= 25);

        string[] requiredKeys =
        {
            "forgotten_beast_quadruped",
            "brewing_vat",
            "artifact_workshop",
            "drawbridge",
            "siege_ballista",
            "siege_catapult",
            "necromancer_grimoire",
            "cyan_lizard",
            "evolutionary_clockwork_automaton",
            "voxel_jail_cell",
            "allometric_wyvern",
            "destructible_ship",
            "destructible_submarine",
            "destructible_airship",
            "stronghold_hearth_counter"
        };

        foreach (string key in requiredKeys)
        {
            string bbPath = Path.Combine(exportDir, $"{key}.bbmodel");
            Assert.True(File.Exists(bbPath), $"Missing exported .bbmodel: {bbPath}");

            using var doc = JsonDocument.Parse(File.ReadAllText(bbPath));
            var root = doc.RootElement;
            Assert.Equal("4.8", root.GetProperty("meta").GetProperty("format_version").GetString());
            Assert.True(root.GetProperty("elements").GetArrayLength() > 0);
            Assert.Equal(3, root.GetProperty("outliner").GetArrayLength());
        }

        // Also export all 16 Stage 5 Queue creatures
        string creatureDir = Path.Combine(exportDir, "creatures");
        Directory.CreateDirectory(creatureDir);
        foreach (var species in Enum.GetValues<Stage5QueueSpecies>())
        {
            var specimen = FiveStageCreaturePipeline.BuildCompleteStage5Specimen(species, 2);
            string bbPath = Path.Combine(creatureDir, $"{specimen.AssetId}.bbmodel");
            BlockbenchModelExporter.SaveToFile(
                bbPath,
                specimen.AssetId,
                species.ToString(),
                specimen.Voxels.ToArray(),
                new("GripSocket", new Vector3(0, 0.5f, 0), Vector3.Zero),
                new("SheathSocket", new Vector3(0, 0.8f, 0), Vector3.Zero),
                new("PocketSocket", Vector3.Zero, Vector3.Zero));
            Assert.True(File.Exists(bbPath));
        }
    }
}

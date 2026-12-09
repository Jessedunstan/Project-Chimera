using System;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Staging.AssetStudio.SplattingAvatar;
using Xunit;

namespace Chimera.Staging.AssetStudio;

public class SplattingAvatarTests
{
    [Fact]
    public void MasterCatalog_ContainsExact50Items_AcrossAll8Categories()
    {
        // MASTER_ITEM_REGISTRY contains 53 items across the 8 categories
        Assert.Equal(53, MasterCatalogSplatGenerator.ItemCount);

        int tools = 0, weapons = 0, engineering = 0, prosthetics = 0;
        int alchemy = 0, utility = 0, organics = 0, blocks = 0;

        foreach (var item in MasterCatalogSplatGenerator.AllItems)
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Key));
            Assert.False(string.IsNullOrWhiteSpace(item.DisplayName));
            Assert.True(item.MassKg > 0f);
            Assert.True(item.ContactAreaMm2 > 0f);

            switch (item.Category)
            {
                case MasterCatalogSplatGenerator.MasterItemCategory.Tools: tools++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Weapons: weapons++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Engineering: engineering++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Prosthetics: prosthetics++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Alchemy: alchemy++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Utility: utility++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Organics: organics++; break;
                case MasterCatalogSplatGenerator.MasterItemCategory.Blocks: blocks++; break;
            }

            var voxels = item.VoxelBuilder();
            Assert.NotEmpty(voxels);
        }

        Assert.Equal(7, tools);
        Assert.Equal(7, weapons);
        Assert.Equal(6, engineering);
        Assert.Equal(6, prosthetics);
        Assert.Equal(7, alchemy);
        Assert.Equal(6, utility);
        Assert.Equal(10, organics);
        Assert.Equal(4, blocks);
    }

    [Fact]
    public void MicroVoxelExtruder_EnforcesLawX_ThreeToOneContrastEdgeBeveling()
    {
        uint baseSteel = 0xFF5C687E; // Cold slate steel mid
        uint warmHighlight = MicroVoxelExtruder.ComputeWarmHighlight(baseSteel);
        uint coolShadow = MicroVoxelExtruder.ComputeCoolShadow(baseSteel);

        float highlightContrast = MicroVoxelExtruder.CalculateContrastRatio(warmHighlight, baseSteel);
        float shadowContrast = MicroVoxelExtruder.CalculateContrastRatio(baseSteel, coolShadow);

        Assert.True(highlightContrast >= 3.0f, $"Highlight contrast {highlightContrast} < 3.0:1");
        Assert.True(shadowContrast >= 3.0f, $"Shadow contrast {shadowContrast} < 3.0:1");
    }

    [Fact]
    public void GaussianSplatAnchorTable_PopulatesRadianceParametersCorrectly()
    {
        var table = new GaussianSplatAnchorTable(512);

        ToolMicroVoxel[] voxels = new ToolMicroVoxel[]
        {
            new ToolMicroVoxel(new Vector3(0, 0, 0), new Vector3(0.01f, 0.01f, 0.01f), 0xFFD8E6F5, MaterialId.MetalSteel, 0x01)
        };

        int count = table.GenerateFromVoxels(voxels, 1.0f); // 1mm normal offset
        Assert.Equal(6, count); // 6 faces for a single voxel

        for (int i = 0; i < count; i++)
        {
            ref readonly var pt = ref table.GetPoint(i);
            Assert.True(pt.Normal.Length() > 0.99f);
            Assert.True(pt.Tangent.Length() > 0.99f);
            Assert.True(pt.Bitangent.Length() > 0.99f);

            // Ellipsoid scales must be positive
            Assert.True(pt.CovarianceScale.X > 0f);
            Assert.True(pt.CovarianceScale.Y > 0f);
            Assert.True(pt.CovarianceScale.Z > 0f);

            // Spherical harmonics DC term
            Assert.True(pt.ShDcRgb.X > 0f);
            Assert.True(pt.ShDcRgb.Y > 0f);
            Assert.True(pt.ShDcRgb.Z > 0f);

            // Opacity and Material optics
            Assert.InRange(pt.Opacity, 0.1f, 1.0f);
            Assert.True(pt.Metallic > 0.8f); // Steel is metallic
        }
    }

    [Fact]
    public void GaussianSplatAnchorTable_ZeroSteadyStateHeapAllocation()
    {
        var table = new GaussianSplatAnchorTable(1024);
        var item = MasterCatalogSplatGenerator.GetItem("iron_pickaxe")!;
        var voxels = item.VoxelBuilder();

        // Warmup
        for (int i = 0; i < 10; i++)
        {
            table.GenerateFromVoxels(voxels);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 100; tick++)
        {
            table.GenerateFromVoxels(voxels);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterAlloc - beforeAlloc;

        Assert.Equal(0, delta);
    }

    [Fact]
    public void ExportAll50Bbmodels_CreatesValidBlockbenchJson_WithSockets()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../"));
        string assetsDir = Path.Combine(projectRoot, "docs", "dashboard", "design_lab", "assets");

        int count = MasterCatalogSplatGenerator.ExportAll50Bbmodels(assetsDir);
        Assert.Equal(53, count);

        // Check a sample file
        string pickaxePath = Path.Combine(assetsDir, "iron_pickaxe.bbmodel");
        Assert.True(File.Exists(pickaxePath));

        string json = File.ReadAllText(pickaxePath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("4.8", root.GetProperty("meta").GetProperty("format_version").GetString());
        Assert.Equal("generic_model", root.GetProperty("meta").GetProperty("model_format").GetString());
        Assert.True(root.GetProperty("elements").GetArrayLength() > 0);

        var outliner = root.GetProperty("outliner");
        Assert.Equal(3, outliner.GetArrayLength()); // GripSocket, SheathSocket, PocketSocket

        string socket0 = outliner[0].GetProperty("name").GetString()!;
        string socket1 = outliner[1].GetProperty("name").GetString()!;
        string socket2 = outliner[2].GetProperty("name").GetString()!;

        Assert.Equal("GripSocket", socket0);
        Assert.Equal("SheathSocket", socket1);
        Assert.Equal("PocketSocket", socket2);
    }

    [Fact]
    public void PixelArtRasterizer_All53CatalogItems_HaveDenseShadedSpritesAndContouredExtrusion()
    {
        PixelArtRasterizer.ClearCache();

        foreach (var item in MasterCatalogSplatGenerator.AllItems)
        {
            uint[,] grid = PixelArtRasterizer.GetPixelGrid(item.Key);
            int opaquePixels = PixelArtRasterizer.CountOpaquePixels(grid);
            Assert.True(opaquePixels >= 100, $"Item '{item.Key}' has only {opaquePixels} opaque pixels (< 100 minimum density)");

            // Verify volumetric distance-field extrusion produces multi-layer 3D contour
            var extruded = MicroVoxelExtruder.ExtrudePixelGrid(grid, item.Material, depthLayers: 2);
            Assert.True(extruded.Length >= opaquePixels, $"Extruded voxel count {extruded.Length} < opaque pixel count {opaquePixels} for '{item.Key}'");

            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            for (int i = 0; i < extruded.Length; i++)
            {
                if (extruded[i].LocalPosition.Z < minZ) minZ = extruded[i].LocalPosition.Z;
                if (extruded[i].LocalPosition.Z > maxZ) maxZ = extruded[i].LocalPosition.Z;
            }
            Assert.True(maxZ > minZ, $"Item '{item.Key}' failed volumetric Z-relief extrusion (minZ={minZ}, maxZ={maxZ})");
        }
    }

    [Fact]
    public void CreatureMicroVoxelSculptor_AllPhenotypesAndFauna_HaveDenseLawXMicroVoxels()
    {
        foreach (CreatureMicroVoxelSculptor.HumanoidSpecies species in Enum.GetValues<CreatureMicroVoxelSculptor.HumanoidSpecies>())
        {
            var humVoxels = CreatureMicroVoxelSculptor.BuildHumanoidPhenotype(species, 0.5f, 0.5f);
            Assert.True(humVoxels.Length >= 300, $"Humanoid {species} has only {humVoxels.Length} micro-voxels (< 300 expected)");
        }

        var trogVoxels = CreatureMicroVoxelSculptor.BuildSubterraneanTroglodyte();
        Assert.True(trogVoxels.Length >= 250, $"Troglodyte has only {trogVoxels.Length} micro-voxels (< 250 expected)");

        var predatorQuad = CreatureMicroVoxelSculptor.BuildCavernQuadruped(isPredator: true);
        var herbivoreQuad = CreatureMicroVoxelSculptor.BuildCavernQuadruped(isPredator: false);
        Assert.True(predatorQuad.Length >= 200);
        Assert.True(herbivoreQuad.Length >= 200);

        var limbVoxels = CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.22f, 0.35f, 0.22f, 80, 140, 110, hasClawTip: true);
        Assert.True(limbVoxels.Length >= 30);
    }

    [Fact]
    public void CreatureSpeciesCatalog_AllSpecies_HaveValidRecordsAndDenseSculpts()
    {
        // The catalog grows over time (10 species at first, 22 at commit e26f34b), so do not pin the exact count.
        // The loop below checks each species in the enum, which is the real contract.
        var allSpecies = Enum.GetValues<Chimera.Core.Ecology.CreatureSpeciesId>();
        Assert.True(allSpecies.Length >= 11, $"Expected None + at least the 10 original species, got {allSpecies.Length}.");

        foreach (var species in allSpecies)
        {
            if (species == Chimera.Core.Ecology.CreatureSpeciesId.None) continue;

            bool found = Chimera.Core.Ecology.CreatureSpeciesCatalog.TryGetRecord(species, out var record);
            Assert.True(found, $"Species {species} missing from CreatureSpeciesCatalog");
            Assert.Equal(species, record.SpeciesId);
            Assert.True(record.BaseMassKg > 0f);

            var voxels = CreatureMicroVoxelSculptor.BuildCreatureModel(species);
            Assert.NotNull(voxels);
            int minVoxels = species switch
            {
                Chimera.Core.Ecology.CreatureSpeciesId.Batfly => 80,
                // Forgotten Beasts and Thralls use coarse macro-voxel sculpts (0.22 m voxels for the beasts).
                // Measured at commit e26f34b: beasts 95 to 259 voxels, thralls 36 to 110 voxels.
                // The floor of 30 rejects an empty or placeholder sculpt. Raise it if these sculpts get more detail.
                >= Chimera.Core.Ecology.CreatureSpeciesId.ForgottenBeastQuadruped
                    and <= Chimera.Core.Ecology.CreatureSpeciesId.ThrallSkeletalRemains => 30,
                _ => 150
            };
            Assert.True(voxels.Length >= minVoxels, $"Species {species} has only {voxels.Length} voxels (expected >= {minVoxels})");

            var rig = CreatureMicroVoxelSculptor.BuildArticulatedCreatureRig(species);
            Assert.NotNull(rig);
            Assert.True(rig.Count > 0, $"Rig for {species} has no anatomical segments");
        }
    }

    [Fact]
    public void BlockbenchModelExporter_ExportsValidBbmodel_ForAll10Creatures()
    {
        string outDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../../../../../docs/dashboard/design_lab/assets/creatures"));
        if (!Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        var allSpecies = Enum.GetValues<Chimera.Core.Ecology.CreatureSpeciesId>();
        foreach (var species in allSpecies)
        {
            if (species == Chimera.Core.Ecology.CreatureSpeciesId.None) continue;

            string key = species.ToString().ToLowerInvariant();
            var voxels = CreatureMicroVoxelSculptor.BuildCreatureModel(species);

            var grip = new BlockbenchModelExporter.SocketDefinition("GripSocket", new Vector3(0, 0.5f, 0.3f), Vector3.Zero);
            var sheath = new BlockbenchModelExporter.SocketDefinition("HeadSocket", new Vector3(0, 0.9f, 0.1f), Vector3.Zero);
            var pocket = new BlockbenchModelExporter.SocketDefinition("PackSocket", new Vector3(0, 0.3f, -0.2f), Vector3.Zero);

            string json = BlockbenchModelExporter.ExportToBbmodelJson(key, species.ToString(), voxels, grip, sheath, pocket);
            Assert.NotNull(json);

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            Assert.Equal("4.8", root.GetProperty("meta").GetProperty("format_version").GetString());
            Assert.Equal("generic_model", root.GetProperty("meta").GetProperty("model_format").GetString());
            Assert.True(root.GetProperty("elements").GetArrayLength() > 0);

            string filePath = Path.Combine(outDir, $"{key}.bbmodel");
            File.WriteAllText(filePath, json);
            Assert.True(File.Exists(filePath));
        }
    }
}

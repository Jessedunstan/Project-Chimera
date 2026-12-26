using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Authoritative Single-TEST-SEED Spatial Site Registry (Seed 3249654f4f44954).
/// Permanent Design Lab Eradication Standard:
/// - Every interactive, visual, physics, and GPU engine test lives inside the real TEST SEED world.
/// - Every test site is assigned an isolated non-overlapping geographic sector (minimum 180m separation).
/// - Exact Y elevation is NEVER hardcoded; it derives procedurally from GeologicalStratigraphyGenerator.
/// </summary>
public sealed class TestRunOptions
{
    public int DwarfNpcCount { get; set; } = 2;
    public int ElfNpcCount { get; set; } = 2;
    public int LlmBotCount { get; set; } = 1;
    public string OllamaModel { get; set; } = "qwen2.5-coder:7b";
    public bool ContinuousSnowfall { get; set; }
    public bool EnableMagmaHazard { get; set; } = true;
    public bool LoadDistilledKnowledge { get; set; } = true;
}

public sealed class TestSiteDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Section { get; init; } = "World & GPU";
    public string Category { get; init; } = string.Empty;
    public bool IsObsidianCubeArena { get; init; }
    public bool IsCustomDesigned { get; init; }
    public int WorldX { get; init; }
    public int WorldZ { get; init; }
    public float SiteRadiusMeters { get; init; } = 64.0f;
    public string Summary { get; init; } = string.Empty;
    public string EvolutionHistory { get; init; } = string.Empty;
    public string ProofScreenshotRelativePath { get; init; } = string.Empty;
    public float DefaultLookYawDeg { get; init; }
    public float DefaultLookPitchDeg { get; init; } = -12.0f;
    public bool SliceUndergroundOnArrive { get; init; }
}

public static class TestSeedSiteRegistry
{
    public const string CanonicalTestSeedString = "3249654f4f44954";
    public static readonly ulong CanonicalTestSeedHash = WorldConfig.HashSeed(CanonicalTestSeedString);
    public const float MinimumSiteSeparationMeters = 180.0f;

    private static readonly TestSiteDescriptor[] _sites = new[]
    {
        new TestSiteDescriptor
        {
            Id = "spawn",
            DisplayName = "Origin Base Camp (Live World Spawn)",
            Section = "World & GPU",
            Category = "Core World",
            WorldX = 0,
            WorldZ = 0,
            SiteRadiusMeters = 48.0f,
            Summary = "Safe procedurally resolved surface spawn with granite shelter, autonomous creatures, and infinite chunk streaming on TEST SEED 3249654f4f44954.",
            EvolutionHistory = "Baseline live game rules: swept AABB kinematics, 60Hz worker thread, DoubleBufferedSnapshot, and persistent player sessions.",
            ProofScreenshotRelativePath = "proofs/test_spawn.png",
            DefaultLookYawDeg = 25.0f,
            DefaultLookPitchDeg = -10.0f
        },
        new TestSiteDescriptor
        {
            Id = "gpu_foliage",
            DisplayName = "GPU-Resident Forest, 36k Understory & Reflection Cache",
            Section = "World & GPU",
            Category = "GPU Rendering",
            WorldX = 240,
            WorldZ = 180,
            SiteRadiusMeters = 64.0f,
            Summary = "Option 1 Path-B GPU engine site on real TEST SEED voxel terrain: 120k static-VRAM foliage clusters + 36k 4-species understory tufts across 64 BVH-culled spatial patches.",
            EvolutionHistory = "Migrated out of retired Design Lab Scenario 16; grounded roots flush onto GeologicalStratigraphyGenerator voxel faces.",
            ProofScreenshotRelativePath = "proofs/test_gpu_foliage.png",
            DefaultLookYawDeg = -35.0f,
            DefaultLookPitchDeg = -14.0f
        },
        new TestSiteDescriptor
        {
            Id = "lbm_thermal",
            DisplayName = "LBM D3Q7 Convective Thermal Drafts & Firelight",
            Section = "Atmosphere & Voxels",
            Category = "Atmosphere & Fluid",
            WorldX = -240,
            WorldZ = 180,
            SiteRadiusMeters = 56.0f,
            Summary = "Multi-source Lattice Boltzmann D3Q7 thermal buoyancy site with live campfire and blazing crucible heat injection coupled into understory sway.",
            EvolutionHistory = "Expanded LBM from torch-only heat injection to multi-source campfire/crucible/fire buoyancy.",
            ProofScreenshotRelativePath = "proofs/test_lbm_thermal.png",
            DefaultLookYawDeg = -135.0f,
            DefaultLookPitchDeg = -16.0f
        },
        new TestSiteDescriptor
        {
            Id = "reflection_taa",
            DisplayName = "2,048-Probe Split-Sum Specular & Native TAA Overlook",
            Section = "World & GPU",
            Category = "Lighting & AA",
            WorldX = 240,
            WorldZ = -220,
            SiteRadiusMeters = 56.0f,
            Summary = "High-contrast wet foliage and mineral overlook exercising the 2,048-probe Split-Sum specular radiance cache paired with native TAA.",
            EvolutionHistory = "Bound 2,048-probe specular to shaders and replaced manual jitter with native Viewport.UseTaa.",
            ProofScreenshotRelativePath = "proofs/test_reflection_taa.png",
            DefaultLookYawDeg = 45.0f,
            DefaultLookPitchDeg = -18.0f
        },
        new TestSiteDescriptor
        {
            Id = "cavern_slice",
            DisplayName = "Subterranean Z-Slice & Anti-Cheat Fog-of-War",
            Section = "Atmosphere & Voxels",
            Category = "Voxels & Visibility",
            WorldX = -240,
            WorldZ = -220,
            SiteRadiusMeters = 56.0f,
            Summary = "Dwarf Fortress stratigraphy Z-slice cutaway and subterranean raycast Fog-of-War test sector proving solid top-cap rendering.",
            EvolutionHistory = "Unified directly into TEST SEED 3249654f4f44954 so subterranean visibility and slice caps run under production rules.",
            ProofScreenshotRelativePath = "proofs/test_cavern_slice.png",
            DefaultLookYawDeg = 140.0f,
            DefaultLookPitchDeg = -22.0f,
            SliceUndergroundOnArrive = true
        },
        new TestSiteDescriptor
        {
            Id = "microvoxel_debris",
            DisplayName = "Teardown 64B MicroVoxelBrick8x8x8 Debris & OBB Islands",
            Section = "Physics & Fluids",
            Category = "Micro-Voxel Fracture",
            WorldX = 440,
            WorldZ = 0,
            SiteRadiusMeters = 56.0f,
            Summary = "Teardown-class Copy-on-Write 64-byte 8x8x8 12.5cm micro-voxel fracture site: destructible voxel arch, bitwise flood-fill island separation, and OBB rigid bodies.",
            EvolutionHistory = "Pure C# MicroVoxelBrick8x8x8 paired with GPU MultiMesh debris and CoM-torque OBB rigid bodies.",
            ProofScreenshotRelativePath = "proofs/test_microvoxel_debris.png",
            DefaultLookYawDeg = -64.0f,
            DefaultLookPitchDeg = -6.0f
        },
        new TestSiteDescriptor
        {
            Id = "volumetric_clouds",
            DisplayName = "Volumetric Raymarched Clouds, Ground Shadows & Quantum Foveation",
            Section = "Atmosphere & Voxels",
            Category = "Atmosphere & Foveation",
            WorldX = -440,
            WorldZ = 0,
            SiteRadiusMeters = 60.0f,
            Summary = "Full-sky 3D FBM cumulus clouds with Beer-Lambert extinction & Henyey-Greenstein silver lining, plus Quantum-Observer Foveated LOD Collapse.",
            EvolutionHistory = "Deterministic volumetric raymarched clouds with anti-HDR-whiteout cap and gaze-driven LOD collapse.",
            ProofScreenshotRelativePath = "proofs/test_volumetric_clouds.png",
            DefaultLookYawDeg = 125.0f,
            DefaultLookPitchDeg = 14.0f
        },
        new TestSiteDescriptor
        {
            Id = "active_ragdoll",
            DisplayName = "Active-Ragdoll Limb Physics, Held Mass & Quality Overhaul",
            Section = "Physics & Fluids",
            Category = "Embodied Physics",
            WorldX = 0,
            WorldZ = 320,
            SiteRadiusMeters = 52.0f,
            Summary = "Real-time PD-torque articulated arm/torso solver where held item Mass (kg), Lever Arm (m), and Quality govern inertia and recoil.",
            EvolutionHistory = "Wired ActiveRagdollLimbEngine into UniversalKineticStrikerEngine and CameraController.",
            ProofScreenshotRelativePath = "proofs/test_active_ragdoll.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -8.0f
        },
        new TestSiteDescriptor
        {
            Id = "ocean_waves",
            DisplayName = "No Man's Sky Spectral Ocean & Voxel Ship Hull",
            Section = "Physics & Fluids",
            Category = "Hydrology & Ships",
            WorldX = 0,
            WorldZ = -560,
            SiteRadiusMeters = 56.0f,
            Summary = "Dual-tier 8-cascade Gerstner SpectralOceanField with finite-depth shoaling, open-fetch attenuation, and destructible VoxelShipHullEngine.",
            EvolutionHistory = "Graduated from PROJECT GOD Frontiers handoff into TEST SEED 3249654f4f44954.",
            ProofScreenshotRelativePath = "proofs/test_ocean_waves.png",
            DefaultLookYawDeg = 180.0f,
            DefaultLookPitchDeg = -14.0f
        },
        new TestSiteDescriptor
        {
            Id = "fluid_vfx",
            DisplayName = "Unified FluidFlux + FluidNinja Emergent Slider VFX",
            Section = "Physics & Fluids",
            Category = "Fluid & VFX",
            WorldX = 0,
            WorldZ = -340,
            SiteRadiusMeters = 52.0f,
            Summary = "6-channel 2.5D coupled FluidFlux Shallow Water + FluidNinja advection solver (/vfx_heat, /vfx_cold, /vfx_blast, /vfx_rain, /vfx_wind).",
            EvolutionHistory = "Synthesized from FluidFlux + FluidNinja + slider-hook VFX.",
            ProofScreenshotRelativePath = "proofs/test_fluid_vfx.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -22.0f
        },
        new TestSiteDescriptor
        {
            Id = "nature_foundry",
            DisplayName = "Soil-Fertility Micro-Voxel Trees & Wind-Transform Chopping",
            Section = "World & GPU",
            Category = "Botany & Micro-Voxels",
            WorldX = 440,
            WorldZ = 240,
            SiteRadiusMeters = 52.0f,
            Summary = "Option 1 Hybrid Procedural Nature site: SoilFertilitySample drives deterministic oak/conifer/krummholz genomes, 12.5 cm MicroVoxelBrick8x8x8 trunks/canopies sway natively in wind via Euler-Bernoulli cantilever shaders, and /chop inverse-transforms axe strikes cleanly into moving micro-voxel space.",
            EvolutionHistory = "Implemented ProceduralTreeGenomeEngine (0-alloc pure C#), nature_microvoxel_tree.gdshader wind deflection, and inverse wind-transform fibrous wood chopping across 3 soil fertility zones.",
            ProofScreenshotRelativePath = "proofs/test_nature_foundry.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = 4.0f
        },
        new TestSiteDescriptor
        {
            Id = "bot_neuro_arena",
            DisplayName = "Biological Imperatives & Bot Distillation Arena",
            Section = "Bot Tests",
            Category = "Obsidian Cube Bot Arena",
            IsObsidianCubeArena = true,
            WorldX = -440,
            WorldZ = 240,
            SiteRadiusMeters = 24.5f,
            Summary = "49x49x49 perfect obsidian cube arena where NPCs & LLM/VLM bots feel physical foot/grip pressure and heat sliders, compare current hedonic state vs 1s/1m/1h/Trauma/Joy memories, teach safe fire distances, manipulate boulders, and distill 60Hz Core policies.",
            EvolutionHistory = "Encased in a 49x49x49 obsidian cube with interior lighting; future obsidian-cube bot tests tile adjacent at +50m X steps.",
            ProofScreenshotRelativePath = "proofs/test_bot_neuro_arena.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -26.0f
        },
        new TestSiteDescriptor
        {
            Id = "creature_bestiary",
            DisplayName = "Playable Bestiary & UniRig .GLB Creature Arena",
            Section = "Bot Tests",
            Category = "Obsidian Cube Bot Arena",
            IsObsidianCubeArena = true,
            WorldX = -490,
            WorldZ = 240,
            SiteRadiusMeters = 24.5f,
            Summary = "Sunk 49x49 obsidian arena with 3m-thick walls embedded in real TEST SEED terrain (player spawns at top rim) showcasing Dwarf, Elf, Goblin, Uruk, Snaga, Bear, Giant, HillTroll, CaveTroll, FireDrake, & GreatDragon.",
            EvolutionHistory = "Sunk 5m into TEST SEED ground with 3m-thick open-top obsidian walls and top-rim spawn at (-490, 240).",
            ProofScreenshotRelativePath = "proofs/test_creature_bestiary.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -26.0f
        },
        new TestSiteDescriptor
        {
            Id = "snow_test",
            DisplayName = "Snowy Biome, Continuous Snowfall & Snowman Compaction",
            Section = "Bot Tests",
            Category = "Snow & Granular Bots",
            IsObsidianCubeArena = false,
            WorldX = 440,
            WorldZ = -240,
            SiteRadiusMeters = 52.0f,
            Summary = "Natural-terrain snowy area with continuous 60Hz DfAtmosphericWeatherEngine snowfall, MaterialId.SolidSnow coverage, and GranularCohesionAndCompactionEngine autonomous snowman construction (/snowman_test).",
            EvolutionHistory = "Separated snow compaction & snowman test into a dedicated snowy biome sector with always-on snowfall particles on TEST SEED 3249654f4f44954.",
            ProofScreenshotRelativePath = "proofs/test_snow_test.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -14.0f
        },
        new TestSiteDescriptor
        {
            Id = "geothermal_geyser",
            DisplayName = "Geothermal Geyser & High-Pressure Steam Eruption",
            Section = "Atmosphere & Voxels",
            Category = "Thermal & Steam",
            IsObsidianCubeArena = false,
            WorldX = -440,
            WorldZ = -240,
            SiteRadiusMeters = 52.0f,
            Summary = "Magma-heated basalt/obsidian geothermal crater driving 60Hz GeothermalGeyserEngine pressure cycles and high-pressure GPU steam eruptions (/erupt).",
            EvolutionHistory = "Integrated GeothermalGeyserEngine into Single-TEST-SEED 3249654f4f44954 at (-440, -240).",
            ProofScreenshotRelativePath = "proofs/test_geothermal_geyser.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -16.0f
        },
        new TestSiteDescriptor
        {
            Id = "winding_valley",
            DisplayName = "Winding Valley Outpost & Dam Break (Vertical Slice)",
            Section = "World & GPU",
            Category = "Vertical Slice",
            WorldX = 720,
            WorldZ = -420,
            SiteRadiusMeters = 56.0f,
            Summary = "10-minute playable Vertical Slice: chlorophyll-engine growing trees, plateau cliff rockslide, destructible dam break, and MicroVoxelBrick8x8x8 outpost props.",
            EvolutionHistory = "Wired Shared RenderingDevice + Texture2Drd zero-readback fluid/dust and 3-layer debris.",
            ProofScreenshotRelativePath = "proofs/test_winding_valley.png",
            DefaultLookYawDeg = -20.0f,
            DefaultLookPitchDeg = -16.0f
        }
    };

    private static readonly List<TestSiteDescriptor> _dynamicSites = new();
    private static readonly Dictionary<string, TestRunOptions> _siteOptions = new(StringComparer.OrdinalIgnoreCase);

    static TestSeedSiteRegistry()
    {
        foreach (var s in _sites) _dynamicSites.Add(s);
        LoadCustomTestsFromDisk();
        ValidateNonOverlappingSites();
    }

    public static IReadOnlyList<TestSiteDescriptor> AllSites => _dynamicSites;

    public static TestRunOptions GetOptions(string siteId)
    {
        if (_siteOptions.TryGetValue(siteId, out var opts)) return opts;
        opts = new TestRunOptions
        {
            ContinuousSnowfall = siteId.Equals("snow_test", StringComparison.OrdinalIgnoreCase),
            EnableMagmaHazard = !siteId.Equals("snow_test", StringComparison.OrdinalIgnoreCase)
        };
        _siteOptions[siteId] = opts;
        return opts;
    }

    public static (int llmBots, int dwarves, int elves) RecommendBotAndNpcCounts(string prompt)
    {
        string lower = (prompt ?? string.Empty).ToLowerInvariant();
        int llm = lower.Contains("swarm") || lower.Contains("team") || lower.Contains("multi") ? 3 : (lower.Contains("solo") ? 1 : 2);
        int dwarves = lower.Contains("elf") && !lower.Contains("dwarf") ? 1 : 3;
        int elves = lower.Contains("dwarf") && !lower.Contains("elf") ? 1 : 3;
        if (lower.Contains("crowd") || lower.Contains("tribe") || lower.Contains("colony"))
        {
            dwarves = 5;
            elves = 5;
            llm = 4;
        }
        return (llm, dwarves, elves);
    }

    public static TestSiteDescriptor RegisterCustomBotTest(string title, string prompt, bool persistToDisk = true)
    {
        int cubeCount = 0;
        for (int i = 0; i < _dynamicSites.Count; i++)
            if (_dynamicSites[i].IsObsidianCubeArena) cubeCount++;

        var (wx, wz) = GetAdjacentObsidianCubeCenter(cubeCount);
        string slug = "custom_bot_" + (cubeCount + 1);
        var (llm, dwarves, elves) = RecommendBotAndNpcCounts(prompt);

        var desc = new TestSiteDescriptor
        {
            Id = slug,
            DisplayName = string.IsNullOrWhiteSpace(title) ? $"Custom Bot Test #{cubeCount + 1}" : title.Trim(),
            Section = "Bot Tests",
            Category = "Obsidian Cube Bot Arena",
            IsObsidianCubeArena = true,
            IsCustomDesigned = true,
            WorldX = wx,
            WorldZ = wz,
            SiteRadiusMeters = 24.5f,
            Summary = $"Auto-sized {llm} LLM bots + {dwarves} Dwarves + {elves} Elves with distilled policy knowledge. Prompt: {prompt}",
            EvolutionHistory = "Designed dynamically via Test Seed Builder inside 49x49x49 obsidian cube.",
            ProofScreenshotRelativePath = "proofs/test_bot_neuro_arena.png",
            DefaultLookYawDeg = 0.0f,
            DefaultLookPitchDeg = -18.0f
        };

        _dynamicSites.Add(desc);
        _siteOptions[slug] = new TestRunOptions
        {
            DwarfNpcCount = dwarves,
            ElfNpcCount = elves,
            LlmBotCount = llm,
            ContinuousSnowfall = (prompt ?? string.Empty).Contains("snow", StringComparison.OrdinalIgnoreCase),
            EnableMagmaHazard = !(prompt ?? string.Empty).Contains("no fire", StringComparison.OrdinalIgnoreCase),
            LoadDistilledKnowledge = true
        };

        if (persistToDisk)
        {
            SaveCustomTestToDisk(desc, prompt, _siteOptions[slug]);
        }

        return desc;
    }

    private static string CustomTestsFilePath => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../TESTS/custom_tests/custom_tests.json"));

    private static void LoadCustomTestsFromDisk()
    {
        try
        {
            string path = CustomTestsFilePath;
            if (!File.Exists(path)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                string title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                string prompt = el.TryGetProperty("prompt", out var p) ? p.GetString() ?? "" : "";
                RegisterCustomBotTest(title, prompt, persistToDisk: false);
            }
        }
        catch { }
    }

    private static void SaveCustomTestToDisk(TestSiteDescriptor desc, string? rawPrompt, TestRunOptions opts)
    {
        try
        {
            string path = CustomTestsFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var list = new List<Dictionary<string, object>>();
            if (File.Exists(path))
            {
                var existing = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(path));
                if (existing != null) list.AddRange(existing);
            }
            list.Add(new Dictionary<string, object>
            {
                ["id"] = desc.Id,
                ["title"] = desc.DisplayName,
                ["prompt"] = rawPrompt ?? string.Empty,
                ["llmBots"] = opts.LlmBotCount,
                ["dwarves"] = opts.DwarfNpcCount,
                ["elves"] = opts.ElfNpcCount
            });
            File.WriteAllText(path, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static bool TryGetSite(string? id, out TestSiteDescriptor site)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            string normalized = id.Trim().ToLowerInvariant();
            normalized = normalized switch
            {
                "16" or "16_cull" or "scenario_16" or "culling" or "foliage" or "grass" => "gpu_foliage",
                "thermal" or "wind" or "lbm" or "fire" or "10_chimney" => "lbm_thermal",
                "reflection" or "probes" or "taa" => "reflection_taa",
                "fog" or "07_fog" or "cavern" or "slice" => "cavern_slice",
                "debris" or "microvoxel" or "teardown" or "obb" or "02_debris" => "microvoxel_debris",
                "clouds" or "cloud" or "weather" or "foveation" or "quantum" => "volumetric_clouds",
                "ragdoll" or "weight" or "quality" or "swing" or "arm" or "euphoria" => "active_ragdoll",
                "fluid" or "vfx" or "flux" or "ninja" or "silt" or "sand" => "fluid_vfx",
                "nature" or "trees" or "tree" or "chlorophyll" or "foundry" => "nature_foundry",
                "bots" or "neuro" or "arena" or "ai" or "imperatives" => "bot_neuro_arena",
                "bestiary" or "creatures" => "creature_bestiary",
                "snow" or "snowman" or "snow_test" or "snowman_test" => "snow_test",
                "geothermal" or "geyser_site" => "geothermal_geyser",
                "valley" or "dam" or "outpost" or "winding_valley" => "winding_valley",
                "origin" or "home" or "base" => "spawn",
                _ => normalized
            };

            for (int i = 0; i < _dynamicSites.Count; i++)
            {
                if (_dynamicSites[i].Id.Equals(normalized, StringComparison.OrdinalIgnoreCase))
                {
                    site = _dynamicSites[i];
                    return true;
                }
            }
        }

        site = _sites[0];
        return false;
    }

    /// <summary>
    /// Resolves exact safe standing coordinates on TEST SEED terrain (solid footing + 2-block open headroom).
    /// </summary>
    public static System.Numerics.Vector3 ResolveSafeSiteSpawnPosition(TestSiteDescriptor site, GeologicalStratigraphyGenerator stratigraphy, ulong seed)
    {
        if (site.Id == "spawn")
        {
            var resolved = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
            return new System.Numerics.Vector3(resolved.X, resolved.Y, resolved.Z);
        }

        int surfY = stratigraphy.GetSurfaceElevation(site.WorldX, site.WorldZ);
        if (site.IsObsidianCubeArena)
        {
            // Spawn player on top of the 3m-thick South obsidian wall rim overlooking the sunk arena & real TEST SEED world
            return new System.Numerics.Vector3(site.WorldX + 0.5f, surfY + 6 + 1.15f, site.WorldZ + 23.5f);
        }
        // Surface voxel occupies [surfY, surfY + 1]; standing feet sit cleanly at surfY + 1.05f
        return new System.Numerics.Vector3(site.WorldX + 0.5f, surfY + 1.15f, site.WorldZ + 0.5f);
    }

    /// <summary>
    /// Computes the world (X, Z) center for the Nth adjacent 49x49x49 obsidian cube test (placed right next to the previous one).
    /// </summary>
    public static (int WorldX, int WorldZ) GetAdjacentObsidianCubeCenter(int cubeIndex) => (-440 - (cubeIndex * 50), 240);

    /// <summary>
    /// Enforces spatial non-overlap across all registered TEST SEED sites (>= 180m for open sites; >= sum of radii for adjacent obsidian-cube tests).
    /// </summary>
    public static void ValidateNonOverlappingSites()
    {
        for (int i = 0; i < _dynamicSites.Count; i++)
        {
            for (int j = i + 1; j < _dynamicSites.Count; j++)
            {
                float dx = _dynamicSites[i].WorldX - _dynamicSites[j].WorldX;
                float dz = _dynamicSites[i].WorldZ - _dynamicSites[j].WorldZ;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                bool bothCubes = _dynamicSites[i].IsObsidianCubeArena && _dynamicSites[j].IsObsidianCubeArena;
                float minAllowed = bothCubes
                    ? (_dynamicSites[i].SiteRadiusMeters + _dynamicSites[j].SiteRadiusMeters)
                    : MathF.Max(MinimumSiteSeparationMeters, _dynamicSites[i].SiteRadiusMeters + _dynamicSites[j].SiteRadiusMeters + 32.0f);
                if (dist < minAllowed)
                {
                    throw new InvalidOperationException(
                        $"[TestSeedSiteRegistry] Spatial overlap detected between '{_dynamicSites[i].Id}' and '{_dynamicSites[j].Id}': distance {dist:F1}m < required {minAllowed:F1}m.");
                }
            }
        }
    }
}

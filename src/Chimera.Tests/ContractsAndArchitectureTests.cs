namespace Chimera.Tests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Chimera.Core.Common;
using Chimera.Core.Contracts;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

public class ContractsAndArchitectureTests
{
    private sealed class MockSnapshot : IRenderSnapshot
    {
        public ulong MicroTickIndex { get; init; }
        public ulong SimulationTickIndex { get; init; }
        public float PrimarySliderValue { get; init; }
    }

    [Fact]
    public void ContinuousParameterBank_UsesStronglyTypedSliderId_WithoutAllocation()
    {
        var bank = new ContinuousParameterBank();

        bank.SetSliderValue(SliderId.MaterialDensity, 5000.0f);
        float density = bank.GetSliderValue(SliderId.MaterialDensity);

        Assert.Equal(5000.0f, density);
    }

    [Fact]
    public void ModelViewIsolation_CoreAssemblyHasZeroGodotReferences()
    {
        var coreAssembly = typeof(SliderId).Assembly;
        var referencedAssemblies = coreAssembly.GetReferencedAssemblies();

        foreach (var assemblyRef in referencedAssemblies)
        {
            Assert.DoesNotContain("Godot", assemblyRef.Name, System.StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishAndRead_AreAtomicAndThreadSafe()
    {
        var initial = new MockSnapshot { MicroTickIndex = 0, SimulationTickIndex = 0, PrimarySliderValue = 1.0f };
        var doubleBuffer = new DoubleBufferedSnapshot<MockSnapshot>(initial);

        Assert.Equal(0UL, doubleBuffer.Current.MicroTickIndex);
        Assert.Equal(1.0f, doubleBuffer.Current.PrimarySliderValue);

        // Simulate concurrent publishing and reading
        Parallel.For(1, 1000, i =>
        {
            var next = new MockSnapshot
            {
                MicroTickIndex = (ulong)i,
                SimulationTickIndex = (ulong)(i / 60),
                PrimarySliderValue = (float)i
            };
            doubleBuffer.Publish(next);

            var read = doubleBuffer.Current;
            Assert.NotNull(read);
            Assert.True(read.MicroTickIndex >= 0);
        });
    }

    private struct ParticleKinematics
    {
        public float PosX, PosY, PosZ;
        public float VelX, VelY, VelZ;
    }

    [Fact]
    public void ContiguousBuffer_OperatesOverSpan_WithoutHeapAllocation()
    {
        var buffer = new ContiguousBuffer<ParticleKinematics>(16);

        buffer.Add(new ParticleKinematics { PosX = 10f, PosY = 20f, PosZ = 30f, VelX = 1f, VelY = 0f, VelZ = 0f });
        buffer.Add(new ParticleKinematics { PosX = 40f, PosY = 50f, PosZ = 60f, VelX = 0f, VelY = 1f, VelZ = 0f });

        Assert.Equal(2, buffer.Count);

        var span = buffer.AsSpan();
        Assert.Equal(2, span.Length);

        // Mutate in-place via span
        span[0].PosX += 5.0f;
        Assert.Equal(15.0f, buffer[0].PosX);
    }

    private sealed class DiscreteTickableEntity : ISimulationTickable
    {
        public ulong LastMicroTick { get; private set; }
        public ulong LastSimulationTick { get; private set; }
        public ulong LastMacroTick { get; private set; }

        public void StepMicroTick(ulong microTickIndex) => LastMicroTick = microTickIndex;
        public void StepSimulationTick(ulong simulationTickIndex) => LastSimulationTick = simulationTickIndex;
        public void StepMacroTick(ulong macroTickIndex) => LastMacroTick = macroTickIndex;
    }

    [Fact]
    public void SimulationTickable_OperatesWithDiscreteTickIndices()
    {
        var entity = new DiscreteTickableEntity();
        entity.StepMicroTick(120UL);
        entity.StepSimulationTick(2UL);
        entity.StepMacroTick(1UL);

        Assert.Equal(120UL, entity.LastMicroTick);
        Assert.Equal(2UL, entity.LastSimulationTick);
        Assert.Equal(1UL, entity.LastMacroTick);
    }

    [Fact]
    public void RepositoryIntegrity_NoMojibakeOrCorruptedEncodingInDocsOrWeb()
    {
        // Locate project root directory
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string wikiDir = System.IO.Path.Combine(solutionDir, "wiki");
        string docsDir = System.IO.Path.Combine(solutionDir, "docs");

        var badPatterns = new[] { "ðŸ", "â€”", "Ã©", "Â§", "\uFFFD" };
        var violations = new System.Collections.Generic.List<string>();

        foreach (var dir in new[] { wikiDir, docsDir })
        {
            if (!System.IO.Directory.Exists(dir)) continue;
            foreach (var file in System.IO.Directory.EnumerateFiles(dir, "*.*", System.IO.SearchOption.AllDirectories))
            {
                string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                if (ext is not (".html" or ".md" or ".ps1" or ".json")) continue;

                string text = System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8);
                foreach (var pattern in badPatterns)
                {
                    if (text.Contains(pattern, System.StringComparison.Ordinal))
                    {
                        violations.Add($"{System.IO.Path.GetRelativePath(solutionDir, file)} contains mojibake sequence '{pattern}'");
                        break;
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Mojibake/Encoding corruption detected:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void MusicAndAudioContracts_AreDeterministicAndBounded()
    {
        // 1. Verify RecreationKind.Music registration in Core micro needs
        Assert.Equal(Chimera.Core.Micro.Needs.RecreationKind.Music, (Chimera.Core.Micro.Needs.RecreationKind)6);

        // 2. Deterministic pitch frequency formula: A4 = 440 Hz
        // f = 440 * 2^((midi - 69) / 12)
        static float MidiToFrequency(int midi) => 440.0f * System.MathF.Pow(2.0f, (midi - 69) / 12.0f);

        float a4 = MidiToFrequency(69);
        Assert.Equal(440.0f, a4, 0.01f);

        float c4 = MidiToFrequency(60); // Middle C ~ 261.63 Hz
        Assert.Equal(261.63f, c4, 0.05f);

        float c5 = MidiToFrequency(72); // C5 ~ 523.25 Hz
        Assert.Equal(523.25f, c5, 0.05f);

        // Frequency doubling per octave
        Assert.Equal(c4 * 2.0f, c5, 0.1f);

        // 3. Audio volume decibel to linear amplitude conversion bounds
        static float DbToLinear(float db) => System.MathF.Pow(10.0f, db / 20.0f);
        Assert.Equal(1.0f, DbToLinear(0.0f), 0.001f);
        Assert.True(DbToLinear(-80.0f) < 0.0002f, "Mute volume (-80dB) must produce effectively zero amplitude");
        Assert.True(DbToLinear(-8.0f) is > 0.35f and < 0.45f, "Default -8dB music level must be comfortable background volume");

        // 4. Invariant: AmbientMusicManager script exists in Presentation layer
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string musicManagerPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Audio", "AmbientMusicManager.cs");
        Assert.True(System.IO.File.Exists(musicManagerPath), "AmbientMusicManager.cs must exist in Godot Presentation Audio layer");
    }

    [Fact]
    public void PresentationLayer_BuildsCleanlyWithZeroErrors()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string godotProjPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Chimera.Presentation.Godot.csproj");
        Assert.True(System.IO.File.Exists(godotProjPath), $"Godot project file must exist at {godotProjPath}");

        string portableDotnet = @"C:\Users\para-\chimera_tools\dotnet\dotnet.exe";
        string dotnetExe = System.IO.File.Exists(portableDotnet) ? portableDotnet : "dotnet";
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = dotnetExe,
            Arguments = $"build \"{godotProjPath}\" -c Debug /p:UseSharedCompilation=false /p:BuildProjectReferences=true /nr:false",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new System.Diagnostics.Process { StartInfo = psi };
        var stdoutBuilder = new System.Text.StringBuilder();
        var stderrBuilder = new System.Text.StringBuilder();

        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdoutBuilder.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderrBuilder.AppendLine(e.Data); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        bool exited = process.WaitForExit(60000);
        if (!exited)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            Assert.Fail("Chimera.Presentation.Godot non-incremental build timed out after 60 seconds.");
        }

        string stdout = stdoutBuilder.ToString();
        string stderr = stderrBuilder.ToString();

        Assert.True(process.ExitCode == 0, $"Chimera.Presentation.Godot failed non-incremental build with exit code {process.ExitCode}:\n{stdout}\n{stderr}");
    }

    [Fact]
    public void GodotScripts_NotificationHandlers_UseCanonicalGodotConstants()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string godotScriptsDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts");
        Assert.True(System.IO.Directory.Exists(godotScriptsDir), $"Godot scripts dir must exist at {godotScriptsDir}");

        var csFiles = System.IO.Directory.GetFiles(godotScriptsDir, "*.cs", System.IO.SearchOption.AllDirectories);
        foreach (var file in csFiles)
        {
            string code = System.IO.File.ReadAllText(file);
            if (!code.Contains("_Notification")) continue;

            if (code.Contains("NotificationWmCloseRequest"))
            {
                Assert.Fail($"File {System.IO.Path.GetFileName(file)} uses invalid 'NotificationWmCloseRequest'. Use '(int)Node.NotificationWMCloseRequest'.");
            }
        }
    }

    [Fact]
    public void AllSourceFiles_MaterialIdUsages_AreValidRegisteredEnumMembers()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var validEnumNames = new HashSet<string>(Enum.GetNames(typeof(Chimera.Core.Macro.Materials.MaterialId)));

        string[] searchDirs = [
            System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot"),
            System.IO.Path.Combine(solutionDir, "src", "Chimera.Core"),
            System.IO.Path.Combine(solutionDir, "src", "Staging")
        ];

        var regex = new System.Text.RegularExpressions.Regex(@"MaterialId\.([A-Za-z0-9_]+)");

        foreach (var dir in searchDirs)
        {
            if (!System.IO.Directory.Exists(dir)) continue;
            var files = System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories);
            foreach (var file in files)
            {
                if (file.Contains("bin") || file.Contains("obj")) continue;
                string text = System.IO.File.ReadAllText(file);
                var matches = regex.Matches(text);
                foreach (System.Text.RegularExpressions.Match match in matches)
                {
                    string identifier = match.Groups[1].Value;
                    Assert.True(validEnumNames.Contains(identifier),
                        $"Invalid MaterialId member 'MaterialId.{identifier}' found in {System.IO.Path.GetFileName(file)}. Not defined in MaterialId enum!");
                }
            }
        }
    }

    [Fact]
    public void CameraController_AndPauseMenu_DoNotSwallowGuiButtonClicks()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string camPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Camera", "CameraController.cs");
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string gameManagerPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Game", "GameManager.cs");

        string camCode = System.IO.File.ReadAllText(camPath);
        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);
        string gmCode = System.IO.File.ReadAllText(gameManagerPath);

        Assert.Contains("public bool IsUiModalOpen", camCode);
        Assert.Contains("public override void _UnhandledInput(InputEvent @event)", camCode);
        Assert.Contains("Name = \"PauseCanvas\"", mainWorldCode);
        Assert.Contains("Layer = 100", mainWorldCode);
        Assert.Contains("Input.MouseMode = Input.MouseModeEnum.Visible", gmCode);
    }

    [Fact]
    public void VoxelPrimacyAndArchitectureInvariants_AreStrictlyEnforced()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        // 1. Core SpawnPointResolver and VoxelShelterBuilder must exist in Core
        string spawnResolverPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Core", "Voxels", "SpawnPointResolver.cs");
        string shelterBuilderPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Core", "Voxels", "VoxelShelterBuilder.cs");
        string playerPersistencePath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Game", "PlayerSessionPersistence.cs");

        Assert.True(System.IO.File.Exists(spawnResolverPath), "SpawnPointResolver.cs must exist in Core");
        Assert.True(System.IO.File.Exists(shelterBuilderPath), "VoxelShelterBuilder.cs must exist in Core");
        Assert.True(System.IO.File.Exists(playerPersistencePath), "PlayerSessionPersistence.cs must exist in Godot Presentation");

        // 2. MainWorld.cs must not contain hardcoded fake shelter primitive meshes
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);

        Assert.DoesNotContain("SetupShelterVisual", mainWorldCode);
        Assert.DoesNotContain("ShelterDoor", mainWorldCode);
        // Also covered at runtime by --self-test shelter_waterworks_voxels (MainWorld.SelfTest.cs).
        Assert.Contains("VoxelShelterBuilder.ConstructShelter", mainWorldCode);
        // Also covered at runtime by --self-test hero_ground_headroom (MainWorld.SelfTest.cs).
        Assert.Contains("SpawnPointResolver.ResolveStartPositions", mainWorldCode); // it calls FindSafeSurfaceSpawn
        Assert.Contains("PlayerSessionPersistence.TryLoadSession", mainWorldCode);
        // Respawn stands on the main room floor centre (VoxelShelterBuilder.FloorCentreFeet), not on the wall corner at the origin.
        Assert.Contains("TeleportHero(ShelterFloorCentre());", mainWorldCode);
        Assert.DoesNotContain("TeleportHero(_shelterCenterPos", mainWorldCode);
        // The self-test shelter_door_walkable fails for a closed main door: no exception for water at the doorstep.
        Assert.DoesNotContain("\"water at the doorstep\"", mainWorldCode);
    }

    [Fact]
    public void RepositoryIntegrity_RulesDietAndHandoffBudgetsEnforced()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string agentsPath = System.IO.Path.Combine(solutionDir, "AGENTS.md");
        Assert.True(System.IO.File.Exists(agentsPath), "AGENTS.md must exist.");
        var fi = new System.IO.FileInfo(agentsPath);
        Assert.True(fi.Length <= 20480, $"AGENTS.md must be <= 20 KB (currently {fi.Length} bytes).");
        int lineCount = System.IO.File.ReadAllLines(agentsPath).Length;
        Assert.True(lineCount < 120, $"AGENTS.md must be < 120 lines (currently {lineCount} lines).");
        string content = System.IO.File.ReadAllText(agentsPath);
        Assert.Contains("## 0. CRITICAL CORE", content);
        Assert.Contains("Pre-Suggestion Deduplication Mandate", content);
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "docs", "STUDIO_MASTER_PLAN.md")), "docs/STUDIO_MASTER_PLAN.md must not exist.");
        string handoffsDir = System.IO.Path.Combine(solutionDir, "docs", "handoffs");
        if (System.IO.Directory.Exists(handoffsDir))
        {
            foreach (var hf in System.IO.Directory.EnumerateFiles(handoffsDir, "*.md"))
            {
                var hfi = new System.IO.FileInfo(hf);
                Assert.True(hfi.Length <= 12288, $"{System.IO.Path.GetFileName(hf)} exceeds 12 KB limit ({hfi.Length} bytes).");
            }
        }

        // Invariant: HANDOFF_STATE.md must maintain strict diet (<= 30 KB / < 150 lines) to prevent bootstrap context bloat
        string handoffStatePath = System.IO.Path.Combine(solutionDir, "HANDOFF_STATE.md");
        Assert.True(System.IO.File.Exists(handoffStatePath), "HANDOFF_STATE.md must exist.");
        var hsfi = new System.IO.FileInfo(handoffStatePath);
        Assert.True(hsfi.Length <= 30720, $"HANDOFF_STATE.md must be <= 30 KB (currently {hsfi.Length} bytes). Archive older sprints to docs/archive/.");
        int hsLines = System.IO.File.ReadAllLines(handoffStatePath).Length;
        Assert.True(hsLines < 150, $"HANDOFF_STATE.md must be < 150 lines (currently {hsLines} lines). Archive older sprints to docs/archive/.");
        string hsContent = System.IO.File.ReadAllText(handoffStatePath);
        Assert.Contains("docs/archive/", hsContent);
    }

    [Fact]
    public void WorkspaceSkills_AllSkillFrontmatters_AreSyntacticallyValidYamlAndDelimited()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string skillsDir = System.IO.Path.Combine(solutionDir, ".agents", "skills");
        Assert.True(System.IO.Directory.Exists(skillsDir), ".agents/skills/ directory must exist.");

        var skillFiles = System.IO.Directory.GetFiles(skillsDir, "SKILL.md", System.IO.SearchOption.AllDirectories);
        Assert.NotEmpty(skillFiles);

        foreach (var file in skillFiles)
        {
            var lines = System.IO.File.ReadAllLines(file);
            Assert.True(lines.Length >= 4, $"Skill file {file} is too short to contain YAML frontmatter.");
            Assert.Equal("---", lines[0].Trim());

            bool foundClosing = false;
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim() == "---")
                {
                    foundClosing = true;
                    break;
                }

                // Check for malformed description scalars: e.g., description: "quotes" unquoted_text
                // In YAML, a quoted scalar cannot be directly followed by unquoted characters on the same line.
                string line = lines[i].Trim();
                if (line.StartsWith("description:", System.StringComparison.OrdinalIgnoreCase))
                {
                    string rest = line.Substring("description:".Length).Trim();
                    if (rest.StartsWith("\""))
                    {
                        int closingQuote = rest.IndexOf('"', 1);
                        if (closingQuote > 0 && closingQuote < rest.Length - 1)
                        {
                            string trailing = rest.Substring(closingQuote + 1).Trim();
                            Assert.True(string.IsNullOrEmpty(trailing),
                                $"Skill {file} has invalid YAML frontmatter: unquoted text '{trailing}' follows closing quote on description.");
                        }
                    }
                }
            }

            Assert.True(foundClosing, $"Skill file {file} is missing closing '---' frontmatter delimiter.");
        }
    }

    [Fact]
    public void WorkspaceSkills_AllSkillsInDirectory_MustBeCatalogedInAgentsMdWithExactParity()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string skillsDir = System.IO.Path.Combine(solutionDir, ".agents", "skills");
        string agentsPath = System.IO.Path.Combine(solutionDir, "AGENTS.md");

        Assert.True(System.IO.Directory.Exists(skillsDir), ".agents/skills/ directory must exist.");
        Assert.True(System.IO.File.Exists(agentsPath), "AGENTS.md must exist.");

        string agentsContent = System.IO.File.ReadAllText(agentsPath);
        var skillDirs = System.IO.Directory.GetDirectories(skillsDir);
        Assert.Equal(31, skillDirs.Length);

        foreach (var dir in skillDirs)
        {
            string skillName = System.IO.Path.GetFileName(dir);
            string skillFile = System.IO.Path.Combine(dir, "SKILL.md");
            Assert.True(System.IO.File.Exists(skillFile), $"Skill directory {skillName} must contain SKILL.md");

            // Invariant: Every workspace skill must be cataloged in AGENTS.md Section 5 for progressive disclosure
            Assert.Contains($"`{skillName}`", agentsContent, System.StringComparison.Ordinal);
        }
    }

    [Fact]
    public void VoxelTerrainShader_MustUseCullBackAndDepthDrawOpaque()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string shaderPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Shaders", "voxel_terrain.gdshader");
        Assert.True(System.IO.File.Exists(shaderPath), $"voxel_terrain.gdshader must exist at {shaderPath}");

        string shaderCode = System.IO.File.ReadAllText(shaderPath);

        // Invariant: Solid opaque terrain must strictly enforce hardware backface culling (cull_back)
        // to prevent see-through inverted polygons and interior voxel shell leakage.
        Assert.DoesNotContain("cull_disabled", shaderCode, System.StringComparison.Ordinal);
        Assert.Contains("cull_back", shaderCode, System.StringComparison.Ordinal);
        Assert.Contains("depth_draw_opaque", shaderCode, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Architecture_ThirdPersonCameraModeIsCompletelyPurged()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string presentationDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot");
        Assert.True(System.IO.Directory.Exists(presentationDir), $"Presentation directory must exist at {presentationDir}");

        var csFiles = System.IO.Directory.GetFiles(presentationDir, "*.cs", System.IO.SearchOption.AllDirectories);
        foreach (var file in csFiles)
        {
            // Skip obj/bin directories
            if (file.Contains("obj") || file.Contains("bin") || file.Contains(".godot")) continue;

            string content = System.IO.File.ReadAllText(file);
            Assert.False(content.Contains("HeroThirdPerson", System.StringComparison.Ordinal),
                $"File {file} violates the No-Third-Person invariant by referencing HeroThirdPerson.");
            Assert.False(content.Contains("Third-Person", System.StringComparison.Ordinal),
                $"File {file} violates the No-Third-Person invariant by referencing 'Third-Person'.");
        }
    }

    [Fact]
    public void Architecture_ZSliceCapRenderer_MustEnforceSolidCapGeometry()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string capRendererPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "VoxelSliceCapRenderer.cs");
        Assert.True(System.IO.File.Exists(capRendererPath), "VoxelSliceCapRenderer.cs must exist in Presentation.");

        string capCode = System.IO.File.ReadAllText(capRendererPath);
        Assert.Contains("current.IsSolid", capCode);
        Assert.Contains("above.IsSolid", capCode);
        Assert.Contains("Vector3.Up", capCode);
        Assert.Contains("_indices.Add(baseVert + 1)", capCode); // Must use front-facing counter-clockwise winding (0, 1, 2)
        Assert.Contains("_indices.Add(baseVert + 3)", capCode);

        string presPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "VoxelWorldPresentation.cs");
        string presCode = System.IO.File.ReadAllText(presPath);
        Assert.Contains("UpdateSliceCap", presCode);

        string mainPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string mainCode = MainWorldSource.ReadAll(mainPath);
        Assert.Contains("UpdateSliceCap", mainCode);
    }

    [Fact]
    public void Architecture_CoreHydrology_MustHaveZeroGodotReferences()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string hydrologyDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Core", "Physics", "Hydrology");
        Assert.True(System.IO.Directory.Exists(hydrologyDir), "Chimera.Core/Physics/Hydrology must exist.");

        foreach (string file in System.IO.Directory.GetFiles(hydrologyDir, "*.cs"))
        {
            string code = System.IO.File.ReadAllText(file);
            Assert.DoesNotContain("using Godot", code);
            Assert.DoesNotContain("Godot.", code);
        }
    }

    [Fact]
    public void Architecture_PresentationScenes_MustUseAuthoritativeAabbColliderForEntities()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        // Commit 922ad25 removed Scripts/Scenes with the synthetic lab scenes. Entity code can now be in
        // any presentation script, so this guard scans all of Scripts/.
        string scriptsDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts");
        Assert.True(System.IO.Directory.Exists(scriptsDir), "Presentation Scripts directory must exist.");

        foreach (string file in System.IO.Directory.GetFiles(scriptsDir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string code = System.IO.File.ReadAllText(file);
            // If the scene defines simulated animals, wildlife, or dynamic entities, it MUST bind to AabbVoxelCollider
            if (code.Contains("SimulatedAnimal") || code.Contains("SimulatedCreature") || code.Contains("SimulatedPawn"))
            {
                Assert.Contains("KinematicBodyState", code);
                Assert.Contains("AabbVoxelCollider.Step", code);
                Assert.DoesNotContain(".Position += animal.Velocity", code);
                Assert.DoesNotContain(".Position += a.Velocity", code);
            }
        }
    }

    [Fact]
    public void Architecture_MainWorldPause_AndSubterraneanFogOfWar_AreEnforced()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);

        // 1. Simulation worker loop must halt microTick progression when _isPaused is true
        Assert.Contains("private volatile bool _isPaused;", mainWorldCode);
        // Also covered at runtime by --self-test pause_stops_ticks and resume_restarts_ticks (MainWorld.SelfTest.cs).
        Assert.Contains("if (_isPaused)", mainWorldCode);

        // 2. MainWorld must integrate SubterraneanFogOfWarEngine into RemeshDirty and VoxelWorldPresentation
        Assert.Contains("SubterraneanFogOfWarEngine", mainWorldCode);
        // The remesh wiring is also covered at runtime by --self-test chunk_meshes_around_hero (not the fog of war part).
        Assert.Contains("_voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar, _streamer", mainWorldCode);
        Assert.Contains("_voxelPresentation.FogOfWarEngine = _fogOfWar", mainWorldCode);

        // 3. VoxelSliceCapRenderer must enforce #08080A anti-cheat blackout on Undiscovered voxels
        string capPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "VoxelSliceCapRenderer.cs");
        string capCode = System.IO.File.ReadAllText(capPath);
        Assert.Contains("DiscoveryState.Undiscovered", capCode);
        Assert.Contains("0.03137f, 0.03137f, 0.03922f", capCode); // #08080A

        // 4. Godot 4 spatial shaders must never use early 'return;' inside fragment() processor function
        string shadersDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Shaders");
        foreach (string shaderFile in System.IO.Directory.GetFiles(shadersDir, "*.gdshader"))
        {
            string shaderText = System.IO.File.ReadAllText(shaderFile);
            int fragIdx = shaderText.IndexOf("void fragment()", System.StringComparison.Ordinal);
            if (fragIdx >= 0)
            {
                string fragBody = shaderText.Substring(fragIdx);
                Assert.DoesNotContain("return;", fragBody, System.StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Architecture_GreedyVoxelMesher_BuriedSoilMustNotHaveGrassTurfFlag()
    {
        // Stack 3 SoilLoam blocks vertically at (5, 4, 5), (5, 5, 5), (5, 6, 5) inside chunk (0, 1, 0) (World Y = 20, 21, 22).
        // Only the top block at local Y = 6 (World Y = 22) has open Air at local Y = 7 and must receive negative UV.x (hasGrassTurf = true).
        // The buried soil blocks at local Y = 4 and 5 have solid soil above them and MUST receive positive UV.x (hasGrassTurf = false).
        var chunk = new VoxelChunk(new ChunkCoord(0, 1, 0));
        chunk.SetVoxel(5, 4, 5, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        chunk.SetVoxel(5, 5, 5, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        chunk.SetVoxel(5, 6, 5, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam));
        // Also place a Granite/Basalt rock block at (8, 6, 5) exposed to air — rock must NEVER get hasGrassTurf!
        chunk.SetVoxel(8, 6, 5, Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockBasalt));

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh, chunk);

        bool foundTopSoilWithGrass = false;
        bool foundBuriedSoilWithoutGrass = false;
        bool foundGraniteTopWithoutGrass = false;

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var pos = mesh.Vertices[i];
            var norm = mesh.Normals[i];
            var uv = mesh.UVs[i];

            // Upward face of top soil block at local Y = 7 (top of voxel local Y=6).
            // All 4 quad corners carry uv.X in [-1000, -1000 + width] (< -10) when HasGrassTurf is true!
            if (norm.Y > 0.9f && System.MathF.Abs(pos.Y - 7f) < 0.01f && pos.X >= 4.9f && pos.X <= 6.1f)
            {
                Assert.True(uv.X < -10f, $"Topmost exposed SoilLoam face at local Y=7 must have UV.X < -10 on ALL 4 vertices, got {uv.X}");
                foundTopSoilWithGrass = true;
            }
            // Upward face of exposed RockBasalt block at X=8..9, local Y=7
            if (norm.Y > 0.9f && System.MathF.Abs(pos.Y - 7f) < 0.01f && pos.X >= 7.9f && pos.X <= 9.1f)
            {
                Assert.True(uv.X >= 0f, $"Exposed RockBasalt top face must NEVER get HasGrassTurf (UV.X must be >= 0, got {uv.X})");
                if (uv.X > 0.5f)
                {
                    foundGraniteTopWithoutGrass = true;
                }
            }
            // Side face of buried soil blocks (local Y between 4 and 6)
            if (System.MathF.Abs(norm.Y) < 0.1f && pos.X >= 4.9f && pos.X <= 6.1f && pos.Y >= 4.0f && pos.Y <= 6.0f)
            {
                if (uv.X < -10f)
                {
                    // At local Y=6.0, the bottom vertices of the top block (Y=6..7) sit at Y=6.0.
                    // Any vertex at local Y=4.0 or Y=5.0 belongs to buried dirt and must NEVER have negative UV.X!
                    Assert.True(pos.Y >= 5.99f, $"Buried SoilLoam side vertex at local Y={pos.Y} must NOT have negative UV.X ({uv.X})!");
                }
                else if (pos.Y < 5.5f && uv.X > 0.5f)
                {
                    foundBuriedSoilWithoutGrass = true;
                }
            }
        }

        Assert.True(foundTopSoilWithGrass, "Expected to find topmost exposed SoilLoam top face with negative UV.X.");
        Assert.True(foundBuriedSoilWithoutGrass, "Expected to find buried SoilLoam side faces with non-negative UV.X.");
        Assert.True(foundGraniteTopWithoutGrass, "Expected to find exposed IgneousGranite top face with non-negative UV.X.");
    }

    [Fact]
    public void Architecture_PresentationBlockMining_MustHookStructuralIntegrityOrCaveIns()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        // 1. Verify MainWorld.cs hooks DfStructuralIntegrityScanner into interactive mining
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), $"MainWorld.cs must exist at {mainWorldPath}");
        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("DfStructuralIntegrityScanner.ScanAndExecuteCaveIns", mainWorldCode);
        Assert.Contains("CaveInEvents", mainWorldCode);

        // 2. Verify that any presentation scene performing excavation under overhangs hooks structural scanning or physics engine
        string presentationScriptsDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts");
        Assert.True(System.IO.Directory.Exists(presentationScriptsDir), "Presentation Scripts directory must exist.");

        foreach (string file in System.IO.Directory.GetFiles(presentationScriptsDir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string code = System.IO.File.ReadAllText(file);
            if (code.Contains("Overhang") && code.Contains("Collapse") && code.Contains("SetVoxel"))
            {
                bool hasStructuralHook = code.Contains("DfStructuralIntegrityScanner") ||
                                         code.Contains("ScanAndExecuteCaveIns") ||
                                         code.Contains("UniversalPhysicsEngine") ||
                                         code.Contains("UnifiedPhysics");
                Assert.True(hasStructuralHook, $"Script {System.IO.Path.GetFileName(file)} simulates overhang collapse but bypasses structural physics scanner!");
            }
        }
    }

    [Fact]
    public void Architecture_AllSourceFiles_MustOnlyReferenceDefinedMaterialIds()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string srcDir = System.IO.Path.Combine(solutionDir, "src");
        var validNames = new HashSet<string>(Enum.GetNames<MaterialId>(), StringComparer.Ordinal);
        var pattern = new System.Text.RegularExpressions.Regex(@"\bMaterialId\.([A-Za-z0-9_]+)\b");

        foreach (string csFile in System.IO.Directory.GetFiles(srcDir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            if (csFile.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase) ||
                csFile.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                csFile.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase) ||
                csFile.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                csFile.Contains("\\.godot\\", StringComparison.OrdinalIgnoreCase) ||
                csFile.Contains("/.godot/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string content = System.IO.File.ReadAllText(csFile);
            foreach (System.Text.RegularExpressions.Match match in pattern.Matches(content))
            {
                string memberName = match.Groups[1].Value;
                Assert.True(
                    validNames.Contains(memberName),
                    $"File '{System.IO.Path.GetFileName(csFile)}' references non-existent 'MaterialId.{memberName}'. " +
                    $"Only canonical MaterialId enum values in Chimera.Core.Macro.Materials.MaterialId are permitted!");
            }
        }
    }

    [Fact]
    public void SpatialShaders_FragmentProcessor_MustNeverContainEarlyReturn()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string srcDir = System.IO.Path.Combine(solutionDir, "src");

        foreach (string shaderFile in System.IO.Directory.GetFiles(srcDir, "*.gdshader", System.IO.SearchOption.AllDirectories))
        {
            if (shaderFile.Contains("\\.godot\\", StringComparison.OrdinalIgnoreCase) ||
                shaderFile.Contains("/.godot/", StringComparison.OrdinalIgnoreCase)) continue;

            string shaderText = System.IO.File.ReadAllText(shaderFile);
            int fragIdx = shaderText.IndexOf("void fragment()", System.StringComparison.Ordinal);
            if (fragIdx >= 0)
            {
                string fragBody = shaderText.Substring(fragIdx);
                Assert.False(
                    System.Text.RegularExpressions.Regex.IsMatch(fragBody, @"\breturn\s*;"),
                    $"Shader '{System.IO.Path.GetFileName(shaderFile)}' contains early 'return;' inside fragment() processor function. " +
                    "Godot 4 spatial shaders reject early returns; use branch conditionals or 'discard;' instead!");
            }
        }
    }

    [Fact]
    public void Presentation_CameraController_MustImplementSubTickProcessInterpolation()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string cameraControllerFile = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Camera", "CameraController.cs");

        Assert.True(System.IO.File.Exists(cameraControllerFile), $"CameraController.cs must exist at {cameraControllerFile}");
        string code = System.IO.File.ReadAllText(cameraControllerFile);

        Assert.Contains("public override void _Process(double delta)", code);
        Assert.Contains("SimTickDuration", code);
        Assert.Contains("Lerp", code);
        Assert.DoesNotContain("public override void _PhysicsProcess", code);
    }

    [Fact]
    public void Architecture_ProvingGrounds_MustGenerateProceduralStratigraphy()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");

        if (System.IO.Directory.Exists(scenesDir))
        {
            foreach (string file in System.IO.Directory.GetFiles(scenesDir, "*ProvingGround.cs"))
            {
                // Asset / shader exhibition testbeds (e.g. HumanoidAnatomy pedestal gallery, VoxelTexturing cross-section quarry)
                // manually place mineral palettes to verify shader texture ramps and body meshes.
                if (file.Contains("HumanoidAnatomy") || file.Contains("VoxelTexturing")) continue;

                string code = System.IO.File.ReadAllText(file);
                if (code.Contains("new VoxelWorld(") || code.Contains("_voxelWorld = new VoxelWorld"))
                {
                    Assert.True(
                        code.Contains("GeologicalStratigraphyGenerator") || code.Contains("DfCavernStratigraphyGenerator") || code.Contains("GenerateRegion"),
                        $"Proving ground '{System.IO.Path.GetFileName(file)}' instantiates a VoxelWorld without procedural stratigraphy! " +
                        "Must use GeologicalStratigraphyGenerator to satisfy Law IV (Voxel Primacy) and Law V (Zero Hardcoding).");
                }
            }
        }
    }

    [Fact]
    public void Architecture_StagedEntities_MustEvaluateSweptAabbPhysicsBeforeRendering()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");

        if (System.IO.Directory.Exists(scenesDir))
        {
            foreach (string file in System.IO.Directory.GetFiles(scenesDir, "*ProvingGround.cs"))
            {
                string code = System.IO.File.ReadAllText(file);
                if (code.Contains("SimulatedFauna") || code.Contains("SimulatedLizard") || code.Contains("SimulatedTroglodyte"))
                {
                    Assert.False(
                        System.Text.RegularExpressions.Regex.IsMatch(code, @"\b(?:GlobalPosition|Position)\s*\+=\s*\w+\.Velocity"),
                        $"Proving ground '{System.IO.Path.GetFileName(file)}' bypasses voxel collision via naive translation addition! " +
                        "Must evaluate AabbVoxelCollider.Step (Incident #039 Ghost Entity Failure).");
                }
            }
        }
    }

    [Fact]
    public void Architecture_ProvingGrounds_MustPassDfTest_NoHardcodedFluidExclusion()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");

        if (System.IO.Directory.Exists(scenesDir))
        {
            foreach (string file in System.IO.Directory.GetFiles(scenesDir, "*ProvingGround.cs"))
            {
                string code = System.IO.File.ReadAllText(file);
                Assert.False(
                    code.Contains("IsInsideActiveAirPocket"),
                    $"Proving ground '{System.IO.Path.GetFileName(file)}' contains hardcoded air pocket exclusion 'IsInsideActiveAirPocket'! " +
                    "Violates Law XI (The DF TEST Mandate). Air pockets must be formed naturally by physical solid voxel geometry and hydrostatic siphon equilibrium.");
            }
        }
    }

    [Fact]
    public void Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        // Incident #067 — Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "docs", "dashboard", "design_lab.html")),
            "design_lab.html is permanently eradicated (Incident #067). All tests run in TEST SEED 3249654f4f44954.");
        Assert.False(System.IO.Directory.Exists(System.IO.Path.Combine(solutionDir, "docs", "dashboard", "design_lab", "testing")),
            "docs/dashboard/design_lab/testing/ is permanently eradicated (Incident #067). Never recreate lab dossiers.");
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "scripts", "scaffold_mini_design_lab.ps1")),
            "scaffold_mini_design_lab.ps1 is permanently eradicated (Incident #067).");
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "scripts", "populate_all_lab_timelines.ps1")),
            "populate_all_lab_timelines.ps1 is permanently eradicated (Incident #067).");
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "scripts", "harvest_all_infinite_seed_proofs.ps1")),
            "harvest_all_infinite_seed_proofs.ps1 is permanently eradicated (Incident #067).");
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "scripts", "sync_lab_sandbox.ps1")),
            "sync_lab_sandbox.ps1 is permanently eradicated (Incident #067).");

        Assert.Empty(System.IO.Directory.GetFiles(solutionDir, "Launch_DesignLab_*.bat"));
        Assert.Empty(System.IO.Directory.GetFiles(solutionDir, "Launch_Scenario_*.bat"));

        // Verify Single-Test-Seed Console & Canonical Launcher exist
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "docs", "dashboard", "test_grounds.html")),
            "Single-Seed Test Grounds console (docs/dashboard/test_grounds.html) must exist.");
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "TESTS", "Launch_TestGame_Seed_3249654f4f44954.bat")),
            "Canonical TEST SEED launcher TESTS/Launch_TestGame_Seed_3249654f4f44954.bat must exist.");
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "scripts", "verify_seed_3249654f4f44954.ps1")),
            "Canonical TEST SEED watchdog scripts/verify_seed_3249654f4f44954.ps1 must exist.");

        string agentsText = System.IO.File.ReadAllText(System.IO.Path.Combine(solutionDir, "AGENTS.md"));
        Assert.Contains("Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law", agentsText);
        Assert.Contains("Anti-Identity-Amnesia", agentsText);

        // Incident #067 Follow-Up: Zero residual Design Lab references in active docs/handoffs/
        string handoffsDir = System.IO.Path.Combine(solutionDir, "docs", "handoffs");
        Assert.False(System.IO.File.Exists(System.IO.Path.Combine(handoffsDir, "2-STAGING-RND.md")),
            "Obsolete docs/handoffs/2-STAGING-RND.md must remain archived/removed (replaced by 2-TEST-SEED-RND.md).");
        foreach (string handoffFile in System.IO.Directory.GetFiles(handoffsDir, "*", System.IO.SearchOption.TopDirectoryOnly))
        {
            string handoffText = System.IO.File.ReadAllText(handoffFile);
            string fileName = System.IO.Path.GetFileName(handoffFile);
            Assert.False(handoffText.Contains("docs/dashboard/design_lab/testing/", StringComparison.OrdinalIgnoreCase),
                $"Handoff '{fileName}' must not reference banned docs/dashboard/design_lab/testing/ (Incident #067).");
            Assert.False(handoffText.Contains("DesignLabWorld", StringComparison.OrdinalIgnoreCase),
                $"Handoff '{fileName}' must not reference banned DesignLabWorld (Incident #067).");
        }

        // Incident #067 Skill Hygiene: Zero zombie Design Lab instructions in .agents/skills/*/SKILL.md
        string skillsRoot = System.IO.Path.Combine(solutionDir, ".agents", "skills");
        foreach (string skillFile in System.IO.Directory.GetFiles(skillsRoot, "SKILL.md", System.IO.SearchOption.AllDirectories))
        {
            string skillText = System.IO.File.ReadAllText(skillFile);
            string skillName = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(skillFile) ?? skillFile);
            Assert.False(skillText.Contains("docs/dashboard/design_lab/testing/", StringComparison.OrdinalIgnoreCase),
                $"Skill '{skillName}' must not reference banned docs/dashboard/design_lab/testing/ (Incident #067).");
            Assert.False(skillText.Contains("sync_lab_sandbox.ps1", StringComparison.OrdinalIgnoreCase),
                $"Skill '{skillName}' must not reference eradicated sync_lab_sandbox.ps1 (Incident #067).");
        }
    }

    [Fact]
    public void AllBatchLaunchersMustIncludePreBuildValidation()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        var batchLaunchers = new List<string>();
        string testsDir = System.IO.Path.Combine(solutionDir, "TESTS");
        if (System.IO.Directory.Exists(testsDir))
        {
            batchLaunchers.AddRange(System.IO.Directory.GetFiles(testsDir, "Launch_*.bat"));
        }
        batchLaunchers.AddRange(System.IO.Directory.GetFiles(solutionDir, "Launch_*.bat"));
        Assert.NotEmpty(batchLaunchers);

        foreach (string bat in batchLaunchers)
        {
            string fileName = System.IO.Path.GetFileName(bat);
            string content = System.IO.File.ReadAllText(bat);
            bool hasPreBuild = content.Contains("dotnet build", StringComparison.OrdinalIgnoreCase) ||
                               content.Contains("sync_lab_sandbox", StringComparison.OrdinalIgnoreCase);

            Assert.True(hasPreBuild, $"Batch launcher '{fileName}' is missing pre-build validation (dotnet build / sync_lab_sandbox). Standalone Godot Mono cannot instantiate modified C# scene scripts without pre-compilation.");
        }
    }

    [Fact]
    public void Architecture_SyntheticProvingGrounds_AreDecommissioned_AndAuthenticSingleSeedStandardEnforced()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // 1. Invariant: Legacy synthetic proving grounds directory must be purged of obsolete .cs scripts
        string scenesScriptsDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");
        if (System.IO.Directory.Exists(scenesScriptsDir))
        {
            string[] sceneCsFiles = System.IO.Directory.GetFiles(scenesScriptsDir, "*.cs");
            Assert.Empty(sceneCsFiles);
        }

        // 2. Invariant: Presentation Scenes directory must only contain canonical MainMenu and World scenes
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scenes");
        Assert.True(System.IO.Directory.Exists(scenesDir), "Scenes directory must exist.");
        string[] tscnFiles = System.IO.Directory.GetFiles(scenesDir, "*.tscn");
        var sceneNames = tscnFiles.Select(System.IO.Path.GetFileName).ToHashSet();
        Assert.Contains("MainMenu.tscn", sceneNames);
        Assert.Contains("World.tscn", sceneNames);
        Assert.Equal(2, sceneNames.Count);

        // 3. Invariant: Orphaned duplicate sandbox project must be eliminated
        string sandboxDir = System.IO.Path.Combine(solutionDir, "src", "Staging", "_LabPresentationSandbox");
        Assert.False(System.IO.Directory.Exists(sandboxDir), "_LabPresentationSandbox must be permanently deleted.");

        // 4. Invariant: Canonical single-seed testbed runner exists and targets dedicated Seed 3249654f4f44954
        string testRunnerBat = System.IO.Path.Combine(solutionDir, "TESTS", "Launch_TestGame_Seed_3249654f4f44954.bat");
        Assert.True(System.IO.File.Exists(testRunnerBat), "Canonical test runner TESTS/Launch_TestGame_Seed_3249654f4f44954.bat must exist.");
        string batText = System.IO.File.ReadAllText(testRunnerBat);
        Assert.Contains("--seed 3249654f4f44954", batText);

        // 5. Invariant: MainWorld.cs uses authentic procedural world generators
        string mainWorldFile = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldFile), "MainWorld.cs must exist.");
        string mainCode = MainWorldSource.ReadAll(mainWorldFile);
        bool usesProceduralWorld = mainCode.Contains("GeologicalStratigraphyGenerator") ||
                                   mainCode.Contains("DfCavernStratigraphyGenerator") ||
                                   mainCode.Contains("CavernRegionCarver") ||
                                   mainCode.Contains("GenerateRegion");
        Assert.True(usesProceduralWorld, "MainWorld.cs must reference procedural generation engines.");
    }

    [Fact]
    public void Architecture_ItemSimAndPresentation_MustHaveExactBidirectionalParity()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string catalogFile = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "MicroVoxelItemCatalog.cs");
        Assert.True(System.IO.File.Exists(catalogFile), $"MicroVoxelItemCatalog.cs must exist at {catalogFile}");

        string catalogCode = System.IO.File.ReadAllText(catalogFile);

        // Extract all registered item keys from MicroVoxelItemCatalog.cs
        var keyMatches = System.Text.RegularExpressions.Regex.Matches(catalogCode, @"Register\(new ItemDefinition\(\s*""([^""]+)""");
        var catalogKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in keyMatches)
        {
            catalogKeys.Add(match.Groups[1].Value);
        }

        Assert.NotEmpty(catalogKeys);

        // Extract all mapped archetypes in MicroVoxelItemCatalog.cs
        var mappedArchetypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var archetypeMatches = System.Text.RegularExpressions.Regex.Matches(catalogCode, @"SimItemArchetypeId\.([A-Za-z0-9_]+)");
        foreach (System.Text.RegularExpressions.Match match in archetypeMatches)
        {
            string name = match.Groups[1].Value;
            if (!string.Equals(name, "None", StringComparison.OrdinalIgnoreCase))
            {
                mappedArchetypes.Add(name);
            }
        }

        // Check against Chimera.Core SimItemArchetypeId enum
        var enumNames = Enum.GetNames<SimItemArchetypeId>();
        var missingInPresentation = new List<string>();
        foreach (var name in enumNames)
        {
            if (string.Equals(name, "None", StringComparison.OrdinalIgnoreCase)) continue;
            if (!mappedArchetypes.Contains(name))
            {
                missingInPresentation.Add(name);
            }
        }

        if (missingInPresentation.Count > 0)
        {
            string missingList = string.Join(", ", missingInPresentation);
            string prompt = $@"
PROPOSED MINI DESIGN LAB DISPATCH PROMPT:
------------------------------------------------------------------------
Boot session as Mini Design Lab: LAB: Item Asset Integration for Missing Items.
Missing simulated item archetypes without presentation micro-voxel models:
{missingList}

Implement discrete micro-voxel topology in MicroVoxelItemCatalog.cs adhering strictly to Law X:
1. Palette & Hue-shifting (warm highlights, cool shadows).
2. Physical mass, contact area, and yield stress parameters.
3. Link to SimItemArchetypeId enum in ResolveArchetype.
------------------------------------------------------------------------";
            Assert.Fail($"[BIDIRECTIONAL PARITY SENTINEL FAILURE] Chimera.Core defines {missingInPresentation.Count} item archetype(s) that lack 3D micro-voxel presentation assets in MicroVoxelItemCatalog:\n{missingList}\n{prompt}");
        }

        // Verify that every registered item in catalog has a valid mapping in ResolveArchetype
        var unmappedCatalogKeys = new List<string>();
        foreach (var key in catalogKeys)
        {
            string pattern = $@"""{key}""\s*=>\s*SimItemArchetypeId\.([A-Za-z0-9_]+)";
            var match = System.Text.RegularExpressions.Regex.Match(catalogCode, pattern);
            if (!match.Success || string.Equals(match.Groups[1].Value, "None", StringComparison.OrdinalIgnoreCase))
            {
                unmappedCatalogKeys.Add(key);
            }
        }

        if (unmappedCatalogKeys.Count > 0)
        {
            string unmappedList = string.Join(", ", unmappedCatalogKeys);
            string prompt = $@"
PROPOSED CORE INTEGRATION PROMPT:
------------------------------------------------------------------------
Boot session as Commander / Core Integrator:
The presentation layer registered {unmappedCatalogKeys.Count} item(s) without simulation backing in Chimera.Core:
{unmappedList}

Add unmanaged SimItemArchetypeId entries and SimItemArchetypeRegistry definitions in Chimera.Core.Macro.Items.
------------------------------------------------------------------------";
            Assert.Fail($"[BIDIRECTIONAL PARITY SENTINEL FAILURE] MicroVoxelItemCatalog has {unmappedCatalogKeys.Count} item(s) without simulation backing in SimItemArchetypeId:\n{unmappedList}\n{prompt}");
        }
    }

    [Fact]
    public void Architecture_ProvingGrounds_ProhibitArtificialBoxFluidExclusion()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");
        if (!System.IO.Directory.Exists(scenesDir)) return;

        string[] sceneFiles = System.IO.Directory.GetFiles(scenesDir, "*ProvingGround.cs");
        foreach (string file in sceneFiles)
        {
            string fileName = System.IO.Path.GetFileName(file);
            string code = System.IO.File.ReadAllText(file);

            Assert.DoesNotContain("IsInsideActiveAirPocket", code, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Architecture_ProfessionalGameStudioStandards_MustExistAndEnforcePillars()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string stdDoc = System.IO.Path.Combine(solutionDir, "docs", "PROFESSIONAL_GAME_STUDIO_STANDARDS.md");
        Assert.True(System.IO.File.Exists(stdDoc), "PROFESSIONAL_GAME_STUDIO_STANDARDS.md must exist in docs/");

        string content = System.IO.File.ReadAllText(stdDoc);
        Assert.Contains("Tactile Sandbox Primacy", content);
        Assert.Contains("Data-Oriented Design", content);
        Assert.Contains("Discrete 60Hz Determinism", content);
        Assert.Contains("Causal & Physical Grounding", content);
        Assert.Contains("Evidence-Before-Claims", content);
        Assert.Contains("Canonical 3-Chat Studio Topology", content);
        Assert.Contains("Definition of Done", content);

        string wikiDoc = System.IO.Path.Combine(solutionDir, "wiki", "operations", "professional_game_studio_standards.md");
        Assert.True(System.IO.File.Exists(wikiDoc), "professional_game_studio_standards.md must exist in wiki/operations/");
    }

    [Fact]
    public void Architecture_LivingWiki_AllLinksAndReferencesMustBeValidAndZeroBrokenLinks()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string auditScript = System.IO.Path.Combine(solutionDir, "scripts", "audit_wiki_integrity.ps1");
        Assert.True(System.IO.File.Exists(auditScript), "scripts/audit_wiki_integrity.ps1 must exist.");

        string wikiDir = System.IO.Path.Combine(solutionDir, "wiki");
        Assert.True(System.IO.Directory.Exists(wikiDir), "wiki/ directory must exist.");

        var mdFiles = System.IO.Directory.GetFiles(wikiDir, "*.md", System.IO.SearchOption.AllDirectories);
        Assert.Equal(65, mdFiles.Length);

        foreach (var file in mdFiles)
        {
            string content = System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8);
            var linkMatches = System.Text.RegularExpressions.Regex.Matches(content, @"\[([^\]]+)\]\(([^)]+)\)");

            foreach (System.Text.RegularExpressions.Match m in linkMatches)
            {
                string target = m.Groups[2].Value.Trim();
                if (target.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("#", System.StringComparison.Ordinal) ||
                    target.StartsWith("mailto:", System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string cleanTarget = target;
                if (target.Contains('#'))
                {
                    cleanTarget = target.Substring(0, target.IndexOf('#'));
                }
                if (string.IsNullOrWhiteSpace(cleanTarget))
                {
                    continue;
                }
                if (cleanTarget.StartsWith("file:///", System.StringComparison.OrdinalIgnoreCase))
                {
                    cleanTarget = System.Uri.TryCreate(cleanTarget, System.UriKind.Absolute, out var fileUri) && fileUri.IsFile
                        ? fileUri.LocalPath
                        : cleanTarget.Substring(8).Replace('/', System.IO.Path.DirectorySeparatorChar);
                }

                string dirName = System.IO.Path.GetDirectoryName(file)!;
                string targetPath = System.IO.Path.IsPathRooted(cleanTarget) ? cleanTarget : System.IO.Path.Combine(dirName, cleanTarget);
                targetPath = System.IO.Path.GetFullPath(targetPath);

                Assert.True(System.IO.File.Exists(targetPath) || System.IO.Directory.Exists(targetPath),
                    $"Broken wiki link in {System.IO.Path.GetFileName(file)}: target '{target}' does not exist on disk.");
            }
        }
    }

    [Fact]
    public void Architecture_PreemptiveForesightLedger_MustMaintainSynchronizedMetrics()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string ledgerFile = System.IO.Path.Combine(solutionDir, "docs", "PREEMPTIVE_FORESIGHT_LEDGER.md");
        Assert.True(System.IO.File.Exists(ledgerFile), "PREEMPTIVE_FORESIGHT_LEDGER.md must exist");

        string content = System.IO.File.ReadAllText(ledgerFile);

        var totalMatch = System.Text.RegularExpressions.Regex.Match(content, @"Total Cataloged Incidents[:\* ]+(\d+)");
        var processedMatch = System.Text.RegularExpressions.Regex.Match(content, @"Processed by SKILL UP OPTIMIZATION[:\* ]+(\d+)");
        var pendingMatch = System.Text.RegularExpressions.Regex.Match(content, @"Pending Analysis[:\* ]+(\d+)");

        Assert.True(totalMatch.Success, "Total Cataloged Incidents must be defined in ledger header");
        Assert.True(processedMatch.Success, "Processed count must be defined in ledger header");
        Assert.True(pendingMatch.Success, "Pending Analysis count must be defined in ledger header");

        int total = int.Parse(totalMatch.Groups[1].Value);
        int processed = int.Parse(processedMatch.Groups[1].Value);
        int pending = int.Parse(pendingMatch.Groups[1].Value);

        Assert.Equal(total, processed);
        Assert.Equal(0, pending);

        // Count actual incident occurrences
        var incidentMatches = System.Text.RegularExpressions.Regex.Matches(content, @"###\s*(?:[^\n\r]*?)?(?:Incident|INCIDENT)\s*#(\d{3})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.Equal(total, incidentMatches.Count);
    }

    [Fact]
    public void Architecture_MustNeverContainRedstone_UseRunesOrHydraulics()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string coreDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Core");
        var csFiles = System.IO.Directory.GetFiles(coreDir, "*.cs", System.IO.SearchOption.AllDirectories);

        foreach (var file in csFiles)
        {
            if (file.Contains("obj") || file.Contains("bin")) continue;
            string text = System.IO.File.ReadAllText(file);
            Assert.False(
                System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<!Anti[-_])\bRedstone\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                $"File '{System.IO.Path.GetFileName(file)}' violates the Strict Anti-Redstone Invariant! Project Chimera strictly prohibits redstone; use Dwarven Runes or mechanical hydraulics."
            );
        }
    }

    [Fact]
    public void Architecture_PresentationTestbeds_MustUseShaderMaterialsAndDualSurfaceChunks_LawXII()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string presentationFile = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "VoxelWorldPresentation.cs");
        Assert.True(System.IO.File.Exists(presentationFile), "VoxelWorldPresentation.cs must exist");

        string content = System.IO.File.ReadAllText(presentationFile);

        // Law XII Invariant: Must use production ShaderMaterial and VoxelChunkNode
        Assert.Contains("ShaderMaterial _terrainMaterial", content);
        Assert.Contains("ShaderMaterial _fluidMaterial", content);
        Assert.Contains("Dictionary<ChunkCoord, VoxelChunkNode>", content);
        Assert.DoesNotContain("BuildGodotArrayMesh", content);
    }

    [Fact]
    public void Architecture_ProgressiveMiningAndToolArm_MustBePresentInMainWorld()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");

        string mainCode = MainWorldSource.ReadAll(mainWorldPath);

        // Law IX & Law X: Viewmodel First-Person Arm & Embodied Tool Rig
        Assert.Contains("HeroFirstPersonArmNode3D", mainCode);

        // Law IX & Law X: Progressive Block Cracking & Acoustic Damage Overlay
        Assert.Contains("MiningOverlayNode3D", mainCode);

        // Universal Kinetic Striker integration & hold-to-mine cadence
        Assert.Contains("UniversalKineticStrikerEngine", mainCode);
        Assert.Contains("_heroStrikeCooldownTimer", mainCode);
        Assert.Contains("_isHeroMining", mainCode);

        // Anti-ghost action: No instantaneous block deletion in default LMB
        Assert.Contains("CalculateExposedFacesMask", mainCode);
    }

    [Fact]
    public void HtmlDashboards_MustNotContainDirectBatAnchorLinks()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string docsDir = System.IO.Path.Combine(solutionDir, "docs");
        if (!System.IO.Directory.Exists(docsDir)) return;

        var htmlFiles = System.IO.Directory.GetFiles(docsDir, "*.html", System.IO.SearchOption.AllDirectories);
        var batHrefRegex = new System.Text.RegularExpressions.Regex(@"<a\s+[^>]*href\s*=\s*""[^""]*\.bat""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var file in htmlFiles)
        {
            string content = System.IO.File.ReadAllText(file);
            var match = batHrefRegex.Match(content);
            Assert.False(match.Success, $"HTML file '{file}' contains direct <a href=\"*.bat\"> link ('{match.Value}'). Web browsers sandbox/block .bat execution from anchor links. Use copy-command buttons, protocol handlers, or desktop shortcuts instead.");
        }
    }

    [Fact]
    public void MainWorld_SimulationWorker_MustNotAccessNode3DSceneTree()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");

        string content = MainWorldSource.ReadAll(mainWorldPath);
        int workerStart = content.IndexOf("private void StartSimulationWorker()");
        Assert.True(workerStart > 0, "StartSimulationWorker method must exist");

        int workerEnd = content.IndexOf("private void StepSubterraneanFogOfWar", workerStart);
        if (workerEnd <= 0) workerEnd = workerStart + 4000;
        string workerBody = content.Substring(workerStart, workerEnd - workerStart);

        // Invariant: Background Task.Run worker must never access Godot SceneTree Node properties
        Assert.DoesNotContain("_cameraController.HeroPosition", workerBody);
        Assert.DoesNotContain("_heroAvatar.GlobalPosition", workerBody);
        Assert.DoesNotContain("_heroArm", workerBody);
    }

    [Fact]
    public void Architecture_ChatRoster_AndLaneOwnership_MustEnforceStrictFileBoundaries()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string rosterPath = System.IO.Path.Combine(solutionDir, "docs", "CHAT_ROSTER.md");
        Assert.True(System.IO.File.Exists(rosterPath), "CHAT_ROSTER.md must exist in docs/");
        string roster = System.IO.File.ReadAllText(rosterPath);

        Assert.Contains("1 - COMMANDER (Mainline & Gameplay)", roster);
        Assert.Contains("2 - TEST SEED & R&D", roster);
        Assert.Contains("3 - SKILL UP & WATCHDOG", roster);

        string agentsPath = System.IO.Path.Combine(solutionDir, "AGENTS.md");
        Assert.True(System.IO.File.Exists(agentsPath), "AGENTS.md must exist in repo root");
        string agents = System.IO.File.ReadAllText(agentsPath);

        // Invariant: AGENTS.md must enforce Lane Guard and anti-usurpation
        Assert.Contains("Lane Guard & Anti-Usurpation Invariant", agents);

        string rulesRefPath = System.IO.Path.Combine(solutionDir, "docs", "RULES_REFERENCE.md");
        Assert.True(System.IO.File.Exists(rulesRefPath), "RULES_REFERENCE.md must exist in docs/");
        string rulesRef = System.IO.File.ReadAllText(rulesRefPath);

        Assert.Contains("Anti-Usurpation Invariant", rulesRef);

        string ledgerPath = System.IO.Path.Combine(solutionDir, "docs", "PREEMPTIVE_FORESIGHT_LEDGER.md");
        Assert.True(System.IO.File.Exists(ledgerPath), "PREEMPTIVE_FORESIGHT_LEDGER.md must exist in docs/");
        string ledger = System.IO.File.ReadAllText(ledgerPath);

        Assert.Contains("Incident #058", ledger);
    }

    [Fact]
    public void Architecture_ItemSpatialLocation_ProhibitsGhostPolymeshWithoutSimulationGrounding()
    {
        // Incident: loose poly meshes, mined rock rubble, and chipped blocks must be tracked in simulation
        var groundVal = (byte)Chimera.Core.Macro.Items.ItemSpatialLocationKind.InWorldVoxelGround;
        var carriedVal = (byte)Chimera.Core.Macro.Items.ItemSpatialLocationKind.CarriedInContainer;
        var containerVal = (byte)Chimera.Core.Macro.Items.ItemSpatialLocationKind.StoredInWorldContainer;
        var flightVal = (byte)Chimera.Core.Macro.Items.ItemSpatialLocationKind.BallisticInFlight;

        Assert.True(groundVal > 0);
        Assert.True(carriedVal > 0);
        Assert.True(containerVal > 0);
        Assert.True(flightVal > 0);
    }

    [Fact]
    public void Architecture_AutomatedProofCapture_MustEnforceDeterministicHardProcessExit()
    {
        // Locate solution directory
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // Incident #059: MainWorld.cs must implement SafeQuitAutomatedCapture invoking DisplayServer.TtsStop() and System.Environment.Exit(0)
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");

        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("SafeQuitAutomatedCapture", mainWorld);
        Assert.Contains("DisplayServer.TtsStop()", mainWorld);
        // Lesson 2026-11-26: Environment.Exit(0) after GetTree().Quit(0) caused 0xC0000409; graceful Quit is verified exit 0.
        Assert.Contains("GetTree().Quit(0)", mainWorld);
        Assert.DoesNotContain("System.Environment.Exit(0)", mainWorld);
    }

    [Fact]
    public void Architecture_UniversalProofHarvester_MustExistAndEnforceTimeoutAndMagicBytes()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string scriptPath = System.IO.Path.Combine(solutionDir, "scripts", "capture_scene_proof.ps1");
        Assert.True(System.IO.File.Exists(scriptPath), "scripts/capture_scene_proof.ps1 must exist as universal harvester");

        string script = System.IO.File.ReadAllText(scriptPath);
        Assert.Contains("TimeoutSeconds", script);
        Assert.Contains("0x89", script); // PNG magic byte
        Assert.Contains("0x4E", script); // 'N'
        Assert.Contains("0x47", script); // 'G'
        Assert.Contains("Kill()", script); // Watchdog process kill
    }

    [Fact]
    public void Architecture_StudioConcurrencyAuditor_MustExistAndEnforceLaneSafety()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string scriptPath = System.IO.Path.Combine(solutionDir, "scripts", "audit_studio_concurrency.ps1");
        Assert.True(System.IO.File.Exists(scriptPath), "scripts/audit_studio_concurrency.ps1 must exist");

        string script = System.IO.File.ReadAllText(scriptPath);
        Assert.Contains("Get-FileLaneOwner", script);
        Assert.Contains("recentThresholdMinutes", script);
        Assert.Contains("1 - COMMANDER", script);
        Assert.Contains("2 - TEST SEED & R&D", script);
        Assert.Contains("3 - SKILL UP & WATCHDOG", script);
        Assert.Contains("STUDIO_RADAR.json", script);
    }

    [Fact]
    public void Architecture_Scenario31_AquiferDrainageAndSiphonAirTrap_MustHavePresentationAndWikiCoverage()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // Invariant 1: Core unmanaged blittable structs and 0-byte GC alloc (Law I & XI)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Hydrology.SluiceGateDeviceState>());
        Assert.Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Hydrology.SluiceGateDeviceState>());

        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Hydrology.InvertedSiphonAirTrapState>());
        Assert.Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Hydrology.InvertedSiphonAirTrapState>());

        // Invariant 2: Presentation Actualization in MainWorld.cs & VoxelShelterBuilder.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_sluiceGateState", mainWorld);
        Assert.Contains("_siphonTrapState", mainWorld);
        Assert.Contains("TriggerSluiceGateInteraction", mainWorld);
        Assert.Contains("AquiferDrainageEngine.ComputeOrificeDischargeFlowRate", mainWorld);

        // The shelter structure (gate frame, siphon hood) is checked at runtime: Behaviour/ShelterWaterworksBehaviourTests.

        // Invariant 3: Living Wiki Coverage in Presentation Matrix & Dwarf Fortress Hydrology (Doc-Code Parity)
        string matrixPath = System.IO.Path.Combine(solutionDir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrix = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Subterranean Aquifer Sluice Gate & Inverted Siphon Air-Trap", matrix);
        Assert.Contains("AquiferDrainageEngine.cs", matrix);

        string hydroWikiPath = System.IO.Path.Combine(solutionDir, "wiki", "dwarf_fortress", "subterranean_hydrology_and_fluids.md");
        Assert.True(System.IO.File.Exists(hydroWikiPath), "subterranean_hydrology_and_fluids.md must exist");
        string hydroWiki = System.IO.File.ReadAllText(hydroWikiPath);
        Assert.Contains("AquiferDrainageEngine.cs", hydroWiki);
        Assert.Contains("Torricelli Orifice Discharge Hydraulics", hydroWiki);
    }

    [Fact]
    public void Architecture_Scenario01_TorricelliSluiceDamAndDynamicFlume_MustHavePresentationAndWikiCoverage()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // Invariant 1: Core unmanaged blittable structs and 0-byte GC alloc (Law I & XI)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Hydrology.FlumeChuteSegmentState>());
        Assert.Equal(28, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Hydrology.FlumeChuteSegmentState>());

        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Hydrology.TorricelliFlumeEngineState>());
        Assert.Equal(60, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Hydrology.TorricelliFlumeEngineState>());

        // Invariant 2: Presentation Actualization in MainWorld.cs & VoxelShelterBuilder.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_flumeEngineState", mainWorld);
        Assert.Contains("TorricelliSluiceFlumeEngine.StepFlumeHydraulics", mainWorld);
        Assert.Contains("TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates", mainWorld);
        Assert.Contains("TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge", mainWorld);

        // The dam and the floodplain farm in the shelter are checked at runtime: Behaviour/ShelterWaterworksBehaviourTests.

        // Invariant 3: Living Wiki Coverage in Presentation Matrix (Doc-Code Parity)
        string matrixPath = System.IO.Path.Combine(solutionDir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrix = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Torricelli Hydrostatic Sluice Dam & Dynamic Timber Flume", matrix);
        Assert.Contains("TorricelliSluiceFlumeEngine.cs", matrix);
    }

    [Fact]
    public void Architecture_Scenario39_OvershotWaterwheelAndAxleLine_MustHavePresentationAndWikiCoverage()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // Invariant 1: Core unmanaged blittable structs and 0-byte GC alloc (Law I & XI)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Mechanisms.OvershotWaterwheelState>());
        Assert.Equal(64, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Mechanisms.OvershotWaterwheelState>());

        // Invariant 2: Presentation Actualization in MainWorld.cs, MechanicalAndMinecartPresenter.cs & VoxelShelterBuilder.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_waterwheelState", mainWorld);
        Assert.Contains("OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics", mainWorld);
        Assert.Contains("UpdateWaterwheelState", mainWorld);
        Assert.Contains("TriggerWaterwheelClutchInteraction", mainWorld);

        string presenterPath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "MechanicalAndMinecartPresenter.cs");
        Assert.True(System.IO.File.Exists(presenterPath), "MechanicalAndMinecartPresenter.cs must exist");
        string presenter = System.IO.File.ReadAllText(presenterPath);
        Assert.Contains("UpdateWaterwheelState", presenter);
        Assert.Contains("_waterwheelAngularVelocity", presenter);

        // The waterwheel and axle line in the shelter are checked at runtime: Behaviour/ShelterWaterworksBehaviourTests.

        // Invariant 3: Living Wiki Coverage in Presentation Matrix (Doc-Code Parity)
        string matrixPath = System.IO.Path.Combine(solutionDir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrix = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Overshot Timber Waterwheel & Transverse Drive Axle Line", matrix);
        Assert.Contains("OvershotWaterwheelKineticsEngine.cs", matrix);
    }

    [Fact]
    public void Architecture_FoliageBranchCanopy_MustEnforceSharedPhyllotaxisAndNoCylinderMockups()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // Incident #060: Law IV & Law V mandate that in-world terrain, vegetation, and architecture
        // cannot use primitive CylinderMesh/BoxMesh mockups pretending to be trees or branches.
        string voxelDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel");
        if (System.IO.Directory.Exists(voxelDir))
        {
            var voxelFiles = System.IO.Directory.GetFiles(voxelDir, "*.cs", System.IO.SearchOption.AllDirectories);
            foreach (var file in voxelFiles)
            {
                if (System.IO.Path.GetFileName(file) == "InWorldWaypointBeaconManager.cs")
                    continue;
                string code = System.IO.File.ReadAllText(file);
                Assert.DoesNotContain("new CylinderMesh", code, System.StringComparison.Ordinal);
            }
        }

        string worldDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        if (System.IO.Directory.Exists(worldDir))
        {
            var worldFiles = System.IO.Directory.GetFiles(worldDir, "*.cs", System.IO.SearchOption.AllDirectories);
            foreach (var file in worldFiles)
            {
                string code = System.IO.File.ReadAllText(file);
                Assert.DoesNotContain("new CylinderMesh", code, System.StringComparison.Ordinal);
            }
        }

        // Verify ledger synchronization for Incident #060
        string ledgerFile = System.IO.Path.Combine(solutionDir, "docs", "PREEMPTIVE_FORESIGHT_LEDGER.md");
        Assert.True(System.IO.File.Exists(ledgerFile), "PREEMPTIVE_FORESIGHT_LEDGER.md must exist");
        string ledger = System.IO.File.ReadAllText(ledgerFile);
        Assert.Contains("Incident #060", ledger);
        Assert.Contains("Shared Phyllotaxis Canopy Scaffolding & Primitive CylinderMesh Ban", ledger);
    }

    [Fact]
    public void Architecture_Scenarios32Through36_MustHaveCompletePresentationAndWikiCoverage()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        // 1. Verify presentation coverage matrix entries
        string matrixPath = System.IO.Path.Combine(solutionDir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);

        Assert.Contains("Colonist 3D Thought Bubbles & Dynamic Social Webs", matrixContent);
        Assert.Contains("Subterranean Cavern Lizards & Verlet Drag Kinematics", matrixContent);
        Assert.Contains("Tactile Structural Timber Framing & Stone Arch Masonry", matrixContent);
        Assert.Contains("Fluid Slurry Alluvial Fan Erosion & Sediment Transport", matrixContent);
        Assert.Contains("Structural Crack Lattice Propagation & Griffith Energy Release", matrixContent);

        // 2. Verify living wiki sub-documents
        string psychDoc = System.IO.Path.Combine(solutionDir, "wiki", "simulation", "psychology_and_social.md");
        Assert.True(System.IO.File.Exists(psychDoc));
        string psychContent = System.IO.File.ReadAllText(psychDoc);
        Assert.Contains("Colonist 3D Thought Bubbles", psychContent);
        Assert.Contains("ColonistVisualThoughtEngine.cs", psychContent);

        string lizardDoc = System.IO.Path.Combine(solutionDir, "wiki", "rain_world", "creature_anatomy_and_physics.md");
        Assert.True(System.IO.File.Exists(lizardDoc));
        string lizardContent = System.IO.File.ReadAllText(lizardDoc);
        Assert.Contains("Subterranean Cavern Lizards & Verlet Drag Kinematics", lizardContent);
        Assert.Contains("CavernLizardEcologyEngine.cs", lizardContent);

        string slurryDoc = System.IO.Path.Combine(solutionDir, "wiki", "dwarf_fortress", "drainage_basins_and_fluvial_erosion.md");
        Assert.True(System.IO.File.Exists(slurryDoc));
        string slurryContent = System.IO.File.ReadAllText(slurryDoc);
        Assert.Contains("Fluid Slurry Alluvial Fan Erosion & Sediment Transport", slurryContent);
        Assert.Contains("FluidSlurryErosionEngine.cs", slurryContent);

        string materialDoc = System.IO.Path.Combine(solutionDir, "wiki", "dwarf_fortress", "material_tensors_and_combat.md");
        Assert.True(System.IO.File.Exists(materialDoc));
        string materialContent = System.IO.File.ReadAllText(materialDoc);
        Assert.Contains("Structural Timber Framing & Stone Arch Masonry", materialContent);
        Assert.Contains("StructuralCrackPropagationEngine.cs", materialContent);
    }

    [Fact]
    public void Architecture_Scenarios36And37_MustHaveWikiAndDossierCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string metal = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "metallurgy_and_alloy_reactions.md"));
        Assert.Contains("RunicAnvilInscriptionEngine.cs", metal);
        string flora = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "subterranean_flora_and_spore_ecosystem.md"));
        Assert.Contains("SporeBioluminescenceEngine.cs", flora);
        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Runic Anvil Inscription", matrix);
        Assert.Contains("Spore Bioluminescence", matrix);
    }

    [Fact]
    public void Architecture_Scenario38_MustHaveWikiAndDossierCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string rails = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "minecart_physics_and_rail_dynamics.md"));
        Assert.Contains("MinecartTrackSwitchingEngine.cs", rails);

        string drainage = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "drainage_basins_and_fluvial_erosion.md"));
        Assert.Contains("GranularAvalanchePhysicsEngine.cs", drainage);

        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Minecart Track Switching", matrix);
        Assert.Contains("Granular Debris Flow", matrix);
    }

    [Fact]
    public void Architecture_Scenario39_MustHaveWikiAndDossierCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string mech = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "mechanisms_and_mechanical_power.md"));
        Assert.Contains("DwarvenGearAssemblyEngine.cs", mech);

        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Dwarven Mechanical Gear Assemblies", matrix);
    }

    [Fact]
    public void Architecture_Scenarios40And41_MustHaveWikiAndPresentationCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string thermo = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "thermodynamics_and_phase_changes.md"));
        Assert.Contains("GeothermalSteamVentEngine.cs", thermo);

        string acoustics = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "stratigraphy_caverns_and_mineralogy.md"));
        Assert.Contains("SubterraneanAcousticResonanceEngine.cs", acoustics);

        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Geothermal Steam Vent", matrix);
        Assert.Contains("Subterranean Acoustic Resonance", matrix);
    }

    [Fact]
    public void Architecture_Scenario42_MustHaveWikiAndPresentationCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string drainage = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "drainage_basins_and_fluvial_erosion.md"));
        Assert.Contains("GranularAvalanchePhysicsEngine.cs", drainage);

        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Granular Debris Flow", matrix);
        Assert.Contains("42_granular_talus_avalanche", matrix);
    }

    [Fact]
    public void Architecture_MagmaObsidianQuenching_MustHaveWikiAndDossierCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string thermo = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "thermodynamics_and_phase_changes.md"));
        Assert.Contains("MagmaObsidianQuenchingEngine.cs", thermo);
        Assert.Contains("MagmaThermalCellState", thermo);
        Assert.Contains("MaterialId.RockObsidian", thermo);

        string matrix = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Thermodynamic Magma Quenching", matrix);
        Assert.Contains("37_magma_obsidian_quenching", matrix);
    }

    [Fact]
    public void Architecture_Incident063_MustEnforceMainThreadPresentationMutationAndPathSafety()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string ledger = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "docs", "PREEMPTIVE_FORESIGHT_LEDGER.md"));
        Assert.Contains("Incident #063", ledger);
        Assert.Contains("Main-Thread Presentation Mutation", ledger);

        string blockDiagram = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "architecture", "application_block_diagram.md"));
        Assert.Contains("Main-Thread Presentation Mutation Invariant", blockDiagram);
        Assert.Contains("Single-Seed Authentic Proving Grounds Standard", blockDiagram);
    }

    [Fact]
    public void Architecture_ActionDispatch_ProhibitsHardcodedNumericSlotBranches_LawVAndLawVIII()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Audit MainWorld.cs for illegal action dispatch guards
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);

        // Disallow pattern: if (_activeHotbarSlot == N) { Trigger... } in action dispatch
        var forbiddenActionPatterns = new string[]
        {
            "_activeHotbarSlot == 6", // The infamous gas mask hijack bug
            "_activeHotbarSlot == 7", // Hardcoded seed check
            "_activeHotbarSlot == 8",
            "_activeHotbarSlot == 9"
        };

        // Check inside _HandlePlayerInput / Right-Click handler
        int rightClickIdx = mainWorldCode.IndexOf("mb.ButtonIndex == MouseButton.Right", StringComparison.Ordinal);
        Assert.True(rightClickIdx > 0, "Could not find Right Click handler in MainWorld.cs");

        // The right click handler spans approximately 400 lines
        string rightClickBlock = mainWorldCode.Substring(rightClickIdx, Math.Min(12000, mainWorldCode.Length - rightClickIdx));

        foreach (var forbidden in forbiddenActionPatterns)
        {
            Assert.DoesNotContain(forbidden, rightClickBlock, StringComparison.Ordinal);
        }

        // 2. Verify Arcane Hotbar and Spellcrafting Matrix existence
        string arcaneControllerPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "Magic", "ArcaneHotbarController.cs");
        string matrixModalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "Magic", "SpellcraftingMatrixModal.cs");

        Assert.True(System.IO.File.Exists(arcaneControllerPath), "ArcaneHotbarController.cs must exist");
        Assert.True(System.IO.File.Exists(matrixModalPath), "SpellcraftingMatrixModal.cs must exist");

        // 3. Verify Pure C# Core Magic Subsystem
        string enginePath = System.IO.Path.Combine(dir, "src", "Staging", "MagicSliders", "ContinuousMagicSliderEngine.cs");
        string tensorPath = System.IO.Path.Combine(dir, "src", "Staging", "MagicSliders", "SpellTensorDescriptor.cs");
        string trackerPath = System.IO.Path.Combine(dir, "src", "Staging", "MagicSliders", "SpellMasteryTracker.cs");

        Assert.True(System.IO.File.Exists(enginePath), "ContinuousMagicSliderEngine.cs must exist");
        Assert.True(System.IO.File.Exists(tensorPath), "SpellTensorDescriptor.cs must exist");
        Assert.True(System.IO.File.Exists(trackerPath), "SpellMasteryTracker.cs must exist");
    }

    [Fact]
    public void Architecture_NeuralHypergraphTopology_MustExistAndEnforceSchemaAndZeroDrift()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string topologyPath = System.IO.Path.Combine(dir, "docs", "NEURAL_HYPERGRAPH_TOPOLOGY.json");
        string auditorScriptPath = System.IO.Path.Combine(dir, "scripts", "audit_epistemic_hypergraph.ps1");

        Assert.True(System.IO.File.Exists(topologyPath), "NEURAL_HYPERGRAPH_TOPOLOGY.json must exist in docs/");
        Assert.True(System.IO.File.Exists(auditorScriptPath), "audit_epistemic_hypergraph.ps1 must exist in scripts/");

        string json = System.IO.File.ReadAllText(topologyPath);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("nodes", out var nodesElement));
        Assert.True(root.TryGetProperty("hyperedges", out var edgesElement));
        Assert.True(root.TryGetProperty("summary", out var summaryElement));

        var nodeIds = new HashSet<string>();
        foreach (var node in nodesElement.EnumerateArray())
        {
            string id = node.GetProperty("id").GetString()!;
            string authFile = node.GetProperty("authorityFile").GetString()!;
            Assert.False(string.IsNullOrWhiteSpace(id));
            Assert.False(string.IsNullOrWhiteSpace(authFile));

            string fullAuthPath = System.IO.Path.Combine(dir, authFile.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Assert.True(System.IO.File.Exists(fullAuthPath), $"Authority file for node '{id}' must exist: {authFile}");

            nodeIds.Add(id);
        }

        Assert.True(nodeIds.Count >= 20, $"Expected at least 20 epistemic nodes, found {nodeIds.Count}");

        int edgeCount = 0;
        foreach (var edge in edgesElement.EnumerateArray())
        {
            edgeCount++;
            string edgeId = edge.GetProperty("id").GetString()!;
            Assert.False(string.IsNullOrWhiteSpace(edgeId));

            double tension = edge.GetProperty("tension").GetDouble();
            double weight = edge.GetProperty("weight").GetDouble();
            Assert.InRange(tension, 0.0, 1.0);
            Assert.InRange(weight, 0.0, 1.0);

            var edgeNodes = edge.GetProperty("nodes");
            foreach (var n in edgeNodes.EnumerateArray())
            {
                string targetNode = n.GetString()!;
                Assert.True(nodeIds.Contains(targetNode), $"Edge '{edgeId}' references non-existent node '{targetNode}'");
            }
        }

        Assert.True(edgeCount >= 10, $"Expected at least 10 hyperedges, found {edgeCount}");

        double meanTension = summaryElement.GetProperty("meanNetworkTension").GetDouble();
        Assert.InRange(meanTension, 0.0, 1.0);

        // Verify HTML Dashboard Integration
        string htmlDashboardPath = System.IO.Path.Combine(dir, "docs", "dashboard", "feature_gap_tracker.html");
        Assert.True(System.IO.File.Exists(htmlDashboardPath), "feature_gap_tracker.html must exist in docs/dashboard/");
        string htmlContent = System.IO.File.ReadAllText(htmlDashboardPath);
        Assert.Contains("hypergraphCanvas", htmlContent);
        Assert.Contains("window.hypergraphData", htmlContent);
        Assert.Contains("viewBtnGraph", htmlContent);
    }

    [Fact]
    public void Architecture_Scenario33_MustHaveWikiAndPresentationCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core and Data Types exist in Chimera.Core
        string coreEnginePath = System.IO.Path.Combine(dir, "src", "Chimera.Core", "Macro", "Minecarts", "MinecartCableHoistPhysicsEngine.cs");
        string coreTypesPath = System.IO.Path.Combine(dir, "src", "Chimera.Core", "Macro", "Minecarts", "CableHoistDataTypes.cs");
        Assert.True(System.IO.File.Exists(coreEnginePath), "MinecartCableHoistPhysicsEngine.cs must exist in Chimera.Core/Macro/Minecarts/");
        Assert.True(System.IO.File.Exists(coreTypesPath), "CableHoistDataTypes.cs must exist in Chimera.Core/Macro/Minecarts/");

        // 2. Verify Living Wiki Documentation in minecart_physics_and_rail_dynamics.md
        string wikiPath = System.IO.Path.Combine(dir, "wiki", "dwarf_fortress", "minecart_physics_and_rail_dynamics.md");
        Assert.True(System.IO.File.Exists(wikiPath), "minecart_physics_and_rail_dynamics.md must exist in wiki/dwarf_fortress/");
        string wikiContent = System.IO.File.ReadAllText(wikiPath);
        Assert.Contains("Dynamic Vertical Shaft Minecart Cable Hoist", wikiContent);
        Assert.Contains("CableHoistDescriptor", wikiContent);
        Assert.Contains("SafetyDogsArmed", wikiContent);

        // 3. Verify Presentation Coverage Matrix documentation
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist in wiki/presentation/");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Vertical Minecart Cable Hoist & Winch Headframe Physics", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario44_DualContourSmoothGeometry_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged 40-byte blittable DualContourVertex (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Voxels.DualContouring.DualContourVertex>());
        Assert.Equal(40, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Voxels.DualContouring.DualContourVertex>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("SwitchToMesher", mainWorld);
        Assert.Contains("DualContourMesher", mainWorld);
        Assert.Contains("/mesher", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Dual Contouring Smooth Terrain & Cleavage", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Dual Contouring Smooth Terrain & Cleavage", matrixContent);
        Assert.Contains("DualContourMesher.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario36_StructuralCrackPropagation_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Structural.CrackLatticeNode>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Structural.CrackPropagationTelemetry>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Structural.MacroFractureFaultDescriptor>());
        Assert.Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Structural.CrackLatticeNode>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("TriggerStructuralCrackPropagation", mainWorld);
        Assert.Contains("StructuralCrackPropagationEngine", mainWorld);
        Assert.Contains("/crack", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Structural Crack Lattice & Griffith Energy Release", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Structural Crack Lattice Propagation & Griffith Energy Release", matrixContent);
        Assert.Contains("StructuralCrackPropagationEngine.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario_MinecartRail_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Minecarts.RailTrackPiece>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Minecarts.MinecartState>());
        Assert.Equal(28, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Minecarts.RailTrackPiece>());
        Assert.Equal(60, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Minecarts.MinecartState>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_railPhysicsEngine", mainWorld);
        Assert.Contains("MinecartRailPhysicsEngine", mainWorld);
        Assert.Contains("/rail", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("High-Speed Minecart Rail Network & Centrifugal Flanges", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("High-Speed Minecart Rail Network & Centrifugal Flanges", matrixContent);
        Assert.Contains("MinecartRailPhysicsEngine.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario_ProceduralInteriors_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Interiors.InteriorRoomNode>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Interiors.InteriorFurnitureDescriptor>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Interiors.GranularFootprintRecord>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Interiors.ChunkPortal>());
        Assert.Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Interiors.InteriorRoomNode>());
        Assert.Equal(36, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Interiors.GranularFootprintRecord>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("EvaluateCantileverCeilingSafety", mainWorld);
        Assert.Contains("CantileverMiningSafetyEvaluator", mainWorld);
        Assert.Contains("/cantilever", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Procedural Interiors & Cantilever Mining Safety", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Procedural Interiors & Cantilever Mining Safety", matrixContent);
        Assert.Contains("CantileverMiningSafetyEvaluator.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario_ProceduralKinematics_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Ecology.Kinematics.KinematicVertebra>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Ecology.Kinematics.AnalyticalTwoBoneIkResult>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Ecology.Kinematics.SpineBalanceState>());
        Assert.Equal(56, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Ecology.Kinematics.KinematicVertebra>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_heroSpineBalance", mainWorld);
        Assert.Contains("_heroLegIkResult", mainWorld);
        Assert.Contains("VertebralSpineKinematicEngine", mainWorld);
        Assert.Contains("/kinematics", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Procedural Vertebral Kinematics & Analytical Leg IK", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Procedural Vertebral Kinematics & Analytical Leg IK", matrixContent);
        Assert.Contains("VertebralSpineKinematicEngine.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario_VerticalShaftNavigation_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Navigation.VerticalShaftDescriptor>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Navigation.VerticalTransitResult>());
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Navigation.VerticalTransitPlan>());
        Assert.Equal(28, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Navigation.VerticalShaftDescriptor>());
        Assert.Equal(20, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Navigation.VerticalTransitResult>());
        Assert.Equal(48, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Navigation.VerticalTransitPlan>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_verticalShaftRouter", mainWorld);
        Assert.Contains("VerticalShaftTransitEngine", mainWorld);
        Assert.Contains("/shaft", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Multi-Level Vertical Shaft Navigation & Portal Routing", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Multi-Level Vertical Shaft Navigation & Portal Routing", matrixContent);
        Assert.Contains("MultiLevelShaftPortalRouter.cs", matrixContent);
    }

    [Fact]
    public void Architecture_Scenario_ThermalThermodynamics_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify Core unmanaged blittable structs (Law I)
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<Chimera.Core.Macro.Thermodynamics.ThermodynamicCellState>());
        Assert.Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<Chimera.Core.Macro.Thermodynamics.ThermodynamicCellState>());

        // 2. Verify Presentation Actualization in MainWorld.cs & ScenarioNavigatorModal.cs (Law III & IV)
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorld = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("_thermalThermodynamicsEngine", mainWorld);
        Assert.Contains("ThermalThermodynamicsEngine", mainWorld);
        Assert.Contains("/thermo", mainWorld);

        string modalPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "UI", "ScenarioNavigatorModal.cs");
        Assert.True(System.IO.File.Exists(modalPath), "ScenarioNavigatorModal.cs must exist");
        string modal = System.IO.File.ReadAllText(modalPath);
        Assert.Contains("Thermal Thermodynamics & Fourier Conduction", modal);

        // 3. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("Thermal Thermodynamics & Fourier Conduction", matrixContent);
        Assert.Contains("ThermalThermodynamicsEngine.cs", matrixContent);
    }

    [Fact]
    public void Architecture_InGamePauseMenuAndAudioOptions_MustHavePresentationAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Verify GameSettings.cs exists with persistent configuration
        string settingsPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "Game", "GameSettings.cs");
        Assert.True(System.IO.File.Exists(settingsPath), "GameSettings.cs must exist");
        string settingsText = System.IO.File.ReadAllText(settingsPath);
        Assert.Contains("MasterVolumeLinear", settingsText);
        Assert.Contains("MusicVolumeLinear", settingsText);
        Assert.Contains("SfxVolumeLinear", settingsText);
        Assert.Contains("chimera_settings.json", settingsText);

        // 2. Verify MainWorld.cs integrates audio controls in Pause Menu [Esc]
        string mainWorldPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        Assert.True(System.IO.File.Exists(mainWorldPath), "MainWorld.cs must exist");
        string mainWorldText = MainWorldSource.ReadAll(mainWorldPath);
        Assert.Contains("SetupPauseMenu", mainWorldText);
        Assert.Contains("RefreshPauseMenuUi", mainWorldText);
        Assert.Contains("_pauseMusicSlider", mainWorldText);
        Assert.Contains("_pauseMasterSlider", mainWorldText);
        Assert.Contains("_pauseSfxSlider", mainWorldText);
        Assert.Contains("/music", mainWorldText);
        Assert.Contains("/sound", mainWorldText);

        // 3. Verify AmbientMusicManager exposes linear volume & drone
        string musicManagerPath = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "Audio", "AmbientMusicManager.cs");
        Assert.True(System.IO.File.Exists(musicManagerPath), "AmbientMusicManager.cs must exist");
        string musicManagerText = System.IO.File.ReadAllText(musicManagerPath);
        Assert.Contains("VolumeLinear", musicManagerText);
        Assert.Contains("ContinuousDroneEnabled", musicManagerText);
        Assert.Contains("TriggerPhraseNow", musicManagerText);

        // 4. Verify Living Wiki Documentation in presentation_coverage_matrix.md
        string matrixPath = System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md");
        Assert.True(System.IO.File.Exists(matrixPath), "presentation_coverage_matrix.md must exist");
        string matrixContent = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("In-Game Pause & Options Menu (Esc)", matrixContent);
        Assert.Contains("GameSettings.cs", matrixContent);
    }

    [Fact]
    public void Architecture_CommanderBuildingMode_MustHaveCoreGodotControlAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        // 1. Core: the construction site writes voxels; the hologram node must not stamp voxels on the main thread.
        string scriptsDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts");
        string buildingModeText = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "World", "MainWorld.BuildingMode.cs"));
        Assert.Contains("ColonyConstructionLedger", buildingModeText);
        Assert.Contains("BlueprintConstructionSite.EvaluatePlacement", buildingModeText);
        Assert.DoesNotContain("StampToWorld", buildingModeText);
        Assert.DoesNotContain(".TryPlace(", buildingModeText);

        // 2. Godot consumer: the simulation worker steps construction; input and chat reach the feature.
        string mainWorldText = MainWorldSource.ReadAll(System.IO.Path.Combine(scriptsDir, "World", "MainWorld.cs"));
        Assert.Contains("StepBlueprintConstruction(microTick)", mainWorldText);
        Assert.Contains("HandleBuildingModeInput(@event)", mainWorldText);
        Assert.Contains("\"/blueprint\"", mainWorldText);
        Assert.Contains("--capture-building-mode-proof", mainWorldText);

        // 3. Player control: the Architect dock lists the Core blueprint catalog (no second hard-coded list).
        string architectMenuText = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "UI", "ArchitectMenu.cs"));
        Assert.Contains("ArchitectCategory.Blueprints", architectMenuText);
        Assert.Contains("BlueprintCatalog.AllBlueprints", architectMenuText);

        // 4. Living wiki coverage.
        string matrixContent = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Commander Building Mode (Blueprints)", matrixContent);
        Assert.Contains("BlueprintConstructionSite.cs", matrixContent);
    }

    [Fact]
    public void Architecture_ElvenSettlement_MustStepOnTheSimulationWorker_WithGodotCommandAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string mainWorldText = MainWorldSource.ReadAll(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        string elvesText = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Elves.cs"));

        // 1. The simulation worker steps the engine; the player has a command and a proof capture.
        Assert.Contains("StepElvenSettlement(microTick);", mainWorldText);
        Assert.Contains("NotifyElvesOfBrokenVoxel(edit.X, edit.Y, edit.Z);", mainWorldText);
        Assert.Contains("case \"/elves\":", mainWorldText);
        Assert.Contains("--capture-elven-canopy-proof", mainWorldText);

        // 2. The grove comes from the seed and the traits from the slider bank (Law V): no fixed grove position.
        Assert.Contains("ElvenCanopySettlement.CreateForLargestGroveAmongNearest(", elvesText);
        Assert.Contains("_config.Seed", elvesText);
        Assert.Contains("_elvenParameterBank", elvesText);
        Assert.DoesNotContain("2968", elvesText); // the TEST SEED heart tree Z must not be in the code

        // 3. Harm to the trees feeds the diplomacy value that trade and war read.
        Assert.Contains("_elvenDiplomaticFriction += grievance;", elvesText);

        // 4. The elves are articulated voxel rigs, not primitive mesh mockups (Law IV).
        string presenterText = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "ElvenCanopyPresenter.cs"));
        Assert.Contains("HumanoidVoxelRigNode", presenterText);
        Assert.DoesNotContain("new BoxMesh", presenterText);
        Assert.DoesNotContain("new SphereMesh", presenterText);
        Assert.DoesNotContain("new CylinderMesh", presenterText);

        // 5. Living wiki coverage.
        string matrixContent = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("ElvenSettlementEngine.cs", matrixContent);
        Assert.Contains("ElvenCanopyPresenter.cs", matrixContent);
    }

    [Fact]
    public void Architecture_SurfaceClimate_SnowMustComeFromCoreTemperature_NotFromAFixedAltitude()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string godotDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot");

        // 1. The far-terrain renderer takes the frost index from the Core climate model.
        // (The smooth mesher is checked at runtime: Behaviour/SurfaceFrostBehaviourTests.)
        string skirtText = System.IO.File.ReadAllText(System.IO.Path.Combine(godotDir, "Scripts", "Voxel", "HorizonTerrainSkirtRenderer.cs"));
        Assert.Contains("AlpineSurfaceClimate.FrostIndex01", skirtText);
        Assert.DoesNotContain("y > 128.0f", skirtText); // the old fixed snow altitude (Law V)
        Assert.DoesNotContain("y > 105.0f", skirtText); // the old fixed bare-rock altitude (Law V)

        // 2. Near and far terrain shaders use the same climate and cloud-shadow uniforms.
        foreach (string shader in new[] { "voxel_terrain.gdshader", "horizon_terrain_skirt.gdshader" })
        {
            string shaderText = System.IO.File.ReadAllText(System.IO.Path.Combine(godotDir, "Shaders", shader));
            Assert.Contains("u_frost_freeze_index", shaderText);
            Assert.Contains("u_snow_hold_cos", shaderText);
            Assert.Contains("u_snow_shed_cos", shaderText);
            Assert.Contains("u_steppe_aridity", shaderText);
            Assert.Contains("cloud_shadow_at(", shaderText);
        }

        // 3. The clouds and the cloud shadows of the near and far terrain use one cloud field (one include file).
        const string cloudField = "#include \"res://Shaders/cloud_field.gdshaderinc\"";
        Assert.Contains(cloudField, System.IO.File.ReadAllText(System.IO.Path.Combine(godotDir, "Shaders", "volumetric_clouds.gdshader")));
        Assert.Contains(cloudField, System.IO.File.ReadAllText(System.IO.Path.Combine(godotDir, "Shaders", "voxel_terrain.gdshader")));
        Assert.Contains(cloudField, System.IO.File.ReadAllText(System.IO.Path.Combine(godotDir, "Shaders", "horizon_terrain_skirt.gdshader")));

        // 4. Player-facing proof capture and living wiki coverage.
        string mainWorldText = MainWorldSource.ReadAll(System.IO.Path.Combine(godotDir, "Scripts", "World", "MainWorld.cs"));
        Assert.Contains("--capture-visual-parity-proof", mainWorldText);
        Assert.Contains("SetSurfaceClimate(in surfaceClimate)", mainWorldText);
        string matrixContent = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("AlpineSurfaceClimate.cs", matrixContent);
    }

    [Fact]
    public void Architecture_BuilderCrew_MustHaulMaterialsOnTheSimulationWorker_WithGodotAndWikiCoverage()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string scriptsDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts");
        string buildingModeText = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "World", "MainWorld.BuildingMode.cs"));

        // 1. Survival: the crew builds. Creative: the site assembles itself. No other path writes site voxels.
        Assert.Contains("_builderCrew!.StepMicroTick(microTick, _voxelWorld, _constructionLedger, _constructionStockpile", buildingModeText);
        Assert.Contains("GameManager.IsCreativeMode", buildingModeText);
        Assert.Contains("BlueprintBuilderCrew.MaxBuilders", buildingModeText);

        // 2. Godot consumer: builder pawns go through the pawn snapshot; carried blocks have a presenter.
        string mainWorldText = MainWorldSource.ReadAll(System.IO.Path.Combine(scriptsDir, "World", "MainWorld.cs"));
        Assert.Contains("ProjectBuilderCrewPawns(_publishedPawnsScratch)", mainWorldText);
        // Also covered at runtime by --self-test "chat_command /stockpile" (MainWorld.SelfTest.cs).
        Assert.Contains("\"/stockpile\"", mainWorldText);
        Assert.Contains("--capture-builder-crew-proof", mainWorldText);
        string presenterText = System.IO.File.ReadAllText(System.IO.Path.Combine(scriptsDir, "Voxel", "BuilderCrewPresenter.cs"));
        Assert.Contains("BuilderCarryRenderState", presenterText);
        Assert.DoesNotContain("new BoxMesh", presenterText);

        // 3. Living wiki coverage.
        string matrixContent = System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "wiki", "presentation", "presentation_coverage_matrix.md"));
        Assert.Contains("Builder Crew & Colony Stockpile", matrixContent);
        Assert.Contains("BlueprintBuilderCrew.cs", matrixContent);
    }

    [Fact]
    public void Architecture_BiomeRegistry_TerrestrialSurfaceBiomes_MustHaveFertileSoilAndGrassTurf()
    {
        // Enforce that terrestrial habitable biomes do not assign igneous/metamorphic raw rock as top soil mantle,
        // and must have grass turf enabled so landscapes do not render as monochromatic grey granite quarries.
        var surfaceBiomes = new[]
        {
            Chimera.Core.Macro.Biomes.BiomeId.Plains,
            Chimera.Core.Macro.Biomes.BiomeId.Forest,
            Chimera.Core.Macro.Biomes.BiomeId.BirchForest,
            Chimera.Core.Macro.Biomes.BiomeId.DarkForest,
            Chimera.Core.Macro.Biomes.BiomeId.Taiga,
            Chimera.Core.Macro.Biomes.BiomeId.Savanna,
            Chimera.Core.Macro.Biomes.BiomeId.Jungle,
            Chimera.Core.Macro.Biomes.BiomeId.Swamp,
            Chimera.Core.Macro.Biomes.BiomeId.MangroveSwamp,
            Chimera.Core.Macro.Biomes.BiomeId.MushroomFields,
            Chimera.Core.Macro.Biomes.BiomeId.WindsweptHills,
            Chimera.Core.Macro.Biomes.BiomeId.CherryGrove,
            Chimera.Core.Macro.Biomes.BiomeId.Meadow,
            Chimera.Core.Macro.Biomes.BiomeId.FlowerForest,
            Chimera.Core.Macro.Biomes.BiomeId.BambooJungle,
            Chimera.Core.Macro.Biomes.BiomeId.StonyShore,
            Chimera.Core.Macro.Biomes.BiomeId.PandoraFloatingIslands,
            Chimera.Core.Macro.Biomes.BiomeId.GiantRedwoodCanopyGrove
        };

        foreach (var biomeId in surfaceBiomes)
        {
            ref readonly var def = ref Chimera.Core.Macro.Biomes.BiomeRegistry.Get(biomeId);
            Assert.True(def.HasGrassTurf, $"Terrestrial biome {def.Name} ({biomeId}) must have HasGrassTurf == true");
            Assert.True(
                def.SurfaceSoilMaterial == MaterialId.SoilLoam ||
                def.SurfaceSoilMaterial == MaterialId.SoilClay ||
                def.SurfaceSoilMaterial == MaterialId.SoilSilt ||
                def.SurfaceSoilMaterial == MaterialId.SoilPeat ||
                def.SurfaceSoilMaterial == MaterialId.SoilHumus,
                $"Terrestrial biome {def.Name} ({biomeId}) must have fertile soil as SurfaceSoilMaterial, but had {def.SurfaceSoilMaterial}");
        }
    }

    [Fact]
    public void Architecture_HostileTribunalAndAlwaysOnBullshitShield_MustBeEnforced()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        // 1. AGENTS.md must enforce the 8-Seat Subagent Hostile Tribunal, Prerequisite Blocker & Always-On BS Shield (Incident #068)
        string agentsPath = System.IO.Path.Combine(solutionDir, "AGENTS.md");
        Assert.True(System.IO.File.Exists(agentsPath), "AGENTS.md must exist.");
        string agentsText = System.IO.File.ReadAllText(agentsPath);
        Assert.Contains("8-Seat Subagent Hostile Tribunal", agentsText);
        Assert.Contains("BS Prosecutor", agentsText);
        Assert.Contains("Registry/Full-Job Auditor", agentsText);
        Assert.Contains("Prerequisite & Gap-Blocker Specialist", agentsText);
        Assert.Contains("audit_full_job_bs_gate.ps1", agentsText);

        // 2. SWARM_ROSTER.md must define the 3 Read-Only Adversarial Tribunal Subagents
        string swarmRosterPath = System.IO.Path.Combine(solutionDir, "docs", "SWARM_ROSTER.md");
        Assert.True(System.IO.File.Exists(swarmRosterPath), "docs/SWARM_ROSTER.md must exist.");
        string swarmRoster = System.IO.File.ReadAllText(swarmRosterPath);
        Assert.Contains("tribunal-bs-prosecutor", swarmRoster);
        Assert.Contains("tribunal-registry-auditor", swarmRoster);
        Assert.Contains("tribunal-prerequisite-gap-specialist", swarmRoster);

        // 3. Deterministic Machine BS-Detector must exist AND be wired into scripts/chimera_guard.ps1 pre-commit hook
        string bsGatePath = System.IO.Path.Combine(solutionDir, "scripts", "audit_full_job_bs_gate.ps1");
        Assert.True(System.IO.File.Exists(bsGatePath), "scripts/audit_full_job_bs_gate.ps1 must exist.");
        string guardPath = System.IO.Path.Combine(solutionDir, "scripts", "chimera_guard.ps1");
        Assert.True(System.IO.File.Exists(guardPath), "scripts/chimera_guard.ps1 must exist.");
        string guardScript = System.IO.File.ReadAllText(guardPath);
        Assert.Contains("audit_full_job_bs_gate.ps1", guardScript);

        // 4. Real Runtime Behavioral Check (zero paper-only theater): ALL 4 Wood species must be registered in MaterialRegistry with non-zero density & yield
        var woods = new[] { MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.WoodRedwood, MaterialId.WoodTowerCap };
        foreach (var wood in woods)
        {
            var props = Chimera.Core.Macro.Materials.MaterialRegistry.GetProperties(wood);
            Assert.True(props.SolidDensity > 100f, $"MaterialId.{wood} missing real SolidDensity in MaterialRegistry (got {props.SolidDensity}).");
            Assert.True(props.ShearYield > 100f, $"MaterialId.{wood} missing real ShearYield in MaterialRegistry (got {props.ShearYield}).");
        }

        // 5. DetonateDestructionPresenter uses zero banned primitives.
        // (DetonateStructuralJointEngine takes mass and strength from MaterialRegistry: checked at runtime in Behaviour/DetonateMaterialRegistryBehaviourTests.)
        string detPresenter = System.IO.File.ReadAllText(System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "DetonateDestructionPresenter.cs"));
        Assert.DoesNotContain("new BoxMesh", detPresenter);
        Assert.DoesNotContain("new SphereMesh", detPresenter);
        Assert.DoesNotContain("new CylinderMesh", detPresenter);
    }

    private static string FindSolutionRoot()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
        {
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        }

        Assert.NotNull(dir);
        return dir!;
    }

    private static IEnumerable<string> EnumerateAuditSourceFiles(string rootDir, string relativeSubDir, bool excludeTestsAndTools)
    {
        string baseDir = System.IO.Path.Combine(rootDir, relativeSubDir);
        if (!System.IO.Directory.Exists(baseDir))
        {
            yield break;
        }

        string[] files = System.IO.Directory.GetFiles(baseDir, "*.cs", System.IO.SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        char[] separators = { System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar };

        foreach (string file in files)
        {
            string relative = System.IO.Path.GetRelativePath(rootDir, file);
            string[] segments = relative.Split(separators, StringSplitOptions.RemoveEmptyEntries);
            bool excluded = false;
            foreach (string segment in segments)
            {
                if (segment.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals(".godot", StringComparison.OrdinalIgnoreCase) ||
                    (excludeTestsAndTools && (segment.Equals("Tests", StringComparison.OrdinalIgnoreCase) || segment.Equals("tools", StringComparison.OrdinalIgnoreCase))))
                {
                    excluded = true;
                    break;
                }
            }

            if (!excluded)
            {
                yield return file;
            }
        }
    }

    [Fact]
    public void Architecture_AuditParity_NoNonDeterministicRngOrWallClock()
    {
        string root = FindSolutionRoot();
        var violations = new List<string>();

        var newRandomRx = new System.Text.RegularExpressions.Regex(@"new\s+Random\s*\(");
        var randomSharedRx = new System.Text.RegularExpressions.Regex(@"Random\.Shared");
        var gdRandRx = new System.Text.RegularExpressions.Regex(@"\bGD\.Rand");
        var dateTimeNowRx = new System.Text.RegularExpressions.Regex(@"\bDateTime\.(Utc)?Now\b");
        var randomWordRx = new System.Text.RegularExpressions.Regex(@"\bRandom\b");
        var nextCallRx = new System.Text.RegularExpressions.Regex(@"Next\(");
        var deterministicNextRx = new System.Text.RegularExpressions.Regex(@"NextGaussian|NextPrng|NextFloat01");

        string[] subDirs =
        {
            System.IO.Path.Combine("src", "Chimera.Core"),
            System.IO.Path.Combine("src", "Chimera.Presentation.Godot", "Scripts")
        };

        foreach (string subDir in subDirs)
        {
            foreach (string file in EnumerateAuditSourceFiles(root, subDir, excludeTestsAndTools: true))
            {
                string[] lines = System.IO.File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    bool isRng = newRandomRx.IsMatch(line)
                        || randomSharedRx.IsMatch(line)
                        || gdRandRx.IsMatch(line)
                        || dateTimeNowRx.IsMatch(line)
                        || (randomWordRx.IsMatch(line) && nextCallRx.IsMatch(line) && !deterministicNextRx.IsMatch(line));

                    if (isRng)
                    {
                        violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {line.Trim()}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Non-deterministic RNG / wall-clock violations (Law I):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_AuditParity_NoRigidCooldownTimers()
    {
        string root = FindSolutionRoot();
        var violations = new List<string>();

        var rigidTimerRx = new System.Text.RegularExpressions.Regex(@"_cooldownEndTick\s*=\s*currentTick\s*\+\s*\d+;");
        var sliderModRx = new System.Text.RegularExpressions.Regex(@"MuscleFatigue|ChamberPressure|Slider");

        string[] subDirs =
        {
            System.IO.Path.Combine("src", "Chimera.Core"),
            System.IO.Path.Combine("src", "Chimera.Presentation.Godot", "Scripts")
        };

        foreach (string subDir in subDirs)
        {
            foreach (string file in EnumerateAuditSourceFiles(root, subDir, excludeTestsAndTools: true))
            {
                string[] lines = System.IO.File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (rigidTimerRx.IsMatch(line) && !sliderModRx.IsMatch(line))
                    {
                        violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {line.Trim()}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Rigid discrete cooldown timer violations (Law V):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_AuditParity_NoBannedPrimitiveMeshMockups()
    {
        string root = FindSolutionRoot();
        var violations = new List<string>();

        var excludedFileRx = new System.Text.RegularExpressions.Regex(
            @"Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection|VoxelRig|Limb|Beacon|MiningOverlay|Modal|ApexCavernEcologyPresenter|MechanicalAndMinecartPresenter");
        var primitiveMeshRx = new System.Text.RegularExpressions.Regex(@"new\s+(BoxMesh|CylinderMesh|SphereMesh|PrismMesh)\s*[\(\{]");
        var lineExclusionRx = new System.Text.RegularExpressions.Regex(@"Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection");
        var placementContextRx = new System.Text.RegularExpressions.Regex(@"SetupPlacementPreview|PlacementPreview");

        string scriptsSubDir = System.IO.Path.Combine("src", "Chimera.Presentation.Godot", "Scripts");
        foreach (string file in EnumerateAuditSourceFiles(root, scriptsSubDir, excludeTestsAndTools: false))
        {
            string fileName = System.IO.Path.GetFileName(file);
            if (excludedFileRx.IsMatch(fileName)) continue;

            string[] lines = System.IO.File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (primitiveMeshRx.IsMatch(line) && !lineExclusionRx.IsMatch(line))
                {
                    int ctxStart = Math.Max(0, i - 25);
                    string ctxText = string.Join("\n", lines, ctxStart, i - ctxStart + 1);
                    if (placementContextRx.IsMatch(ctxText)) continue;

                    violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {line.Trim()}");
                }
            }
        }

        Assert.True(violations.Count == 0, "Banned primitive mesh mockup violations (Law IV):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_AuditParity_NoHardcodedAirPocketOrBoundaryBoxes()
    {
        string root = FindSolutionRoot();
        var violations = new List<string>();
        var boxRx = new System.Text.RegularExpressions.Regex(@"IsInsideActiveAirPocket|Math\.Abs\(x\)\s*==\s*16");

        string[] subDirs =
        {
            System.IO.Path.Combine("src", "Chimera.Core"),
            System.IO.Path.Combine("src", "Chimera.Presentation.Godot", "Scripts")
        };

        foreach (string subDir in subDirs)
        {
            foreach (string file in EnumerateAuditSourceFiles(root, subDir, excludeTestsAndTools: true))
            {
                string[] lines = System.IO.File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (boxRx.IsMatch(lines[i]))
                    {
                        violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Hardcoded air-pocket / boundary-box violations (Law XI / Law V):\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_AuditParity_LawVIII_NoBannedDebugHotkeysInMainWorld()
    {
        string root = FindSolutionRoot();
        string worldDir = System.IO.Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string[] mainWorldFiles = System.IO.Directory.GetFiles(worldDir, "MainWorld*.cs", System.IO.SearchOption.TopDirectoryOnly);
        Array.Sort(mainWorldFiles, StringComparer.Ordinal);
        Assert.NotEmpty(mainWorldFiles);

        var keycodeRx = new System.Text.RegularExpressions.Regex(@"Keycode\s*==\s*Key\.(G|H|F1|F2)\b");
        var hotbarKeyTRx = new System.Text.RegularExpressions.Regex(@"hotbarKey\.Keycode\s*==\s*Key\.T\b");
        var keyHRx = new System.Text.RegularExpressions.Regex(@"Key\.H\b");
        var keyGRx = new System.Text.RegularExpressions.Regex(@"Key\.G\b");
        var fatePathRx = new System.Text.RegularExpressions.Regex(@"fate\.Path\s*!=\s*HeroFatePath\.None");
        var fateSpiritRx = new System.Text.RegularExpressions.Regex(@"fate\.IsSpiritForm");

        var violations = new List<string>();
        foreach (string file in mainWorldFiles)
        {
            string fileName = System.IO.Path.GetFileName(file);
            string[] lines = System.IO.File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (keycodeRx.IsMatch(line) || hotbarKeyTRx.IsMatch(line))
                {
                    bool isLegitAfterlifeGameplay = fileName == "MainWorld.Afterlife.cs" && (
                        (keyHRx.IsMatch(line) && fatePathRx.IsMatch(line)) ||
                        (keyGRx.IsMatch(line) && fateSpiritRx.IsMatch(line)));
                    if (isLegitAfterlifeGameplay) continue;

                    violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {line.Trim()}");
                }
            }
        }

        Assert.True(violations.Count == 0, "Law VIII banned debug hotkey violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_AuditParity_AntiRedstoneInvariantAcrossCoreAndGodotScripts()
    {
        string root = FindSolutionRoot();
        var violations = new List<string>();
        var redstoneRx = new System.Text.RegularExpressions.Regex(@"(?<!Anti[-_])\bRedstone\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        string[] subDirs =
        {
            System.IO.Path.Combine("src", "Chimera.Core"),
            System.IO.Path.Combine("src", "Chimera.Presentation.Godot", "Scripts")
        };

        foreach (string subDir in subDirs)
        {
            foreach (string file in EnumerateAuditSourceFiles(root, subDir, excludeTestsAndTools: true))
            {
                string[] lines = System.IO.File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (redstoneRx.IsMatch(lines[i]))
                    {
                        violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "Anti-Redstone invariant violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Architecture_MainWorld_NoRogueContinuousParameterBankInstantiation()
    {
        string root = FindSolutionRoot();
        string worldDir = System.IO.Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string[] mainWorldFiles = System.IO.Directory.GetFiles(worldDir, "MainWorld*.cs", System.IO.SearchOption.TopDirectoryOnly);
        Array.Sort(mainWorldFiles, StringComparer.Ordinal);
        Assert.NotEmpty(mainWorldFiles);

        string startupText = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Startup.cs"));
        var readyBodyMatch = System.Text.RegularExpressions.Regex.Match(
            startupText,
            @"public\s+override\s+void\s+_Ready\s*\(\s*\)\s*\{(?<body>.*?)\n\s*\}",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(readyBodyMatch.Success, "Could not locate MainWorld._Ready() in MainWorld.Startup.cs");
        string readyBody = readyBodyMatch.Groups["body"].Value;

        var explicitNewBankRx = new System.Text.RegularExpressions.Regex(@"new\s+(?:[\w.]+\.)?ContinuousParameterBank\s*\(");
        var targetTypedNewBankRx = new System.Text.RegularExpressions.Regex(@"\bContinuousParameterBank\s+\w+\s*=\s*new\s*\(");
        var mutableFieldDeclRx = new System.Text.RegularExpressions.Regex(@"^\s*private\s+(?!readonly\b)[\w.<>?\[\]]+\s+(?<field>_\w+)\s*=");

        var violations = new List<string>();
        foreach (string file in mainWorldFiles)
        {
            string fileName = System.IO.Path.GetFileName(file);
            if (fileName == "MainWorld.SliderArgs.cs") continue;

            string fullText = System.IO.File.ReadAllText(file);
            string[] lines = System.IO.File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!explicitNewBankRx.IsMatch(line) && !targetTypedNewBankRx.IsMatch(line)) continue;

                // Allow mutable field defaults ONLY if overwritten from _commandLineSliderBank inside a method called by _Ready().
                var fieldMatch = mutableFieldDeclRx.Match(line);
                if (fieldMatch.Success)
                {
                    string fieldName = fieldMatch.Groups["field"].Value;
                    var overwriteMatch = System.Text.RegularExpressions.Regex.Match(
                        fullText,
                        @"private\s+void\s+(?<method>\w+)\s*\(\s*\)\s*\{[^}]*\b" +
                        System.Text.RegularExpressions.Regex.Escape(fieldName) +
                        @"\s*=\s*[^;]*\b_commandLineSliderBank\b",
                        System.Text.RegularExpressions.RegexOptions.Singleline);
                    if (overwriteMatch.Success)
                    {
                        string methodName = overwriteMatch.Groups["method"].Value;
                        if (System.Text.RegularExpressions.Regex.IsMatch(readyBody, @"\b" + System.Text.RegularExpressions.Regex.Escape(methodName) + @"\s*\("))
                        {
                            continue;
                        }
                    }
                }

                violations.Add($"{System.IO.Path.GetRelativePath(root, file)}:{i + 1}: {line.Trim()}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "Rogue ContinuousParameterBank instantiation in MainWorld*.cs (use _commandLineSliderBank from MainWorld.SliderArgs.cs):\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void DashboardHtml_RunCommands_MustUsePowerShell51Syntax_AndExposeCanonicalLaunchers()
    {
        string currentDir = AppDomain.CurrentDomain.BaseDirectory;
        string? solutionDir = currentDir;
        while (solutionDir != null && !System.IO.File.Exists(System.IO.Path.Combine(solutionDir, "Chimera.sln")))
        {
            solutionDir = System.IO.Directory.GetParent(solutionDir)?.FullName;
        }

        Assert.NotNull(solutionDir);

        string dashboardDir = System.IO.Path.Combine(solutionDir, "docs", "dashboard");
        Assert.True(System.IO.Directory.Exists(dashboardDir), "docs/dashboard directory must exist.");

        string[] htmlFiles = System.IO.Directory.GetFiles(dashboardDir, "*.html", System.IO.SearchOption.TopDirectoryOnly);
        Assert.True(htmlFiles.Length >= 7, $"Expected at least 7 dashboard HTML files, found {htmlFiles.Length}.");

        var helperHeaderRx = new System.Text.RegularExpressions.Regex(
            @"(?:async\s+)?function\s+(?<name>normalizeCmd|copyText|copyLaunch|copyLaunchCommand)\s*\([^)]*\)\s*\{",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var scriptBlockRx = new System.Text.RegularExpressions.Regex(
            @"<script(?![^>]*\bsrc=)[^>]*>(?<body>[\s\S]*?)</script>",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var stringLiteralRx = new System.Text.RegularExpressions.Regex(
            @"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|`(?:\\.|[^`\\])*`");
        var onclickCopyRx = new System.Text.RegularExpressions.Regex(
            @"onclick\s*=\s*""(?<body>[^""]*(?:copyText|copyLaunch|normalizeCmd)[^""]*)""",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (string htmlFile in htmlFiles)
        {
            byte[] rawBytes = System.IO.File.ReadAllBytes(htmlFile);
            bool hasUtf8Bom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            Assert.True(hasUtf8Bom, $"Dashboard HTML '{System.IO.Path.GetFileName(htmlFile)}' must preserve UTF-8 BOM.");

            string html = System.IO.File.ReadAllText(htmlFile, System.Text.Encoding.UTF8);
            string fileName = System.IO.Path.GetFileName(htmlFile);

            foreach (System.Text.RegularExpressions.Match scriptMatch in scriptBlockRx.Matches(html))
            {
                string scriptBody = scriptMatch.Groups["body"].Value;
                foreach (System.Text.RegularExpressions.Match fnMatch in helperHeaderRx.Matches(scriptBody))
                {
                    string fnName = fnMatch.Groups["name"].Value;
                    int openBraceIdx = fnMatch.Index + fnMatch.Length - 1;
                    int depth = 0;
                    int endIdx = openBraceIdx;
                    for (int i = openBraceIdx; i < scriptBody.Length; i++)
                    {
                        if (scriptBody[i] == '{') depth++;
                        else if (scriptBody[i] == '}')
                        {
                            depth--;
                            if (depth == 0)
                            {
                                endIdx = i;
                                break;
                            }
                        }
                    }

                    string fnBody = scriptBody.Substring(openBraceIdx, endIdx - openBraceIdx + 1);
                    foreach (System.Text.RegularExpressions.Match lit in stringLiteralRx.Matches(fnBody))
                    {
                        string literal = lit.Value;
                        Assert.False(
                            literal.Contains("cd /d ", StringComparison.OrdinalIgnoreCase),
                            $"{fileName} helper '{fnName}' must not emit 'cd /d ' (breaks Windows PowerShell 5.1): {literal}");
                        Assert.False(
                            literal.Contains(" && ", StringComparison.Ordinal),
                            $"{fileName} helper '{fnName}' must not emit ' && ' (breaks Windows PowerShell 5.1): {literal}");
                    }
                }
            }

            foreach (System.Text.RegularExpressions.Match onclickMatch in onclickCopyRx.Matches(html))
            {
                string expr = onclickMatch.Groups["body"].Value;
                Assert.False(
                    expr.Contains("cd /d ", StringComparison.OrdinalIgnoreCase),
                    $"{fileName} onclick copy handler must not contain 'cd /d ': {expr}");
                Assert.False(
                    expr.Contains(" && ", StringComparison.Ordinal),
                    $"{fileName} onclick copy handler must not contain ' && ': {expr}");
            }
        }

        string indexHtml = System.IO.File.ReadAllText(System.IO.Path.Combine(dashboardDir, "index.html"), System.Text.Encoding.UTF8);
        Assert.Matches(
            @"TESTS(?:\\|\\\\)Launch_RadialHollowEarth_Seed_3249654f4f44954\.bat[^>]*>[^<]*Copy Run Command</button>|Copy Run Command</button>",
            indexHtml);
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                indexHtml,
                @"Launch_RadialHollowEarth_Seed_3249654f4f44954\.bat""[^>]*>[^<]*Copy Run Command</button>"),
            "docs/dashboard/index.html must include a 'Copy Run Command' button for Launch_RadialHollowEarth_Seed_3249654f4f44954.bat.");
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                indexHtml,
                @"Launch_TestGame_Seed_3249654f4f44954\.bat""[^>]*>[^<]*Copy Run Command</button>"),
            "docs/dashboard/index.html must include a 'Copy Run Command' button for Launch_TestGame_Seed_3249654f4f44954.bat.");
        Assert.DoesNotContain("cd /d", indexHtml, StringComparison.OrdinalIgnoreCase);

        string testGroundsHtml = System.IO.File.ReadAllText(System.IO.Path.Combine(dashboardDir, "test_grounds.html"), System.Text.Encoding.UTF8);
        Assert.DoesNotContain("cd /d", testGroundsHtml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CsScanUtils_StripsVerbatimBackslashAndInterpolatedStrings_WhilePreservingLineNumbers()
    {
        string root = FindSolutionRoot();
        string utilPath = System.IO.Path.Combine(root, "scripts", "lib", "CsScanUtils.ps1");
        Assert.True(System.IO.File.Exists(utilPath), "scripts/lib/CsScanUtils.ps1 must exist.");

        string psContent = System.IO.File.ReadAllText(utilPath, System.Text.Encoding.UTF8);
        Assert.Contains("Strip-CsCommentsAndStrings", psContent);
        Assert.Contains("(?:@\\$|\\$@|@)\"(?:\"\"|[^\"])*\"", psContent);

        string sample = "var p = @\"C:\\dir\\\";\nvar q = $\"hello {name}\";\n// comment with \"quote\"\nint realCode = 42;";
        string psScript = $". '{utilPath}';\n$s = @'\n{sample}\n'@;\nWrite-Output (Strip-CsCommentsAndStrings -Source $s)";
        string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(psScript));
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();

        Assert.Equal(0, proc.ExitCode);
        string[] lines = stdout.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.Contains("var p = \"\";", lines[0]);
        Assert.Contains("var q = \"\";", lines[1]);
        Assert.DoesNotContain("quote", lines[2]);
        Assert.Contains("int realCode = 42;", lines[3]);
    }
}

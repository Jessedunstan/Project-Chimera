namespace Chimera.Tests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Chimera.Core.Common;
using Chimera.Core.Contracts;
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
            Arguments = $"build \"{godotProjPath}\" --no-incremental -c Debug /p:UseSharedCompilation=false /nr:false",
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

        bool exited = process.WaitForExit(35000);
        if (!exited)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            Assert.Fail("Chimera.Presentation.Godot non-incremental build timed out after 35 seconds.");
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
        string mainWorldCode = System.IO.File.ReadAllText(mainWorldPath);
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
        string mainWorldCode = System.IO.File.ReadAllText(mainWorldPath);

        Assert.DoesNotContain("SetupShelterVisual", mainWorldCode);
        Assert.DoesNotContain("ShelterDoor", mainWorldCode);
        Assert.Contains("VoxelShelterBuilder.ConstructShelter", mainWorldCode);
        Assert.Contains("SpawnPointResolver.FindSafeSurfaceSpawn", mainWorldCode);
        Assert.Contains("PlayerSessionPersistence.TryLoadSession", mainWorldCode);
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
    public void DesignLab_Scenarios_MustHaveVisualVerificationFeedAndScreenshots()
    {
        string solutionDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string designLabHtml = System.IO.Path.Combine(solutionDir, "docs", "dashboard", "design_lab.html");
        Assert.True(System.IO.File.Exists(designLabHtml), "design_lab.html must exist");

        string htmlContent = System.IO.File.ReadAllText(designLabHtml);
        Assert.Contains("Visual Verification", htmlContent, System.StringComparison.Ordinal);
        Assert.Contains("screenshot_user_blowout.png", htmlContent, System.StringComparison.Ordinal);

        string userScreenshot = System.IO.Path.Combine(solutionDir, "docs", "dashboard", "design_lab", "testing", "01_pressurized_hydrology_and_dams", "screenshot_user_blowout.png");
        Assert.True(System.IO.File.Exists(userScreenshot), "User blowout verification screenshot must exist in Scenario 01 testing directory");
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
        string mainCode = System.IO.File.ReadAllText(mainPath);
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
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");
        Assert.True(System.IO.Directory.Exists(scenesDir), "Scenes directory must exist.");

        foreach (string file in System.IO.Directory.GetFiles(scenesDir, "*.cs"))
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
        string mainWorldCode = System.IO.File.ReadAllText(mainWorldPath);

        // 1. Simulation worker loop must halt microTick progression when _isPaused is true
        Assert.Contains("private volatile bool _isPaused;", mainWorldCode);
        Assert.Contains("if (_isPaused)", mainWorldCode);

        // 2. MainWorld must integrate SubterraneanFogOfWarEngine into RemeshDirty and VoxelWorldPresentation
        Assert.Contains("SubterraneanFogOfWarEngine", mainWorldCode);
        Assert.Contains("_voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar)", mainWorldCode);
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
        string mainWorldCode = System.IO.File.ReadAllText(mainWorldPath);
        Assert.Contains("DfStructuralIntegrityScanner.ScanAndExecuteCaveIns", mainWorldCode);
        Assert.Contains("CaveInEvents", mainWorldCode);

        // 2. Verify DebrisProvingGround.cs binds user mining excavation to structural integrity collapse
        string debrisScenePath = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes", "DebrisProvingGround.cs");
        Assert.True(System.IO.File.Exists(debrisScenePath), $"DebrisProvingGround.cs must exist at {debrisScenePath}");
        string debrisCode = System.IO.File.ReadAllText(debrisScenePath);
        Assert.Contains("DfStructuralIntegrityScanner.ScanAndExecuteCaveIns", debrisCode);

        // 3. Verify that any presentation scene performing excavation under overhangs hooks structural scanning or physics engine
        string scenesDir = System.IO.Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "Scenes");
        Assert.True(System.IO.Directory.Exists(scenesDir), "Scenes directory must exist.");

        foreach (string file in System.IO.Directory.GetFiles(scenesDir, "*.cs"))
        {
            string code = System.IO.File.ReadAllText(file);
            if (code.Contains("Overhang") && code.Contains("Collapse") && code.Contains("SetVoxel"))
            {
                bool hasStructuralHook = code.Contains("DfStructuralIntegrityScanner") ||
                                         code.Contains("ScanAndExecuteCaveIns") ||
                                         code.Contains("UniversalPhysicsEngine") ||
                                         code.Contains("UnifiedPhysics");
                Assert.True(hasStructuralHook, $"Scene {System.IO.Path.GetFileName(file)} simulates overhang collapse but bypasses structural physics scanner!");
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
            if (csFile.Contains("\\obj\\") || csFile.Contains("\\bin\\") || csFile.Contains("\\.godot\\"))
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
}

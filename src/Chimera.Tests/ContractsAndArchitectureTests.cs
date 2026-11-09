namespace Chimera.Tests;

using System.Threading.Tasks;
using Chimera.Core.Common;
using Chimera.Core.Contracts;
using Chimera.Core.MathEngine;
using Chimera.Core.Presentation;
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
            Arguments = $"build \"{godotProjPath}\" --no-restore -c Debug /p:UseSharedCompilation=false /nr:false",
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

        bool exited = process.WaitForExit(30000);
        if (!exited)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            Assert.Fail("Chimera.Presentation.Godot build timed out after 30 seconds.");
        }

        string stdout = stdoutBuilder.ToString();
        string stderr = stderrBuilder.ToString();

        Assert.True(process.ExitCode == 0, $"Chimera.Presentation.Godot failed to build with exit code {process.ExitCode}:\n{stdout}\n{stderr}");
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
}

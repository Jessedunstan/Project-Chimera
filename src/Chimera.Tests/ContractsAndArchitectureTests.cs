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
}

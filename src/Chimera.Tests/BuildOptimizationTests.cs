using System.Diagnostics;
using System.Reflection;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Godot runs the Debug build of the game. The game libraries must still be JIT-optimized:
/// unoptimized Core code ran the simulations and the chunk generation about 5 to 10 times slower
/// (teleport stream-in to 128 m: 10.5 s unoptimized, 2.2 s optimized). See <c>src/Directory.Build.targets</c>.
/// </summary>
public class BuildOptimizationTests
{
    [Fact]
    public void CoreAssembly_IsJitOptimized_InEveryConfiguration()
    {
        var debuggable = typeof(VoxelWorld).Assembly.GetCustomAttribute<DebuggableAttribute>();

        Assert.False(debuggable?.IsJITOptimizerDisabled ?? false, "Chimera.Core is built with the JIT optimizer off. Set <Optimize>true</Optimize> for non-test projects.");
    }
}

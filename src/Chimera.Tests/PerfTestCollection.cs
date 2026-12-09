using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Test classes that assert a wall-clock budget (Stopwatch) belong to this collection.
/// xUnit runs a collection with DisableParallelization = true after all parallel collections end,
/// one class at a time. The timing tests then measure the code under test, not CPU contention
/// from the other 1,200 tests. Add [Collection(PerfTestCollection.Name)] to each new timing test class.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerfTestCollection
{
    public const string Name = "Perf";
}

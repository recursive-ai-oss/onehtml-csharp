using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// Tests that measure process-wide quantities (retained heap size) run alone: xunit runs a collection with parallelization
/// disabled after the parallel ones have finished, so other tests' live data cannot land inside the measurement.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialRun
{
    /// <summary>The collection name.</summary>
    public const string Name = "Serial";
}

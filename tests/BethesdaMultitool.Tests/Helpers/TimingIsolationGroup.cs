using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Runs timing-sensitive coordination tests without concurrent test collections while preserving
///     each test's internal workers, assertions and deadlines.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingIsolationGroup
{
    /// <summary>The collection name used by tests requiring isolation from suite scheduling.</summary>
    public const string Name = "TimingIsolation";

    /// <summary>Prevents construction of this collection-definition marker.</summary>
    private TimingIsolationGroup()
    {
    }
}

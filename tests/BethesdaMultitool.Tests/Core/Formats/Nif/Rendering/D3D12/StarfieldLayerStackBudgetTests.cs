using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The Starfield layer-stack budget (SF-LAYERS Part B, B21, N6): the descriptor reserve after the stack's own
///     entries, the 80 percent local-memory ceiling, the skipped tests (capacity 0, a failed query), and the refusal
///     text with its unknown terms (11 U10). The thresholds are BMT policy (SA-B14), not engine values.
/// </summary>
public sealed class StarfieldLayerStackBudgetTests
{
    /// <summary>The world view's persistent descriptor capacity; its reserve is 6,144.</summary>
    private const uint WorldCapacity = 49_152;

    /// <summary>
    ///     Test 30: capacity 49,152 (reserve 6,144) and 12 new entries. Used 43,000: 6,152 free before, 6,140 after,
    ///     refused. Used 42,990: 6,162 free before, 6,150 after, admitted. Near miss (asserted): a rule that ignores the
    ///     stack's own entries sees 6,152 &gt;= 6,144 and admits the first case; the same call with 0 new entries is that
    ///     rule, and it is admitted, so the refusal comes from the 12 entries alone.
    /// </summary>
    [Fact]
    public void Admit_KeepsTheDescriptorReserve()
    {
        Assert.False(StarfieldLayerStackBudget.Admit(12, 43_000, WorldCapacity, null, null));
        Assert.True(StarfieldLayerStackBudget.Admit(0, 43_000, WorldCapacity, null, null));
        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, null, null));

        // The boundary: 6,144 free after the stack is admitted, 6,143 is not (used 42,996 and 42,997).
        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_996, WorldCapacity, null, null));
        Assert.False(StarfieldLayerStackBudget.Admit(12, 42_997, WorldCapacity, null, null));
    }

    /// <summary>
    ///     Capacity 0 (no persistent region) skips the descriptor test, even with a use that would fail any reserve; a
    ///     region that is full or over-full refuses. Near miss: a rule that computes a reserve of 0 / 8 = 0 and then
    ///     compares a negative free count refuses the capacity-0 case.
    /// </summary>
    [Fact]
    public void Admit_SkipsTheDescriptorTestWithoutAPersistentRegion()
    {
        Assert.True(StarfieldLayerStackBudget.Admit(12, 0, 0, null, null));
        Assert.True(StarfieldLayerStackBudget.Admit(12, 5_000, 0, null, null));
        Assert.False(StarfieldLayerStackBudget.Admit(0, WorldCapacity, WorldCapacity, null, null));
        Assert.False(StarfieldLayerStackBudget.Admit(0, WorldCapacity + 10, WorldCapacity, null, null));
    }

    /// <summary>
    ///     The byte test: usage 81 of 100 MB is refused, 80 of 100 admitted (at most 80 percent); a failed query
    ///     (either figure null) leaves the descriptor test alone, which then decides both ways. Near misses: a strict
    ///     "below 80 percent" refuses 80 of 100; treating a failed query as refused refuses the null rows.
    /// </summary>
    [Fact]
    public void Admit_KeepsLocalUsageAtMostEightyPercentOfTheBudget()
    {
        Assert.False(StarfieldLayerStackBudget.Admit(1, 0, 0, 81, 100));
        Assert.True(StarfieldLayerStackBudget.Admit(1, 0, 0, 80, 100));
        Assert.True(StarfieldLayerStackBudget.Admit(1, 0, 0, 6_553, 8_192));
        Assert.False(StarfieldLayerStackBudget.Admit(1, 0, 0, 6_554, 8_192));

        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, null, null));
        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, 99, null));
        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, null, 1));
        Assert.False(StarfieldLayerStackBudget.Admit(12, 43_000, WorldCapacity, null, null));

        // Both tests run: each one alone can refuse.
        Assert.False(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, 81, 100));
        Assert.False(StarfieldLayerStackBudget.Admit(12, 43_000, WorldCapacity, 80, 100));
        Assert.True(StarfieldLayerStackBudget.Admit(12, 42_990, WorldCapacity, 80, 100));
    }

    /// <summary>The entry count is the stack's own, 0 to 12 (what the record can hold); anything else throws.</summary>
    [Fact]
    public void Admit_RefusesAnEntryCountOutsideTheRecord()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StarfieldLayerStackBudget.Admit(-1, 0, 0, null, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => StarfieldLayerStackBudget.Admit(13, 0, 0, null, null));
        Assert.True(StarfieldLayerStackBudget.Admit(StarfieldLayerStackBudget.MaxEntriesPerStack, 0, 0, null, null));
    }

    /// <summary>
    ///     11 U10: <c>budget: &lt;descriptors&gt;, &lt;memory&gt;</c>; the descriptor term names the slots free now (before
    ///     the stack), or <c>descriptors not limited</c> at capacity 0; the memory term is <c>memory not known</c> when
    ///     the query failed. Near misses: the free count after the stack (6,140) instead of now (6,152); a culture's
    ///     group separator ("6,152" or "6.152").
    /// </summary>
    [Fact]
    public void FormatRefusal_NamesEachTermOrSaysItIsUnknown()
    {
        Assert.Equal(
            "budget: 6152 of 49152 descriptors free, 7000 of 8192 MB",
            StarfieldLayerStackBudget.FormatRefusal(43_000, WorldCapacity, 7_000, 8_192));
        Assert.Equal(
            "budget: 6152 of 49152 descriptors free, memory not known",
            StarfieldLayerStackBudget.FormatRefusal(43_000, WorldCapacity, null, null));
        Assert.Equal(
            "budget: descriptors not limited, 81 of 100 MB",
            StarfieldLayerStackBudget.FormatRefusal(0, 0, 81, 100));
        Assert.Equal(
            "budget: descriptors not limited, memory not known",
            StarfieldLayerStackBudget.FormatRefusal(0, 0, 81, null));
        Assert.Equal(
            "budget: 0 of 49152 descriptors free, memory not known",
            StarfieldLayerStackBudget.FormatRefusal(WorldCapacity + 10, WorldCapacity, null, 100));
    }
}

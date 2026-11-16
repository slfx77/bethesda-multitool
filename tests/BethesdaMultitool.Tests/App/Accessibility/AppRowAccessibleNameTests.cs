using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The accessible names of the two App row models this test project compiles directly (both hold no UI API). A
///     TreeView row of the record browser takes its UI Automation name from its node's ToString.
/// </summary>
public sealed class AppRowAccessibleNameTests
{
    /// <summary>
    ///     The record row read through UI Automation on 2026-11-16 announced "BethesdaMultitool.EsmBrowserNode", the
    ///     default ToString. It must announce its two texts as the row shows them.
    /// </summary>
    [Fact]
    public void RecordRow_IsNamedByItsDisplayNameAndDetail()
    {
        var node = new EsmBrowserNode
        {
            DisplayName = "Frag Mine",
            Detail = "(MineFragProjectile) [Use 2]",
            NodeType = "Record",
            EditorId = "MineFragProjectile"
        };

        Assert.Equal("Frag Mine (MineFragProjectile) [Use 2]", node.ToString());
    }

    /// <summary>A category row has no detail; its count is part of its display name.</summary>
    [Fact]
    public void CategoryRow_IsNamedByItsDisplayNameAlone()
    {
        var node = new EsmBrowserNode { DisplayName = "Other Records (29,188)", NodeType = "Category" };

        Assert.Equal("Other Records (29,188)", node.ToString());
    }

    /// <summary>A load order dialog row shows the plugin's file name only, never its folder.</summary>
    [Fact]
    public void LoadOrderRow_IsNamedByItsFileName()
    {
        using var entry = new LoadOrderEntry { FilePath = Path.Combine("Data", "FalloutNV.esm") };

        Assert.Equal("FalloutNV.esm", entry.ToString());
    }
}

using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     What the Maps pane says for a selected level it cannot draw (<see cref="AssetLevel2DSource.ThreeDimensionalOnlyNote" />).
///     <para>
///         ⛔ The pane draws only grid-authored levels and showed its idle prompt, "Select a map file in Assets to view
///         it.", for everything else, so a Redguard map selected in Assets left it asking for the file that was selected.
///         A level the 3D pane claims and this pane cannot draw now names where it is shown; a level this pane draws, and
///         a file that is not a 3D level, keep the pane's own view or prompt.
///     </para>
/// </summary>
public sealed class AssetLevel2DSourceThreeDimensionalNoteTests
{
    private static AssetNode Leaf(string virtualPath, AssetNodeKind kind = AssetNodeKind.Raw)
    {
        var name = virtualPath[(virtualPath.LastIndexOf('\\') + 1)..];
        return new AssetNode(name, virtualPath, kind, 1);
    }

    [Theory]
    [InlineData(@"maps\ISLAND.RGM")]
    [InlineData("L8.BS6")]
    [InlineData("RESIAL07.RMB")]
    public void ALevelThatExistsOnlyIn3DNamesWhereItIsShown(string virtualPath)
    {
        // A Redguard map, a Battlespire campaign level and a Daggerfall city block: placed geometry, no grid.
        var node = Leaf(virtualPath);

        Assert.False(AssetLevel2DSource.CanOpen(node));
        Assert.Equal($"{node.Name} has no 2D map. Its 3D view is in the Assets Preview panel.",
            AssetLevel2DSource.ThreeDimensionalOnlyNote(node, isThreeDimensionalLevel: true));
    }

    [Fact]
    public void ALevelThisPaneDrawsKeepsItsOwnView()
    {
        // An Arena .MIF is claimed by both panes; the Maps pane draws it, so no note may replace that view.
        var node = Leaf("START.MIF", AssetNodeKind.Map);

        Assert.True(AssetLevel2DSource.CanOpen(node));
        Assert.Null(AssetLevel2DSource.ThreeDimensionalOnlyNote(node, isThreeDimensionalLevel: true));
    }

    [Theory]
    [InlineData(@"maps\ISLAND.WLD")]
    [InlineData("ARMOR.3D")]
    public void AFileTheLevelPaneDidNotClaimKeepsTheIdlePrompt(string virtualPath)
    {
        // Redguard terrain, drawn inside its map's 3D scene rather than as a level of its own, and a single mesh.
        Assert.Null(AssetLevel2DSource.ThreeDimensionalOnlyNote(Leaf(virtualPath), isThreeDimensionalLevel: false));
    }

    [Fact]
    public void AFolderHasNoNote()
    {
        var folder = new AssetNode("maps", "maps", AssetNodeKind.Folder, 0);

        Assert.Null(AssetLevel2DSource.ThreeDimensionalOnlyNote(folder, isThreeDimensionalLevel: true));
    }
}

using System.Globalization;
using System.Xml.Linq;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map's bottom-left status line (design-claude, on the owner's ruling of December 19): counts while the map
///     loads, one short final line once it has, nothing when nothing is counted.
/// </summary>
public sealed class MapLoadProgressTests
{
    private static readonly Lazy<Dictionary<string, string>> Strings = new(() =>
        XDocument.Load(Path.Combine(SourceContract.RepoRoot, "src", "BethesdaMultitool", "Strings", "en-US",
                "Resources.resw"))
            .Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!));

    private static string? Line(MapLoadProgress progress) =>
        progress.ToStatus() is { } status
            ? string.Format(CultureInfo.GetCultureInfo("en-US"), Strings.Value[status.Key], status.Arguments)
            : null;

    [Fact]
    public void Loading_cells_and_models_reads_as_the_ruling_example()
    {
        var progress = new MapLoadProgress(212, 640, true, true, 98_412, 141_046, false);

        Assert.False(progress.IsLoaded);
        Assert.Equal("Loading map: 212 of 640 cells, 98,412 of 141,046 models", Line(progress));
    }

    [Fact]
    public void A_settled_view_says_one_final_line_with_what_was_drawn()
    {
        var progress = new MapLoadProgress(640, 640, true, true, 141_046, 141_046, true);

        Assert.True(progress.IsLoaded);
        Assert.Equal("Map loaded: 640 cells, 141,046 models", Line(progress));

        // A model the game's files do not hold is never drawn: the final line states the drawn count, not the total.
        Assert.Equal("Map loaded: 640 cells, 141,040 models",
            Line(new MapLoadProgress(640, 640, true, true, 141_040, 141_046, true)));
    }

    [Fact]
    public void The_view_is_not_loaded_while_the_overlay_has_shown_no_pass()
    {
        // The overlay waits for the ground stream: with every cell in, the models have not started yet.
        var waiting = new MapLoadProgress(640, 640, true, false, 0, 0, false);
        Assert.False(waiting.IsLoaded);
        Assert.Equal("Loading map: 640 of 640 cells", Line(waiting));

        // A settled flag without a counted pass is not a loaded view either.
        Assert.False(new MapLoadProgress(640, 640, true, false, 0, 0, true).IsLoaded);
        Assert.Equal("Loading map", Line(new MapLoadProgress(0, 0, true, false, 0, 0, false)));
    }

    [Fact]
    public void An_unsettled_overlay_keeps_the_view_loading_with_its_cells_done()
    {
        var progress = new MapLoadProgress(640, 640, true, true, 92_701, 141_046, false);

        Assert.False(progress.IsLoaded);
        Assert.Equal("Loading map: 640 of 640 cells, 92,701 of 141,046 models", Line(progress));
    }

    [Fact]
    public void Each_part_alone_has_its_own_lines()
    {
        Assert.Equal("Loading map: 3 of 9 cells", Line(new MapLoadProgress(3, 9, false, false, 0, 0, false)));
        Assert.Equal("Map loaded: 9 cells", Line(new MapLoadProgress(9, 9, false, false, 0, 0, false)));
        Assert.Equal("Loading map: 5 of 7 models", Line(new MapLoadProgress(0, 0, true, true, 5, 7, false)));
        Assert.Equal("Map loaded: 7 models", Line(new MapLoadProgress(0, 0, true, true, 7, 7, true)));
    }

    [Fact]
    public void Nothing_counted_writes_no_line()
    {
        var progress = new MapLoadProgress(0, 0, false, false, 0, 0, false);

        Assert.True(progress.IsLoaded);
        Assert.Null(progress.ToStatus());
    }

    [Fact]
    public void Live_counts_use_pending_cells_and_the_reference_cull_and_wait_for_settlement()
    {
        var terrain = new WorldRenderStats { VisibleCandidates = 640, TerrainCellsPending = 428 };
        var references = new WorldRenderStats
        {
            ReferenceCandidates = 141_050, ReferenceCulled = 4, ReferenceDrawn = 98_412
        };

        Assert.Equal("Loading map: 212 of 640 cells, 98,412 of 141,046 models",
            Line(MapLoadProgress.FromLiveFrame(terrain, references, false)));
        terrain.TerrainCellsPending = 0;
        Assert.Equal("Loading map: 640 of 640 cells", Line(MapLoadProgress.FromLiveFrame(terrain, null, false)));
        Assert.Equal("Map loaded: 640 cells, 98,412 models",
            Line(MapLoadProgress.FromLiveFrame(terrain, references, true)));
        Assert.Equal("Map loaded: 98,412 models", Line(MapLoadProgress.FromLiveFrame(null, references, true)));
    }

    [Fact]
    public void Live_counts_omit_incomplete_demand_abandoned_passes_and_unavailable_layers()
    {
        var terrain = new WorldRenderStats { VisibleCandidates = 30, TerrainDemandIncomplete = true };
        var references = new WorldRenderStats { ReferenceCandidates = 85, ReferencePassAbandoned = true };

        Assert.Equal("Loading map", Line(MapLoadProgress.FromLiveFrame(terrain, references, false)));
        Assert.Equal("Loading map", Line(MapLoadProgress.FromLiveFrame(terrain, null, true)));
        Assert.Equal("Loading map", Line(MapLoadProgress.FromLiveFrame(null, references, true)));
        Assert.Equal("Loading map", Line(MapLoadProgress.FromLiveFrame(null, null, false)));
        Assert.Equal("Map loaded", Line(MapLoadProgress.FromLiveFrame(null, null, true)));
    }

    [Fact]
    public void Cell_counts_outside_the_view_are_clamped()
    {
        // Applies of a superseded stream can briefly outnumber the cells left: the count never goes below 0 or past
        // the cells in view.
        Assert.Equal("Loading map: 0 of 9 cells, 1 of 2 models",
            Line(new MapLoadProgress(-4, 9, true, true, 1, 2, false)));
        Assert.Equal("Map loaded: 9 cells", Line(new MapLoadProgress(12, 9, false, false, 0, 0, false)));
    }
}

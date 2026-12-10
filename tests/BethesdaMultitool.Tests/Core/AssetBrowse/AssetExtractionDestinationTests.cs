using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The kept extraction destination as workflows.json stores it (<see cref="AssetExtractionDestination" />): a full
///     path to a folder that exists reads back as itself, anything else as none, so the folder is asked for again.
/// </summary>
public sealed class AssetExtractionDestinationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-destination-");

    public void Dispose() => _root.Delete(true);

    [Fact]
    public void Parse_ReadsAKeptFolderThatExists()
    {
        var folder = _root.CreateSubdirectory("out").FullName;

        Assert.Equal(folder, AssetExtractionDestination.Parse(Values(folder)));
    }

    /// <summary>A folder deleted since it was kept reads as none. Near miss: the stale path handed to the extraction.</summary>
    [Fact]
    public void Parse_OfAFolderThatNoLongerExistsIsNone()
    {
        var folder = _root.CreateSubdirectory("gone").FullName;
        Directory.Delete(folder);

        Assert.Null(AssetExtractionDestination.Parse(Values(folder)));
    }

    [Theory]
    [InlineData("out")]
    [InlineData(@"out\textures")]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_OfARelativeOrBlankValueIsNone(string stored)
    {
        Assert.Null(AssetExtractionDestination.Parse(Values(stored)));
    }

    [Fact]
    public void Parse_WithoutTheKeyIsNone()
    {
        Assert.Null(AssetExtractionDestination.Parse(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Browser.Assets.Images.Recursive"] = "false"
        }));
    }

    /// <summary>The written setting reads back as the folder; no folder removes the key (WorkflowSettingsStore.Set).</summary>
    [Fact]
    public void ToSetting_RoundTripsAndNoneRemovesTheKey()
    {
        var folder = _root.CreateSubdirectory("kept").FullName;

        var setting = AssetExtractionDestination.ToSetting(folder);
        var removed = AssetExtractionDestination.ToSetting(null);

        Assert.Equal("assets.extraction.destination", setting.Key);
        Assert.Equal(folder, AssetExtractionDestination.Parse(Values(setting.Value!)));
        Assert.Equal(setting.Key, removed.Key);
        Assert.Null(removed.Value);
    }

    private static Dictionary<string, string> Values(string folder) =>
        new(StringComparer.Ordinal) { [AssetExtractionDestination.SettingsKey] = folder };
}

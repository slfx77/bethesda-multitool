using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Checks the CLI's actual record snapshot and persistent source identity without loading game data.</summary>
public sealed class ActorThumbnailInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "actor-thumbnail-install-" + Guid.NewGuid().ToString("N"));

    public ActorThumbnailInstallTests() => Directory.CreateDirectory(_root);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoExplicitLoadOrderStatesOnlyThePrimaryPlugin(bool emptyOrder)
    {
        var primary = Write("FalloutNV.esm", "primary");
        Write("Inactive.esp", "not selected");

        var records = ActorThumbnailInstall.CaptureRecordSources(primary, emptyOrder ? [] : null);

        Assert.Equal(ActorThumbnailSourceKind.Plugin, records.Kind);
        Assert.True(records.IsStated);
        Assert.Equal(primary, Assert.Single(records.Files).FullPath);
        Assert.Equal(new FileInfo(primary).Length, records.Files[0].Length);
        Assert.Null(records.Files[0].Sha256);
    }

    [Fact]
    public void ExplicitSinglePluginRemainsLoadOrderAndHasADistinctPersistentIdentity()
    {
        var primary = Write("FalloutNV.esm", "same bytes");
        var plugin = ActorThumbnailInstall.CaptureRecordSources(primary, null);
        var selected = ActorThumbnailInstall.CaptureRecordSources(primary, ["FalloutNV.esm"]);
        Assert.Equal(ActorThumbnailSourceKind.LoadOrder, selected.Kind);
        Assert.Equal(primary, Assert.Single(selected.Files).FullPath);
        var token = TestContext.Current.CancellationToken;
        var pluginContent = ActorSourceContent.TryCompute(plugin, token, out var pluginRefusal);
        var selectedContent = ActorSourceContent.TryCompute(selected, token, out var selectedRefusal);
        Assert.Equal(ActorTileRefusal.None, pluginRefusal);
        Assert.Equal(ActorTileRefusal.None, selectedRefusal);
        Assert.NotNull(pluginContent);
        Assert.NotNull(selectedContent);
        var recipe = ActorThumbnailRecipe.ActorsTabFullNative(96, 1);
        var pluginIdentity = ActorTilePersistentKeys.TryManifestIdentity(Guid.Empty, recipe, pluginContent, 1, false);
        var selectedIdentity = ActorTilePersistentKeys.TryManifestIdentity(Guid.Empty, recipe, selectedContent, 1, false);
        Assert.NotNull(pluginIdentity);
        Assert.NotNull(selectedIdentity);
        Assert.False(pluginIdentity.AsSpan().SequenceEqual(selectedIdentity));
    }

    [Fact]
    public void ExplicitOrderResolvesRelativePathsWithoutReorderingOrAddingInactiveFiles()
    {
        var primary = Write("FalloutNV.esm", "master");
        var first = Write("First.esp", "first");
        var second = Write("Second.esp", "second");
        Write("Inactive.esp", "inactive");
        string[] specifications = ["FalloutNV.esm;Second.esp", "First.esp"];

        var records = ActorThumbnailInstall.CaptureRecordSources(primary, specifications);
        specifications[0] = "Inactive.esp";

        Assert.Equal(ActorThumbnailSourceKind.LoadOrder, records.Kind);
        Assert.Equal(new[] { primary, second, first }, records.Files.Select(file => file.FullPath));
    }

    [Fact]
    public void RecordChangedAfterCaptureIsRefusedRatherThanIdentifyingTheNewBytesAsTheParsedSource()
    {
        var primary = Write("FalloutNV.esm", "before");
        var records = ActorThumbnailInstall.CaptureRecordSources(primary, null);
        File.WriteAllText(primary, "different-length source after capture");

        Assert.Null(ActorSourceContent.TryCompute(records, TestContext.Current.CancellationToken, out var refusal));
        Assert.Equal(ActorTileRefusal.SourceChanged, refusal);
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

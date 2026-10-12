using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene;

/// <summary>
///     A scene directory batch gives the files that share a stem their whole file names as outputs, so a Brotherhood of
///     Steel level folder (<c>X.DDF</c> beside <c>X.CLP</c>) is not refused as one output collision, and leaves every other
///     file's output name alone.
/// </summary>
public sealed class SceneDirectoryOutputNamesTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-scene-output-names-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    [Fact]
    public async Task DisambiguateAsync_NamesOnlyTheSharingFilesByTheirWholeName()
    {
        var level = Path.Combine(_directory, "C1", "TST");
        Directory.CreateDirectory(level);
        foreach (var name in new[] { "TST.DDF", "TST.CLP", "TST_T.CLP", "OTHER.DDF" })
        {
            await File.WriteAllBytesAsync(Path.Combine(level, name), [1], TestContext.Current.CancellationToken);
        }

        var source = new FolderAssetSource(_directory);
        await using (source)
        {
            var expanded = await Collect(ModelInputExpansion.DirectoryAsync(source, _directory,
                cancellationToken: TestContext.Current.CancellationToken));

            // Control: the planner's own names collide for the level file and its clump.
            Assert.Equal(SceneDirectoryOutputNames.DefaultOutput(Find(expanded, "TST.DDF"), "glb"),
                SceneDirectoryOutputNames.DefaultOutput(Find(expanded, "TST.CLP"), "glb"));

            var named = await Collect(SceneDirectoryOutputNames.DisambiguateAsync(
                ModelInputExpansion.DirectoryAsync(source, _directory,
                    cancellationToken: TestContext.Current.CancellationToken), "glb",
                TestContext.Current.CancellationToken));

            Assert.Equal(expanded.Select(static item => item.RelativePath), named.Select(static item => item.RelativePath));
            foreach (var sharing in new[] { Find(named, "TST.DDF"), Find(named, "TST.CLP") })
            {
                Assert.Equal(sharing.RelativePath + ".glb", SceneDirectoryOutputNames.DefaultOutput(sharing, "glb"));
            }

            Assert.Null(Find(named, "TST_T.CLP").OutputRelativePath);
            Assert.Null(Find(named, "OTHER.DDF").OutputRelativePath);
            Assert.Equal(named.Count,
                named.Select(static item => SceneDirectoryOutputNames.DefaultOutput(item, "glb"))
                    .Distinct(ModelPathPolicy.Comparer).Count());
        }
    }

    private static ModelInputItem Find(IReadOnlyList<ModelInputItem> items, string fileName)
    {
        return Assert.Single(items,
            item => string.Equals(Path.GetFileName(item.RelativePath), fileName, StringComparison.Ordinal));
    }

    private static async Task<List<ModelInputItem>> Collect(IAsyncEnumerable<ModelInputItem> items)
    {
        var list = new List<ModelInputItem>();
        await foreach (var item in items)
        {
            list.Add(item);
        }

        return list;
    }
}

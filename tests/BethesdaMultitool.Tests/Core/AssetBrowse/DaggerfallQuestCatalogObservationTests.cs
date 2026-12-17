using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The quest page proves a missing counterpart (a QBN without its QRC) only from a complete observation of every
///     layer of the install. A Daggerfall CD mounts its DEMOS folder beside the game's files as a loose folder under a
///     prefix; that layer lists every entry under its own name, so it is observed whole, while any other prefixed layer
///     stays opaque.
/// </summary>
public sealed class DaggerfallQuestCatalogObservationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-quest-catalog-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ALooseFolderUnderAPrefixIsObservedWholeAndAnotherPrefixedLayerIsNot()
    {
        var arena2 = Directory.CreateDirectory(Path.Combine(_root, "DAGGER", "ARENA2")).FullName;
        File.WriteAllBytes(Path.Combine(arena2, "A0C00Y04.QBN"), [1, 2, 3]);
        var demos = Directory.CreateDirectory(Path.Combine(_root, "DEMOS")).FullName;
        File.WriteAllBytes(Path.Combine(demos, "SKYNET.AVI"), [4]);
        var stop = new DaggerfallQuestPreviewIndex.ReadStop(TestContext.Current.CancellationToken);

#pragma warning disable CA2000 // a layered file system owns its layers and disposes them
        using (var cd = new LayeredGameFileSystem(
                   [new LooseFileSystem(arena2), new PrefixedFileSystem(new LooseFileSystem(demos), "DEMOS")]))
        {
            var observed = DaggerfallQuestPreviewIndex.Observe(cd, "A0C00Y04.QBN", stop);
            Assert.True(observed.Complete, observed.Reason);
            Assert.Contains(observed.Entries, entry => entry.Path.Equals(@"DEMOS\SKYNET.AVI",
                StringComparison.OrdinalIgnoreCase));
            Assert.Equal(DaggerfallQuestAvailability.AbsentObserved,
                DaggerfallQuestPreviewIndex.ObserveMissing(cd, "A0C00Y04.QRC", "A0C00Y04.QBN", stop).Availability);
        }

        // Control: the same folder behind a second prefix is opaque, so the absence stays unproved.
        using var nested = new LayeredGameFileSystem(
        [
            new LooseFileSystem(arena2),
            new PrefixedFileSystem(new PrefixedFileSystem(new LooseFileSystem(demos), "DEMOS"), "CD")
        ]);
#pragma warning restore CA2000
        Assert.False(DaggerfallQuestPreviewIndex.Observe(nested, "A0C00Y04.QBN", stop).Complete);
        Assert.Equal(DaggerfallQuestAvailability.Unavailable,
            DaggerfallQuestPreviewIndex.ObserveMissing(nested, "A0C00Y04.QRC", "A0C00Y04.QBN", stop).Availability);
    }
}

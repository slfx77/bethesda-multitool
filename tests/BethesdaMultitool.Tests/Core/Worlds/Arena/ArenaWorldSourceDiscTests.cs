using Slfx77.Multitool.Core.Maps;
using System.Text;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena world source over a disc image of the synthetic install (<see cref="ArenaDiscTestData" />, the Arena CD's
///     layout with the data at the image's root) is the world source over the install directory, line for line
///     (<see cref="ArenaDiscParity" />): the catalog, START.MIF's map, scene and model, the archived block's and chunk's
///     models, and the generator's reason (the executable read loose from the image). Each test opens the directory too,
///     the control that the directory path is unchanged and that the comparison has something to compare.
/// </summary>
public sealed class ArenaWorldSourceDiscTests
{
    /// <summary>A junk ACD.EXE: found at the root, read, and refused as no measured build.</summary>
    private static readonly byte[] JunkExecutable = "NOT AN EXECUTABLE"u8.ToArray();

    /// <summary>
    ///     The catalog from the image is the directory's, groups and entries with every shown field (the data root a
    ///     token): the loose maps, the maps only GLOBAL.BSA holds (BSBD01A.MIF, ODD.MIF and the chunk, so the root's
    ///     GLOBAL.BSA was read out of the image), MAGE1.MIF loose shadowing its archived namesake, the CITYDATA locations,
    ///     and the generator's reason naming the executable it refused (so ACD.EXE was read from the image's root). The
    ///     decoys appear in neither: the map one folder down and the maps of the other archive two folders down.
    /// </summary>
    [Fact]
    public async Task Catalog_FromTheImage_IsTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create(JunkExecutable);
        await using var directory = ArenaWorldSource.Open(disc.Install.Root, 3);
        await using var image = ArenaWorldSource.Open(disc.Image, 3);
        var token = TestContext.Current.CancellationToken;

        var fromDirectory = await directory.LoadCatalogAsync(token);
        var fromImage = await image.LoadCatalogAsync(token);

        Assert.Equal(ArenaDiscParity.CatalogLines(fromDirectory, directory.DataRoot),
            ArenaDiscParity.CatalogLines(fromImage, image.DataRoot));
        Assert.Equal(Path.GetFullPath(disc.Image), image.DataRoot);
        foreach (var id in new[]
                 {
                     "arena/mif/START.MIF", "arena/mif/BSBD01A.MIF", "arena/mif/ODD.MIF", "arena/rmd/WILD001.RMD",
                     "arena/location/0:9"
                 })
        {
            Assert.True(fromImage.TryGetEntry(id, out _), "the image's catalog lists " + id);
        }

        Assert.True(fromImage.TryGetEntry("arena/mif/MAGE1.MIF", out var mage));
        Assert.Contains("loose, shadowing GLOBAL.BSA", mage.Detail, StringComparison.Ordinal);
        Assert.False(fromImage.TryGetEntry("arena/mif/EXTRA.MIF", out _));
        Assert.False(fromImage.TryGetEntry("arena/mif/DECOY.MIF", out _));
        Assert.Equal(ArenaDiscParity.Root(directory.GeneratorUnavailableReason, directory.DataRoot),
            ArenaDiscParity.Root(image.GeneratorUnavailableReason, image.DataRoot));
        Assert.StartsWith("No measured Arena executable in " + image.DataRoot, image.GeneratorUnavailableReason,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The near miss of the reason above: an image with no executable at its root reports the executable missing, as
    ///     the directory does, so the reason really reports what the image's root holds.
    /// </summary>
    [Fact]
    public async Task GeneratorReason_WithNoExecutable_SaysSoForTheImageAsForTheDirectory()
    {
        using var disc = ArenaDiscTestData.Create();
        await using var directory = ArenaWorldSource.Open(disc.Install.Root);
        await using var image = ArenaWorldSource.Open(disc.Image);
        var token = TestContext.Current.CancellationToken;

        await directory.LoadCatalogAsync(token);
        await image.LoadCatalogAsync(token);

        Assert.StartsWith("No ACD.EXE or A.EXE in ", image.GeneratorUnavailableReason, StringComparison.Ordinal);
        Assert.Equal(ArenaDiscParity.Root(directory.GeneratorUnavailableReason, directory.DataRoot),
            ArenaDiscParity.Root(image.GeneratorUnavailableReason, image.DataRoot));
    }

    /// <summary>
    ///     START.MIF from the image: its map (the textured top view, painted through PAL.COL at the image's root and the
    ///     images in its GLOBAL.BSA, and the start marker), its scene (the start pose) and its model (the scene readers'
    ///     document, every image read through the companions over the image under the directory's companion paths) are the
    ///     directory's. The controls: the top view paints its eleven floors with no white (missing-texture) top, and the
    ///     model is textured, so the companions resolved something.
    /// </summary>
    [Fact]
    public async Task StartMif_MapSceneAndModel_FromTheImage_AreTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create();
        await using var directory = ArenaWorldSource.Open(disc.Install.Root);
        await using var image = ArenaWorldSource.Open(disc.Image);
        var token = TestContext.Current.CancellationToken;
        var entryOfDirectory = Entry(await directory.LoadCatalogAsync(token), "arena/mif/START.MIF");
        var entryOfImage = Entry(await image.LoadCatalogAsync(token), "arena/mif/START.MIF");

        var mapOfDirectory = await directory.LoadMapAsync(entryOfDirectory, token);
        var mapOfImage = await image.LoadMapAsync(entryOfImage, token);
        var sceneOfDirectory = await directory.LoadSceneAsync(entryOfDirectory, token);
        var sceneOfImage = await image.LoadSceneAsync(entryOfImage, token);

        Assert.NotNull(mapOfDirectory);
        Assert.NotNull(mapOfImage);
        Assert.NotNull(sceneOfDirectory);
        Assert.NotNull(sceneOfImage);
        Assert.Equal(ArenaDiscParity.MapLines(mapOfDirectory), ArenaDiscParity.MapLines(mapOfImage));
        Assert.NotNull(mapOfImage.TopView);
        Assert.Equal(0, directory.ModelReadCount);
        Assert.Equal(0, image.ModelReadCount);
        // Compare every level's actual pixels, not merely matching tile declarations.
        for (var level = 0; level < mapOfImage.TopView.Levels.Count; level++)
        {
            var tileKey = new MapTileKey(level, 0, 0);
            var fromImage = await mapOfImage.TopView.LoadTileAsync(tileKey, token);
            Assert.NotNull(fromImage);
            var directoryTiles = mapOfDirectory.TopView;
            Assert.NotNull(directoryTiles);
            var fromDirectory = await directoryTiles.LoadTileAsync(tileKey, token);
            Assert.NotNull(fromDirectory);
            Assert.Equal(fromDirectory.Bounds, fromImage.Bounds);
            Assert.Equal(fromDirectory.Image.Pixels.ToArray(), fromImage.Image.Pixels.ToArray());
            Assert.Contains(fromImage.Image.Pixels.ToArray(), static value => value != 0);
        }
        Assert.Equal(1, directory.ModelReadCount);
        Assert.Equal(1, image.ModelReadCount);
        Assert.Equal(ArenaDiscParity.SceneLines(sceneOfDirectory), ArenaDiscParity.SceneLines(sceneOfImage));
        var key = Assert.Single(sceneOfImage.Instances).ModelKey;
        var modelOfDirectory = await sceneOfDirectory.Content!.LoadModelAsync(key, token);
        var modelOfImage = await sceneOfImage.Content!.LoadModelAsync(key, token);
        Assert.NotNull(modelOfDirectory);
        Assert.NotNull(modelOfImage);
        Assert.NotEmpty(modelOfImage.Images);
        Assert.Equal(ArenaDiscParity.ModelLines(modelOfDirectory), ArenaDiscParity.ModelLines(modelOfImage));
    }

    /// <summary>
    ///     The documents only the image's GLOBAL.BSA holds: the BSBD01A block (textured through the default city .INF,
    ///     which this install lacks) and the WILD001 chunk read the same from the image as from the directory.
    /// </summary>
    /// <param name="id">The document's identity.</param>
    [Theory]
    [InlineData("arena/mif/BSBD01A.MIF")]
    [InlineData("arena/rmd/WILD001.RMD")]
    public async Task ArchivedDocuments_FromTheImage_AreTheDirectorys(string id)
    {
        using var disc = ArenaDiscTestData.Create();
        await using var directory = ArenaWorldSource.Open(disc.Install.Root);
        await using var image = ArenaWorldSource.Open(disc.Image);
        var token = TestContext.Current.CancellationToken;
        var catalog = await image.LoadCatalogAsync(token);
        await directory.LoadCatalogAsync(token);
        Assert.True(image.TryGetTarget(Entry(catalog, id).Id, out var target));
        var key = target.Document?.Id ?? throw new InvalidOperationException(id + " opens no document.");

        var fromDirectory = await directory.Content.LoadModelAsync(key, token);
        var fromImage = await image.Content.LoadModelAsync(key, token);

        Assert.NotNull(fromDirectory);
        Assert.NotNull(fromImage);
        Assert.Equal(ArenaDiscParity.ModelLines(fromDirectory), ArenaDiscParity.ModelLines(fromImage));
    }

    /// <summary>
    ///     The registry opens Arena's adapter over the image as over the directory, and a file that is no image opens
    ///     (nothing is read) and fails at the catalog load with the archive readers' refusal; a path where nothing exists
    ///     is still refused when it opens.
    /// </summary>
    [Fact]
    public async Task Registry_OpensTheImage_AndAFileThatIsNoImageFailsAtTheCatalog()
    {
        using var disc = ArenaDiscTestData.Create();
        var token = TestContext.Current.CancellationToken;
        await using (var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Arena), disc.Image, 1))
        {
            Assert.NotNull(source);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out _));
        }

        var junk = Path.Combine(Path.GetDirectoryName(disc.Image)!, "NOTANIMAGE.ISO");
        await File.WriteAllBytesAsync(junk, Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("NOT A DISC IMAGE ", 256))),
            token);
        await using (var refused = ArenaWorldSource.Open(junk))
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () => await refused.LoadCatalogAsync(token));
        }

        Assert.Throws<DirectoryNotFoundException>(() =>
            ArenaWorldSource.Open(Path.Combine(Path.GetDirectoryName(disc.Image)!, "MISSING.ISO")));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}

using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP world adapter over a UMD image: the synthetic tree
///     (<see cref="OblivionPspDiscTestData.CreateInstall" />) and an ISO 9660 image of the same files open the same
///     catalog, maps, scenes and models, the image's pack read inside it (<c>OblivionPspPackSource</c>); a file that is no
///     disc image, and an image without the pack, are refused when the catalog loads, with the reason; disposing the
///     source closes the image.
/// </summary>
public sealed class OblivionPspWorldDiscTests
{
    /// <summary>
    ///     ⚑ The image opens what the tree opens: the catalog field by field (but the root group, the install's own name:
    ///     the image's file name), every zone's map pixel for pixel and marker for marker, every scene's start, and every
    ///     model vertex for vertex and image byte for byte; the image's models name the pack inside the image. The near miss
    ///     is the adapter before images: its <c>Open</c> refused a root that is not a directory, so the image opened
    ///     nothing.
    /// </summary>
    [Fact]
    public async Task AnImage_OpensTheTreesWorlds()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        var token = TestContext.Current.CancellationToken;
        await using var tree = OblivionPspWorldSource.Open(install.Root, 4);
        await using var image = OblivionPspWorldSource.Open(disc.Image, 4);

        var treeCatalog = await tree.LoadCatalogAsync(token);
        var imageCatalog = await image.LoadCatalogAsync(token);

        Assert.Equal(4, imageCatalog.Entries.Count);
        OblivionPspDiscTestData.AssertSameCatalog(treeCatalog, imageCatalog, "umd.iso");
        var models = 0;
        foreach (var entry in treeCatalog.Entries)
        {
            Assert.True(imageCatalog.TryGetEntry(entry.Id, out var imageEntry));
            if (entry.HasMap2D)
            {
                var treeMap = await tree.LoadMapAsync(entry, token);
                var imageMap = await image.LoadMapAsync(imageEntry, token);
                Assert.NotNull(treeMap);
                Assert.NotNull(imageMap);
                OblivionPspDiscTestData.AssertSameMap(treeMap, imageMap);
            }

            if (!entry.HasScene3D)
            {
                continue;
            }

            var treeScene = await tree.LoadSceneAsync(entry, token);
            var imageScene = await image.LoadSceneAsync(imageEntry, token);
            Assert.NotNull(treeScene);
            Assert.NotNull(imageScene);
            Assert.Equal(treeScene.Start, imageScene.Start);
            Assert.Equal(
                treeScene.Document.Instances.Select(static instance => (instance.Id, instance.ModelKey,
                    instance.Transform)),
                imageScene.Document.Instances.Select(static instance => (instance.Id, instance.ModelKey,
                    instance.Transform)));
            var key = treeScene.Document.Instances[0].ModelKey;
            var treeModel = await tree.LoadModelAsync(key, token);
            var imageModel = await image.LoadModelAsync(key, token);
            Assert.NotNull(treeModel);
            Assert.NotNull(imageModel);
            OblivionPspDiscTestData.AssertSameModel(treeModel, imageModel);
            Assert.Equal(OblivionPspDiscTestData.PackInImage(disc.Image) + "#" + imageScene.Zone.EntryName,
                imageModel.SourceIdentity);
            models++;
        }

        Assert.Equal(3, models);
    }

    /// <summary>
    ///     Explore &gt; Maps reaches the same source through the registry, handed the image as the session's source path:
    ///     the registered adapter opens Oblivion PSP's catalog from the image, the tree's entries.
    /// </summary>
    [Fact]
    public async Task TheRegistry_OpensTheImageAsTheTree()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        var token = TestContext.Current.CancellationToken;
        var profile = GameProfiles.For(BethesdaGame.OblivionPsp);
        await using var tree = ClassicWorldAdapters.TryOpen(profile, install.Root, 2);
        await using var image = ClassicWorldAdapters.TryOpen(profile, disc.Image, 2);
        Assert.NotNull(tree);
        Assert.NotNull(image);

        var treeCatalog = await tree.LoadCatalogAsync(token);
        var imageCatalog = await image.LoadCatalogAsync(token);

        OblivionPspDiscTestData.AssertSameCatalog(treeCatalog, imageCatalog, "umd.iso");
    }

    /// <summary>
    ///     An image without the pack opens a source (the root exists), whose catalog load names what is missing: the
    ///     install markers' path, <c>PSP_GAME/USRDIR/GR.ARC</c>, in the image.
    /// </summary>
    [Fact]
    public async Task AnImageWithoutThePack_IsRefusedWhenTheCatalogLoads()
    {
        using var disc = OblivionPspDiscTestData.Disc.Write("umd.iso", BosLevelSceneDiscFixture.Build(
            new Dictionary<string, byte[]> { ["PSP_GAME/PARAM.SFO"] = [0], [OblivionPspDiscTestData.BootPath] = [0] }));
        await using var source = OblivionPspWorldSource.Open(disc.Image);

        var refused = await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));

        Assert.Contains("PSP_GAME/USRDIR/GR.ARC", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file that is no disc image (named <c>.iso</c>, with no volume descriptor) opens a source, whose catalog load
    ///     says the root is neither a directory nor a disc image; a root that does not exist is refused when the source
    ///     opens, as before.
    /// </summary>
    [Fact]
    public async Task AFileThatIsNoDiscImage_IsRefused()
    {
        using var disc = OblivionPspDiscTestData.Disc.Write("umd.iso", new byte[96 * 1024]);
        await using var source = OblivionPspWorldSource.Open(disc.Image);

        var refused = await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));

        Assert.Contains("neither a directory nor a disc image", refused.Message, StringComparison.Ordinal);
        Assert.Throws<DirectoryNotFoundException>(() =>
            OblivionPspWorldSource.Open(Path.Combine(disc.Directory, "missing.iso")));
    }

    /// <summary>
    ///     The source holds the image open from the catalog load until it is disposed, and no longer: on Windows the open
    ///     image cannot be deleted (the control), and once the source is disposed it can.
    /// </summary>
    [Fact]
    public async Task DisposingTheSource_ClosesTheImage()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        var source = OblivionPspWorldSource.Open(disc.Image);
        await using (source)
        {
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
            if (OperatingSystem.IsWindows())
            {
                Assert.Throws<IOException>(() => File.Delete(disc.Image));
            }
        }

        File.Delete(disc.Image);
        Assert.False(File.Exists(disc.Image));
    }
}

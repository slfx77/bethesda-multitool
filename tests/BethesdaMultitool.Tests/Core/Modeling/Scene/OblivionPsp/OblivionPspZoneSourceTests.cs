using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The scene reader's zone container (psp-zone-export) over the world adapter's synthetic UMD tree
///     (<see cref="OblivionPspWorldTestData" />: BootSequence, a registry without a CZone, then the zones Alpha, Beta,
///     Gamma, which offers no view, and Delta, then Delta.txd), its GR.ARC file and its ISO 9660 image.
/// </summary>
public sealed class OblivionPspZoneSourceTests
{
    private static readonly string[] Zones = ["Alpha", "Beta", "Gamma", "Delta"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The entries are the catalog's zones, in its order, and nothing else: BootSequence (a 0x071C registry declaring
    ///     only CHud) and Delta.txd are not listed. Near miss N1 ("the first chunk is 0x071C") would list BootSequence.
    /// </summary>
    [Fact]
    public async Task ListsZonesOnly()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        await using var zones = OblivionPspZoneSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);

        var paths = await Paths(zones);

        Assert.Equal(Zones.Order(StringComparer.Ordinal), paths.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("BootSequence", paths);
        Assert.DoesNotContain("Delta.txd", paths);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await ReadAsync(zones, "BootSequence"));
        var alpha = await ReadAsync(zones, "alpha");
        Assert.Equal(0x1C, alpha[0]);
        await Assert.ThrowsAsync<ArgumentException>(async () => await zones.OpenReadAsync(
            new AssetReference("another-source", "Alpha"), Token));
    }

    /// <summary>
    ///     The tree, its GR.ARC file and its ISO image list the same zones; a Brotherhood of Steel-shaped ISO (no GR.ARC), a
    ///     plain file and a directory without a pack open no zone container (null), so the shell keeps its other sources.
    /// </summary>
    [Fact]
    public async Task SameRootThreeForms()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        using var bos = OblivionPspDiscTestData.Disc.Write("bos.iso",
            BosLevelSceneDiscFixture.Build(BosLevelSceneFixture.Files()));
        var pack = Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC");
        var plain = Path.Combine(disc.Directory, "plain.bin");
        await File.WriteAllBytesAsync(plain, new byte[4096], Token);

        await using var tree = OblivionPspZoneSource.TryOpen(install.Root);
        await using var file = OblivionPspZoneSource.TryOpen(pack);
        await using var image = OblivionPspZoneSource.TryOpen(disc.Image);

        Assert.NotNull(tree);
        Assert.NotNull(file);
        Assert.NotNull(image);
        var expected = await Paths(tree);
        Assert.Equal(expected, await Paths(file));
        Assert.Equal(expected, await Paths(image));
        Assert.Null(OblivionPspZoneSource.TryOpen(bos.Image));
        Assert.Null(OblivionPspZoneSource.TryOpen(plain));
        Assert.Null(OblivionPspZoneSource.TryOpen(disc.Directory));
    }

    /// <summary>
    ///     Every zone with a view reads to exactly the document the 3D view draws, from each form: the model JSON
    ///     (<see cref="ModelDocumentJsonWriter" />) of <see cref="OblivionPspZoneSource.BuildModel" /> equals the world
    ///     source's for the same root, byte for byte. The pack-wide read shows: Alpha's moss, held only by Beta and Delta,
    ///     says so ("only Beta, Delta"), where an entry-only read (no Elsewhere index) says no other zone holds it. Gamma,
    ///     which offers no view, is refused with its reason.
    /// </summary>
    [Fact]
    public async Task BuildModel_EqualsTheViewsDocument()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        var pack = Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC");
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        foreach (var root in new[] { install.Root, pack, disc.Image })
        {
            await using var zones = OblivionPspZoneSource.Open(root, OblivionPspPersistentStreamTable.Retail);
            await using var world = OblivionPspWorldSource.Open(root, 0, OblivionPspPersistentStreamTable.Retail);
            await world.LoadCatalogAsync(Token);
            foreach (var name in new[] { "Alpha", "Beta", "Delta" })
            {
                var read = zones.BuildModel(name, Token);
                var view = await world.LoadModelAsync(OblivionPspWorldIds.Zone(name), Token);
                Assert.NotNull(view);
                Assert.Equal(Json(view), Json(read.Document));
                Assert.Equal(view.SourceIdentity, read.Document.SourceIdentity);
            }

            var alpha = zones.BuildModel("Alpha", Token).Document;
            Assert.Contains(alpha.Diagnostics, diagnostic =>
                diagnostic.Message.Resolve(strings).Contains("only Beta, Delta", StringComparison.Ordinal));
            var refused = Assert.Throws<NotSupportedException>(() => zones.BuildModel("Gamma", Token));
            Assert.Contains("offers no 3D view", refused.Message, StringComparison.Ordinal);
            Assert.Throws<FileNotFoundException>(() => zones.BuildModel("BootSequence", Token));
        }
    }

    private static async Task<List<string>> Paths(OblivionPspZoneSource zones)
    {
        var paths = new List<string>();
        await foreach (var entry in zones.EnumerateAsync(cancellationToken: Token))
        {
            paths.Add(entry.Reference.Path);
        }

        return paths;
    }

    private static async Task<byte[]> ReadAsync(OblivionPspZoneSource zones, string path)
    {
        await using var stream = await zones.OpenReadAsync(
            new AssetReference(zones.Id, path), Token);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        return output.ToArray();
    }
}

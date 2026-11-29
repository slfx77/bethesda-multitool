using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     A capture's install markers hashed under a tree and inside a disc image root (psp-zone-export,
///     <see cref="ClassicCaptureMarkers" />), over the synthetic Oblivion PSP tree with its boot executable and its ISO
///     9660 image.
/// </summary>
public sealed class ClassicCaptureMarkersTests
{
    private const long Bound = 256L * 1024 * 1024;

    private static readonly string[] _stormholdMarkerMembers = ["ESGame.class", "charin.dat", "monsterfilenamesin.dat"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IReadOnlyList<string> Markers => GameProfiles.For(BethesdaGame.OblivionPsp).InstallMarkers;

    /// <summary>
    ///     The image's members hash as the tree's files: the same marker count, lengths and digests, and the same paths
    ///     relative to the install root (PSP_GAME\PARAM.SFO and so on, as the receipt compares them). Near miss: the old
    ///     rule (files under the root) finds nothing under an image root, three absent markers, which a non-image file
    ///     root still gives.
    /// </summary>
    [Fact]
    public async Task ImageMembers_HashAsTheTree()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);

        var tree = await ClassicCaptureMarkers.HashAsync(Markers, install.Root, ArchiveReader.Opener, Bound, Token);
        var image = await ClassicCaptureMarkers.HashAsync(Markers, disc.Image, ArchiveReader.Opener, Bound, Token);

        Assert.Equal(3, tree.Count);
        Assert.All(tree, static marker => Assert.NotNull(marker.Sha256));
        Assert.Equal(tree.Select(static marker => (marker.Length, marker.Sha256)),
            image.Select(static marker => (marker.Length, marker.Sha256)));
        Assert.Equal(tree.Select(marker => Path.GetRelativePath(install.Root, marker.Path)),
            image.Select(marker => Path.GetRelativePath(disc.Image, marker.Path)));
        Assert.Equal(Path.Combine("PSP_GAME", "PARAM.SFO"), Path.GetRelativePath(disc.Image, image[0].Path));
        Assert.All(image, static marker => Assert.NotNull(marker.ImageMember));
        Assert.All(tree, static marker => Assert.Null(marker.ImageMember));

        var plain = Path.Combine(disc.Directory, "plain.bin");
        await File.WriteAllBytesAsync(plain, new byte[4096], Token);
        var absent = await ClassicCaptureMarkers.HashAsync(Markers, plain, ArchiveReader.Opener, Bound, Token);
        Assert.All(absent, static marker => Assert.Equal(ClassicCaptureMarkers.AbsentNote, marker.Note));
    }

    /// <summary>
    ///     Daggerfall's markers (DF-DEMO-DETECT): a retail-shaped tree resolves two entries to ARENA2\MAPS.BSA and is
    ///     hashed once a file, two records as before the demo markers existed; a tree shaped like a 1995 demo (no
    ///     MAPS.BSA) resolves its three entries to three files. Near miss: one record a marker entry gives three
    ///     records on retail, which refuses every Daggerfall receipt accepted before.
    /// </summary>
    [Fact]
    public async Task DaggerfallMarkers_HashEachFileOnce()
    {
        var markers = GameProfiles.For(BethesdaGame.Daggerfall).InstallMarkers;
        var root = Directory.CreateTempSubdirectory("bmt-capture-df-markers-").FullName;
        try
        {
            var retail = Path.Combine(root, "retail");
            var demo = Path.Combine(root, "demo");
            string[] retailFiles = [@"ARENA2\ARCH3D.BSA", @"ARENA2\MAPS.BSA", @"ARENA2\TEXT.RSC", "FALL.EXE"];
            string[] demoFiles = [@"ARENA2\ARCH3D.BSA", @"ARENA2\TEXT.RSC", "FALL.EXE"];
            foreach (var file in retailFiles)
            {
                await WriteMarkerAsync(retail, file);
            }

            foreach (var file in demoFiles)
            {
                await WriteMarkerAsync(demo, file);
            }

            var retailHashed =
                await ClassicCaptureMarkers.HashAsync(markers, retail, ArchiveReader.Opener, Bound, Token);
            var demoHashed = await ClassicCaptureMarkers.HashAsync(markers, demo, ArchiveReader.Opener, Bound, Token);

            Assert.Equal(new[] { Native(@"ARENA2\ARCH3D.BSA"), Native(@"ARENA2\MAPS.BSA") },
                retailHashed.Select(marker => Path.GetRelativePath(retail, marker.Path)));
            Assert.Equal(new[] { Native(@"ARENA2\ARCH3D.BSA"), Native(@"ARENA2\TEXT.RSC"), "FALL.EXE" },
                demoHashed.Select(marker => Path.GetRelativePath(demo, marker.Path)));
            Assert.All(retailHashed.Concat(demoHashed), static marker => Assert.NotNull(marker.Sha256));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        static string Native(string path) => path.Replace('\\', Path.DirectorySeparatorChar);

        static async Task WriteMarkerAsync(string root, string relative)
        {
            var path = Path.Combine(root, Native(relative));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, new byte[] { 1, 2, 3 }, Token);
        }
    }

    /// <summary>
    ///     A Stormhold JAR's members hash as the folder it was unpacked into (travels-3d): the same lengths, digests and
    ///     relative paths, each marker naming its JAR entry. Controls: a zip no profile names stays absent; a JAR rewritten
    ///     with one charin.dat byte changed (same length) fails the final check.
    /// </summary>
    /// <returns>Completion after unchanged and modified JAR members have been checked.</returns>
    [Fact]
    public async Task JarMembers_HashAsTheUnpackedFolder()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        files["ESGame.class"] = [0x01, 0x02, 0x03];
        files["charin.dat"] = [0x04, 0x05, 0x06, 0x07];
        using var jar = TravelsWorldTestData.WriteJar(files);
        using var tree = TravelsWorldTestData.WriteDirectory(files);
        var markers = GameProfiles.For(BethesdaGame.Stormhold).InstallMarkers;

        var fromTree = await ClassicCaptureMarkers.HashAsync(markers, tree.Root, ArchiveReader.Opener, Bound, Token);
        var fromJar = await ClassicCaptureMarkers.HashAsync(markers, jar.Root, ArchiveReader.Opener, Bound, Token);

        Assert.Equal(3, fromJar.Count);
        Assert.All(fromJar, static marker => Assert.NotNull(marker.Sha256));
        Assert.Equal(fromTree.Select(static marker => (marker.Length, marker.Sha256)),
            fromJar.Select(static marker => (marker.Length, marker.Sha256)));
        Assert.Equal(fromTree.Select(marker => Path.GetRelativePath(tree.Root, marker.Path)),
            fromJar.Select(marker => Path.GetRelativePath(jar.Root, marker.Path)));
        Assert.Equal(_stormholdMarkerMembers, fromJar.Select(static marker => marker.ImageMember));
        await ClassicCaptureMarkers.VerifyUnchangedAsync(fromJar, ArchiveReader.Opener, Bound, Token);

        using var foreign = TravelsWorldTestData.WriteJar(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["readme.txt"] = [0x41]
        });
        var absent = await ClassicCaptureMarkers.HashAsync(markers, foreign.Root, ArchiveReader.Opener, Bound, Token);
        Assert.All(absent, static marker => Assert.Equal(ClassicCaptureMarkers.AbsentNote, marker.Note));

        files["charin.dat"] = [0x04, 0x05, 0x06, 0x08];
        using var changed = TravelsWorldTestData.WriteJar(files);
        File.Copy(changed.Root, jar.Root, overwrite: true);
        await Assert.ThrowsAsync<IOException>(() =>
            ClassicCaptureMarkers.VerifyUnchangedAsync(fromJar, ArchiveReader.Opener, Bound, Token));
    }

    /// <summary>
    ///     A member that changes during the capture fails the final check: the image rewritten with one PARAM.SFO byte
    ///     changed (same length) throws IOException; the unchanged image passes. A marker over the bound is noted, not
    ///     hashed.
    /// </summary>
    [Fact]
    public async Task VerifyUnchanged_DetectsAChangedMember()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        var markers = await ClassicCaptureMarkers.HashAsync(Markers, disc.Image, ArchiveReader.Opener, Bound, Token);
        await ClassicCaptureMarkers.VerifyUnchangedAsync(markers, ArchiveReader.Opener, Bound, Token);

        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x47]);
        await File.WriteAllBytesAsync(disc.Image, Image(install.Root), Token);

        await Assert.ThrowsAsync<IOException>(() =>
            ClassicCaptureMarkers.VerifyUnchangedAsync(markers, ArchiveReader.Opener, Bound, Token));
        var bounded = await ClassicCaptureMarkers.HashAsync(Markers, disc.Image, ArchiveReader.Opener, 2, Token);
        Assert.All(bounded, static marker => Assert.Null(marker.Sha256));
        Assert.Contains(bounded, static marker => marker.Note is { } note && note.StartsWith("larger than",
            StringComparison.Ordinal));
    }

    private static byte[] Image(string root)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            files[Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')] = File.ReadAllBytes(path);
        }

        return BosLevelSceneDiscFixture.Build(files);
    }
}

using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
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

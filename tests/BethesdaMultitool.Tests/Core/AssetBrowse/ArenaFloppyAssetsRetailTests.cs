using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): Explore's session over the original v1.04 floppy release (Disk 1's image, opened as
///     <see cref="ExploreSourcePlanner" /> and <see cref="BethesdaBrowseSource" /> open it) shows GLOBAL.BSA's creature and
///     NPC sprites and its sound effects exactly as its session over the Steam install shows them. The two releases ship
///     the same GLOBAL.BSA (MD5 pinned below, measured on both) and the test proves the same PAL.COL, so any difference is
///     the route's: an installer whose sprites found no palette, or whose GLOBAL.BSA stayed an unopened archive, fails.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaFloppyAssetsRetailTests
{
    /// <summary>GLOBAL.BSA of the v1.04 floppy release, of the CD (v1.07) and of the Steam install (16,802,136 bytes).</summary>
    private const string GlobalBsaMd5 = "397de2bfc678e98347a8727b35299406";

    [Theory]
    [InlineData("GOBLIN1.CFA")] // a creature
    [InlineData("WRAITH1.CFA")] // a ghost: its shading entries rewritten after the palette resolves
    [InlineData("01BARWLK.CFA")] // a walking NPC
    public async Task Disk1SpriteDecodesAsTheSteamInstallDecodesIt(string name)
    {
        await using var floppy = OpenFloppy();
        using var steam = OpenSteam();
        AssertSameArchiveAndPalette(floppy, steam);
        var expected = AssetImageDecoding.TryDecodeFrames(steam, Find(steam.Root, name));
        var node = Find(floppy.Session.Root, name);
        Assert.Equal(name, node.VirtualPath, ignoreCase: true);
        var frames = AssetImageDecoding.TryDecodeFrames(floppy.Session, node);
        Assert.NotNull(expected);
        Assert.NotNull(frames);
        Assert.Equal(expected.Count, frames.Count);
        for (var index = 0; index < frames.Count; index++)
        {
            Assert.Equal(expected[index].Label, frames[index].Label);
            Assert.Equal((expected[index].Width, expected[index].Height), (frames[index].Width, frames[index].Height));
            Assert.Equal(expected[index].Rgba, frames[index].Rgba);
        }
    }

    [Theory]
    [InlineData("GHOST.VOC")]
    [InlineData("LICH.VOC")]
    [InlineData("DRIP1.VOC")]
    public async Task Disk1SoundPlaysAsTheSteamInstallPlaysIt(string name)
    {
        await using var floppy = OpenFloppy();
        using var steam = OpenSteam();
        AssertSameArchiveAndPalette(floppy, steam);
        var token = TestContext.Current.CancellationToken;
        var expected = AssetAudioSource.TryLoad(steam, Find(steam.Root, name), token);
        var node = Find(floppy.Session.Root, name);
        Assert.True(AssetAudioSource.CanPlay(node));
        var sound = AssetAudioSource.TryLoad(floppy.Session, node, token);
        Assert.NotNull(expected);
        Assert.NotNull(sound);
        Assert.True(expected.Value.SampleRate > 0);
        Assert.Equal(expected.Value.SampleRate, sound.Value.SampleRate);
        Assert.Equal(expected.Value.Channels, sound.Value.Channels);
        Assert.Equal(expected.Value.Riff, sound.Value.Riff);
    }

    /// <summary>The Maps pane opens its world over the session's profile and source path: Arena's, and the image itself.</summary>
    [Fact]
    public async Task Disk1SessionCarriesTheArenaWorldAdapterAndItsOwnPath()
    {
        await using var floppy = OpenFloppy();
        Assert.Equal(Path.GetFullPath(RealAssetPaths.Classics.ArenaFloppyImage(1)!), floppy.Session.SourcePath);
        Assert.NotNull(ClassicWorldAdapters.Find(floppy.Session.Profile));
        Assert.IsType<ArenaInstallerFileSystem>(floppy.Session.FileSystem);
    }

    /// <summary>Disk 1's image opened as Explore opens it, with the content sniff.</summary>
    private static BethesdaBrowseSource OpenFloppy()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disk1 = RealAssetPaths.Classics.ArenaFloppyImage(1);
        Assert.SkipWhen(disk1 is null, RealAssetPaths.SkipMessage("Arena v1.04 floppy Disk 1"));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(disk1, token);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        var floppy = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        Assert.Equal(BethesdaGame.Arena, floppy.Session.Profile?.Game);
        return floppy;
    }

    /// <summary>The Steam install opened as Explore opens a classic install folder.</summary>
    private static AssetBrowseSession OpenSteam()
    {
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return AssetBrowseSession.TryOpenGameRoot(root, true, TestContext.Current.CancellationToken)
               ?? throw new InvalidOperationException("The Steam install did not open as an Arena install.");
    }

    /// <summary>The two sources hold the same GLOBAL.BSA (the pinned MD5) and the same PAL.COL.</summary>
    private static void AssertSameArchiveAndPalette(BethesdaBrowseSource floppy, AssetBrowseSession steam)
    {
        var global = floppy.Session.FileSystem.TryReadAllBytes("GLOBAL.BSA");
        Assert.NotNull(global);
        Assert.Equal(GlobalBsaMd5, Md5(global));
        var steamGlobal = steam.FileSystem.TryReadAllBytes("GLOBAL.BSA");
        Assert.NotNull(steamGlobal);
        Assert.Equal(GlobalBsaMd5, Md5(steamGlobal));
        Assert.Equal(steam.FileSystem.TryReadAllBytes("PAL.COL"), floppy.Session.FileSystem.TryReadAllBytes("PAL.COL"));
    }

    // MD5 here is a FILE IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes)
    {
        return Convert.ToHexStringLower(MD5.HashData(bytes));
    }
#pragma warning restore CA5351

    /// <summary>The first node named <paramref name="name" />, depth first.</summary>
    private static AssetNode Find(AssetNode root, string name)
    {
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Children.Count == 0 && node.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        throw new InvalidOperationException($"No node named {name} in the browse tree.");
    }
}

using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in parity between the two routes into the shared sprite pipeline over retail classic
///     installs (<c>RUN_BUCKET_B=1</c>): the Explore browser (<see cref="AssetImageDecoding" />, the
///     path both the gallery thumbnail and the preview take, over the install opened as a game root)
///     and <c>sprite render</c> (<c>SpriteRenderPipeline.Decode</c> on the same file on disk). The
///     same file must come out as the same frames, labels and pixels.
///     <para>
///         Daggerfall is the case that diverged: the browser never passed a game, so .IMG/.CIF/.RCI
///         and SKYnn.DAT fell back to Arena's decoders while the CLI read ART_PAL.COL beside the
///         file and used Daggerfall's. On the old route the TMAP/NITE/FMAP/DANK/CHGN/WEAPON/BUTTONS/
///         MOON/SKY rows fail (the CLI also refused MOON00I0.CFA outright); TEXTURE.002 (decided by
///         its name) and BANK00I0.IMG (a headered raw IMG both readers happen to agree on) pass on
///         either route and are kept as in-theory controls. The Arena rows are the control that the
///         hint changes nothing for Arena.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicBrowserCliParityRetailTests
{
    [Theory]
    [InlineData("TEXTURE.002")] // a texture set: decided by its name on both routes
    [InlineData("BANK00I0.IMG")] // headered IMG, ART_PAL.COL
    [InlineData("TMAP00I0.IMG")] // headerless 320x200, MAP.PAL
    [InlineData("NITE00I0.IMG")] // headerless 512x219, NIGHTSKY.COL
    [InlineData("FMAP0I05.IMG")] // FMAP_PAL.COL
    [InlineData("DANK02I0.IMG")] // headerless 320x215, DANKBMAP.COL
    [InlineData("CHGN00I0.IMG")] // headerless fullscreen with its own embedded palette
    [InlineData("WEAPON01.CIF")] // weapon animation
    [InlineData("BUTTONS.RCI")] // headerless RCI records
    [InlineData("MOON00I0.CFA")] // the shared XnGine CFA format
    [InlineData("SKY01.DAT")] // sky set, one palette per frame
    public void Daggerfall_BrowserAndCli_DecodeIdentically(string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var file = Path.Combine(arena2, fileName);
        Assert.SkipWhen(!File.Exists(file), RealAssetPaths.SkipMessage(fileName));
        var installRoot = Directory.GetParent(arena2)!.FullName;

        using var session = AssetBrowseSession.TryOpenGameRoot(installRoot);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);

        AssertSameFrames(
            SpriteRenderPipeline.Decode(file, null),
            AssetImageDecoding.TryDecodeFrames(session, FindNode(session.Root, fileName)),
            ClassicSpriteGame.Daggerfall);
    }

    [Theory]
    [InlineData("NOAK1.IMG")]
    [InlineData("TITLE.IMG")]
    [InlineData("FACES00.CIF")]
    [InlineData("GOBLIN1.CFA")]
    [InlineData("CASA.SET")]
    public void Arena_BrowserAndCli_DecodeIdentically(string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));

        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);

        // `sprite render` on the loose file when there is one (loose shadows GLOBAL.BSA), else on
        // the archive entry, exactly as the merged filesystem resolves it for the browser.
        var loose = Path.Combine(root, fileName);
        var cli = File.Exists(loose)
            ? SpriteRenderPipeline.Decode(loose, null)
            : SpriteRenderPipeline.Decode(Path.Combine(root, "GLOBAL.BSA"), fileName);

        AssertSameFrames(cli, AssetImageDecoding.TryDecodeFrames(session, FindNode(session.Root, fileName)), ClassicSpriteGame.Arena);
    }

    private static void AssertSameFrames(
        SpriteRenderPipeline.DecodedFrames cli, IReadOnlyList<AssetImageFrame>? browser, ClassicSpriteGame expectedGame)
    {
        Assert.Equal(expectedGame, cli.Game);
        Assert.NotNull(browser);
        Assert.Equal(cli.Frames.Count, browser.Count);
        for (var i = 0; i < browser.Count; i++)
        {
            Assert.Equal(cli.Frames[i].Label, browser[i].Label);
            Assert.Equal((cli.Frames[i].Texture.Width, cli.Frames[i].Texture.Height), (browser[i].Width, browser[i].Height));
            Assert.Equal(cli.Frames[i].Texture.Pixels, browser[i].Rgba);
        }
    }

    /// <summary>The first picture node named <paramref name="name" />, depth first.</summary>
    private static AssetNode FindNode(AssetNode root, string name)
    {
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && AssetThumbnailSource.CanRender(node))
            {
                return node;
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        throw new InvalidOperationException($"No picture node named {name} in the browse tree.");
    }
}

using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The command line's route to the FALL.EXE table (`sprite render` and `sprite info` decode from disk): the table
///     needs its own evidence of Daggerfall besides the resolved game, which names Daggerfall wherever ART_PAL.COL sits
///     beside a file (Redguard's 3dart folder holds one beside its own TEXTURE.nnn sets). The evidence is `-g
///     daggerfall` or the file's folder being a Daggerfall install's ARENA2 by ClassicGameLocator's markers
///     (ARENA2\ARCH3D.BSA or ARENA2\PACKED.DAT, and ARENA2\MAPS.BSA, under the parent). And a PNG `sprite render`
///     writes keeps alpha 0 with the palette entry's RGB. Every folder is made under a unique folder in the temporary
///     folder and removed in a finally.
/// </summary>
public sealed class SpriteIndexZeroFolderTests
{
    private static readonly DaggerfallTextureDraw[] OneFlat = [DaggerfallTextureDraw.Flat];

    /// <summary>
    ///     A Redguard-shaped install (WORLD.INI and ENGLISH.RTX at the root; 3dart holding ART_PAL.COL, a .ROB and
    ///     TEXTURE.176, no ARENA2): the decode resolves Daggerfall from ART_PAL.COL as before, but the set gets no
    ///     draws and stays opaque. Near miss: the table trusted to the resolved game alone (the reviewer measured 116
    ///     of Redguard's 416 sets in the flat list).
    /// </summary>
    [Fact]
    public void ARedguardShapedFolderGetsNoDraws()
    {
        var root = NewRoot();
        try
        {
            Touch(root, "WORLD.INI");
            Touch(root, "ENGLISH.RTX");
            var path = WriteSet(Path.Combine(root, "3dart"));
            Touch(Path.Combine(root, "3dart"), "ISLAND.ROB");

            var decoded = SpriteRenderPipeline.Decode(path, null);

            Assert.Equal(ClassicSpriteGame.Daggerfall, decoded.Game);
            Assert.Null(decoded.TextureDraws);
            Assert.Equal(255, Assert.Single(decoded.Frames).Texture.Pixels[3]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     The same folder with `-g daggerfall` (the caller's explicit evidence) gets the flat draw: index 0 alpha 0.
    ///     Near miss: the explicit game ignored.
    /// </summary>
    [Fact]
    public void AnExplicitDaggerfallGameAppliesTheTable()
    {
        var root = NewRoot();
        try
        {
            var path = WriteSet(Path.Combine(root, "3dart"));
            Touch(Path.Combine(root, "3dart"), "ISLAND.ROB");

            var decoded = SpriteRenderPipeline.Decode(path, null, null, ClassicSpriteGame.Daggerfall);

            Assert.Equal(OneFlat, decoded.TextureDraws);
            Assert.Equal(0, Assert.Single(decoded.Frames).Texture.Pixels[3]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     TEXTURE.176 in a Daggerfall install's ARENA2 (ARCH3D.BSA and MAPS.BSA beside it, the locator's markers under
    ///     the parent) gets the flat draw with no option; the same two files copied to a plain folder get none. Near
    ///     misses: the folder rule climbing to any ancestor; a copy anywhere taken for an install.
    /// </summary>
    [Fact]
    public void ADaggerfallDataRootAppliesTheTableAndACopyDoesNot()
    {
        var root = NewRoot();
        try
        {
            var arena2 = Path.Combine(root, "DAGGER", "ARENA2");
            var installed = WriteSet(arena2);
            Touch(arena2, "ARCH3D.BSA");
            Touch(arena2, "MAPS.BSA");
            var copy = WriteSet(Path.Combine(root, "copy"));

            var fromInstall = SpriteRenderPipeline.Decode(installed, null);
            var fromCopy = SpriteRenderPipeline.Decode(copy, null);

            Assert.Equal(OneFlat, fromInstall.TextureDraws);
            Assert.Equal(0, Assert.Single(fromInstall.Frames).Texture.Pixels[3]);
            Assert.Null(fromCopy.TextureDraws);
            Assert.Equal(255, Assert.Single(fromCopy.Frames).Texture.Pixels[3]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     `sprite render` writes the see-through texel as alpha 0 with palette entry 0's RGB (7, 8, 9) kept, read back
    ///     from the PNG it wrote into a folder nested two levels down; the near-black index 1 stays (1, 1, 1, 255).
    ///     Near misses: a writer that zeroes RGB under alpha 0 (then PACKAGE.md's "RGB kept" is false for the PNG) or
    ///     drops alpha. Only a build settles whether the PNG encoder keeps the RGB; if it does not, this pins what it
    ///     writes after the change and the package's words follow.
    /// </summary>
    [Fact]
    public async Task ARenderedPngKeepsAlphaZeroAndTheEntrysColor()
    {
        var root = NewRoot();
        try
        {
            var input = WriteSet(root);
            var output = Path.Combine(root, "render", "frames");

            var result = await SpriteRenderPipeline.RenderAsync(input, null, output, null, ClassicSpriteGame.Daggerfall,
                cancellationToken: TestContext.Current.CancellationToken);

            var png = await File.ReadAllBytesAsync(Assert.Single(result.Frames).Path,
                TestContext.Current.CancellationToken);
            var pixels = PngImageDecoder.Decode(png).Pixels;
            Assert.Equal(0, pixels[3]);
            Assert.Equal(7, pixels[0]);
            Assert.Equal(8, pixels[1]);
            Assert.Equal(9, pixels[2]);
            Assert.Equal(1, pixels[4]);
            Assert.Equal(255, pixels[7]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-sprite-alpha-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    /// <summary>Writes the four-texel TEXTURE.176 and its ART_PAL.COL into <paramref name="folder" />.</summary>
    private static string WriteSet(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "TEXTURE.176");
        File.WriteAllBytes(path, SpriteIndexZeroFixtures.FourTexelSet());
        File.WriteAllBytes(Path.Combine(folder, SpriteIndexZeroFixtures.PaletteName), SpriteIndexZeroFixtures.ArtPal());
        return path;
    }

    private static void Touch(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name), []);
    }
}

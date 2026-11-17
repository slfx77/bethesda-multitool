using BethesdaMultitool.CLI.Commands.Sprite;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The one line `sprite info` adds: what Explore &gt; Assets plays for the file, through the decode `sprite render`
///     takes (palette included), in the same words as the pane's status line. A decode that fails (no palette) prints
///     no line, so the frame table still stands alone.
/// </summary>
public sealed class SpriteInfoPlaybackTests : IDisposable
{
    private static readonly string[] FrmLines =
    [
        "Playback in Explore > Assets: 2 sequence(s) of two or more frames, looping; frames bottom-centered, their " +
        "stored offsets not applied (ours)",
        "  2 sequence(s) at 12 frames per second, the file's own rate, played as the game's 83 ms a frame"
    ];

    private static readonly string[] TextureLines =
    [
        "Playback in Explore > Assets: 2 sequence(s) of two or more frames, looping; frames placed at their stored " +
        "offsets",
        "  1 sequence(s) at 142 units a frame of the game's clock, about 6.9 frames a second",
        "  1 sequence(s) at 514 units a frame of the game's clock, about 1.9 frames a second"
    ];

    private static readonly string[] SignSetIndexZeroLines =
    [
        "23 frame(s): Index 0 is palette entry 0: the game draws this set on model faces or the ground.",
        "2 frame(s): Index 0 is see-through, as on the game's flat; on its sign model the game draws it as a color, " +
        "palette entry 0."
    ];

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bmt-sprite-info-playback-");

    /// <inheritdoc />
    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    /// <summary>
    ///     The 12 fps fixture beside a COLOR.PAL: two sequences of three frames at the file's own rate,
    ///     bottom-centered: the summary line and one rate line. Near miss: counting one-frame sequences, or naming
    ///     our rate where the file stores one.
    /// </summary>
    [Fact]
    public void TheLineNamesTheSequencesTheRateAndThePlacement()
    {
        var path = WriteFrm();
        File.WriteAllBytes(Path.Combine(_folder.FullName, "COLOR.PAL"), SpriteAnimationFixtures.ColorPal());

        var lines = SpriteCommand.DescribePlayback(path, null, ClassicSpriteGame.Auto);

        Assert.Equal(FrmLines, lines);
    }

    /// <summary>Without its palette the decode fails, and the line is left out; the command does not fail.</summary>
    [Fact]
    public void AFailedDecodePrintsNoLine()
    {
        var path = WriteFrm();

        Assert.Null(SpriteCommand.DescribePlayback(path, null, ClassicSpriteGame.Auto));
    }

    /// <summary>
    ///     A TEXTURE.nnn whose two records store periods 142 and 514: one rate line per period, each naming its number.
    ///     Near misses: one rate line for the file (one animation-wide rate); the periods dropped.
    /// </summary>
    [Fact]
    public void EachStoredPeriodHasItsOwnLine()
    {
        var path = Path.Combine(_folder.FullName, SpriteAnimationFixtures.TextureName);
        File.WriteAllBytes(path, SpriteAnimationFixtures.Texture(142, 514));
        File.WriteAllBytes(Path.Combine(_folder.FullName, "ART_PAL.COL"), SpriteAnimationFixtures.ColorPal());

        Assert.Equal(TextureLines, SpriteCommand.DescribePlayback(path, null, ClassicSpriteGame.Auto));
    }

    /// <summary>
    ///     The index-0 lines (SPRITE-ALPHA) of a 25-record sign set beside its ART_PAL.COL with `-g daggerfall` (the
    ///     temporary folder is no Daggerfall install, so the explicit game is the table's evidence), through the decode
    ///     `sprite render` takes: one line per distinct draw in first-appearance order with its frame count, 23 face
    ///     frames (records 0 to 20, 22, 23) then the 2 both-ways records 21 and 24, in the preview's words. Without the
    ///     evidence (Auto in a plain folder) there is no line, and a file that is not a TEXTURE set prints none. Near
    ///     misses: one line per frame; one line for the whole set; a per-set rule for 53 (one line of 25); the table
    ///     applied on ART_PAL.COL's word alone.
    /// </summary>
    [Fact]
    public void ATextureSetNamesWhatIndexZeroIsPerDraw()
    {
        var path = Path.Combine(_folder.FullName, "TEXTURE.053");
        File.WriteAllBytes(path, SpriteIndexZeroFixtures.SignSet());
        File.WriteAllBytes(Path.Combine(_folder.FullName, SpriteIndexZeroFixtures.PaletteName),
            SpriteIndexZeroFixtures.ArtPal());
        var frm = WriteFrm();
        File.WriteAllBytes(Path.Combine(_folder.FullName, "COLOR.PAL"), SpriteAnimationFixtures.ColorPal());

        Assert.Equal(SignSetIndexZeroLines,
            SpriteCommand.DescribeIndexZero(path, null, ClassicSpriteGame.Daggerfall));
        Assert.Null(SpriteCommand.DescribeIndexZero(path, null, ClassicSpriteGame.Auto));
        Assert.Null(SpriteCommand.DescribeIndexZero(frm, null, ClassicSpriteGame.Auto));
    }

    /// <summary>
    ///     `sprite info` decodes for the index-0 lines only a file named TEXTURE.nnn: the entry's own name inside an
    ///     archive, else the loose file's. The absence of the decode itself has no observable output (a decode of an
    ///     FRM would also yield no line), so the predicate it consults first is pinned. Near misses: the archive's name
    ///     read for an entry (both directions), a name test that is not TEXTURE's.
    /// </summary>
    /// <param name="input">The input path.</param>
    /// <param name="entry">The entry, or null.</param>
    /// <param name="named">Whether the described file is a TEXTURE.nnn by name.</param>
    [Theory]
    [InlineData(@"C:\DF\ARENA2\TEXTURE.176", null, true)]
    [InlineData(@"C:\FALLOUT\SOMEART.FRM", null, false)]
    [InlineData(@"C:\ARCHIVE.BSA", @"sub\TEXTURE.053", true)]
    [InlineData(@"C:\TEXTURE.176", "SOMEART.FRM", false)]
    public void OnlyATextureNameIsDecodedForTheLines(string input, string? entry, bool named)
    {
        Assert.Equal(named, SpriteCommand.NamesATextureSet(input, entry));
    }

    private string WriteFrm()
    {
        var path = Path.Combine(_folder.FullName, SpriteAnimationFixtures.FrmName);
        File.WriteAllBytes(path, SpriteAnimationFixtures.Frm(12));
        return path;
    }
}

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
        "  2 sequence(s) at 12 frames per second, the file's own rate"
    ];

    private static readonly string[] TextureLines =
    [
        "Playback in Explore > Assets: 2 sequence(s) of two or more frames, looping; frames placed at their stored " +
        "offsets",
        "  1 sequence(s) at 10 frames per second, our rate: the record stores a frame period of 142, which the game " +
        "divides its timer by; the timer's unit is not read, so the period is not applied",
        "  1 sequence(s) at 10 frames per second, our rate: the record stores a frame period of 514, which the game " +
        "divides its timer by; the timer's unit is not read, so the period is not applied"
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

    private string WriteFrm()
    {
        var path = Path.Combine(_folder.FullName, SpriteAnimationFixtures.FrmName);
        File.WriteAllBytes(path, SpriteAnimationFixtures.Frm(12));
        return path;
    }
}

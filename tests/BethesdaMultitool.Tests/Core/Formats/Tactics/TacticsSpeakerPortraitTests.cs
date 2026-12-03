using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using S = BethesdaMultitool.Tests.Core.Formats.Tactics.TacticsSpeakerFixtures;
using T = BethesdaMultitool.Tests.Core.Formats.Tactics.TacticsSpeechFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     The speech window's portrait rules (TAC-SPEAKER-PICTURE, TacticsSpeakerPortrait and TacticsUnitDisplayNames):
///     the green tint in float32 with truncation, the picture's path (as stored, <c>.zar</c>, <c>.png</c>, ignoring
///     case), the speakers' Display Name keys, which node shows a picture, and the picture's pixels. Every pin comes
///     from the design's d01 script (an independent float32 emulation and ZAR walk, its output
///     TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE/design/out/d01_pins.out.txt), never from the code under
///     test.
/// </summary>
public sealed class TacticsSpeakerPortraitTests
{
    private const string TableSha256 = "2305c2f25b724fe3c6cc3598a4524f9849c2f6dd95c4624dc002fb91725bd1e3";

    private static readonly byte[] AnyBytes = [1];

    private static readonly string[] OctaviusKeys = ["CORE_QMOctavius"];

    private static readonly string[] KerrKeys = ["CORE_Mis23_merchantKerr", "CORE_mis23_merchantKerr"];

    private static readonly string[] TwinKeys = ["CORE_a", "CORE_b"];

    private static readonly string[] WanderKeys = ["CORE_bosElder", "CORE_bosScribe"];

    private static readonly string[] ElderKeys = ["CORE_bosElder"];

    private static readonly string[] LostSpeakers = ["Nobody"];

    private static readonly string[] BossKeys = ["CORE_boss"];

    private static readonly string[] TalkerKeys = ["CORE_talker"];

    /// <summary>A 513 x 1 row: eight transparent runs of 63 and one of 9.</summary>
    private static readonly byte[] WideBlock = [0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0x24];

    /// <summary>A 512 x 1 row: eight transparent runs of 63 and one of 8.</summary>
    private static readonly byte[] WidestBlock = [0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0xFC, 0x20];

    /// <summary>
    ///     T = 0.75 x color_consoleGreen (60, 248, 0) / 255 + 0.25 x white, each step a float: bits (0x3EDA5A5A,
    ///     0x3F7ABABB, 0x3E800000). A stored 255 shows (108, 249, 63), 128 (54, 125, 32), 64 (27, 62, 16), 2 (0, 1, 0),
    ///     1 (0, 0, 0); the three tables (R 0..255, then G, then B) hash 2305c2f2...5bd1e3. Near misses, each another
    ///     pin: rounding instead of truncation gives (109, 250, 64) at 255; the weights swapped (206, 253, 191); W
    ///     alone (60, 248, 0); the file's gray (255, 255, 255); double arithmetic differs from the pinned tables in 3
    ///     of 768 entries, which only the hash sees.
    /// </summary>
    [Fact]
    public void TheTintIsTheSpeechWindowsGreen()
    {
        var (red, green, blue) = TacticsSpeakerPortrait.SpeechTint;
        (int, int, int) Shown(byte stored) => (TacticsSpeakerPortrait.Shown(stored, red),
            TacticsSpeakerPortrait.Shown(stored, green), TacticsSpeakerPortrait.Shown(stored, blue));

        var tables = new byte[768];
        for (var stored = 0; stored < 256; stored++)
        {
            tables[stored] = TacticsSpeakerPortrait.Shown((byte)stored, red);
            tables[256 + stored] = TacticsSpeakerPortrait.Shown((byte)stored, green);
            tables[512 + stored] = TacticsSpeakerPortrait.Shown((byte)stored, blue);
        }

        Assert.Equal(0x3EDA5A5Au, BitConverter.SingleToUInt32Bits(red));
        Assert.Equal(0x3F7ABABBu, BitConverter.SingleToUInt32Bits(green));
        Assert.Equal(0x3E800000u, BitConverter.SingleToUInt32Bits(blue));
        Assert.Equal((108, 249, 63), Shown(255));
        Assert.Equal((54, 125, 32), Shown(128));
        Assert.Equal((27, 62, 16), Shown(64));
        Assert.Equal((0, 1, 0), Shown(2));
        Assert.Equal((0, 0, 0), Shown(1));
        Assert.Equal(TableSha256, Convert.ToHexStringLower(SHA256.HashData(tables)));
    }

    /// <summary>
    ///     The loader's order (<c>0x6d35d0</c>): the name as stored, then <c>.zar</c>, then <c>.png</c>, through the
    ///     mount, ignoring case, spelled from the key. Near misses: <c>gui/char/A.zar</c> for A (the suffix first),
    ///     <c>gui/char/F.png</c> for F (<c>.png</c> before <c>.zar</c>; the layer holds both), null for d (a
    ///     case-sensitive lookup).
    /// </summary>
    [Fact]
    public void APictureOpensAsStoredThenZarThenPng()
    {
        using var files = new MemoryGameFileSystem("char", ("gui/char/A", AnyBytes), ("gui/char/A.zar", AnyBytes),
            ("gui/char/B.zar", AnyBytes), ("gui/char/C.png", AnyBytes), ("gui/char/D.ZAR", AnyBytes),
            ("gui/char/F.png", AnyBytes), ("gui/char/F.zar", AnyBytes));

        Assert.Equal("gui/char/A", TacticsSpeakerPortrait.PathOf(files, "A"));
        Assert.Equal("gui/char/B.zar", TacticsSpeakerPortrait.PathOf(files, "B"));
        Assert.Equal("gui/char/C.png", TacticsSpeakerPortrait.PathOf(files, "C"));
        Assert.Equal("gui/char/d.zar", TacticsSpeakerPortrait.PathOf(files, "d"));
        Assert.Equal("gui/char/F.zar", TacticsSpeakerPortrait.PathOf(files, "F"));
        Assert.Null(TacticsSpeakerPortrait.PathOf(files, string.Empty));
        Assert.Null(TacticsSpeakerPortrait.PathOf(files, "E"));
    }

    /// <summary>
    ///     The keys are the speaking units' Display Names: a unit property's by its slot (Greet_W's Click Speech,
    ///     Elder_F's Random Speech), an action's selector by every entity whose Tag Name equals it (Kerr_W's two
    ///     spellings, Twins_W's two units, Wander_F's Set Random Speech and Pair_W's Force Speech naming the Elder and
    ///     the Scribe); a selector no entity carries names none (Lost_W, whose speaker is still Nobody), nor does a
    ///     node nothing reaches (Orphan_W). TAC-SPEECH's fixtures: Boss_A00_W's Click Speech unit and its Force Speech
    ///     selector are one entity (one key); Talk_W is CORE_talker's, never CORE_idler's (near miss: its Random Speech
    ///     never plays a Windowed node).
    /// </summary>
    [Fact]
    public void TheSpeakersDisplayNamesAreTheirUnitsKeys()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var install = S.Install();
        var lost = S.Play(install, "Lost_W");
        using var odd = T.OddFiles();
        var oddInstall = TacticsSpeechInstall.Read(odd, cancellationToken);

        Assert.Equal(OctaviusKeys, S.Play(install, "Greet_W").SpeakerDisplayNames);
        Assert.Equal(KerrKeys, S.Play(install, "Kerr_W").SpeakerDisplayNames);
        Assert.Equal(TwinKeys, S.Play(install, "Twins_W").SpeakerDisplayNames);
        Assert.Equal(WanderKeys, S.Play(install, "Wander_F").SpeakerDisplayNames);
        Assert.Equal(WanderKeys, S.Play(install, "Pair_W").SpeakerDisplayNames);
        Assert.Equal(ElderKeys, S.Play(install, "Elder_F").SpeakerDisplayNames);
        Assert.Equal(LostSpeakers, lost.Speakers);
        Assert.Empty(lost.SpeakerDisplayNames);
        Assert.Empty(S.Play(install, "Orphan_W").SpeakerDisplayNames);
        Assert.Equal(BossKeys, Assert.Single(T.Install().Missions).Nodes
            .Single(static play => play.Node.Name == "Boss_A00_W").SpeakerDisplayNames);
        Assert.Equal(TalkerKeys, Assert.Single(oddInstall.Missions).Nodes
            .Single(static play => play.Node.Name == "Talk_W").SpeakerDisplayNames);
    }

    /// <summary>
    ///     Only a Windowed node whose speakers all open one picture shows it: Greet_W Octavius's, Kerr_W the first
    ///     key's spelling of the one file both keys open, Dyson_W its key's spelling (the mount holds CORE_Dyson.zar).
    ///     None for Elder_F (Floating; near miss the Elder's picture, which the mount holds), Wander_F (Floating),
    ///     Pair_W (Windowed, said by the Elder and the Scribe, and only the Elder opens a picture; near miss the
    ///     Elder's path, which skipping the Scribe would show), Twins_W (two files; near miss CORE_a's), Term_W (no
    ///     file), Lost_W and Orphan_W (no unit).
    /// </summary>
    [Fact]
    public void OnlyAWindowedNodeWithOnePictureShowsIt()
    {
        using var files = S.Files();
        var install = TacticsSpeechInstall.Read(files, TestContext.Current.CancellationToken);
        string? PictureOf(string node) => TacticsSpeakerPortrait.PictureOf(files, S.Play(install, node));

        Assert.Equal("gui/char/CORE_QMOctavius.zar", PictureOf("Greet_W"));
        Assert.Equal("gui/char/CORE_Mis23_merchantKerr.zar", PictureOf("Kerr_W"));
        Assert.Equal("gui/char/CORE_dyson.zar", PictureOf("Dyson_W"));
        Assert.Equal("gui/char/CORE_bosElder.zar", TacticsSpeakerPortrait.PathOf(files, "CORE_bosElder"));
        Assert.Equal("gui/char/CORE_a.zar", TacticsSpeakerPortrait.PathOf(files, "CORE_a"));
        Assert.Null(TacticsSpeakerPortrait.PathOf(files, "CORE_bosScribe"));
        Assert.Null(PictureOf("Elder_F"));
        Assert.Null(PictureOf("Wander_F"));
        Assert.Null(PictureOf("Pair_W"));
        Assert.Null(PictureOf("Twins_W"));
        Assert.Null(PictureOf("Term_W"));
        Assert.Null(PictureOf("Lost_W"));
        Assert.Null(PictureOf("Orphan_W"));
    }

    /// <summary>
    ///     The 2 x 2 picture: (63, 249, 108, 255), (0, 0, 108, 255), (16, 62, 27, 128), zeros. Near misses: untinted
    ///     (255, 255, 255, 255) first; not premultiplied (32, 125, 54, 128) third; R and B swapped (63, 0, 0, 255)
    ///     second. At scale 3: 6 x 6, 144 bytes hashing 0b78327c...749f58, each pixel a 3 x 3 block (row 0 the first
    ///     pixel three times then the second; row 3 the translucent pixel three times then zeros).
    /// </summary>
    [Fact]
    public void APictureIsTintedPremultipliedAndEnlarged()
    {
        var image = TacticsZarImage.Parse(S.Octavius(), "CORE_QMOctavius.zar");

        var shown = TacticsSpeakerPortrait.ShownBgra(image, 1);
        var large = TacticsSpeakerPortrait.ShownBgra(image, 3);

        Assert.Equal(S.OctaviusShown, shown);
        Assert.Equal(144, large.Length);
        Assert.Equal(S.OctaviusLargeSha256, Convert.ToHexStringLower(SHA256.HashData(large)));
        Assert.Equal(S.OctaviusLargeRowZero, large[..24]);
        Assert.Equal(S.OctaviusLargeRowThree, large[72..96]);
    }

    /// <summary>
    ///     A side over 512 is refused (a 513 x 1 record that tiles), a 512 x 1 one is drawn (2,048 bytes); the scale
    ///     is 1 to 4 (0 and 5 refused, 4 gives 8 x 8).
    /// </summary>
    [Fact]
    public void APictureTooLargeOrOutOfRangeIsRefused()
    {
        var wide = TacticsZarImage.Parse(S.Zar(513, 1, WideBlock), "wide.zar");
        var widest = TacticsZarImage.Parse(S.Zar(512, 1, WidestBlock), "widest.zar");
        var image = TacticsZarImage.Parse(S.Octavius(), "CORE_QMOctavius.zar");

        Assert.Throws<InvalidDataException>(() => TacticsSpeakerPortrait.ShownBgra(wide, 1));
        Assert.Equal(2_048, TacticsSpeakerPortrait.ShownBgra(widest, 1).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => TacticsSpeakerPortrait.ShownBgra(image, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TacticsSpeakerPortrait.ShownBgra(image, 5));
        Assert.Equal(8 * 8 * 4, TacticsSpeakerPortrait.ShownBgra(image, 4).Length);
    }
}

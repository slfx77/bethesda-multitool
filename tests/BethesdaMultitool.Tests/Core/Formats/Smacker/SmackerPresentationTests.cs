using BethesdaMultitool.Core.Formats.Smacker;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>
///     The one presentation rule, player by player and header Y bits by Y bits, with the near misses scored against the
///     games' populations (the Smacker interlace verifier's census): "always line-double" (BMT's player before
///     2026-10-16) fails Redguard at SMK_interlace 1, "always black lines" fails the other three, "follow the header"
///     fails Redguard at 0 and Battlespire's chop2, and the swapped constants read header 2 as Y-doubled. Only the
///     per-game rule gets all four populations right. Every rival is a production resolver run on the populations.
/// </summary>
public sealed class SmackerPresentationTests
{
    /// <summary>A 2x2 stored frame: row 0 is 1, 2 and row 1 is 3, 4.</summary>
    private static readonly byte[] StoredRows = [1, 2, 3, 4];

    /// <summary>Each stored row on two display lines.</summary>
    private static readonly byte[] LineDoubledRows = [1, 2, 1, 2, 3, 4, 3, 4];

    /// <summary>Each stored row on an even line, palette index 0 on the odd lines.</summary>
    private static readonly byte[] BlackLineRows = [1, 2, 0, 0, 3, 4, 0, 0];

    /// <summary>The fixture's palette entry 5, in 6-bit components.</summary>
    private static readonly byte[] Orange = [63, 16, 0];

    /// <summary>RAD's meaning, which both executables follow: 0x2 is Y-interlaced, 0x4 Y-doubled, 6 neither.</summary>
    [Fact]
    public void HeaderFlagTwoIsYInterlacedAndFourIsYDoubled()
    {
        Assert.Equal(2u, SmackerFile.FlagYInterlaced);
        Assert.Equal(4u, SmackerFile.FlagYDoubled);
        Assert.Equal(6u, SmackerFile.YFlagsMask);

        var interlaced = Parse(SmackerFile.FlagYInterlaced);
        Assert.True(interlaced.IsYInterlaced);
        Assert.False(interlaced.IsYDoubled);
        Assert.Equal(8, interlaced.DisplayHeight);

        var doubled = Parse(SmackerFile.FlagYDoubled);
        Assert.True(doubled.IsYDoubled);
        Assert.False(doubled.IsYInterlaced);
        Assert.Equal(8, doubled.DisplayHeight);
    }

    /// <summary>
    ///     Both Y bits select no mode in SmackOpen, so a header of 6 is neither interlaced nor doubled and keeps its stored
    ///     height; the ring-frame bit 1 never counts as a Y bit.
    /// </summary>
    [Fact]
    public void BothYBitsSelectNoModeAndTheRingBitIsNoYBit()
    {
        var both = Parse(SmackerFile.YFlagsMask);
        Assert.False(both.IsYInterlaced);
        Assert.False(both.IsYDoubled);
        Assert.Equal(4, both.DisplayHeight);

        var none = Parse(0);
        Assert.Equal(4, none.DisplayHeight);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced,
            SmackerPresentation.Resolve(SmackerPlayback.Format, SmackerFile.FlagYInterlaced | SmackerFile.FlagRingFrame).Mode);
    }

    /// <summary>Every player under every header Y value.</summary>
    /// <param name="player">The player: format, redguard or battlespire.</param>
    /// <param name="smkInterlace">Redguard's SMK_interlace value (ignored by the other players).</param>
    /// <param name="headerFlags">The header's flags.</param>
    /// <param name="expected">The mode the player shows.</param>
    [Theory]
    [InlineData("format", 0, 0u, SmackerDisplayMode.AsStored)]
    [InlineData("format", 0, 2u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("format", 0, 4u, SmackerDisplayMode.LineDoubled)]
    [InlineData("format", 0, 6u, SmackerDisplayMode.AsStored)]
    [InlineData("redguard", 1, 0u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", 1, 2u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", 1, 4u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", 1, 6u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", 0, 0u, SmackerDisplayMode.LineDoubled)]
    [InlineData("redguard", 0, 2u, SmackerDisplayMode.LineDoubled)]
    [InlineData("redguard", 0, 4u, SmackerDisplayMode.LineDoubled)]
    [InlineData("redguard", 2, 2u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", -1, 2u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("redguard", 65536, 2u, SmackerDisplayMode.LineDoubled)]
    [InlineData("redguard", 65537, 2u, SmackerDisplayMode.BlackLineInterlaced)]
    [InlineData("battlespire", 0, 0u, SmackerDisplayMode.AsStored)]
    [InlineData("battlespire", 0, 2u, SmackerDisplayMode.LineDoubled)]
    [InlineData("battlespire", 0, 4u, SmackerDisplayMode.LineDoubled)]
    [InlineData("battlespire", 0, 6u, SmackerDisplayMode.AsStored)]
    internal void EachPlayerShowsTheHeaderAsItsExecutableDoes(string player, int smkInterlace, uint headerFlags,
        SmackerDisplayMode expected)
    {
        var presentation = SmackerPresentation.Resolve(Playback(player, smkInterlace), headerFlags);

        Assert.Equal(expected, presentation.Mode);
        Assert.Equal(expected == SmackerDisplayMode.AsStored ? 240 : 480, presentation.DisplayHeight(240));
        Assert.Equal(headerFlags & SmackerFile.YFlagsMask, presentation.HeaderYFlags);
    }

    /// <summary>
    ///     The four retail populations (Redguard at 1 and at 0, all header 2; Battlespire's chop2, header 2; its
    ///     female, male and story, header 4) under the per-game rule and the three rivals the verifier scored, each rival
    ///     a production resolver applied to every population whatever its game: "always line-double" is RG.EXE at 0 (it
    ///     doubles every header), "always black lines" RG.EXE at 1, "follow the header" RAD's rule. Each rival misses at
    ///     least one population, so the per-game rule is the only one consistent with all four.
    /// </summary>
    [Fact]
    public void OnlyThePerGameRuleShowsAllFourPopulations()
    {
        var populations = new (SmackerPlayback Player, uint Flags, SmackerDisplayMode Game)[]
        {
            (Playback("redguard", 1), SmackerFile.FlagYInterlaced, SmackerDisplayMode.BlackLineInterlaced),
            (Playback("redguard", 0), SmackerFile.FlagYInterlaced, SmackerDisplayMode.LineDoubled),
            (Playback("battlespire", 0), SmackerFile.FlagYInterlaced, SmackerDisplayMode.LineDoubled),
            (Playback("battlespire", 0), SmackerFile.FlagYDoubled, SmackerDisplayMode.LineDoubled)
        };

        Assert.Equal(4, Shown(populations, population => population.Player));
        Assert.Equal(3, Shown(populations, _ => Playback("redguard", 0)));
        Assert.Equal(1, Shown(populations, _ => Playback("redguard", 1)));
        Assert.Equal(2, Shown(populations, _ => SmackerPlayback.Format));
    }

    /// <summary>
    ///     The three layouts of one stored frame: the stored array itself, each row twice, and each row over a line of
    ///     index 0, each pinned to its independently written rows. (The row map BMT's player used before 2026-10-16 for
    ///     every doubled movie, display row y = stored row y / 2, is the line-doubled layout.)
    /// </summary>
    [Fact]
    public void ExpandRowsBuildsEachLayout()
    {
        Assert.Same(StoredRows, SmackerPresentation.ExpandRows(StoredRows, 2, 2, SmackerDisplayMode.AsStored));
        Assert.Equal(LineDoubledRows, SmackerPresentation.ExpandRows(StoredRows, 2, 2, SmackerDisplayMode.LineDoubled));
        Assert.Equal(BlackLineRows,
            SmackerPresentation.ExpandRows(StoredRows, 2, 2, SmackerDisplayMode.BlackLineInterlaced));
    }

    /// <summary>A frame that is not width x height indices is refused rather than read past.</summary>
    [Fact]
    public void ExpandRowsRefusesAMismatchedFrame()
    {
        Assert.Throws<ArgumentException>(() =>
            SmackerPresentation.ExpandRows(StoredRows, 3, 2, SmackerDisplayMode.LineDoubled));
    }

    /// <summary>
    ///     A poster's identity carries the mode, the player and Redguard's setting and SYSTEM.INI: the same movie shown two
    ///     ways, or read from two installs, is two identities; a Redguard player with no SYSTEM.INI says so in the words the
    ///     CLI prints.
    /// </summary>
    [Fact]
    public void IdentitiesSeparateModesPlayersAndSystemInis()
    {
        var retail = SmackerPlayback.ForRedguard(1, @"C:\retail\SYSTEM.INI", null, "test");
        var steam = SmackerPlayback.ForRedguard(0, @"C:\steam\SYSTEM.INI", null, "test");
        var other = SmackerPlayback.ForRedguard(1, @"C:\other\SYSTEM.INI", null, "test");
        var missing = SmackerPlayback.ForRedguard(0, null, null, "test");
        var identities = new[]
        {
            SmackerPresentation.Resolve(retail, 2).Identity,
            SmackerPresentation.Resolve(steam, 2).Identity,
            SmackerPresentation.Resolve(other, 2).Identity,
            SmackerPresentation.Resolve(missing, 2).Identity,
            SmackerPresentation.Resolve(SmackerPlayback.Format, 2).Identity,
            SmackerPresentation.Resolve(SmackerPlayback.ForBattlespire("test"), 2).Identity
        };

        Assert.Equal(identities.Length, identities.Distinct(StringComparer.Ordinal).Count());
        Assert.StartsWith("smacker-mode=black-line-interlaced;", identities[0], StringComparison.Ordinal);
        Assert.EndsWith(@"system-ini=C:\retail\SYSTEM.INI", identities[0], StringComparison.Ordinal);
        Assert.Equal("not found: RG.EXE missing-key default 0", missing.SystemIniLabel);
        Assert.Contains("not found: RG.EXE missing-key default 0", SmackerPresentation.Resolve(missing, 2).Reason,
            StringComparison.Ordinal);
        Assert.Contains(@"SMK_interlace = 1 (stored word 1) in C:\retail\SYSTEM.INI", retail.SettingLabel,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The one-line status the browser's preview shows beside the movie's size: the mode, the player and, for
    ///     Redguard, the setting with its SYSTEM.INI, or the missing-key default stated as such; the other players name
    ///     themselves alone.
    /// </summary>
    [Fact]
    public void TheStatusLabelStatesTheModeThePlayerAndTheSystemIni()
    {
        var retail = SmackerPresentation.Resolve(SmackerPlayback.ForRedguard(1, @"C:\retail\SYSTEM.INI", null, "test"),
            SmackerFile.FlagYInterlaced);
        var missing = SmackerPresentation.Resolve(Playback("redguard", 0), SmackerFile.FlagYInterlaced);
        var battlespire = SmackerPresentation.Resolve(Playback("battlespire", 0), SmackerFile.FlagYInterlaced);

        Assert.Equal(@"black-line-interlaced: Redguard's RG.EXE, SMK_interlace = 1 (stored word 1) in C:\retail\SYSTEM.INI",
            retail.StatusLabel);
        Assert.Equal("line-doubled: Redguard's RG.EXE, not found: RG.EXE missing-key default 0", missing.StatusLabel);
        Assert.Equal("line-doubled: Battlespire's GAME.EXE", battlespire.StatusLabel);
        Assert.StartsWith("black-line-interlaced: RAD's Smacker library",
            SmackerPresentation.Resolve(SmackerPlayback.Format, SmackerFile.FlagYInterlaced).StatusLabel,
            StringComparison.Ordinal);
    }

    /// <summary>The header bits as <c>video info</c> names them.</summary>
    [Fact]
    public void HeaderYFlagsAreNamedByRadsMeaning()
    {
        Assert.Equal("0x2 (Y-interlaced)", SmackerPresentation.DescribeHeaderYFlags(SmackerFile.FlagYInterlaced));
        Assert.Equal("0x4 (Y-doubled)", SmackerPresentation.DescribeHeaderYFlags(SmackerFile.FlagYDoubled));
        Assert.Equal("none", SmackerPresentation.DescribeHeaderYFlags(SmackerFile.FlagRingFrame));
        Assert.StartsWith("0x6", SmackerPresentation.DescribeHeaderYFlags(SmackerFile.YFlagsMask), StringComparison.Ordinal);
    }

    /// <summary>A player by its <c>--player</c> name; Redguard's with an SMK_interlace value and no SYSTEM.INI.</summary>
    private static SmackerPlayback Playback(string player, int smkInterlace) => player switch
    {
        "redguard" => SmackerPlayback.ForRedguard(smkInterlace, null, null, "synthetic"),
        "battlespire" => SmackerPlayback.ForBattlespire("synthetic"),
        _ => SmackerPlayback.ForFormat("synthetic")
    };

    /// <summary>
    ///     How many populations the resolver shows as their game does when each takes the player <paramref name="rule" />
    ///     gives it: its own game's player for the per-game rule, one fixed player for a rival.
    /// </summary>
    private static int Shown((SmackerPlayback Player, uint Flags, SmackerDisplayMode Game)[] populations,
        Func<(SmackerPlayback Player, uint Flags, SmackerDisplayMode Game), SmackerPlayback> rule) =>
        populations.Count(population =>
            SmackerPresentation.Resolve(rule(population), population.Flags).Mode == population.Game);

    /// <summary>A 4x4 fixture movie with the given header flags.</summary>
    private static SmackerFile Parse(uint flags)
    {
        SmackerFixtureFrame[] frames = [new(Orange, null)];
        return SmackerFile.Parse(SmackerMediaFixture.Create(frames, 0, flags: flags), "flags.smk");
    }
}

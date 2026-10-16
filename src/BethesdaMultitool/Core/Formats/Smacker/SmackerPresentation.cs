// The presentation rule the games' players apply to a decoded Smacker frame, as read and emulated from Redguard's RG.EXE
// and both Battlespire GAME.EXE builds (the Smacker interlace investigator of 2026-10-15 and its binding verifier of
// 2026-10-16, TestOutput/smacker-interlace-re-20261015{,-verify}). It decodes nothing; no third-party Smacker
// implementation was consulted for it.

using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Smacker;

/// <summary>How a player puts a Smacker movie's stored rows on its screen.</summary>
internal enum SmackerDisplayMode
{
    /// <summary>The stored rows as they are; the display height is the stored height.</summary>
    AsStored,

    /// <summary>Every stored row r on display lines 2r and 2r + 1.</summary>
    LineDoubled,

    /// <summary>Stored row r on display line 2r; line 2r + 1 holds palette index 0 of the frame's palette.</summary>
    BlackLineInterlaced
}

/// <summary>
///     The one decision of how a Smacker movie is shown: the player a <see cref="SmackerPlayback" /> names, applied to
///     the movie's header Y bits. The browser's player, the gallery's poster and <c>video export</c> all expand their
///     frames through <see cref="ExpandRows" />, so the three show the same rows.
/// </summary>
/// <remarks>
///     <para>
///         Redguard's RG.EXE ignores the header. Its Smacker init reads SYSTEM.INI [screen] SMK_interlace into a word
///         (0xA29B0..0xA29C4) and its movie open (0xA2EBB) passes SmackOpen 0x1FE040 when that word is non-zero and
///         0x2FE040 when it is zero (0xA2EDB), forcing Y-interlaced or Y-doubled. The player clears its 640x480 movie
///         buffer to palette index 0 before playback (0xA2B79) and a Y-interlaced decode never writes an odd row, so a
///         non-zero setting shows black lines between the stored rows and zero shows every row twice: 26,028 of 26,028
///         frames under each setting, the buffer prefilled with 0xEE as the control.
///     </para>
///     <para>
///         Battlespire's GAME.EXE (CD and Steam alike) opens with 0xFE000, which forces no Y mode. Header 4 (female,
///         male, story) is doubled by Smacker; header 2 (chop2) is decoded interlaced and then copied row 2k onto row
///         2k + 1 after every frame by the chop2 player (0x117AD, CD 0x115DA), so both show line-doubled; header 0 (JUMP
///         and ANCHORS, stored at 640x480) shows as stored. ⚠ GAME.EXE picks the chop2 player by MOVIE, not by flag: the
///         header rule here reproduces all six shipped movies, and no shipped flag-2 movie plays through the other
///         player.
///     </para>
///     <para>
///         Every other source takes RAD's library with no Y override, the header's own meaning: 2 black-line interlaced
///         (the lines the decode skips stay at index 0, the value a player that clears its buffer leaves there, as
///         RG.EXE does), 4 line-doubled, 0 or 6 as stored (SmackOpen selects no mode for 6).
///     </para>
/// </remarks>
internal sealed class SmackerPresentation
{
    private SmackerPresentation(SmackerDisplayMode mode, SmackerPlayback playback, uint headerYFlags)
    {
        Mode = mode;
        Playback = playback;
        HeaderYFlags = headerYFlags;
    }

    /// <summary>How the stored rows are shown.</summary>
    internal SmackerDisplayMode Mode { get; }

    /// <summary>The player that decided, how it was chosen, and the setting it read.</summary>
    internal SmackerPlayback Playback { get; }

    /// <summary>The movie's header Y bits (<see cref="SmackerFile.YFlags" />).</summary>
    internal uint HeaderYFlags { get; }

    /// <summary>The mode as the CLI's tables print it.</summary>
    internal string ModeLabel => Mode switch
    {
        SmackerDisplayMode.LineDoubled => "line-doubled (each stored row on two display lines)",
        SmackerDisplayMode.BlackLineInterlaced =>
            "black-line interlaced (stored row r on display line 2r, line 2r + 1 palette index 0)",
        _ => "as stored"
    };

    /// <summary>The mode's short name, as identities and the export summary spell it.</summary>
    internal string ModeName => Mode switch
    {
        SmackerDisplayMode.LineDoubled => "line-doubled",
        SmackerDisplayMode.BlackLineInterlaced => "black-line-interlaced",
        _ => "as-stored"
    };

    /// <summary>Why the player shows the movie this way: the rule it follows and the setting or header bits it read.</summary>
    internal string Reason => Playback.Player switch
    {
        SmackerPlayer.Redguard => "RG.EXE ignores the header's Y flag and reads SYSTEM.INI [screen] SMK_interlace: " +
                                  Playback.SettingLabel + (Playback.SmkInterlaceWord != 0
                                      ? "; non-zero, so every movie opens Y-interlaced over a buffer cleared to index 0"
                                      : "; zero, so every movie opens Y-doubled"),
        SmackerPlayer.Battlespire => HeaderYFlags switch
        {
            SmackerFile.FlagYInterlaced =>
                "GAME.EXE decodes the Y-interlaced movie (header 0x2) and its chop2 player copies every row onto the " +
                "line below after each frame (0x117AD)",
            SmackerFile.FlagYDoubled => "GAME.EXE opens the Y-doubled movie (header 0x4) and Smacker writes every row twice",
            _ => "GAME.EXE shows a movie whose header sets no Y mode as stored"
        },
        _ => HeaderYFlags switch
        {
            SmackerFile.FlagYInterlaced =>
                "the header's Y flag 0x2 (Y-interlaced): the decode writes every other line and the lines between stay " +
                "palette index 0",
            SmackerFile.FlagYDoubled => "the header's Y flag 0x4 (Y-doubled): the decode writes every row twice",
            SmackerFile.YFlagsMask => "the header's Y bits 0x6, for which RAD's SmackOpen selects no Y mode",
            _ => "the header sets no Y flag"
        }
    };

    /// <summary>
    ///     What a poster's identity carries: the mode first, then the player and, for Redguard, the setting and the
    ///     SYSTEM.INI path (or that none was found) last, so the same bytes shown two ways are two entries.
    /// </summary>
    internal string Identity => "smacker-mode=" + ModeName + ";" + Playback.Identity;

    /// <summary>
    ///     The mode and what decided it on one line, as the browser's preview status states it beside the movie's size:
    ///     the mode, the player and, for Redguard, the setting and the SYSTEM.INI it came from, or that none was found and
    ///     RG.EXE's missing-key default stands in.
    /// </summary>
    internal string StatusLabel => Playback.Player == SmackerPlayer.Redguard
        ? ModeName + ": " + Playback.PlayerLabel + ", " + Playback.SettingLabel
        : ModeName + ": " + Playback.PlayerLabel;

    /// <summary>
    ///     The presentation of a movie whose header carries <paramref name="headerFlags" /> under
    ///     <paramref name="playback" />: Redguard by its SMK_interlace word alone, Battlespire line-doubled for header Y bits
    ///     2 and 4 and as stored otherwise, any other player by the header's own meaning.
    /// </summary>
    /// <param name="playback">The player the movie's source chose.</param>
    /// <param name="headerFlags">The header's <c>+0x14</c> flags; only the Y bits are read.</param>
    /// <returns>The presentation.</returns>
    internal static SmackerPresentation Resolve(SmackerPlayback playback, uint headerFlags)
    {
        ArgumentNullException.ThrowIfNull(playback);
        var yFlags = headerFlags & SmackerFile.YFlagsMask;
        var mode = playback.Player switch
        {
            SmackerPlayer.Redguard => playback.SmkInterlaceWord != 0
                ? SmackerDisplayMode.BlackLineInterlaced
                : SmackerDisplayMode.LineDoubled,
            SmackerPlayer.Battlespire => yFlags is SmackerFile.FlagYInterlaced or SmackerFile.FlagYDoubled
                ? SmackerDisplayMode.LineDoubled
                : SmackerDisplayMode.AsStored,
            _ => yFlags switch
            {
                SmackerFile.FlagYInterlaced => SmackerDisplayMode.BlackLineInterlaced,
                SmackerFile.FlagYDoubled => SmackerDisplayMode.LineDoubled,
                _ => SmackerDisplayMode.AsStored
            }
        };
        return new SmackerPresentation(mode, playback, yFlags);
    }

    /// <summary>The header Y bits as <c>video info</c> names them.</summary>
    /// <param name="headerFlags">The header's <c>+0x14</c> flags.</param>
    /// <returns>The bits and their name.</returns>
    internal static string DescribeHeaderYFlags(uint headerFlags) => (headerFlags & SmackerFile.YFlagsMask) switch
    {
        SmackerFile.FlagYInterlaced => "0x2 (Y-interlaced)",
        SmackerFile.FlagYDoubled => "0x4 (Y-doubled)",
        SmackerFile.YFlagsMask => "0x6 (both bits: SmackOpen selects no Y mode)",
        _ => "none"
    };

    /// <summary>The display height for a stored height: doubled unless the rows are shown as stored.</summary>
    /// <param name="storedHeight">The movie's stored height.</param>
    /// <returns>The height the player shows.</returns>
    internal int DisplayHeight(int storedHeight) =>
        Mode == SmackerDisplayMode.AsStored ? storedHeight : checked(storedHeight * 2);

    /// <summary>
    ///     A frame as the player shows it: the stored indices themselves when shown as stored, otherwise a new array twice
    ///     as tall whose odd rows repeat the row above (line-doubled) or stay palette index 0 (black-line interlaced). The
    ///     palette is the frame's own, so an odd row of an interlaced frame shows whatever entry 0 is, black on every
    ///     retail frame.
    /// </summary>
    /// <param name="stored">The stored frame's indices, <paramref name="width" /> by <paramref name="storedHeight" />.</param>
    /// <param name="width">The frame width in pixels.</param>
    /// <param name="storedHeight">The stored height.</param>
    /// <param name="mode">How the rows are shown.</param>
    /// <returns>The display frame's indices.</returns>
    internal static byte[] ExpandRows(byte[] stored, int width, int storedHeight, SmackerDisplayMode mode)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(storedHeight);
        if (stored.LongLength != (long)width * storedHeight)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"{stored.Length} indices are not a {width}x{storedHeight} frame."),
                nameof(stored));
        }

        if (mode == SmackerDisplayMode.AsStored)
        {
            return stored;
        }

        // A new array is all index 0: the interlaced lines are the ones never written, as in RG.EXE's cleared buffer.
        var display = new byte[checked(stored.Length * 2)];
        for (var row = 0; row < storedHeight; row++)
        {
            Buffer.BlockCopy(stored, row * width, display, 2 * row * width, width);
            if (mode == SmackerDisplayMode.LineDoubled)
            {
                Buffer.BlockCopy(stored, row * width, display, (2 * row + 1) * width, width);
            }
        }

        return display;
    }
}

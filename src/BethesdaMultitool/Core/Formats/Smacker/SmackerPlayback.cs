using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Smacker;

/// <summary>Whose player shows a Smacker movie.</summary>
internal enum SmackerPlayer
{
    /// <summary>
    ///     RAD's library with no Y override in the open flags, the header's own meaning: the player of every source
    ///     neither game was found for, and what a caller naming no source gets.
    /// </summary>
    Format,

    /// <summary>Redguard's RG.EXE: SYSTEM.INI [screen] SMK_interlace decides and the header's Y flag is ignored.</summary>
    Redguard,

    /// <summary>Battlespire's GAME.EXE (CD and Steam): header Y flags 2 and 4 line-doubled, no Y flag as stored.</summary>
    Battlespire
}

/// <summary>
///     The player a Smacker movie takes, how it was chosen and, for Redguard, the SYSTEM.INI setting RG.EXE would read.
///     The dispatch tier's <c>SmackerPlaybackRouting</c> (Core/Formats/Classic) chooses it from the movie's source and
///     reads the setting through the Redguard adapter, and the CLI's <c>--player</c> can force it;
///     <see cref="SmackerPresentation.Resolve" /> applies it to a movie's header. The setting arrives as plain values, so
///     this format depends on no game adapter.
/// </summary>
internal sealed class SmackerPlayback
{
    private SmackerPlayback(SmackerPlayer player, int smkInterlace, string? systemIniPath, string? systemIniReadFailure,
        string origin)
    {
        Player = player;
        SmkInterlace = smkInterlace;
        SystemIniPath = systemIniPath;
        SystemIniReadFailure = systemIniReadFailure;
        Origin = origin;
    }

    /// <summary>RAD's header rule, for a caller that names no source.</summary>
    internal static SmackerPlayback Format { get; } = ForFormat("no source was named");

    /// <summary>Whose player shows the movie.</summary>
    internal SmackerPlayer Player { get; }

    /// <summary>
    ///     Redguard: the SYSTEM.INI the setting was read from, or null when none was found. Always null for the other
    ///     players.
    /// </summary>
    internal string? SystemIniPath { get; }

    /// <summary>
    ///     Redguard: [screen] SMK_interlace as RG.EXE's reader returns it (32 bits), or, when no SYSTEM.INI was found or
    ///     read, the value the router took in its place: RG.EXE's missing-key default, the one named constant
    ///     <c>RedguardSystemIni.SmkInterlaceWithoutSystemIni</c>. 0 for the other players.
    /// </summary>
    internal int SmkInterlace { get; }

    /// <summary>The word RG.EXE stores and tests: the low 16 bits of <see cref="SmkInterlace" />.</summary>
    internal ushort SmkInterlaceWord => unchecked((ushort)SmkInterlace);

    /// <summary>Redguard: why an existing SYSTEM.INI could not be read, or null.</summary>
    internal string? SystemIniReadFailure { get; }

    /// <summary>How the player was chosen: the install the movie's source led to, or the option that forced it.</summary>
    internal string Origin { get; }

    /// <summary>The player as <c>--player</c> names it.</summary>
    internal string PlayerName => Player switch
    {
        SmackerPlayer.Redguard => "redguard",
        SmackerPlayer.Battlespire => "battlespire",
        _ => "format"
    };

    /// <summary>The player as the CLI's tables name it.</summary>
    internal string PlayerLabel => Player switch
    {
        SmackerPlayer.Redguard => "Redguard's RG.EXE",
        SmackerPlayer.Battlespire => "Battlespire's GAME.EXE",
        _ => "RAD's Smacker library with no Y override (the header's Y flag decides)"
    };

    /// <summary>
    ///     Redguard: the SYSTEM.INI read, or <c>not found: RG.EXE missing-key default 0</c> when none was found (with the
    ///     reason when one exists but could not be read). Empty for the other players.
    /// </summary>
    internal string SystemIniLabel
    {
        get
        {
            if (Player != SmackerPlayer.Redguard)
            {
                return string.Empty;
            }

            var fallback = string.Create(CultureInfo.InvariantCulture, $"RG.EXE missing-key default {SmkInterlace}");
            if (SystemIniPath is null)
            {
                return "not found: " + fallback;
            }

            return SystemIniReadFailure is null
                ? SystemIniPath
                : SystemIniPath + " could not be read (" + SystemIniReadFailure + "): " + fallback;
        }
    }

    /// <summary>Redguard: the setting and where it came from, as the CLI states it. Empty for the other players.</summary>
    internal string SettingLabel
    {
        get
        {
            if (Player != SmackerPlayer.Redguard)
            {
                return string.Empty;
            }

            return SystemIniPath is not null && SystemIniReadFailure is null
                ? string.Create(CultureInfo.InvariantCulture,
                    $"SMK_interlace = {SmkInterlace} (stored word {SmkInterlaceWord}) in {SystemIniPath}")
                : SystemIniLabel;
        }
    }

    /// <summary>
    ///     What a poster's identity carries: the player and, for Redguard, the stored word and the SYSTEM.INI path (or that
    ///     none was found), last.
    /// </summary>
    internal string Identity
    {
        get
        {
            if (Player != SmackerPlayer.Redguard)
            {
                return "smacker-player=" + PlayerName;
            }

            var ini = SystemIniLabel;
            if (SystemIniPath is not null && SystemIniReadFailure is not null)
            {
                ini = "unreadable:" + SystemIniPath;
            }

            return string.Create(CultureInfo.InvariantCulture,
                $"smacker-player=redguard;smk-interlace-word={SmkInterlaceWord};system-ini={ini}");
        }
    }

    /// <summary>RAD's header rule, chosen as <paramref name="origin" /> says.</summary>
    /// <param name="origin">How the player was chosen.</param>
    /// <returns>The playback.</returns>
    internal static SmackerPlayback ForFormat(string origin) => Create(SmackerPlayer.Format, 0, null, null, origin);

    /// <summary>Battlespire's GAME.EXE, chosen as <paramref name="origin" /> says.</summary>
    /// <param name="origin">How the player was chosen.</param>
    /// <returns>The playback.</returns>
    internal static SmackerPlayback ForBattlespire(string origin) =>
        Create(SmackerPlayer.Battlespire, 0, null, null, origin);

    /// <summary>
    ///     Redguard's RG.EXE with the setting its install's SYSTEM.INI gives, chosen as <paramref name="origin" /> says.
    /// </summary>
    /// <param name="smkInterlace">
    ///     [screen] SMK_interlace as RG.EXE's reader returns it, or RG.EXE's missing-key default when no SYSTEM.INI was
    ///     found or read.
    /// </param>
    /// <param name="systemIniPath">The SYSTEM.INI it was read from, or null when none was found.</param>
    /// <param name="systemIniReadFailure">Why an existing SYSTEM.INI could not be read, or null.</param>
    /// <param name="origin">How the player was chosen.</param>
    /// <returns>The playback.</returns>
    internal static SmackerPlayback ForRedguard(int smkInterlace, string? systemIniPath, string? systemIniReadFailure,
        string origin) =>
        Create(SmackerPlayer.Redguard, smkInterlace, systemIniPath, systemIniReadFailure, origin);

    /// <summary>The player and how it was chosen, as the CLI's tables print it.</summary>
    /// <returns>The label and the origin.</returns>
    internal string Describe() => PlayerLabel + ", " + Origin;

    /// <summary>Checks the origin and builds the playback.</summary>
    private static SmackerPlayback Create(SmackerPlayer player, int smkInterlace, string? systemIniPath,
        string? systemIniReadFailure, string origin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(origin);
        return new SmackerPlayback(player, smkInterlace, systemIniPath, systemIniReadFailure, origin);
    }
}

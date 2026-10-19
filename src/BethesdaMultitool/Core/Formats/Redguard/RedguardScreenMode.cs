using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The screen modes RG.EXE plays in, as SetScreenRes 0xB0C96 opens them from SYSTEM.INI <c>[screen] resolution</c>
///     (read and emulated by two independent verifiers, 2026-10-15 and 2026-10-19; docs/formats/redguard-rg-exe-sky-20261015.md
///     section 1). RG.EXE has no other gameplay screen: 360 x 480 and 800 x 600 are labels of a table nothing opens.
/// </summary>
internal enum RedguardScreenMode
{
    /// <summary>320 x 200, mode code 0: resolution 0, and every value outside 0 to 4, which the INI read turns into 0.</summary>
    Mode320x200,

    /// <summary>640 x 480, mode code 0xC: resolution 1, and 3, which SetScreenRes maps to 1 (0xB0CB4..0xB0CBA).</summary>
    Mode640x480,

    /// <summary>320 x 400, mode code 0x1001: resolution 2, the value every shipped SYSTEM.INI carries.</summary>
    Mode320x400
}

/// <summary>The sizes of <see cref="RedguardScreenMode" /> and SYSTEM.INI's <c>resolution</c> as RG.EXE maps it.</summary>
internal static class RedguardScreenModes
{
    /// <summary>The SYSTEM.INI section RG.EXE reads the resolution from (0x668CF; never <c>[3dfx]</c>).</summary>
    public const string Section = "screen";

    /// <summary>The SYSTEM.INI key RG.EXE reads through its integer reader 0x5D9FB.</summary>
    public const string ResolutionKey = "resolution";

    /// <summary>Why resolution 4 shows nothing (the 2026-10-19 verdict, A3 and AD1).</summary>
    public const string NoPictureReason =
        "RG.EXE mode 0xD has no size; it leaves text mode and shows no picture in play";

    /// <summary>The mode's screen width in pixels.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>640 for <see cref="RedguardScreenMode.Mode640x480" />, else 320.</returns>
    public static int Width(this RedguardScreenMode mode)
    {
        return mode == RedguardScreenMode.Mode640x480 ? 640 : 320;
    }

    /// <summary>The mode's screen height in pixels.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>200, 480 or 400.</returns>
    public static int Height(this RedguardScreenMode mode)
    {
        return mode switch
        {
            RedguardScreenMode.Mode320x200 => 200,
            RedguardScreenMode.Mode640x480 => 480,
            _ => 400
        };
    }

    /// <summary>The mode as the Display menu labels it, for messages: for example <c>320 x 400</c>.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The label.</returns>
    public static string Label(this RedguardScreenMode mode)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{mode.Width()} x {mode.Height()}");
    }

    /// <summary>
    ///     The screen SYSTEM.INI's <c>[screen] resolution</c> opens: a value outside 0 to 4 reads as 0 (0x668E6..0x668F2),
    ///     then SetScreenRes maps 0 to 320 x 200, 1 and 3 to 640 x 480, 2 to 320 x 400, and 4 to mode 0xD, which opens no
    ///     picture and is declined.
    /// </summary>
    /// <param name="resolution">The value RG.EXE's integer reader returns for the key.</param>
    /// <param name="reason">Why the value opens no picture, or null.</param>
    /// <returns>The mode, or null with <paramref name="reason" /> for 4.</returns>
    public static RedguardScreenMode? FromResolution(int resolution, out string? reason)
    {
        reason = null;
        var value = resolution is < 0 or > 4 ? 0 : resolution;
        switch (value)
        {
            case 1 or 3:
                return RedguardScreenMode.Mode640x480;
            case 2:
                return RedguardScreenMode.Mode320x400;
            case 4:
                reason = NoPictureReason;
                return null;
            default:
                return RedguardScreenMode.Mode320x200;
        }
    }
}

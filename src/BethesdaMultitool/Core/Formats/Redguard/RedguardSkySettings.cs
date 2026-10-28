using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Where a sky rotate came from in RG.EXE's chain (0xAE626..0xAE666 for the world, 0x66A4F..0x66A75 for the default).
/// </summary>
internal enum RedguardSkyRotateSource
{
    /// <summary>The WORLD.INI world's own non-zero value.</summary>
    World,

    /// <summary>SYSTEM.INI <c>[xngine]</c>, the world's value being zero or absent.</summary>
    SystemIni,

    /// <summary>The engine's default (3 across, 63 down), both values being zero or absent.</summary>
    Default
}

/// <summary>
///     One WORLD.INI world's sky inputs, resolved as RG.EXE resolves them (docs/formats/redguard-rg-exe-sky-20261015.md
///     section 1): the screen it plays in, the screen scale, the sky switches and rotates of SYSTEM.INI, and the world's
///     sky image, palette, HAZE table and background index.
/// </summary>
/// <remarks>
///     <para>
///         <b>SYSTEM.INI</b> is read through <see cref="RedguardSystemIni.ReadInteger" />, RG.EXE's own integer reader
///         0x5D9FB, which every key here goes through (0x668CF and 0x669A8..0x66A4A): section-scoped, so the
///         <c>[3dfx] resolution=7</c> the shipped file carries never wins, and an absent key reads 0. <c>resolution</c>
///         maps through <see cref="RedguardScreenModes.FromResolution" />; <c>screen_scale</c> below 128 is raised to 128
///         (0x669C1..0x669CD) and a value above 256 is declined, because RG.EXE's band then writes outside its frame buffer
///         (the 2026-10-19 verdict, B9; no shipped option produces it); <c>sky_disable</c> disables the sky only when it is
///         1 (0xA2144) and <c>sky_move</c> drifts it only when it is 1 (0xA2593, [V] C1); <c>sky_xrotate</c> and
///         <c>sky_yrotate</c> are the defaults, a zero turned into 3 and 63.
///     </para>
///     <para>
///         <b>WORLD.INI</b> (the world's first value of each key, <see cref="RedguardWorldIni" />): <c>world_sky</c>, absent
///         or empty for no sky; <c>world_palette</c>, required for any background; <c>world_haze</c>, absent 0 (0xAE56A..
///         0xAE571), naming <c>3dart\HAZE.nnn</c>; <c>world_background</c>, absent 0, stored as its low byte (0xAE69B);
///         <c>world_sky_xrotate</c> and <c>world_sky_yrotate</c>, a zero or absent value taking the default (Assumed for
///         an absent key: RG.EXE's reader 0x5D884 was not read, and 0 is what the zero-default branch repairs). RG.EXE's
///         readers of these values (0x5D82C with 0x5DD54, and 0x5D884) were not read, so a value that is not a plain
///         decimal integer declines the sky instead of being guessed.
///     </para>
///     <para>
///         <b>Domain</b> (the 2026-10-19 verdict, item 6): a band is drawn only for rotates of magnitude 127 or less (retail
///         3 and 20 or 40) and a HAZE number 0 to 999 (three digits, as <c>HAZE.%03d</c> names every shipped table);
///         outside it the exact 64-bit form is not proved to stay below 2^57, and RG.EXE's 32-bit band would wrap where it
///         does not. A world without a sky is not declined for its rotates or HAZE number: MainLoop's clear reads neither,
///         so it draws whatever they are.
///     </para>
/// </remarks>
internal sealed record RedguardSkySettings
{
    /// <summary>The SYSTEM.INI section holding the sky keys and the screen scale.</summary>
    public const string EngineSection = "xngine";

    /// <summary>SYSTEM.INI <c>[xngine]</c> key: the 3D view's scale, 256 for the whole screen.</summary>
    public const string ScreenScaleKey = "screen_scale";

    /// <summary>SYSTEM.INI <c>[xngine]</c> key: 1 opens no sky.</summary>
    public const string SkyDisableKey = "sky_disable";

    /// <summary>SYSTEM.INI <c>[xngine]</c> key: 1 makes the sky drift with the frame counter.</summary>
    public const string SkyMoveKey = "sky_move";

    /// <summary>SYSTEM.INI <c>[xngine]</c> key: the default across rotate.</summary>
    public const string SkyXRotateKey = "sky_xrotate";

    /// <summary>SYSTEM.INI <c>[xngine]</c> key: the default down rotate.</summary>
    public const string SkyYRotateKey = "sky_yrotate";

    /// <summary>WORLD.INI key: the sky image, a registry path such as <c>system\sky61.GXA</c>.</summary>
    public const string SkyKey = "world_sky";

    /// <summary>WORLD.INI key: the world palette, a registry path such as <c>3DART\island.COL</c>.</summary>
    public const string PaletteKey = "world_palette";

    /// <summary>WORLD.INI key: the number of the world's HAZE table.</summary>
    public const string HazeKey = "world_haze";

    /// <summary>WORLD.INI key: the palette index below the band and of the clear.</summary>
    public const string BackgroundKey = "world_background";

    /// <summary>WORLD.INI key: the world's across rotate.</summary>
    public const string WorldXRotateKey = "world_sky_xrotate";

    /// <summary>WORLD.INI key: the world's down rotate.</summary>
    public const string WorldYRotateKey = "world_sky_yrotate";

    /// <summary>The scale RG.EXE raises a smaller <c>screen_scale</c> to (0x669C1..0x669CD).</summary>
    public const int MinimumScreenScale = 128;

    /// <summary>The largest scale drawn: above it RG.EXE's band leaves its frame buffer (the 2026-10-19 verdict, B9).</summary>
    public const int MaximumScreenScale = 256;

    /// <summary>The largest rotate magnitude of the proved domain (the 2026-10-19 verdict, item 6).</summary>
    public const int MaximumRotate = 127;

    /// <summary>The default across rotate, for a zero SYSTEM.INI value (0x66A58).</summary>
    public const int DefaultXRotate = 3;

    /// <summary>The default down rotate, for a zero SYSTEM.INI value (0x66A6B).</summary>
    public const int DefaultYRotate = 63;

    /// <summary>The largest HAZE number three digits name.</summary>
    public const int MaximumHazeNumber = 999;

    /// <summary>The directory RG.EXE reads HAZE tables from, as a registry path prefix.</summary>
    public const string HazeDirectoryPrefix = @"3dart\";

    /// <summary>The WORLD.INI world's bracketed index.</summary>
    public required int WorldIndex { get; init; }

    /// <summary>SYSTEM.INI <c>[screen] resolution</c> as RG.EXE's reader returned it, before the clamp.</summary>
    public required int Resolution { get; init; }

    /// <summary>The screen RG.EXE plays in (<see cref="RedguardScreenModes.FromResolution" />).</summary>
    public required RedguardScreenMode ScreenMode { get; init; }

    /// <summary><c>screen_scale</c> after the raise to 128: 128 to 256.</summary>
    public required int ScreenScale { get; init; }

    /// <summary><c>sky_disable</c> as read.</summary>
    public required int SkyDisable { get; init; }

    /// <summary><c>sky_move</c> as read.</summary>
    public required int SkyMove { get; init; }

    /// <summary>The across rotate after the chain.</summary>
    public required int XRotate { get; init; }

    /// <summary>The down rotate after the chain.</summary>
    public required int YRotate { get; init; }

    /// <summary>Where <see cref="XRotate" /> came from.</summary>
    public required RedguardSkyRotateSource XRotateSource { get; init; }

    /// <summary>Where <see cref="YRotate" /> came from.</summary>
    public required RedguardSkyRotateSource YRotateSource { get; init; }

    /// <summary>The <c>world_sky</c> registry path, or null when the world declares none.</summary>
    public string? SkyPath { get; init; }

    /// <summary>The <c>world_palette</c> registry path.</summary>
    public required string PalettePath { get; init; }

    /// <summary>The <c>world_haze</c> number.</summary>
    public required int HazeNumber { get; init; }

    /// <summary>The <c>world_background</c> palette index (its low byte).</summary>
    public required byte Background { get; init; }

    /// <summary>Whether <c>sky_disable</c> closes the sky (RG.EXE tests it against 1, 0xA2144).</summary>
    public bool SkyDisabled => SkyDisable == 1;

    /// <summary>Whether the sky drifts with the frame counter (RG.EXE tests <c>sky_move</c> against 1, [V] C1).</summary>
    public bool Drifts => SkyMove == 1;

    /// <summary>Whether RG.EXE opens a sky and draws its band; otherwise MainLoop clears the frame to the background.</summary>
    public bool DrawsBand => SkyPath is not null && !SkyDisabled;

    /// <summary>
    ///     The HAZE table's file name, <c>HAZE.</c> and three digits; empty for a number three digits do not name, which only
    ///     a world without a sky keeps (it reads no table).
    /// </summary>
    public string HazeFileName => HazeNumber is >= 0 and <= MaximumHazeNumber
        ? RedguardShadeTable.HazeFileName(HazeNumber)
        : string.Empty;

    /// <summary>The HAZE table as a registry path, <c>3dart\HAZE.nnn</c>.</summary>
    public string HazePath => HazeDirectoryPrefix + HazeFileName;

    /// <summary>Reads a world's sky inputs, or says why its sky is not drawn.</summary>
    /// <param name="world">The WORLD.INI world.</param>
    /// <param name="systemIni">The install's SYSTEM.INI bytes.</param>
    /// <param name="reason">Why the world's background is declined, or null.</param>
    /// <returns>The settings, or null with <paramref name="reason" />.</returns>
    public static RedguardSkySettings? TryRead(RedguardWorld world, ReadOnlySpan<byte> systemIni, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(world);
        var culture = CultureInfo.InvariantCulture;
        var resolution = RedguardSystemIni.ReadInteger(systemIni, RedguardScreenModes.Section,
            RedguardScreenModes.ResolutionKey);
        if (RedguardScreenModes.FromResolution(resolution, out reason) is not { } mode)
        {
            return null;
        }

        var scale = Math.Max(MinimumScreenScale,
            RedguardSystemIni.ReadInteger(systemIni, EngineSection, ScreenScaleKey));
        if (scale > MaximumScreenScale)
        {
            reason = string.Create(culture,
                $"SYSTEM.INI [{EngineSection}] {ScreenScaleKey}={scale} is above {MaximumScreenScale}: RG.EXE's sky band then writes outside its frame buffer");
            return null;
        }

        if (!TryWorldValue(world, PaletteKey, out var palettePath))
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares no {PaletteKey}, which every background is drawn through");
            return null;
        }

        if (!TryWorldInteger(world, BackgroundKey, out var background, out reason) ||
            !TryWorldInteger(world, HazeKey, out var haze, out reason) ||
            !TryWorldInteger(world, WorldXRotateKey, out var worldX, out reason) ||
            !TryWorldInteger(world, WorldYRotateKey, out var worldY, out reason))
        {
            return null;
        }

        var systemX = RedguardSystemIni.ReadInteger(systemIni, EngineSection, SkyXRotateKey);
        var systemY = RedguardSystemIni.ReadInteger(systemIni, EngineSection, SkyYRotateKey);
        var (xRotate, xSource) = Rotate(worldX, systemX, DefaultXRotate);
        var (yRotate, ySource) = Rotate(worldY, systemY, DefaultYRotate);
        var settings = new RedguardSkySettings
        {
            WorldIndex = world.Index,
            Resolution = resolution,
            ScreenMode = mode,
            ScreenScale = scale,
            SkyDisable = RedguardSystemIni.ReadInteger(systemIni, EngineSection, SkyDisableKey),
            SkyMove = RedguardSystemIni.ReadInteger(systemIni, EngineSection, SkyMoveKey),
            XRotate = xRotate,
            YRotate = yRotate,
            XRotateSource = xSource,
            YRotateSource = ySource,
            SkyPath = TryWorldValue(world, SkyKey, out var skyPath) ? skyPath : null,
            PalettePath = palettePath,
            HazeNumber = haze,
            Background = unchecked((byte)background)
        };
        if (!settings.DrawsBand)
        {
            // MainLoop's clear reads no rotate and no HAZE table, so neither declines it.
            return settings;
        }

        if (!IsRotateInDomain(xRotate) || !IsRotateInDomain(yRotate))
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} draws its sky with rotates {xRotate} and {yRotate} ({SourceLabel(xSource)}, {SourceLabel(ySource)}), outside the proved domain of magnitude {MaximumRotate} (retail 3 and 20 or 40)");
            return null;
        }

        if (haze is < 0 or > MaximumHazeNumber)
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares {HazeKey} {haze}, which no three-digit HAZE.nnn names");
            return null;
        }

        return settings;
    }

    /// <summary>
    ///     Whether a rotate lies in the proved domain, a magnitude of <see cref="MaximumRotate" /> or less (the
    ///     2026-10-19 verdict, item 6). Tested as a range, never through a magnitude, so <see cref="int.MinValue" />
    ///     (which a WORLD.INI value or SYSTEM.INI's 32-bit atoi wrap can produce) lies outside it.
    /// </summary>
    /// <param name="rotate">The rotate.</param>
    /// <returns>True inside the domain.</returns>
    public static bool IsRotateInDomain(int rotate)
    {
        return rotate is >= -MaximumRotate and <= MaximumRotate;
    }

    /// <summary>A one-line description of the inputs, for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var screen = string.Create(culture,
            $"{ScreenMode.Label()} (SYSTEM.INI resolution {Resolution}), scale {ScreenScale}");
        if (!DrawsBand)
        {
            return string.Create(culture,
                $"{(SkyDisabled ? "SYSTEM.INI sky_disable=1" : "no world_sky")}; {PalettePath}, background {Background}; {screen}");
        }

        return string.Create(culture,
            $"{SkyPath} through {PalettePath}, {HazeFileName}, background {Background}, rotates {XRotate} and {YRotate} ({SourceLabel(XRotateSource)}, {SourceLabel(YRotateSource)}), {screen}");
    }

    private static string SourceLabel(RedguardSkyRotateSource source)
    {
        return source switch
        {
            RedguardSkyRotateSource.World => "WORLD.INI",
            RedguardSkyRotateSource.SystemIni => "SYSTEM.INI",
            _ => "default"
        };
    }

    /// <summary>The rotate chain: the world's non-zero value, else SYSTEM.INI's non-zero value, else the default.</summary>
    private static (int Value, RedguardSkyRotateSource Source) Rotate(int world, int system, int fallback)
    {
        if (world != 0)
        {
            return (world, RedguardSkyRotateSource.World);
        }

        return system != 0 ? (system, RedguardSkyRotateSource.SystemIni) : (fallback, RedguardSkyRotateSource.Default);
    }

    private static bool TryWorldValue(RedguardWorld world, string key, out string value)
    {
        if (world.Values.TryGetValue(key, out var found) && found.Trim().Length > 0)
        {
            value = found.Trim();
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>
    ///     The world's <c>world_haze</c> number as the sky reads it (absent 0, a plain decimal integer as itself), for the
    ///     terrain's HAZE post (<c>RedguardScenePaletteLight</c>): RG.EXE loads one HAZE table per world (0xADE6F formats
    ///     <c>HAZE.%03d</c>), which both the sky band and the scene's post-pass read.
    /// </summary>
    /// <param name="world">The WORLD.INI world.</param>
    /// <param name="haze">The number, 0 to <see cref="MaximumHazeNumber" />, when it reads.</param>
    /// <param name="reason">Why it does not read, or null.</param>
    /// <returns>Whether the number reads.</returns>
    public static bool TryReadHazeNumber(RedguardWorld world, out int haze, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(world);
        var culture = CultureInfo.InvariantCulture;
        if (!TryWorldInteger(world, HazeKey, out haze, out _))
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index}'s {HazeKey} is not a plain decimal integer; RG.EXE's reader of it was not read");
            return false;
        }

        if (haze is < 0 or > MaximumHazeNumber)
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares {HazeKey} {haze}, which no three-digit HAZE.nnn names");
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>A WORLD.INI integer: absent reads 0, a plain decimal integer reads as itself, anything else declines.</summary>
    private static bool TryWorldInteger(RedguardWorld world, string key, out int value, out string? reason)
    {
        reason = null;
        if (!TryWorldValue(world, key, out var text))
        {
            value = 0;
            return true;
        }

        if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        reason = string.Create(CultureInfo.InvariantCulture,
            $"WORLD.INI world {world.Index} declares {key} '{text}', not a plain decimal integer; RG.EXE's reader of it was not read, so the sky is not drawn");
        return false;
    }
}

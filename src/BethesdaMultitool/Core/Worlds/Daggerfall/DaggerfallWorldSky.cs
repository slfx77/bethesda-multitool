using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     Loads an exterior's sky for the world viewer, reading each file FALL.EXE's sky pass reads
///     (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): the state's SKYnn.DAT at its time step by day
///     (<see cref="DaggerfallSkyFile.ReadFrame" />), HAZE.000's byte 0 in fog, NIGHTSKY.COL and the zone's NITEnnI0.IMG by
///     night, each from the data directory and matched without regard to case
///     (<see cref="DaggerfallWorldInstall.FindFile(string)" />). One instance belongs to one world source, which calls it on
///     its loading thread only, under its gate; it keeps every frame and file it read until <see cref="Clear" />.
/// </summary>
/// <remarks>
///     A sky the install cannot give is declined with the reason, and the viewer keeps its own clear color (the Inspection
///     panel's Background line says why): no readable PAL.RAW (FALL.EXE shows the sky through its DAC state, whose
///     entries other than 1 to 31 and 255 are PAL.RAW's: 3.77% of the band's pixels, the fog's 0x77, the night's 0xDF and
///     the star colors come from it, while the night fill 0x0F shows NIGHTSKY.COL's entry 15), a missing file, a set or
///     night image of the wrong length, or a COL palette that does not read.
/// </remarks>
internal sealed class DaggerfallWorldSky
{
    /// <summary>The Inspection panel's property name for the exterior's background.</summary>
    public const string PropertyName = "Background";

    /// <summary>The haze table FALL.EXE loads at start-up and on dungeon entry, its byte 0 a steep view's fill in fog.</summary>
    public const string Haze000FileName = "HAZE.000";

    /// <summary>The night palette, whose entries 1 to 31 FALL.EXE sends to the DAC by night.</summary>
    public const string NightSkyFileName = "NIGHTSKY.COL";

    private readonly Dictionary<string, (DaggerfallSkyFrame? Frame, string? Reason)> _frames =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, (byte[]? Image, string? Reason)> _nightImages =
        new(StringComparer.OrdinalIgnoreCase);

    private (byte? Index, string? Reason)? _haze000;
    private (Palette? Palette, string? Reason)? _nightSky;

    /// <summary>The sky FALL.EXE draws for a state, or why the viewer shows none.</summary>
    /// <param name="install">The install.</param>
    /// <param name="palRaw">The install's PAL.RAW, or null when it holds none readable.</param>
    /// <param name="palRawReason">Why there is no PAL.RAW, or null.</param>
    /// <param name="state">The sky state.</param>
    /// <returns>The renderer, or null with the reason.</returns>
    public (DaggerfallSkyRenderer? Sky, string? Reason) Load(DaggerfallWorldInstall install, Palette? palRaw,
        string? palRawReason, DaggerfallSkyState state)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(state);
        if (palRaw is null)
        {
            return (null, "FALL.EXE shows its sky through PAL.RAW's DAC state, and " +
                          (palRawReason ?? "the install holds no " + DaggerfallPalRaw.FileName));
        }

        if (!state.IsDay)
        {
            return Night(install, palRaw, state);
        }

        if (state.IsFog)
        {
            var (index, hazeReason) = Haze000(install);
            return index is { } steep ? (DaggerfallSkyRenderer.Fog(state, steep, palRaw), null) : (null, hazeReason);
        }

        var name = DaggerfallSkyRules.SkyFileName(state.SkyFileNumber!.Value);
        var (frame, reason) = Frame(install, name, state.TimeStep);
        return frame is null ? (null, reason) : (DaggerfallSkyRenderer.Day(state, frame, palRaw), null);
    }

    /// <summary>Forgets every file read.</summary>
    public void Clear()
    {
        _frames.Clear();
        _nightImages.Clear();
        _haze000 = null;
        _nightSky = null;
    }

    /// <summary>The Inspection panel's description of an exterior scene's background.</summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The sky's summary, or why the viewer's clear color shows.</returns>
    public static string Describe(DaggerfallExteriorSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return DescribeBackground(scene.Sky, scene.SkyReason);
    }

    /// <summary>The Inspection panel's description of a scene's background, an exterior's or a wilderness's.</summary>
    /// <param name="sky">The sky the scene draws, or null.</param>
    /// <param name="reason">Why the scene draws no sky, or null.</param>
    /// <returns>The sky's summary, or why the viewer's clear color shows.</returns>
    public static string DescribeBackground(DaggerfallSkyRenderer? sky, string? reason)
    {
        return sky is not null
            ? sky.Summary()
            : "none, the viewer's clear color: " + (reason ?? "no sky was loaded");
    }

    private (DaggerfallSkyRenderer? Sky, string? Reason) Night(DaggerfallWorldInstall install, Palette palRaw,
        DaggerfallSkyState state)
    {
        var (nightSky, paletteReason) = NightSky(install);
        if (nightSky is null)
        {
            return (null, paletteReason);
        }

        var (image, imageReason) = NightImage(install, DaggerfallSkyRules.NightImageName(state.Zone));
        return image is null
            ? (null, imageReason)
            : (DaggerfallSkyRenderer.Night(state, image, nightSky, palRaw), null);
    }

    /// <summary>A set's frame at a time step, read once.</summary>
    private (DaggerfallSkyFrame? Frame, string? Reason) Frame(DaggerfallWorldInstall install, string name, int step)
    {
        if (install.FindFile(name) is not { } path)
        {
            return (null, "the install holds no " + name);
        }

        var key = path + "|" + step.ToString(CultureInfo.InvariantCulture);
        if (_frames.TryGetValue(key, out var cached))
        {
            return cached;
        }

        (DaggerfallSkyFrame?, string?) result;
        try
        {
            using var stream = File.OpenRead(path);
            result = (DaggerfallSkyFile.ReadFrame(stream, step, Path.GetFileName(path)), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            result = (null, Path.GetFileName(path) + " does not read: " + error.Message);
        }

        _frames[key] = result;
        return result;
    }

    /// <summary>HAZE.000's byte 0, read once.</summary>
    private (byte? Index, string? Reason) Haze000(DaggerfallWorldInstall install)
    {
        if (_haze000 is { } cached)
        {
            return cached;
        }

        (byte?, string?) result;
        if (install.FindFile(Haze000FileName) is not { } path)
        {
            result = (null, "the install holds no " + Haze000FileName);
        }
        else
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                result = bytes.Length == DaggerfallSkyFile.HazeTableLength
                    ? (bytes[0], null)
                    : (null, string.Create(CultureInfo.InvariantCulture,
                        $"{Path.GetFileName(path)} is {bytes.Length} bytes; FALL.EXE reads a 16,384-byte haze table"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                result = (null, Path.GetFileName(path) + " does not read: " + error.Message);
            }
        }

        _haze000 = result;
        return result;
    }

    /// <summary>NIGHTSKY.COL, read once.</summary>
    private (Palette? Palette, string? Reason) NightSky(DaggerfallWorldInstall install)
    {
        if (_nightSky is { } cached)
        {
            return cached;
        }

        (Palette?, string?) result;
        if (install.FindFile(NightSkyFileName) is not { } path)
        {
            result = (null, "the install holds no " + NightSkyFileName);
        }
        else
        {
            try
            {
                result = (Palette.LoadDaggerfallCol(File.ReadAllBytes(path)), null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                result = (null, Path.GetFileName(path) + " does not read as a COL palette: " + error.Message);
            }
        }

        _nightSky = result;
        return result;
    }

    /// <summary>A night image, read once.</summary>
    private (byte[]? Image, string? Reason) NightImage(DaggerfallWorldInstall install, string name)
    {
        if (install.FindFile(name) is not { } path)
        {
            return (null, "the install holds no " + name);
        }

        if (_nightImages.TryGetValue(path, out var cached))
        {
            return cached;
        }

        (byte[]?, string?) result;
        try
        {
            var bytes = File.ReadAllBytes(path);
            result = bytes.Length == DaggerfallSkyRules.NightImageLength
                ? (bytes, null)
                : (null, string.Create(CultureInfo.InvariantCulture,
                    $"{Path.GetFileName(path)} is {bytes.Length} bytes; FALL.EXE reads 112,128 (512 x 219, no header)"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            result = (null, Path.GetFileName(path) + " does not read: " + error.Message);
        }

        _nightImages[path] = result;
        return result;
    }
}

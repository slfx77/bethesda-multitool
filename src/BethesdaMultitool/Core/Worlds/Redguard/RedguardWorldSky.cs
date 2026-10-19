using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     Loads a WORLD.INI world's sky for the world viewer, reading every file the way RG.EXE does
///     (docs/formats/redguard-rg-exe-sky-20261015.md): SYSTEM.INI from the data root, the world's <c>world_sky</c> and
///     <c>world_palette</c> registry paths and <c>3dart\HAZE.nnn</c>, each segment matched without regard to case
///     (<see cref="RedguardWorldInstall.FindRegistryFile" />). One instance belongs to one world source, which calls it on
///     its loading thread only; it keeps every SYSTEM.INI, palette and (sky, palette, HAZE) table it read until
///     <see cref="Clear" />.
/// </summary>
/// <remarks>
///     A document of an unregistered map has no WORLD.INI world and so no RG.EXE background: the viewer keeps its own
///     clear color, and the Inspection panel says why, as it does for every declined input. A missing SYSTEM.INI declines
///     too: RG.EXE has no path for one (0x853EB returns no image), so nothing is guessed.
/// </remarks>
internal sealed class RedguardWorldSky
{
    /// <summary>The Inspection panel's property name for the sky.</summary>
    public const string PropertyName = "Sky";

    private readonly Dictionary<string, (Palette? Palette, string? Reason)> _palettes =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, (RedguardSkyTables? Tables, string? Reason)> _tables =
        new(StringComparer.OrdinalIgnoreCase);

    private (byte[]? Bytes, string? Reason)? _systemIni;

    /// <summary>The sky RG.EXE draws for a world, or why the viewer shows none.</summary>
    /// <param name="install">The install.</param>
    /// <param name="world">The document's WORLD.INI world, or null for an unregistered map.</param>
    /// <returns>The renderer (a band or the clear), or null with the reason.</returns>
    public (RedguardSkyRenderer? Sky, string? Reason) Load(RedguardWorldInstall install, RedguardWorld? world)
    {
        ArgumentNullException.ThrowIfNull(install);
        if (world is null)
        {
            return (null, "no WORLD.INI world registers the map, so RG.EXE has no background for it");
        }

        var (systemIni, systemReason) = SystemIni(install);
        if (systemIni is null)
        {
            return (null, systemReason);
        }

        var settings = RedguardSkySettings.TryRead(world, systemIni, out var reason);
        if (settings is null)
        {
            return (null, reason);
        }

        var (palette, paletteReason) = ReadPalette(install, settings.PalettePath);
        if (palette is null)
        {
            return (null, paletteReason);
        }

        if (!settings.DrawsBand)
        {
            return (RedguardSkyRenderer.Clear(settings, palette), null);
        }

        var (tables, tablesReason) = ReadTables(install, settings, palette);
        return tables is null ? (null, tablesReason) : (RedguardSkyRenderer.Band(settings, tables), null);
    }

    /// <summary>Forgets every file read.</summary>
    public void Clear()
    {
        _palettes.Clear();
        _tables.Clear();
        _systemIni = null;
    }

    /// <summary>The Inspection panel's description of a level's sky.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The description.</returns>
    public static string Describe(RedguardWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.Sky is { } sky
            ? sky.Summary()
            : "none, the viewer's clear color: " + (level.SkyReason ?? "no sky was loaded");
    }

    private (byte[]? Bytes, string? Reason) SystemIni(RedguardWorldInstall install)
    {
        if (_systemIni is { } cached)
        {
            return cached;
        }

        (byte[]?, string?) result;
        if (install.FindRegistryFile(RedguardSystemIni.FileName) is not { } path)
        {
            result = (null, "the install holds no " + RedguardSystemIni.FileName +
                            ", and RG.EXE has no path for a missing one (0x853EB returns no image)");
        }
        else
        {
            try
            {
                result = (File.ReadAllBytes(path), null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                result = (null, RedguardSystemIni.FileName + " does not read: " + error.Message);
            }
        }

        _systemIni = result;
        return result;
    }

    private (Palette? Palette, string? Reason) ReadPalette(RedguardWorldInstall install, string registryPath)
    {
        if (install.FindRegistryFile(registryPath) is not { } path)
        {
            return (null, "the install does not hold " + registryPath);
        }

        if (_palettes.TryGetValue(path, out var cached))
        {
            return cached;
        }

        (Palette?, string?) result;
        try
        {
            result = (Palette.LoadDaggerfallCol(File.ReadAllBytes(path)), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            result = (null, registryPath + " does not read as a COL palette: " + error.Message);
        }

        _palettes[path] = result;
        return result;
    }

    private (RedguardSkyTables? Tables, string? Reason) ReadTables(RedguardWorldInstall install,
        RedguardSkySettings settings, Palette palette)
    {
        var skyPath = settings.SkyPath ?? string.Empty;
        if (install.FindRegistryFile(skyPath) is not { } imagePath)
        {
            return (null, "the install does not hold " + skyPath);
        }

        if (install.FindRegistryFile(settings.HazePath) is not { } hazePath)
        {
            return (null, "the install does not hold " + settings.HazePath);
        }

        var key = imagePath + "|" + install.FindRegistryFile(settings.PalettePath) + "|" + hazePath;
        if (_tables.TryGetValue(key, out var cached))
        {
            return cached;
        }

        (RedguardSkyTables?, string?) result;
        try
        {
            var image = RedguardGxaFile.Parse(File.ReadAllBytes(imagePath), Path.GetFileName(imagePath));
            var haze = RedguardShadeTable.Parse(File.ReadAllBytes(hazePath), Path.GetFileName(hazePath));
            var tables = RedguardSkyTables.TryLoad(image, palette, haze, out var reason);
            result = (tables, reason);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            result = (null, skyPath + " or " + settings.HazePath + " does not read: " + error.Message);
        }

        _tables[key] = result;
        return result;
    }
}

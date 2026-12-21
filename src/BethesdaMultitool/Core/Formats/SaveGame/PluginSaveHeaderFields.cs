using System.Globalization;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     The header and the plugin lists of a Skyrim or Fallout 4 save as fields, and where the games keep their saves.
///     <para>
///         The played-time text matches the hours and minutes in the game's own save file names (<c>008.12.35</c>
///         beside <c>_000812_</c>); Fallout 4 stores it doubled (<c>0d.6h.24m.0 days.6 hours.24 minutes</c>) and it is
///         shown as stored. The FILETIME is UTC: on all 218 saves measured it lies within 52 seconds of the file's
///         modification time taken as UTC (and it equals the clock time in the file name), so it is shown with "UTC"
///         and not converted.
///     </para>
/// </summary>
internal static class PluginSaveHeaderFields
{
    /// <summary>
    ///     The Saves folder the game keeps under My Games for the install that holds <paramref name="pluginPath" />
    ///     (a master in the install's Data folder, or the Data folder itself). The install's program names the edition:
    ///     SkyrimSE.exe writes to "Skyrim Special Edition", TESV.exe to "Skyrim", Fallout4.exe to "Fallout4" (the Steam
    ///     names; other stores' folder names were not measured). Null when nothing matches or the folder is missing.
    /// </summary>
    public static string? FindSaveFolder(BethesdaGame game, string pluginPath, string myDocuments)
    {
        if (game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4) || string.IsNullOrEmpty(pluginPath) ||
            string.IsNullOrEmpty(myDocuments))
        {
            return null;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginPath));
        var data = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        if (data is null || !Path.GetFileName(data).Equals("Data", StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(data) is not { } install)
        {
            return null;
        }

        var folder = game switch
        {
            BethesdaGame.Skyrim when File.Exists(Path.Combine(install, "SkyrimSE.exe")) => "Skyrim Special Edition",
            BethesdaGame.Skyrim when File.Exists(Path.Combine(install, "TESV.exe")) => "Skyrim",
            BethesdaGame.Fallout4 when File.Exists(Path.Combine(install, "Fallout4.exe")) => "Fallout4",
            _ => null
        };
        if (folder is null)
        {
            return null;
        }

        var saves = Path.Combine(myDocuments, "My Games", folder, "Saves");
        return Directory.Exists(saves) ? saves : null;
    }

    /// <summary>The saves directly in <paramref name="saveFolder" />: .ess for Skyrim, .fos for Fallout 4.</summary>
    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string saveFolder)
    {
        var extension = game switch
        {
            BethesdaGame.Skyrim => ".ess",
            BethesdaGame.Fallout4 => ".fos",
            BethesdaGame.Starfield => ".sfs",
            _ => null
        };
        if (extension is null || !Directory.Exists(saveFolder))
        {
            return [];
        }

        // The script extenders' co-saves (.skse, .f4se) sit beside the saves under other extensions.
        return Directory.EnumerateFiles(saveFolder, "*" + extension, SearchOption.TopDirectoryOnly)
            .Where(path => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The save's fields, or null when the file does not begin with either signature.</summary>
    /// <exception cref="InvalidDataException">The file is truncated or a length runs past its end.</exception>
    public static ClassicSaveDetails? TryRead(string path) =>
        PluginSaveFile.TryRead(path) is { } save ? Describe(save) : null;

    /// <summary>The fields of a save that was read.</summary>
    public static ClassicSaveDetails Describe(PluginSaveFile save)
    {
        var header = save.Header;
        var format = save.Game == BethesdaGame.Skyrim ? "TESV_SAVEGAME" : "FO4_SAVEGAME";
        var fields = new List<ClassicSaveField>
        {
            new("Save", "Format", FormattableString.Invariant($"{format} version {header.Version}")),
            new("Save", "Number", Number(header.SaveNumber)),
            new("Save", "Saved", SavedTime(header.FileTime)),
            new("Save", "Played time", header.PlayedTime),
            new("Character", "Name", header.PlayerName),
            new("Character", "Level", Number(header.Level)),
            new("Character", "Race", header.Race),
            new("Character", "Sex", header.Sex switch { 0 => "Male", 1 => "Female", _ => Number(header.Sex) }),
            new("Character", "Experience",
                FormattableString.Invariant($"{header.Experience:0.##} / {header.NextLevelExperience:0.##}")),
            new("Location", "Location", header.Location),
            new("Screenshot", "Size",
                FormattableString.Invariant($"{header.ScreenshotWidth} × {header.ScreenshotHeight}")),
            new("Screenshot", "Pixels", save.PictureChannels == 3 ? "RGB" : "RGBA")
        };

        if (header.Compression is { } type)
        {
            fields.Add(new("Save", "Compression", save.FormVersion is null
                ? FormattableString.Invariant($"{type} (not read)")
                : "LZ4"));
        }

        if (save.FormVersion is { } formVersion)
        {
            fields.Add(new("Save", "Form version", Number(formVersion)));
        }

        if (save.GameVersion is { } gameVersion)
        {
            fields.Add(new("Save", "Game version", gameVersion));
        }

        fields.AddRange(save.Plugins.Select((plugin, index) => new ClassicSaveField("Plugins",
            index.ToString("X2", CultureInfo.InvariantCulture), plugin, IsSourceName: true)));
        fields.AddRange(save.LightPlugins.Select((plugin, index) => new ClassicSaveField("Light plugins",
            FormattableString.Invariant($"FE {index:X3}"), plugin, IsSourceName: true)));
        return new ClassicSaveDetails(save.Game, save.SourcePath, fields);
    }

    private static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string SavedTime(long fileTime)
    {
        if (fileTime <= 0 || fileTime > DateTime.MaxValue.Ticks - new DateTime(1601, 1, 1).Ticks)
        {
            return Number(fileTime);
        }

        // A FILETIME is UTC (measured against the files' modification times): shown as stored, named UTC.
        return new DateTime(1601, 1, 1).AddTicks(fileTime)
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
    }
}

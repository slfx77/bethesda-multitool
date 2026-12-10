using System.Text;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     Where a J2ME game's install meets its saves. The install is the JAR (or the folder it was unpacked into); an
///     emulator keeps its stores under its own working folder. The one layout read here is FreeJ2ME-Plus run from the
///     folder that holds the game: <c>&lt;that folder&gt;/save/rms/&lt;suite&gt;/</c>.
///     <para>
///         The suite folder is named by the FIRST MIDlet's name (the first field of the manifest's <c>MIDlet-1</c>), not by
///         <c>MIDlet-Name</c>: measured on FreeJ2ME-Plus 1.52, Dawnstar's stores sit in <c>DawnStar</c> (its
///         <c>MIDlet-1</c>) while its <c>MIDlet-Name</c> reads "DawnStar by milaro", and the store metadata's
///         <c>ownerName</c> is the same <c>DawnStar</c>. Stormhold's two names agree ("The Elder Scrolls").
///     </para>
/// </summary>
internal static class TravelsSaveInstall
{
    /// <summary>The JAR manifest, which names the MIDlet suite.</summary>
    public const string ManifestPath = "META-INF/MANIFEST.MF";

    /// <summary>FreeJ2ME-Plus's store folder, relative to the folder it runs in.</summary>
    public const string FreeJ2meStoreFolder = "save/rms";

    private const string FirstMidletAttribute = "MIDlet-1";
    private const string MidletNameAttribute = "MIDlet-Name";
    private const int MaxJarsSearched = 16;

    /// <summary>Mounts the install as Explore does: the JAR itself, or the folder through the game's profile.</summary>
    public static IGameFileSystem Mount(BethesdaGame game, string installRoot) => File.Exists(installRoot)
        ? GameFileSystem.OpenArchive(installRoot)
        : GameFileSystem.OpenGameRoot(GameProfiles.For(game), installRoot);

    /// <summary>
    ///     The FreeJ2ME-Plus suite folder beside the install (<c>save/rms/&lt;suite&gt;</c> under the JAR's folder, or
    ///     under the install folder), or null when the install names no suite or the folder does not exist.
    /// </summary>
    public static string? FindFreeJ2meSuiteFolder(BethesdaGame game, string installRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        var baseFolder = File.Exists(installRoot) ? Path.GetDirectoryName(Path.GetFullPath(installRoot))
            : Directory.Exists(installRoot) ? Path.GetFullPath(installRoot)
            : null;
        if (baseFolder is null || TryReadSuiteName(game, installRoot) is not { } suite)
        {
            return null;
        }

        var folder = HostPath.ResolveDirectory(baseFolder, FreeJ2meStoreFolder + "/" + suite);
        return Directory.Exists(folder) ? folder : null;
    }

    /// <summary>
    ///     The install of <paramref name="game" /> that a FreeJ2ME-Plus store sits beside: a JAR in the folder holding
    ///     <c>save/rms/&lt;suite&gt;</c> whose game and suite name match. Null when there is none.
    /// </summary>
    public static string? FindInstallBeside(J2meRecordStoreInfo store, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (store.Container != J2meStoreContainer.FreeJ2mePlus)
        {
            return null;
        }

        var suite = Path.GetDirectoryName(store.PrimaryPath);
        var rms = suite is null ? null : Path.GetDirectoryName(suite);
        var save = rms is null ? null : Path.GetDirectoryName(rms);
        var baseFolder = save is null ? null : Path.GetDirectoryName(save);
        if (baseFolder is null || !Path.GetFileName(rms!).Equals("rms", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(save!).Equals("save", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var suiteName = Path.GetFileName(suite!);
        foreach (var jar in HostPath.EnumerateFiles(baseFolder, "*.jar").Order(StringComparer.OrdinalIgnoreCase)
                     .Take(MaxJarsSearched))
        {
            if (ClassicGameLocator.DetectFromArchive(jar)?.Game == game &&
                string.Equals(TryReadSuiteName(game, jar), suiteName, StringComparison.Ordinal))
            {
                return jar;
            }
        }

        return null;
    }

    /// <summary>The install's suite folder name (<see cref="ParseSuiteName" />), or null without a manifest naming one.</summary>
    public static string? TryReadSuiteName(BethesdaGame game, string installRoot)
    {
        try
        {
            using var install = Mount(game, installRoot);
            return install.TryReadAllBytes(ManifestPath) is { } manifest ? ParseSuiteName(manifest) : null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The suite folder name of a JAR manifest: the first field of <c>MIDlet-1</c> (name, icon, class), else
    ///     <c>MIDlet-Name</c>.
    /// </summary>
    internal static string? ParseSuiteName(ReadOnlySpan<byte> manifest)
    {
        if (ParseAttribute(manifest, FirstMidletAttribute) is { } first)
        {
            var comma = first.IndexOf(',', StringComparison.Ordinal);
            var name = (comma < 0 ? first : first[..comma]).Trim();
            if (name.Length > 0)
            {
                return name;
            }
        }

        return ParseAttribute(manifest, MidletNameAttribute);
    }

    /// <summary>
    ///     One attribute of a JAR manifest: <c>Name: value</c> lines, attribute names compared without case, a line that
    ///     starts with one space continuing the value before it. Null when absent or blank.
    /// </summary>
    internal static string? ParseAttribute(ReadOnlySpan<byte> manifest, string attribute)
    {
        var text = Encoding.UTF8.GetString(manifest).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        StringBuilder? value = null;
        var continuing = false;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith(' '))
            {
                if (continuing)
                {
                    value!.Append(line.AsSpan(1));
                }

                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            continuing = colon > 0 && line.AsSpan(0, colon).Equals(attribute, StringComparison.OrdinalIgnoreCase);
            if (continuing)
            {
                value = new StringBuilder(line[(colon + 1)..].TrimStart(' '));
            }
        }

        var name = value?.ToString().Trim();
        return string.IsNullOrEmpty(name) ? null : name;
    }
}

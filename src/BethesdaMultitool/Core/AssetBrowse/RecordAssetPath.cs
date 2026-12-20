using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Resolves the paths written by record fields against game directories. Never searches by basename.</summary>
internal sealed record RecordAssetPath(AssetNodeKind Kind, IReadOnlyList<string> Candidates, bool IsModelAddress = false)
{
    private static readonly HashSet<string> Roots = new(StringComparer.OrdinalIgnoreCase)
    {
        "art", "icons", "interface", "menus", "meshes", "music", "scripts", "shaders", "sound", "strings",
        "textures", "video", "materials", "vis", "lodsettings", "trees"
    };

    /// <summary>The paths a record field's value may name, in the order they are tried; null when it names no file.</summary>
    /// <param name="field">The field's label: an icon's folder and a song's depend on it.</param>
    /// <param name="value">The path as the record stores it.</param>
    /// <param name="game">The game whose folders the path is read against.</param>
    /// <param name="musicRecord">
    ///     The field's record is a music type (MUSC): the engine reads its file under Data\Music\, a sound's under
    ///     Data\Sound\, and both name .mp3 and .wav files, so only the record tells them apart
    ///     (AssetPathCollector.FieldRootHint). New Vegas labels both fields "File Name".
    /// </param>
    internal static RecordAssetPath? FromField(string? field, string? value, BethesdaGame game, bool musicRecord = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 ||
            value.IndexOfAny([':', '*', '?', '"', '<', '>', '|']) >= 0 || value.Any(char.IsControl)) return null;
        var path = value.Trim().Replace('/', '\\');
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        path = path.TrimStart('\\');
        if (path.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase)) path = path[5..];
        if (path.StartsWith(@"Data Files\", StringComparison.OrdinalIgnoreCase)) path = path[11..];
        var parts = path.Split('\\');
        if (parts.Any(part => part is "" or "." or "..") || !Path.HasExtension(parts[^1])) return null;
        if (game == BethesdaGame.OblivionPsp && (field is "Model" or "Template Model") &&
            OblivionPspMemberCatalog.TryParseAddress(value.Trim(), out _, out _, out _))
            return new RecordAssetPath(AssetNodeKind.Model, [value.Trim()], IsModelAddress: true);

        var kind = AssetTreeBuilder.ClassifyExtension(parts[^1]);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var isIcon = field?.Contains("icon", StringComparison.OrdinalIgnoreCase) == true;
        var candidates = new List<string>(4) { path };
        if (parts.Length > 1 && Roots.Contains(parts[0]) && !(parts[0].Equals("interface", StringComparison.OrdinalIgnoreCase) &&
            kind == AssetNodeKind.Texture)) return WithOtherSpelling(kind, candidates);
        string? directory = kind switch
        {
            AssetNodeKind.Model => "meshes",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon && game == BethesdaGame.Morrowind => "icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon && game == BethesdaGame.Oblivion => @"textures\menus\icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon => @"textures\interface\icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite => "textures",
            AssetNodeKind.Audio when musicRecord || field?.Contains("music", StringComparison.OrdinalIgnoreCase) == true => "music",
            AssetNodeKind.Audio => "sound",
            AssetNodeKind.Video => "video",
            _ when extension is ".kf" or ".hkx" or ".kfm" or ".egm" or ".tri" => "meshes",
            _ when extension is ".bgsm" or ".bgem" => "materials",
            _ when extension == ".pex" => "scripts",
            _ when extension == ".psc" => @"scripts\source",
            _ when extension == ".lip" => "sound",
            _ => null
        };
        if (kind == AssetNodeKind.Raw && directory is null) return null;
        if (directory is not null) candidates.Add(directory + "\\" + path);
        if (isIcon && kind == AssetNodeKind.Texture && directory != "textures") candidates.Add(@"textures\" + path);
        return WithOtherSpelling(kind, candidates);
    }

    /// <summary>
    ///     The candidates, then each picture's and sound's path in its other spellings (AssetPathRules' interchangeable
    ///     formats, the rule the Data folder resolver uses), after every stored spelling. The Xbox 360 builds hold what a
    ///     record names .dds as .ddx, and what it names .wav or .mp3 as .xma (New Vegas X360 Final: the master stores the
    ///     PC's 1,478 .wav and 463 .mp3 names; its sound archive holds 6,095 .xma files, its Music folder 154).
    ///     Still exact paths, never a search by name.
    /// </summary>
    private static RecordAssetPath WithOtherSpelling(AssetNodeKind kind, List<string> candidates)
    {
        if (kind is AssetNodeKind.Texture or AssetNodeKind.Sprite or AssetNodeKind.Audio)
        {
            var stored = candidates.Count;
            for (var index = 0; index < stored; index++)
            {
                foreach (var other in AssetPathRules.EnumerateExtensionSwaps(candidates[index]))
                {
                    if (!candidates.Contains(other, StringComparer.OrdinalIgnoreCase)) candidates.Add(other);
                }
            }
        }
        return new(kind, candidates);
    }
}

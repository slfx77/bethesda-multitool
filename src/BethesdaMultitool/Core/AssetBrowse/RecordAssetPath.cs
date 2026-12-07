using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Resolves the paths written by record fields against game directories. Never searches by basename.</summary>
internal sealed record RecordAssetPath(AssetNodeKind Kind, IReadOnlyList<string> Candidates)
{
    private static readonly HashSet<string> Roots = new(StringComparer.OrdinalIgnoreCase)
    {
        "art", "icons", "interface", "menus", "meshes", "music", "scripts", "shaders", "sound", "strings",
        "textures", "video", "materials", "vis", "lodsettings", "trees"
    };

    internal static RecordAssetPath? FromField(string? field, string? value, BethesdaGame game)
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
        var kind = AssetTreeBuilder.ClassifyExtension(parts[^1]);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var isIcon = field?.Contains("icon", StringComparison.OrdinalIgnoreCase) == true;
        var candidates = new List<string>(4) { path };
        if (parts.Length > 1 && Roots.Contains(parts[0]) && !(parts[0].Equals("interface", StringComparison.OrdinalIgnoreCase) &&
            kind == AssetNodeKind.Texture)) return new(kind, candidates);
        string? directory = kind switch
        {
            AssetNodeKind.Model => "meshes",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon && game == BethesdaGame.Morrowind => "icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon && game == BethesdaGame.Oblivion => @"textures\menus\icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite when isIcon => @"textures\interface\icons",
            AssetNodeKind.Texture or AssetNodeKind.Sprite => "textures",
            AssetNodeKind.Audio when field?.Contains("music", StringComparison.OrdinalIgnoreCase) == true => "music",
            AssetNodeKind.Audio => "sound",
            AssetNodeKind.Video => "video",
            _ when extension is ".kf" or ".hkx" or ".kfm" or ".egm" or ".tri" => "meshes",
            _ when extension is ".bgsm" or ".bgem" => "materials",
            _ when extension == ".pex" => "scripts",
            _ when extension == ".psc" => @"scripts\source",
            _ when extension is ".lip" or ".fuz" => "sound",
            _ => null
        };
        if (kind == AssetNodeKind.Raw && directory is null) return null;
        if (directory is not null) candidates.Add(directory + "\\" + path);
        if (isIcon && kind == AssetNodeKind.Texture && directory != "textures") candidates.Add(@"textures\" + path);
        return new(kind, candidates);
    }
}

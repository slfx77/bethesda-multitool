using BethesdaMultitool.Core.Formats.Esm.Enums;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Legacy embedded-art lookups. Installed game art requires the archive-backed map source.</summary>
public static class MapMarkerIconProvider
{
    /// <summary>Game-derived icons are supplied by the opened data source.</summary>
    public static byte[]? GetIconPng(MapMarkerType type) => null;

    /// <summary>Game-derived icons are supplied by the opened data source.</summary>
    public static byte[]? GetIconPng(string iconKey) => null;

    /// <summary>The product no longer embeds marker artwork.</summary>
    public static bool HasIcon(MapMarkerType? type) => false;
}

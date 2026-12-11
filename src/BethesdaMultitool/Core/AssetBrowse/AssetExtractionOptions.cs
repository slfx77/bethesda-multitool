namespace BethesdaMultitool.Core.AssetBrowse;

internal enum ExtractionCategory { Original, Texture, Bitmap, Audio, Video, Mesh, Archive }

internal sealed record AssetExtractionOptions(
    string? Texture, bool Atlas, bool SeparateMips, string? Bitmap, bool SpriteSheet, bool AllPalettes,
    string? Audio, bool Midi, bool Video, bool DosGif, string? Mesh, bool PcMeshes,
    string? TrimPath, double Start, double? End)
{
    internal bool RecursiveArchives { get; init; }
    internal IReadOnlySet<AssetNode>? RecursiveArchiveNodes { get; init; }
    internal string? Palette { get; init; }

    /// <summary>
    ///     Whether every file is written in the destination folder itself, without the folders it is stored in (an
    ///     expanded archive's members too, with no folder named after the archive). A second file of the same name
    ///     fails; it never replaces the first.
    /// </summary>
    internal bool OneFolder { get; init; }

    internal static ExtractionCategory Category(AssetNode node) => node.Kind switch
    {
        AssetNodeKind.Texture when AssetImageDecoding.TakesTextureDecode(node) => ExtractionCategory.Texture,
        AssetNodeKind.Texture or AssetNodeKind.Sprite => ExtractionCategory.Bitmap,
        AssetNodeKind.Audio => ExtractionCategory.Audio,
        AssetNodeKind.Video => ExtractionCategory.Video,
        AssetNodeKind.Model => ExtractionCategory.Mesh,
        AssetNodeKind.Archive => ExtractionCategory.Archive,
        _ => ExtractionCategory.Original
    };

    internal bool Converts(AssetNode node) => Category(node) switch
    {
        ExtractionCategory.Texture => Texture is not null,
        ExtractionCategory.Bitmap => Bitmap is not null,
        ExtractionCategory.Audio => Audio is not null,
        ExtractionCategory.Video => Video,
        ExtractionCategory.Mesh => Mesh is not null || PcMeshes && node.Name.EndsWith(".nif", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}

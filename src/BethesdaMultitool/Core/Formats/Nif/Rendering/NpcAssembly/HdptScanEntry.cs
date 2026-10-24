namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned HDPT record data (head part mesh).
/// </summary>
internal sealed class HdptScanEntry
{
    public string? EditorId { get; init; }
    public bool HasNonAsciiEditorId { get; init; }
    public string? ModelPath { get; init; }
    public SkyrimHeadPartType? PartType { get; init; }
    public IReadOnlyList<uint> ExtraPartFormIds { get; init; } = [];
    public IReadOnlyList<HeadPartMorphReference> Morphs { get; init; } = [];
    public bool HasMalformedMorphReferences { get; init; }
}

/// <summary>The authored Skyrim HDPT PNAM value, independent of mesh or node names.</summary>
internal enum SkyrimHeadPartType : uint
{
    Misc = 0,
    Face = 1,
    Eyes = 2,
    Hair = 3,
    FacialHair = 4,
    Scar = 5,
    Eyebrows = 6
}

/// <summary>An ordered Skyrim HDPT NAM0/NAM1 pair; unknown roles remain represented.</summary>
internal sealed record HeadPartMorphReference(uint Type, string Path);

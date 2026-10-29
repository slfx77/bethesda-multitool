using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Detached original-Skyrim AMMO model declarations, before inventory selection or texture resolution.</summary>
/// <remarks>Owns decoded strings and ordered texture declarations, never an archive or plugin lease.
/// FormID and texture references remain in the scanned plugin's namespace until selected-source rebasing.</remarks>
internal sealed record OriginalSkyrimAmmoScanEntry
{
    /// <summary>The scanned AMMO identity; selection rebases it with the owning plugin.</summary>
    public required uint FormId { get; init; }

    /// <summary>The authored editor identifier, when present.</summary>
    public string? EditorId { get; init; }

    /// <summary>The unique nonempty MODL path, or null when its declaration cannot be established.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Complete MODS entries in authored order, including wire-zero and built-in null-texture references.</summary>
    public IReadOnlyList<AlternateTextureEntry> AlternateTextures { get; init; } = [];

    /// <summary>Missing, ambiguous or malformed source declarations that prevent preparing this selected ammo.</summary>
    public IReadOnlyList<string> PreparationIssues { get; init; } = [];
}

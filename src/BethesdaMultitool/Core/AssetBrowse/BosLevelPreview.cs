using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One Brotherhood of Steel level preparation (<see cref="BosLevelPreviewSource" />): the presentable document and its
///     framing, or the reason there is none, with the reader's diagnostics for the pane's notes.
/// </summary>
internal sealed class BosLevelPreview
{
    /// <summary>The selected node: the level file or its level clump.</summary>
    internal required AssetNode Node { get; init; }

    /// <summary>The level file the selection routes to, or null when there is none beside it.</summary>
    internal AssetNode? DataFile { get; init; }

    /// <summary>The presentable document, its bounds and what it hides, or null when the level is not previewed.</summary>
    internal NativeDocumentLoweringResult? Presentation { get; init; }

    /// <summary>Why the level is not previewed (a content gate, a reader refusal or a preview limit), or null.</summary>
    internal string? Reason { get; init; }

    /// <summary>The level's long name (the class-8 record's name), or the file's stem when none verifies.</summary>
    internal string LevelName { get; init; } = string.Empty;

    /// <summary>The console the reader chose from the world's content (<c>PS2</c> or <c>Xbox</c>), or empty.</summary>
    internal string Platform { get; init; } = string.Empty;

    /// <summary>The reader's diagnostics, in its order (load notes, approximations, refused elements, layers).</summary>
    internal IReadOnlyList<SceneDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>The presentable document, or null.</summary>
    internal ModelDocument? Document => Presentation?.Document;

    /// <summary>The framing bounds, or null.</summary>
    internal Bounds3? Bounds => Presentation?.Bounds;

    /// <summary>The notes the pane shows: the hidden default-off layer sets and the reader's diagnostics.</summary>
    internal BosLevelPreviewNotes Notes =>
        new(Presentation?.HiddenLayerSets ?? Array.Empty<string>(), Presentation?.HiddenNodes ?? 0, Diagnostics);
}

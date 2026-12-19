using BethesdaMultitool.Core.AssetBrowse;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     A record named by its FormID, opened through the window's record navigation (NavigateToFormId): the Records
///     page, or the Dialogue tab for a topic or a response, with the index wait and the "unavailable" message.
/// </summary>
/// <param name="FormId">The record's FormID as the panel stated it.</param>
internal sealed record RecordFormLink(uint FormId);

/// <summary>A cell opened in the World map (a placement's cell column).</summary>
/// <param name="CellFormId">The cell's FormID.</param>
internal sealed record RecordCellLink(uint CellFormId);

/// <summary>A topic's lines opened in the Dialogue tab (the "Open in the Dialogue tab" row).</summary>
/// <param name="FormId">The topic's or the quest's FormID.</param>
internal sealed record RecordDialogueLink(uint FormId);

/// <summary>
///     A file a record field names, labeled by its field: the label picks the folder an icon or a song lives in, and a
///     music record's files lie under Data\Music\ (RecordAssetPath.FromField), so the target carries both to the Assets
///     pane and to the row's picture or player.
/// </summary>
/// <param name="Label">The field's label.</param>
/// <param name="Value">The path as the record stores it.</param>
/// <param name="Kind">The kind of file the path names.</param>
/// <param name="MusicRecord">The field's record is a music type (MUSC), whose files the engine reads under Data\Music\.</param>
internal sealed record RecordAssetLink(string Label, string Value, AssetNodeKind Kind, bool MusicRecord = false);

/// <summary>The shown record's bytes in its file (the Source section's "View Offset in File").</summary>
internal sealed record RecordOffsetLink
{
    /// <summary>The one target: the page knows which record is shown.</summary>
    internal static RecordOffsetLink Instance { get; } = new();
}

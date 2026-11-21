namespace BethesdaMultitool.Core.Ui;

/// <summary>Where a code block's text comes from: it decides the cap (<see cref="CodeBlockPlan" />).</summary>
internal enum CodeBlockKind
{
    /// <summary>
    ///     A script inside another record: a quest stage's or an INFO's result script, a terminal's. At most
    ///     <see cref="CodeBlockPlan.MaxInlineLines" /> lines show; a longer one scrolls inside its surface.
    /// </summary>
    Inline,

    /// <summary>The record is the script: a SCPT's source, decompiled text or compiled bytes. Shown whole.</summary>
    RecordSource
}

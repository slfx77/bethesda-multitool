using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The row of a classic install's Dialogue view that a Dialogue view record stands for (<c>DialogueRecord.Classic</c>,
///     BS-TALK-VIEW-2): ONE seam for every game whose conversations BMT reads from the game's own files instead of
///     stored INFO records. Fallout and Fallout 2 answer it with FalloutLineDetail (their pane routines, unchanged),
///     Battlespire with BattlespireLineDetail. The record is a view row, never a stored record: it lives only in the
///     Dialogue tab's tree. Every Dialogue pane asks a view row through these members and keeps no arm of its own for a
///     game. Public so the public record can hold it; its members are internal, so no reflective walker reads them and
///     no other assembly derives from it.
/// </summary>
public abstract class ClassicDialogueLine
{
    /// <summary>Only this assembly's views derive a row.</summary>
    private protected ClassicDialogueLine()
    {
    }

    /// <summary>The row's number column: a Fallout row's moment label ("1b"), a Battlespire row's place ("2").</summary>
    internal abstract string Label { get; }

    /// <summary>The row's speaker column (ResponseRowPlan.Row).</summary>
    /// <param name="speakerFormId">The record's speaker view id, or null.</param>
    /// <param name="speakerName">The name of a speaker id.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The speaker's words.</returns>
    internal abstract string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName, IStringCatalog strings);

    /// <summary>A source-established role for the speaker panel, including when the transcript omits its speaker.</summary>
    internal virtual string? SpeakerRoleKey => null;

    /// <summary>Whether this row's transcript label identifies a speaker rather than a window or source node.</summary>
    internal virtual bool HasSpeakerIdentity => true;

    /// <summary>What the row draws besides its text, or in its place; null for none (ResponseRowPlan.Row).</summary>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The note, or null.</returns>
    internal abstract string? Note(IStringCatalog strings);

    /// <summary>The row's condition lines, with no truth and no mark (DialogueResponseWhen.Describe).</summary>
    /// <returns>The lines.</returns>
    internal abstract ResponseWhen Conditions();

    /// <summary>The row's folded Details rows (DialogueRecordDetailBuilder.BuildRecordDetailRows).</summary>
    /// <returns>The rows.</returns>
    internal abstract List<DetailRow> Details();

    /// <summary>The end line of a row that offers no reply, or null when the row says it itself (the App).</summary>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The end line, or null.</returns>
    internal abstract string? EndLine(IStringCatalog strings);

    /// <summary>
    ///     The header's count line over the shown rows of this row's view (ResponseRowPlan.Build, ScriptWalk); empty for
    ///     none.
    /// </summary>
    /// <param name="shown">The shown rows, in their order, this one first.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The count line, or empty.</returns>
    internal abstract string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings);

    /// <summary>The count line's Info note: how the rows were read and ordered; null for none.</summary>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The note, or null.</returns>
    internal abstract string? OrderNote(IStringCatalog strings);

    /// <summary>
    ///     Whether the short form's rule (Dialogue_Short_Note) is true of this view's rows, so the count line's Info
    ///     note says it after the order note when a shown row has a condition (ResponseRowPlan.Build). True unless the
    ///     view overrides it: a Fallout row may hold several condition lines, of which the short form names the
    ///     rarest, or lines in script terms only.
    /// </summary>
    internal virtual bool ShortFormRuleApplies => true;

    /// <summary>
    ///     The count line of the shown records: the first view row's <see cref="CountLine" /> over every view row among
    ///     them, in their order; empty when none is a view row.
    /// </summary>
    /// <param name="shown">The shown records.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The count line, or empty.</returns>
    internal static string CountLineOf(IReadOnlyList<DialogueRecord> shown, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(strings);
        var lines = shown.Select(static record => record.Classic).OfType<ClassicDialogueLine>().ToList();
        return lines.Count == 0 ? string.Empty : lines[0].CountLine(lines, strings);
    }

    /// <summary>The first view row among the shown records, or null.</summary>
    /// <param name="shown">The shown records.</param>
    /// <returns>The row, or null.</returns>
    internal static ClassicDialogueLine? FirstOf(IReadOnlyList<DialogueRecord> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        foreach (var record in shown)
        {
            if (record.Classic is { } line)
            {
                return line;
            }
        }

        return null;
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The trigger records of a Fallout Tactics install (TAC-RECORDS-2): one <c>TTRG</c> per <c>&lt;Trigger&gt;</c> of
///     each mission the mount resolves (<see cref="TacticsWorldTrigger" />), the missions' scripting: 1,331 on the Steam
///     install, every one version 4, 3,495 actions and 1,669 conditions, 143 with neither.
///     <para>
///         Fields: <c>Mission</c> (the <c>TMIS</c> record's FormID), <c>MissionPath</c>, <c>Order</c> (its place in
///         the mission's list, from 1), <c>Name</c>, <c>Version</c>, the stored <c>Word1</c>, <c>Word2</c>, <c>Byte1</c>
///         and <c>Byte2</c> (not read further: TacticsWorldTrigger), a version 3 trigger's <c>Note</c>, then
///         <c>Condition1</c>... and <c>Action1</c>..., each the object's class with its bag after it under its own key
///         (<c>Condition1 / has</c>, <see cref="TacticsPropertyFields" />), and last <c>IdCollidesWith</c> when its key
///         stepped past another's index (<see cref="TacticsRecordIds" />). The editor ID is the mission's stem and the
///         trigger's name (and the occurrence of that name past the first); the full name is the trigger's name.
///     </para>
///     <para>
///         A trigger is drafted while its mission's world is read (<see cref="Drafts" />, every value a copy) and
///         stamped with its FormID and its mission's once both domains are assigned (<see cref="Stamp" />).
///     </para>
/// </summary>
internal static class TacticsTriggerRecords
{
    /// <summary>Record type of one trigger.</summary>
    public const string RecordType = "TTRG";

    /// <summary>The field naming a trigger's mission record.</summary>
    public const string MissionField = "Mission";

    /// <summary>The field holding a trigger's place in its mission's list.</summary>
    public const string OrderField = "Order";

    /// <summary>The prefix of a condition's field (<c>Condition1</c>).</summary>
    public const string ConditionPrefix = "Condition";

    /// <summary>The prefix of an action's field (<c>Action1</c>).</summary>
    public const string ActionPrefix = "Action";

    /// <summary>
    ///     The keys of a mission's triggers in stored order (<see cref="TacticsRecordIds.TriggerKey" />): each name's
    ///     occurrence counted ignoring case, from 1.
    /// </summary>
    /// <param name="missionPath">The mission's normalized mounted path.</param>
    /// <param name="triggers">Its triggers.</param>
    /// <returns>One (key, occurrence) per trigger.</returns>
    public static List<(string Key, int Occurrence)> KeysOf(
        string missionPath,
        IReadOnlyList<TacticsWorldTrigger> triggers)
    {
        ArgumentNullException.ThrowIfNull(missionPath);
        ArgumentNullException.ThrowIfNull(triggers);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var keys = new List<(string Key, int Occurrence)>(triggers.Count);
        foreach (var trigger in triggers)
        {
            var occurrence = seen.GetValueOrDefault(trigger.Name) + 1;
            seen[trigger.Name] = occurrence;
            keys.Add((TacticsRecordIds.TriggerKey(missionPath, trigger.Name, occurrence), occurrence));
        }

        return keys;
    }

    /// <summary>
    ///     The drafts of a mission's triggers in stored order, each with its key (<see cref="KeysOf" />).
    /// </summary>
    /// <param name="missionPath">The mission's normalized mounted path.</param>
    /// <param name="triggers">Its triggers.</param>
    /// <returns>One (key, draft) per trigger (<see cref="Draft" />).</returns>
    public static List<(string Key, GenericEsmRecord Draft)> Drafts(
        string missionPath,
        IReadOnlyList<TacticsWorldTrigger> triggers)
    {
        var keys = KeysOf(missionPath, triggers);
        var drafts = new List<(string Key, GenericEsmRecord Draft)>(triggers.Count);
        for (var i = 0; i < triggers.Count; i++)
        {
            var (key, occurrence) = keys[i];
            drafts.Add((key, Draft(missionPath, triggers[i], i + 1, occurrence)));
        }

        return drafts;
    }

    /// <summary>
    ///     A trigger's draft given its FormID, with <see cref="MissionField" /> first and, when its key stepped past
    ///     another's index, <c>IdCollidesWith</c> last (<see cref="TacticsRecordIds.Stamp" />).
    /// </summary>
    /// <param name="draft">The trigger's draft (<see cref="Draft" />).</param>
    /// <param name="key">Its key (<see cref="TacticsRecordIds.TriggerKey" />).</param>
    /// <param name="missionFormId">The mission record's FormID.</param>
    /// <param name="ids">The trigger domain's assignment.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord Stamp(
        GenericEsmRecord draft,
        string key,
        uint missionFormId,
        TacticsRecordIdAssignment ids)
    {
        return TacticsRecordIds.Stamp(draft, key, ids, new KeyValuePair<string, object?>(MissionField, missionFormId));
    }

    /// <summary>
    ///     The record of one trigger without its FormID and its mission's (<see cref="Stamp" /> adds both): every value
    ///     a copy, nothing pointing into the mission's world.
    /// </summary>
    /// <param name="missionPath">The mission's normalized mounted path.</param>
    /// <param name="trigger">The trigger.</param>
    /// <param name="order">Its place in the mission's list, from 1.</param>
    /// <param name="occurrence">Which trigger of its name it is in the mission, from 1.</param>
    /// <returns>The draft.</returns>
    public static GenericEsmRecord Draft(
        string missionPath,
        TacticsWorldTrigger trigger,
        int order,
        int occurrence)
    {
        ArgumentNullException.ThrowIfNull(missionPath);
        ArgumentNullException.ThrowIfNull(trigger);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["MissionPath"] = missionPath,
            [OrderField] = order,
            ["Name"] = trigger.Name,
            ["Version"] = trigger.Version,
            ["Word1"] = trigger.Word1,
            ["Word2"] = trigger.Word2,
            ["Byte1"] = trigger.Byte1,
            ["Byte2"] = trigger.Byte2
        };
        if (trigger.Note.Length > 0)
        {
            fields["Note"] = trigger.Note;
        }

        AppendObjects(fields, ConditionPrefix, trigger.Conditions);
        AppendObjects(fields, ActionPrefix, trigger.Actions);

        var stem = Path.GetFileNameWithoutExtension(missionPath.Replace('\\', '/'));
        var editorId = ClassicRecordNaming.ToEditorId(stem + "_" + trigger.Name);
        if (occurrence > 1)
        {
            editorId += "_" + occurrence.ToString(CultureInfo.InvariantCulture);
        }

        return new GenericEsmRecord
        {
            RecordType = RecordType,
            EditorId = editorId,
            FullName = trigger.Name.Length > 0 ? ClassicRecordNaming.Summarize(trigger.Name) : null,
            Fields = fields
        };
    }

    /// <summary>The key of the <paramref name="number" />th object of a list (<c>Condition2</c>).</summary>
    /// <param name="prefix"><see cref="ConditionPrefix" /> or <see cref="ActionPrefix" />.</param>
    /// <param name="number">From 1.</param>
    /// <returns>The key.</returns>
    public static string ObjectKey(string prefix, int number)
    {
        return prefix + number.ToString(CultureInfo.InvariantCulture);
    }

    private static void AppendObjects(
        Dictionary<string, object?> fields,
        string prefix,
        IReadOnlyList<TacticsScriptObject> objects)
    {
        for (var i = 0; i < objects.Count; i++)
        {
            var key = ObjectKey(prefix, i + 1);
            fields[key] = objects[i].ClassName;
            TacticsPropertyFields.Append(fields, objects[i].Properties, key + TacticsPropertyFields.Separator, 1);
        }
    }
}

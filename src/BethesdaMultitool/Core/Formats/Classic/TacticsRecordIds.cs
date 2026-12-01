using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The FormIDs of one Fallout Tactics domain, and the keys whose hash another key had taken.</summary>
/// <param name="Ids">Each key's FormID (ignoring case).</param>
/// <param name="CollidedWith">A key that stepped past a taken index, and the key that held it.</param>
internal sealed record TacticsRecordIdAssignment(
    IReadOnlyDictionary<string, uint> Ids,
    IReadOnlyDictionary<string, string> CollidedWith);

/// <summary>
///     The FormIDs of a Fallout Tactics install's records (TAC-RECORDS-2), three domains in the block after Fallout's
///     0x50 to 0x57 (Brotherhood of Steel holds 0x60 to 0x62):
///     <list type="bullet">
///         <item><c>TMIS</c>, <see cref="MissionDomain" />: the mission's mounted path.</item>
///         <item>
///             <c>TACR</c>, <c>TCHR</c>, <c>TENT</c>, <see cref="TemplateDomain" />: the template file's mounted path
///             (<c>entities\Actors\Mutants\sm_01.ent</c>); the three types share one domain, as they share one tree.
///         </item>
///         <item>
///             <c>TTRG</c>, <see cref="TriggerDomain" />: the mission's path, the trigger's name and which of the
///             mission's triggers of that name (ignoring case) it is, from 1 (<see cref="TriggerKey" />), so a trigger
///             added elsewhere in a mission moves no other trigger's id.
///         </item>
///     </list>
///     The index is the 24-bit name hash of the key (<see cref="ClassicNameHash" />, which folds case). Keys are taken
///     in ordinal order ignoring case and one whose index is taken steps to the next free one (wrapping), naming the
///     key it met in <see cref="TacticsRecordIdAssignment.CollidedWith" />; the record names it too, as Fallout's
///     script and message records do (FalloutScriptRecordIds), here in its last field (<see cref="CollisionField" />).
///     The keys are the install's own names, never enumeration order, so a <c>diff</c> of two installs pairs a record
///     with itself. Measured on the Steam install (TAC-RECORDS-2, tools/m08_records.py): 116 missions, 1,537
///     templates and 1,331 triggers, no collision.
///     <para>
///         The ids of a domain are known only once every key of it is read, so the record source makes each record
///         without its id first (a draft holding copies only, so a mission's inflated world goes as soon as its
///         records are drafted) and gives it its id last (<see cref="Stamp" />).
///     </para>
/// </summary>
internal static class TacticsRecordIds
{
    /// <summary>Domain byte of the mission records (the Tactics block starts after Fallout's 0x50 to 0x57).</summary>
    public const byte MissionDomain = 0x58;

    /// <summary>Domain byte of the template records.</summary>
    public const byte TemplateDomain = 0x59;

    /// <summary>Domain byte of the trigger records.</summary>
    public const byte TriggerDomain = 0x5A;

    /// <summary>Bits of an index the key's hash takes.</summary>
    public const int HashBits = 24;

    /// <summary>
    ///     The field naming the key whose index a record's key stepped past, after the record's other fields (see the
    ///     type remarks).
    /// </summary>
    public const string CollisionField = "IdCollidesWith";

    /// <summary>The key of a mission's trigger: its path, its name and the occurrence of that name, joined by '|'.</summary>
    /// <param name="missionPath">The mission's normalized mounted path.</param>
    /// <param name="name">The trigger's name.</param>
    /// <param name="occurrence">Which trigger of that name (ignoring case) it is in the mission, from 1.</param>
    /// <returns>The key.</returns>
    public static string TriggerKey(string missionPath, string name, int occurrence)
    {
        ArgumentNullException.ThrowIfNull(missionPath);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(occurrence, 1);
        return missionPath + "|" + name + "|" + occurrence.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The FormIDs of <paramref name="keys" /> in <paramref name="domain" /> (see the type remarks); a key given
    ///     twice (ignoring case) takes one id.
    /// </summary>
    /// <param name="domain">The domain byte.</param>
    /// <param name="keys">The records' keys.</param>
    /// <returns>The assignment.</returns>
    public static TacticsRecordIdAssignment Assign(byte domain, IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var ids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var collided = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var taken = new Dictionary<uint, string>();
        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var index = ClassicNameHash.Of(key, HashBits);
            while (taken.TryGetValue(index, out var other))
            {
                collided.TryAdd(key, other);
                index = (index + 1) & ClassicFormIdScheme.MaxIndex;
            }

            taken[index] = key;
            ids[key] = ClassicFormIdScheme.Compose(domain, index);
        }

        return new TacticsRecordIdAssignment(ids, collided);
    }

    /// <summary>
    ///     A record drafted before its domain's ids were known, given the FormID <paramref name="ids" /> holds for
    ///     <paramref name="key" />; when that key stepped past another key's index, <see cref="CollisionField" /> names
    ///     the other key after the draft's own fields. <paramref name="lead" />, when given, is a field known only once
    ///     another domain is assigned (a trigger's mission) and goes before them.
    /// </summary>
    /// <param name="draft">The record without its FormID.</param>
    /// <param name="key">The record's key in its domain.</param>
    /// <param name="ids">The domain's assignment.</param>
    /// <param name="lead">The field that goes first, or null.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord Stamp(
        GenericEsmRecord draft,
        string key,
        TacticsRecordIdAssignment ids,
        KeyValuePair<string, object?>? lead = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(ids);
        var formId = ids.Ids[key];
        var collidedWith = ids.CollidedWith.GetValueOrDefault(key);
        if (lead is null && collidedWith is null)
        {
            return draft with { FormId = formId };
        }

        var fields = new Dictionary<string, object?>(draft.Fields.Count + 2, StringComparer.Ordinal);
        if (lead is { } first)
        {
            fields.Add(first.Key, first.Value);
        }

        foreach (var (name, value) in draft.Fields)
        {
            fields.Add(name, value);
        }

        if (collidedWith is not null)
        {
            fields[CollisionField] = collidedWith;
        }

        return draft with { FormId = formId, Fields = fields };
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>One sound list of an install and the stem it was read for: a zone's <c>.zon</c> stem, or <c>menu</c>.</summary>
/// <param name="Stem">The stem.</param>
/// <param name="List">The list.</param>
internal sealed record ShadowkeySoundListFile(string Stem, ShadowkeySoundList List);

/// <summary>One <c>PlaySound</c> call of a script, as the records read it.</summary>
/// <param name="Key">The script's key (<see cref="ShadowkeyScriptFiles.Normalize" />).</param>
/// <param name="RelativePath">The script's path as the install spells it.</param>
/// <param name="Line">The line of the call's name by the record rule (<see cref="ShadowkeySimkinLines" />).</param>
/// <param name="Call">The call as written (<see cref="ShadowkeySimkinCall.Describe" />).</param>
/// <param name="Slot">The first argument when it is an integer literal; else null.</param>
internal sealed record ShadowkeyPlaySoundCall(string Key, string RelativePath, int Line, string Call, long? Slot);

/// <summary>
///     The sound lists of one install read together, in the order the record source visits them (the zones by stem, then
///     <c>menu</c>), and the install's files below the application directory (relative paths, <c>\</c>-separated,
///     compared without case: the Symbian file server folds case, Inferred as for the scripts).
/// </summary>
internal sealed class ShadowkeySoundCatalog
{
    private readonly IReadOnlySet<string> _files;

    /// <summary>The catalog of <paramref name="lists" /> over the install's <paramref name="files" />.</summary>
    /// <param name="lists">The lists, in visit order.</param>
    /// <param name="files">The relative paths below the application directory.</param>
    public ShadowkeySoundCatalog(IReadOnlyList<ShadowkeySoundListFile> lists, IReadOnlySet<string> files)
    {
        ArgumentNullException.ThrowIfNull(lists);
        ArgumentNullException.ThrowIfNull(files);
        Lists = lists;
        _files = files;
    }

    /// <summary>The lists, in visit order.</summary>
    public IReadOnlyList<ShadowkeySoundListFile> Lists { get; }

    /// <summary>The slots some list names a file for, ascending.</summary>
    public IReadOnlyList<int> NamedSlots =>
        Lists.SelectMany(static list => list.List.Slots).Where(static row => !row.IsEmpty)
            .Select(static row => row.Slot).Distinct().Order().ToArray();

    /// <summary>Whether the install holds a file at the row's path.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when the file exists.</returns>
    public bool HasFile(ShadowkeySoundSlot row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _files.Contains(row.RelativePath);
    }

    /// <summary>Whether the application directory itself holds a file of the row's file name.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when the file exists at the root.</returns>
    public bool HasFileAtRoot(ShadowkeySoundSlot row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _files.Contains(row.FileName);
    }

    /// <summary>
    ///     The distinct names the lists give <paramref name="slot" />, other than <c>NULL.wav</c>, compared without case
    ///     and in the spelling of the first list that names each, each with the stems of the lists that name it.
    /// </summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The names; empty when no list names a file for the slot.</returns>
    public List<(ShadowkeySoundSlot Row, List<string> Stems)> NamesOf(long slot)
    {
        var names = new List<(ShadowkeySoundSlot Row, List<string> Stems)>();
        foreach (var list in Lists)
        {
            if (list.List.Find(slot) is not { IsEmpty: false } row)
            {
                continue;
            }

            var index = names.FindIndex(name =>
                string.Equals(name.Row.Name, row.Name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                names.Add((row, [list.Stem]));
            }
            else
            {
                names[index].Stems.Add(list.Stem);
            }
        }

        return names;
    }

    /// <summary>Whether some list holds a row for <paramref name="slot" />, empty or not.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>True when a list reaches the slot.</returns>
    public bool AnyListReaches(long slot)
    {
        return Lists.Any(list => list.List.Find(slot) is not null);
    }
}

/// <summary>
///     The sound records of a Shadowkey (2004, N-Gage) application directory, from its sound lists
///     (<see cref="ShadowkeySoundList" />; plain text, no byte order; the install's binary files are LITTLE-endian):
///     <list type="bullet">
///         <item>
///             One <c>SSND</c> per slot some list names a file for, FormID <see cref="ShadowkeyRecordSource.SoundDomain" />
///             and the slot (<see cref="ShadowkeyRecordSource.SoundFormId" />), EditorID <c>Sound</c> and the slot in at
///             least three digits (<c>Sound087</c>), FULL the name the first naming list stores. Fields in this order:
///             <c>Slot</c>; <c>File</c>; <c>OtherNames</c> (when lists name the slot differently: each other name with the
///             stems naming it); <c>Music</c> (the name ends in <c>.ogg</c>); <c>FileFound</c> (the install holds a file at
///             that path, case ignored); <c>LeafAtRoot</c> (only for a name with a folder that is not found: whether the
///             application directory holds a file of its file name); <c>ListsNaming</c> (int) and <c>Lists</c> (their
///             stems in visit order); <c>PlaySoundCalls</c> (int: the script calls whose first argument is this slot as an
///             integer literal) and <c>PlaySoundScripts</c> (one line per call, <c>path line L</c>, at most
///             <see cref="MaximumCallLines" />, then <c>... and N more</c>; only when there is one); then, when
///             <c>entities.txt</c> was read, <c>AttackPlacements</c>, <c>DeathPlacements</c>, <c>HitPlacements</c> and
///             <c>CreatureNoises</c> (<see cref="ShadowkeyCreatureNoises.WithSoundNoises" />).
///         </item>
///         <item>
///             On each zone record (<c>SZON</c>) with a list, <see cref="AddZoneFields" />: <c>SoundSlotsNamed</c>,
///             <c>SoundList</c>, <c>Music</c> and <c>SoundsAbsent</c>.
///         </item>
///         <item>
///             On each script record (<c>SSIM</c>) that calls <c>PlaySound</c>, a field <c>Sounds</c> before
///             <c>Source</c> (<see cref="WithScriptSounds" />): one line per call, <c>line L: Call: slot</c>; a script
///             that calls a creature noise setter gets <c>Noises</c> after it
///             (<see cref="ShadowkeyCreatureNoises.WithScriptNoises" />).
///         </item>
///     </list>
///     <para>
///         Calls: every call named exactly <c>PlaySound</c>, with any receiver, among the calls BMT's Simkin reader keeps
///         (<see cref="ShadowkeySimkinMethod.Calls" /> of the kept methods; comments are dropped, and a call in tokens the
///         reader skipped is not seen). The slot is the first argument when it is an integer literal. The records
///         state what the lists hold for the slot; the game plays it from the table its zone's (or the menu's) list
///         filled, and a vacant slot starts nothing (6r51.app, read 2026-12-03; docs/formats/reference/shadowkey.md).
///         A creature's attack, death and hit slots come from SetAttackNoise, SetDeathNoise and SetIsHitNoise, not from
///         PlaySound (<see cref="ShadowkeyCreatureNoises" />).
///     </para>
/// </summary>
internal static class ShadowkeySoundRecords
{
    /// <summary>The most call lines one sound record lists.</summary>
    public const int MaximumCallLines = 256;

    /// <summary>The method whose calls the records follow.</summary>
    public const string MethodName = "PlaySound";

    private const string SoundsField = "Sounds";
    private const string SourceField = "Source";
    private const string SourceOmittedField = "SourceOmitted";

    /// <summary>
    ///     Adds a zone's sound fields to its record: <c>SoundSlotsNamed</c> (int, the rows naming a file); and when there is
    ///     one, <c>SoundList</c> (each such row as <c>slot name</c>, in file order, joined by ", "), <c>Music</c> (the
    ///     <c>.ogg</c> names) and <c>SoundsAbsent</c> (the rows whose file the install lacks at that path).
    /// </summary>
    /// <param name="fields">The zone record's fields.</param>
    /// <param name="list">The zone's sound list.</param>
    /// <param name="files">The relative paths below the application directory, compared without case.</param>
    public static void AddZoneFields(Dictionary<string, object?> fields, ShadowkeySoundList list,
        IReadOnlySet<string> files)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(files);

        var named = list.Slots.Where(static row => !row.IsEmpty).ToList();
        fields["SoundSlotsNamed"] = named.Count;
        if (named.Count == 0)
        {
            return;
        }

        fields["SoundList"] = string.Join(", ", named.Select(Row));
        var music = named.Where(static row => row.IsMusic).Select(static row => row.Name).ToList();
        if (music.Count > 0)
        {
            fields["Music"] = string.Join(", ", music);
        }

        var absent = named.Where(row => !files.Contains(row.RelativePath)).Select(Row).ToList();
        if (absent.Count > 0)
        {
            fields["SoundsAbsent"] = string.Join(", ", absent);
        }
    }

    /// <summary>The <c>PlaySound</c> calls of the parsed scripts, in script order, then call order (see the type summary).</summary>
    /// <param name="parsed">The scripts as the script records parsed them, with kept tokens.</param>
    /// <param name="cancellationToken">Checked before each script.</param>
    /// <returns>The calls.</returns>
    public static List<ShadowkeyPlaySoundCall> PlaySoundCalls(IReadOnlyList<ShadowkeyParsedScript> parsed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        var calls = new List<ShadowkeyPlaySoundCall>();
        foreach (var script in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var method in script.Script.Methods)
            {
                for (var j = 0; j < method.Calls.Count; j++)
                {
                    var call = method.Calls[j];
                    if (!string.Equals(call.Method, MethodName, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    long? slot = call.Arguments.Count > 0 &&
                                 call.Arguments[0].Kind == ShadowkeySimkinArgumentKind.Integer
                        ? call.Arguments[0].Value
                        : null;
                    calls.Add(new ShadowkeyPlaySoundCall(script.Key, script.RelativePath, LineOf(script, method, j),
                        call.Describe(), slot));
                }
            }
        }

        return calls;
    }

    /// <summary>
    ///     The script records with a <c>Sounds</c> field on each whose script calls <c>PlaySound</c>, placed before
    ///     <c>Source</c> or <c>SourceOmitted</c>; every other record unchanged. One line per call, in call order:
    ///     <c>line L: Call: </c> and <see cref="DescribeSlot" />, at most <see cref="MaximumCallLines" />, then
    ///     <c>... and N more</c>.
    /// </summary>
    /// <param name="scriptRecords">The script records (<see cref="ShadowkeyScriptRecords" />).</param>
    /// <param name="calls">The calls (<see cref="PlaySoundCalls" />).</param>
    /// <param name="catalog">The install's sound lists.</param>
    /// <returns>The records, in their order.</returns>
    public static List<GenericEsmRecord> WithScriptSounds(IReadOnlyList<GenericEsmRecord> scriptRecords,
        IReadOnlyList<ShadowkeyPlaySoundCall> calls, ShadowkeySoundCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(scriptRecords);
        ArgumentNullException.ThrowIfNull(calls);
        ArgumentNullException.ThrowIfNull(catalog);

        var byScript = new Dictionary<uint, List<ShadowkeyPlaySoundCall>>();
        foreach (var call in calls)
        {
            var formId = ShadowkeyScriptRecords.FormIdOf(call.Key);
            if (!byScript.TryGetValue(formId, out var own))
            {
                own = [];
                byScript.Add(formId, own);
            }

            own.Add(call);
        }

        var result = new List<GenericEsmRecord>(scriptRecords.Count);
        foreach (var record in scriptRecords)
        {
            if (!byScript.TryGetValue(record.FormId, out var own))
            {
                result.Add(record);
                continue;
            }

            var lines = Lines(own, call => string.Create(CultureInfo.InvariantCulture,
                $"line {call.Line}: {call.Call}: {DescribeSlot(call.Slot, catalog)}"));
            result.Add(record with { Fields = WithFieldBeforeSource(record.Fields, lines) });
        }

        return result;
    }

    /// <summary>
    ///     What the lists hold for a call's slot: <c>no integer slot</c> (the first argument is not an integer literal);
    ///     <c>slot N, no sound list read</c>; <c>slot N, past every list</c> (no list holds the row); <c>slot N, NULL.wav
    ///     in every list</c> (every list that holds the row leaves it empty); <c>slot N, name</c>, with <c> (no such file
    ///     in the install)</c> when the file is absent; or, when lists differ, each name with its lists in parentheses,
    ///     joined by <c> or </c>.
    /// </summary>
    /// <param name="slot">The call's slot, or null.</param>
    /// <param name="catalog">The install's sound lists.</param>
    /// <returns>The text.</returns>
    public static string DescribeSlot(long? slot, ShadowkeySoundCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (slot is not { } value)
        {
            return "no integer slot";
        }

        var culture = CultureInfo.InvariantCulture;
        if (catalog.Lists.Count == 0)
        {
            return string.Create(culture, $"slot {value}, no sound list read");
        }

        var names = catalog.NamesOf(value);
        if (names.Count == 0)
        {
            return catalog.AnyListReaches(value)
                ? string.Create(culture, $"slot {value}, {ShadowkeySoundSlot.EmptyName} in every list")
                : string.Create(culture, $"slot {value}, past every list");
        }

        if (names.Count == 1)
        {
            return string.Create(culture, $"slot {value}, {names[0].Row.Name}{Absent(names[0].Row, catalog)}");
        }

        return string.Create(culture, $"slot {value}, ") + string.Join(" or ", names.Select(name =>
            name.Row.Name + Absent(name.Row, catalog) + " (" + string.Join(", ", name.Stems) + ")"));
    }

    /// <summary>The sound records of the catalog's named slots, ascending (see the type summary).</summary>
    /// <param name="catalog">The install's sound lists.</param>
    /// <param name="calls">The scripts' <c>PlaySound</c> calls.</param>
    /// <param name="cancellationToken">Checked before each record.</param>
    /// <returns>The records.</returns>
    public static List<GenericEsmRecord> Build(ShadowkeySoundCatalog catalog,
        IReadOnlyList<ShadowkeyPlaySoundCall> calls, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(calls);

        var records = new List<GenericEsmRecord>();
        foreach (var slot in catalog.NamedSlots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var names = catalog.NamesOf(slot);
            var first = names[0].Row;
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Slot"] = slot,
                ["File"] = first.Name
            };

            if (names.Count > 1)
            {
                fields["OtherNames"] = string.Join("; ", names.Skip(1).Select(static name =>
                    name.Row.Name + " (" + string.Join(", ", name.Stems) + ")"));
            }

            fields["Music"] = first.IsMusic;
            var found = catalog.HasFile(first);
            fields["FileFound"] = found;
            if (!found && first.Folder is not null)
            {
                fields["LeafAtRoot"] = catalog.HasFileAtRoot(first);
            }

            var stems = catalog.Lists.Where(list => list.List.Find(slot) is { IsEmpty: false })
                .Select(static list => list.Stem).ToList();
            fields["ListsNaming"] = stems.Count;
            fields["Lists"] = string.Join(", ", stems);

            var own = calls.Where(call => call.Slot == slot).ToList();
            fields["PlaySoundCalls"] = own.Count;
            if (own.Count > 0)
            {
                fields["PlaySoundScripts"] = Lines(own, static call =>
                    string.Create(CultureInfo.InvariantCulture, $"{call.RelativePath} line {call.Line}"));
            }

            records.Add(new GenericEsmRecord
            {
                FormId = ShadowkeyRecordSource.SoundFormId(slot),
                RecordType = ShadowkeyRecordSource.SoundRecordType,
                EditorId = EditorIdOf(slot),
                FullName = first.Name,
                Fields = fields
            });
        }

        return records;
    }

    /// <summary>The EditorID of the sound record of <paramref name="slot" />: <c>Sound</c> and the slot in at least three digits.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The EditorID, for example <c>Sound087</c>.</returns>
    public static string EditorIdOf(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        return string.Create(CultureInfo.InvariantCulture, $"Sound{slot:D3}");
    }

    /// <summary>
    ///     The record-rule line of call <paramref name="index" /> of <paramref name="method" />: from its name token's offset
    ///     when the parse kept the tokens; else the reader's own line (LF only).
    /// </summary>
    private static int LineOf(ShadowkeyParsedScript script, ShadowkeySimkinMethod method, int index)
    {
        if (method.TokensKept && index < method.CallNameTokens.Count)
        {
            var token = method.CallNameTokens[index];
            if (token >= 0 && token < method.BodyTokens.Count)
            {
                return ShadowkeySimkinLines.LineOf(script.LineStarts, method.BodyTokens[token].Offset);
            }
        }

        return method.Calls[index].Line;
    }

    /// <summary>The fields with <see cref="SoundsField" /> placed before Source or SourceOmitted, else last.</summary>
    private static Dictionary<string, object?> WithFieldBeforeSource(IReadOnlyDictionary<string, object?> fields,
        string value)
    {
        var result = new Dictionary<string, object?>(fields.Count + 1, StringComparer.Ordinal);
        var placed = false;
        foreach (var (key, field) in fields)
        {
            if (!placed && key is SourceField or SourceOmittedField)
            {
                result[SoundsField] = value;
                placed = true;
            }

            result[key] = field;
        }

        if (!placed)
        {
            result[SoundsField] = value;
        }

        return result;
    }

    /// <summary>The items' lines joined with LF, at most <see cref="MaximumCallLines" /> and a count of the rest.</summary>
    private static string Lines(List<ShadowkeyPlaySoundCall> items, Func<ShadowkeyPlaySoundCall, string> line)
    {
        var shown = Math.Min(items.Count, MaximumCallLines);
        var lines = new List<string>(shown + 1);
        for (var i = 0; i < shown; i++)
        {
            lines.Add(line(items[i]));
        }

        if (items.Count > MaximumCallLines)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"... and {items.Count - MaximumCallLines} more"));
        }

        return string.Join("\n", lines);
    }

    private static string Row(ShadowkeySoundSlot row)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{row.Slot} {row.Name}");
    }

    private static string Absent(ShadowkeySoundSlot row, ShadowkeySoundCatalog catalog)
    {
        return catalog.HasFile(row) ? string.Empty : " (no such file in the install)";
    }
}

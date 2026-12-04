using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>What the menu records read of the install beside the scripts.</summary>
/// <param name="Scripts">Every file the script records parsed, in key order, each with its bodies.</param>
/// <param name="Keys">The keys of the install's script index.</param>
/// <param name="English">The English texts by id (<c>stringtable.eng</c>), or null when no table was read.</param>
/// <param name="ZoneStems">The zone stems in the order the source visits them.</param>
/// <param name="Rows">Per script key, the zones whose created rows load it and how many rows each.</param>
internal sealed record ShadowkeyMenuContext(
    IReadOnlyList<ShadowkeyParsedScript> Scripts, IReadOnlySet<string> Keys, IReadOnlyList<string>? English,
    IReadOnlyList<string> ZoneStems, Dictionary<string, List<ShadowkeyScriptZoneRows>> Rows)
{
    public IReadOnlySet<string> EntityScripts { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    ///     Per script key, per zone in visit order, the created rows that load it counted by the entities.txt kind of each
    ///     row's entity (-1: the kind is unknown).
    /// </summary>
    public Dictionary<string, List<(string Zone, int Kind, int Rows)>> RowKinds { get; init; } =
        new(StringComparer.Ordinal);
}

/// <summary>
///     The menu records (<c>SMNU</c>) of a Shadowkey (2004, N-Gage) application directory: one per script that adds an
///     item, that a script names in OpenMenu, CreateMenu or SetPrevMenu, or that calls MenuBackground, CreatePopupMenu,
///     CreateMenu or SetPrevMenu or has a member named OnDisplay (BMT's menu rule; the game's rule is not read; 517 on
///     retail, measured 2026-11-17). FormID:
///     domain <see cref="ShadowkeyRecordSource.MenuDomain" /> and the script's 24-bit name hash, so a menu and its script
///     share an index; EditorID: the script's plus <c>_Menu</c>. Facts of the script's text only, read by
///     <see cref="ShadowkeyMenuReader" />; no kind. The scripts are Latin-1 text, one byte one character; the install's
///     binary files are LITTLE-endian (the N-Gage's ARM), which nothing here reads. See
///     docs/formats/reference/shadowkey.md.
///     <para>
///         Fields, in this order: <c>Script</c> (the relative path as the install spells it), <c>Summary</c>,
///         <c>Basis</c> (which facts of the rule hold), <c>Openers</c> (how many OpenMenu calls name the script, from how
///         many scripts), <c>Lines</c> (the members in print order with their variants, items and effects), then, each
///         when it has a line, <c>OpenedBy</c> (each OpenMenu call: caller, member, line, receiver, the caller's facts
///         and the stored heads around the call), <c>OpenerNames</c> (each opener's receiver-less SetUseText and SetName
///         call statements of Init), <c>Where</c> (the rows that load an opener, by zone and entities.txt kind),
///         <c>AlsoNamedBy</c> (the CreateMenu and SetPrevMenu calls), <c>NamedInSkippedTokens</c> and
///         <c>NamedByNothing</c> (<see cref="NamedByNothingSentence" />), the namings found by
///         <see cref="ShadowkeyMenuOpenings.Find" />; then <c>Conditions</c> (per variant with a head, each stored head
///         with its keyword's line, then after <c>=&gt;</c> the parts as Lines prints them), <c>Items</c> (one line per
///         item), <c>CallsByName</c>, <c>Notes</c> (when any) and <c>Reading</c> (<see cref="ReadingSentence" />). In
///         Lines a head with a reading by <see cref="ShadowkeyMenuConditions" /> prints it ("when" for an if, an else or
///         a case, adjacent ones merged with "and"; "repeated while" for a while) and every other head its stored form.
///         A multi-line field is its lines joined with a line feed.
///         Every line number counts CR LF, LF and a lone CR each as one line end. The FULL name is the first item text in
///         print order, else the relative path.
///     </para>
///     <para>
///         Bounds: <c>Lines</c>, <c>Conditions</c> and <c>Items</c> hold at most <see cref="MaximumFieldCharacters" />
///         each, cut at a line end with a last line that says how many lines are not shown; a head longer than
///         <see cref="MaximumHeadCharacters" /> is named by its length; the records together keep at most
///         <see cref="MaximumTotalCharacters" /> of those three fields, in key order, and from the first record that would
///         pass it each of its three fields says so; <c>CallsByName</c> lists at most <see cref="MaximumCallNames" />
///         names and <c>Notes</c> at most <see cref="MaximumNoteLines" /> lines, then how many more; <c>OpenedBy</c>,
///         <c>OpenerNames</c>, <c>AlsoNamedBy</c> and <c>NamedInSkippedTokens</c> at most
///         <see cref="MaximumListLines" /> lines and <c>Where</c> at most <see cref="MaximumWhereZones" /> zones, then how
///         many more.
///     </para>
/// </summary>
internal static class ShadowkeyMenuRecords
{
    /// <summary>The most characters of one of Lines, Conditions and Items.</summary>
    public const int MaximumFieldCharacters = 65_536;

    /// <summary>The most characters of Lines, Conditions and Items the menu records of one install keep together.</summary>
    public const long MaximumTotalCharacters = 8L * 1024 * 1024;

    /// <summary>The longest head printed as it is stored.</summary>
    public const int MaximumHeadCharacters = 2048;

    /// <summary>The most names CallsByName lists.</summary>
    public const int MaximumCallNames = 256;

    /// <summary>The most lines Notes holds.</summary>
    public const int MaximumNoteLines = 64;

    /// <summary>The most lines each of OpenedBy, OpenerNames, AlsoNamedBy and NamedInSkippedTokens (and a script record's Opens) holds.</summary>
    public const int MaximumListLines = 256;

    /// <summary>The most zone lines Where holds.</summary>
    public const int MaximumWhereZones = 64;

    /// <summary>The Reading field of every menu record.</summary>
    public const string ReadingSentence =
        "BMT's reading of the script's text, not of the game's program. A script has a menu record when its text adds an item, a script names it in OpenMenu, CreateMenu or SetPrevMenu, or it calls MenuBackground, CreatePopupMenu, CreateMenu or SetPrevMenu or has a member named OnDisplay (BMT's rule; Basis names which hold). A page is a member that adds an item; a variant is the outermost block that directly holds one; Init is printed first (else OnDisplay). A text in quotes is the item's string, or the stringtable.eng entry of the item's integer, read as a 0-based id; the lines marked ! (effects) are the statements BMT shows (calls of the player, the level, the opener, the menu calls and the script's own members, and returns); what the game does with either is not read. Lines are counted with CR LF, LF and a lone CR as line ends. A choice calls its target on the menu with no arguments. Native menu names ignore ASCII case. Script member names match exactly, in declaration order. Source references use BMT's normalized script index. The retail loader appends .s to the decoded spelling. A file in the install is evidence for a possible opening. An ordinary Back press can be consumed by the widget; otherwise the menu requests its stored filename's stem plus Back with no arguments. A SetUseText text in quotes is the stringtable.eng entry of its integer, read as a 0-based id in the same way; a SetName integer is a 0-based stringtable.eng id by the program reading. A 'when' summarizes the stored condition. Roll bounds use the known receiver and signed operands. Conditions keeps each authored head.";

    /// <summary>The NamedByNothing field of a menu record that no naming call of the install targets.</summary>
    public const string NamedByNothingSentence =
        "no script of this install names it in OpenMenu, CreateMenu or SetPrevMenu; whether the program opens it by name is not read; Back target unknown (stored path unknown)";

    private const string ScriptField = "Script";
    private const string SummaryField = "Summary";
    private const string BasisField = "Basis";
    private const string LinesField = "Lines";
    private const string ConditionsField = "Conditions";
    private const string ItemsField = "Items";
    private const string CallsByNameField = "CallsByName";
    private const string NotesField = "Notes";
    private const string ReadingField = "Reading";
    private const string OpenersField = "Openers";
    private const string OpenedByField = "OpenedBy";
    private const string OpenerNamesField = "OpenerNames";
    private const string WhereField = "Where";
    private const string AlsoNamedByField = "AlsoNamedBy";
    private const string NamedInSkippedTokensField = "NamedInSkippedTokens";
    private const string NamedByNothingField = "NamedByNothing";
    private const string MenuSuffix = "_Menu";
    private const string OnDisplayName = "OnDisplay";
    private const string ReturnName = "return";
    private const string InitName = "Init";
    private const string SetNameName = "SetName";
    private const string SetUseTextName = "SetUseText";

    /// <summary>The entities.txt kind of a row whose id the table lacks, or of every row when the install ships no table.</summary>
    internal const int UnknownKind = -1;

    // SetName takes a 0-based stringtable.eng id, and an entity that is never named keeps string 14 "Unnamed": the
    // program's reading in docs/formats/reference/shadowkey.md line 120.
    private const string UnnamedSuffix = " (an entity keeps string 14 \"Unnamed\" when Init sets no name)";

    private const string NotKeptSentence =
        "(not kept: the menu records' 8388608-character budget is spent; the script record holds the source)";

    /// <summary>The FormID of the menu record of <paramref name="key" />: the menu domain and the key's 24-bit hash.</summary>
    /// <param name="key">The script's key (the hash ignores case).</param>
    /// <returns>The FormID.</returns>
    public static uint FormIdOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ClassicFormIdScheme.Compose(ShadowkeyRecordSource.MenuDomain,
            ClassicNameHash.Of(key, ShadowkeyScriptRecords.HashBits));
    }

    /// <summary>The EditorID of the menu record of <paramref name="key" />: its script's EditorID and <c>_Menu</c>.</summary>
    /// <param name="key">The script's key.</param>
    /// <returns>The EditorID, for example <c>almatheaconvo_s_Menu</c>.</returns>
    public static string EditorIdOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ShadowkeyScriptRecords.EditorIdOf(key) + MenuSuffix;
    }

    /// <summary>
    ///     Per target key, the naming methods (OpenMenu, CreateMenu, SetPrevMenu) whose calls name it: the namings of
    ///     <see cref="ShadowkeyMenuOpenings.Find" /> that lie in a kept method (every call of every kept method, any
    ///     receiver, in a head or not, closed or not, unstructured methods included, whose first argument is one string)
    ///     and whose name <see cref="ShadowkeyMenuNames.Resolve" /> finds among the keys. This method holds the naming
    ///     rule: the record set and Basis (through <see cref="MethodsByTarget" />, the same body) and
    ///     <see cref="NamedKeys" /> all read it, so a later change of the rule replaces this body.
    /// </summary>
    /// <param name="scripts">The parsed scripts.</param>
    /// <param name="keys">The keys of the install's script index.</param>
    /// <param name="cancellationToken">Checked before each script.</param>
    /// <returns>The naming methods per target.</returns>
    internal static Dictionary<string, HashSet<string>> NamingsByTarget(IReadOnlyList<ShadowkeyParsedScript> scripts,
        IReadOnlySet<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(keys);
        return MethodsByTarget(ShadowkeyMenuOpenings.Find(scripts, keys, cancellationToken));
    }

    /// <summary>
    ///     The lines joined by line feeds, null when there is none; past <paramref name="maximum" /> lines, the first
    ///     <paramref name="maximum" /> and a last line <c>... and N more</c> followed by <paramref name="unit" />.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="maximum">The most lines shown.</param>
    /// <param name="unit">What the count line appends after <c>more</c> (empty, or <c> zones</c>).</param>
    /// <returns>The field, or null.</returns>
    internal static string? Bounded(List<string> lines, int maximum, string unit)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(unit);
        if (lines.Count == 0)
        {
            return null;
        }

        if (lines.Count <= maximum)
        {
            return string.Join("\n", lines);
        }

        return string.Join("\n", lines.Take(maximum)) + string.Create(CultureInfo.InvariantCulture,
            $"\n... and {lines.Count - maximum} more{unit}");
    }

    /// <summary>The keys some naming call names: the key set of <see cref="NamingsByTarget" />, never a rule of its own.</summary>
    /// <param name="scripts">The parsed scripts.</param>
    /// <param name="keys">The keys of the install's script index.</param>
    /// <param name="cancellationToken">Checked before each script.</param>
    /// <returns>The named keys.</returns>
    internal static HashSet<string> NamedKeys(IReadOnlyList<ShadowkeyParsedScript> scripts, IReadOnlySet<string> keys,
        CancellationToken cancellationToken)
    {
        return new HashSet<string>(NamingsByTarget(scripts, keys, cancellationToken).Keys, StringComparer.Ordinal);
    }

    /// <summary>The menu records of the context's scripts, in key order (see the type summary).</summary>
    /// <param name="context">The parsed scripts, the keys and the English table.</param>
    /// <param name="cancellationToken">Checked before each script and while each is read.</param>
    /// <returns>The records.</returns>
    public static List<GenericEsmRecord> Build(ShadowkeyMenuContext context, CancellationToken cancellationToken)
    {
        return Build(context, MaximumTotalCharacters, cancellationToken);
    }

    /// <summary>The records, with the total character bound given (tests reach it with a small one).</summary>
    /// <param name="context">The parsed scripts, the keys and the English table.</param>
    /// <param name="maximumTotalCharacters">The most characters of Lines, Conditions and Items kept together.</param>
    /// <param name="cancellationToken">Checked before each script and while each is read.</param>
    /// <returns>The records.</returns>
    internal static List<GenericEsmRecord> Build(ShadowkeyMenuContext context, long maximumTotalCharacters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumTotalCharacters);
        cancellationToken.ThrowIfCancellationRequested();

        // One find: the record set and Basis read its methods per target, the naming fields its namings.
        var found = ShadowkeyMenuOpenings.Find(context.Scripts, context.Keys, cancellationToken);
        var namings = MethodsByTarget(found);
        var candidates = new List<MenuCandidate>();
        var menuKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in context.Scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var addsItems = ShadowkeyMenuReader.HasAnchor(script);
            var namedBy = namings.GetValueOrDefault(script.Key);
            var markers = Markers(script);
            var onDisplay = script.Script.Methods.Any(static method =>
                string.Equals(method.Name, OnDisplayName, StringComparison.Ordinal));
            if (!addsItems && namedBy is null && markers.Count == 0 && !onDisplay)
            {
                continue;
            }

            candidates.Add(new MenuCandidate(script, addsItems, namedBy, markers, onDisplay));
            menuKeys.Add(script.Key);
        }

        // The second pass: a caller's facts need the whole record set ("has a menu record").
        var facts = new NamingFacts(context, found, menuKeys);
        var records = new List<GenericEsmRecord>(candidates.Count);
        var kept = 0L;
        var spent = false;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var script = candidate.Script;
            var named = facts.Of(script.Key);
            var menu = ShadowkeyMenuReader.Read(script, context.English, cancellationToken, facts.ReceiverOf(script.Key), facts.RollHostOf(script.Key));
            var lines = Field(LinesOf(menu, context.English)) ?? string.Empty;
            var conditions = Field(ConditionsOf(menu));
            var items = Field(ItemsOf(menu, context.English));
            var size = (long)lines.Length + (conditions?.Length ?? 0) + (items?.Length ?? 0);
            if (!spent && kept + size <= maximumTotalCharacters)
            {
                kept += size;
            }
            else
            {
                spent = true;
                lines = NotKeptSentence;
                conditions = conditions is null ? null : NotKeptSentence;
                items = items is null ? null : NotKeptSentence;
            }

            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [ScriptField] = script.RelativePath,
                [SummaryField] = SummaryOf(menu, script.Script.Methods.Count),
                [BasisField] = BasisOf(candidate.AddsItems, candidate.NamedBy, candidate.Markers, candidate.OnDisplay),
                [OpenersField] = facts.OpenersOf(script.Key, named.Openings),
                [LinesField] = lines
            };
            facts.AddFields(fields, script.Key, named);
            if (conditions is not null)
            {
                fields[ConditionsField] = conditions;
            }

            if (items is not null)
            {
                fields[ItemsField] = items;
            }

            fields[CallsByNameField] = CallsByNameOf(script.Script);
            if (NotesOf(menu.Notes) is { } notes)
            {
                fields[NotesField] = notes;
            }

            fields[ReadingField] = ReadingSentence;
            records.Add(new GenericEsmRecord
            {
                FormId = FormIdOf(script.Key),
                RecordType = ShadowkeyRecordSource.MenuRecordType,
                EditorId = EditorIdOf(script.Key),
                FullName = FullNameOf(menu, context.English) ?? script.RelativePath,
                Fields = fields
            });
        }

        return records;
    }

    /// <summary>
    ///     The lines of the Lines field: per member in print order its header, then per variant its header (none for the
    ///     body) and its entries, the effects outside the variants, and the other statements counted.
    /// </summary>
    /// <param name="menu">The menu reading.</param>
    /// <param name="english">The English texts by id, or null when no table was read.</param>
    /// <returns>The lines, at least one.</returns>
    internal static List<string> LinesOf(ShadowkeyMenuScript menu, IReadOnlyList<string>? english)
    {
        ArgumentNullException.ThrowIfNull(menu);
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        if (menu.Members.Count == 0)
        {
            lines.Add("no method kept (see the script record's Reader)");
            return lines;
        }

        foreach (var member in menu.Members)
        {
            var head = string.Create(culture, $"{member.Name} (line {member.Line})");
            if (member.Unstructured is { } reason)
            {
                lines.Add(head + ", unstructured: " + reason);
                continue;
            }

            if (member.Variants.Count == 0)
            {
                lines.Add(head + ", no item:");
                AddEntries(lines, member.Outside, member.OutsideOther, english);
                continue;
            }

            if (member.Variants.Count == 1 && member.Variants[0].BlockId == 0)
            {
                lines.Add(head + ":");
                AddEntries(lines, member.Variants[0].Entries, member.Variants[0].OtherStatements, english);
                continue;
            }

            var count = member.Variants.Count;
            lines.Add(head + string.Create(culture,
                $", {count} {ShadowkeyMenuReader.Plural(count, "variant", "variants")}:"));
            for (var k = 0; k < count; k++)
            {
                var variant = member.Variants[k];
                lines.Add(VariantHeader(k + 1, variant));
                AddEntries(lines, variant.Entries, variant.OtherStatements, english);
            }

            if (member.Outside.Count > 0 || member.OutsideOther > 0)
            {
                lines.Add("  outside its variants:");
                AddEntries(lines, member.Outside, member.OutsideOther, english);
            }
        }

        return lines;
    }

    /// <summary>
    ///     The lines of the Conditions field: per variant with a head, its stored heads with their keyword lines, then
    ///     <c> =&gt; </c> and the parts as the variant's Lines header prints them (without <c>no ClearMenu before</c>).
    /// </summary>
    /// <param name="menu">The menu reading.</param>
    /// <returns>The lines; none when no variant has a head.</returns>
    internal static List<string> ConditionsOf(ShadowkeyMenuScript menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        foreach (var member in menu.Members)
        {
            for (var k = 0; k < member.Variants.Count; k++)
            {
                var variant = member.Variants[k];
                if (variant.Heads.Count == 0)
                {
                    continue;
                }

                var parts = variant.Heads.Select(h => HeaderPart(h) + string.Create(culture, $" [line {h.Line}]"));
                lines.Add(string.Create(culture, $"{member.Name}.{k + 1}, line {variant.Line}: ") +
                          string.Join("; ", parts) + " => " +
                          string.Join("; ", ReadingParts(variant.Heads, false)));
            }
        }

        return lines;
    }

    /// <summary>The lines of the Items field: one per item in print order.</summary>
    /// <param name="menu">The menu reading.</param>
    /// <param name="english">The English texts by id, or null when no table was read.</param>
    /// <returns>The lines; none when no member adds an item.</returns>
    internal static List<string> ItemsOf(ShadowkeyMenuScript menu, IReadOnlyList<string>? english)
    {
        ArgumentNullException.ThrowIfNull(menu);
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        foreach (var member in menu.Members)
        {
            for (var k = 0; k < member.Variants.Count; k++)
            {
                var n = 0;
                foreach (var entry in member.Variants[k].Entries)
                {
                    if (entry.Kind == ShadowkeyMenuEntryKind.Effect || entry.Text is null)
                    {
                        continue;
                    }

                    n++;
                    var isChoice = entry.Kind == ShadowkeyMenuEntryKind.Choice;
                    var builder = new StringBuilder();
                    builder.Append(culture, $"{member.Name}.{k + 1}.{n}, line {entry.Line}: ");
                    builder.Append(isChoice ? "choice, " : "static, ");
                    builder.Append(ItemTextForm(entry.Text, english));
                    if (entry.After.Count > 0)
                    {
                        builder.Append(", then ").Append(string.Join(", ", entry.After));
                    }

                    if (isChoice && entry.Target is not null)
                    {
                        builder.Append(" -> ").Append(ItemTargetForm(entry.Target));
                    }

                    if (!entry.Cleared)
                    {
                        builder.Append("; no ClearMenu before");
                    }

                    lines.Add(builder.ToString());
                }
            }
        }

        return lines;
    }

    /// <summary>One head as a part of a variant header and of a Conditions line.</summary>
    /// <param name="head">The head.</param>
    /// <returns>The part, for example <c>else of if (Level.saved_Gate = 2)</c>.</returns>
    internal static string HeaderPart(ShadowkeyMenuHead head)
    {
        ArgumentNullException.ThrowIfNull(head);
        if (LongHead(head) is { } sentence)
        {
            return sentence;
        }

        return head.Kind switch
        {
            ShadowkeySimkinBlockKind.If => "if (" + head.Head + ")",
            ShadowkeySimkinBlockKind.Else => head.IfHead is null ? "else" : "else of if (" + head.IfHead + ")",
            ShadowkeySimkinBlockKind.While => "repeated while (" + head.Head + ")",
            ShadowkeySimkinBlockKind.For => "for (" + head.Head + ")",
            ShadowkeySimkinBlockKind.Foreach => "foreach (" + head.Head + ")",
            ShadowkeySimkinBlockKind.Case => head.SwitchHead is null
                ? "case " + head.Head
                : "case " + head.Head + " of switch (" + head.SwitchHead + ")",
            _ => string.Empty
        };
    }

    /// <summary>One head as a part of an entry's suffix.</summary>
    /// <param name="head">The head.</param>
    /// <returns>The part, for example <c>in if (Item.GetQuantity() != 1)</c>.</returns>
    internal static string SuffixPart(ShadowkeyMenuHead head)
    {
        ArgumentNullException.ThrowIfNull(head);
        if (LongHead(head) is { } sentence)
        {
            return sentence;
        }

        return head.Kind switch
        {
            ShadowkeySimkinBlockKind.While => HeaderPart(head),
            ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.Else or ShadowkeySimkinBlockKind.For
                or ShadowkeySimkinBlockKind.Foreach or ShadowkeySimkinBlockKind.Case => "in " + HeaderPart(head),
            _ => string.Empty
        };
    }

    /// <summary>The sentence that stands for a head past <see cref="MaximumHeadCharacters" />, or null.</summary>
    private static string? LongHead(ShadowkeyMenuHead head)
    {
        var length = (head.Head?.Length ?? 0) + (head.IfHead?.Length ?? 0) + (head.SwitchHead?.Length ?? 0);
        return length > MaximumHeadCharacters
            ? string.Create(CultureInfo.InvariantCulture,
                $"(a condition of {length} characters at line {head.Line}; the script record holds it)")
            : null;
    }

    /// <summary>
    ///     The parts of a run of heads as Lines prints them: a head with a reading prints it (an if, an else or a case
    ///     <c>when R</c>, a while <c>repeated while R</c>), adjacent <c>when</c> parts merged into one with " and " (an
    ///     or-join among several put in parentheses); every other head, and a head past
    ///     <see cref="MaximumHeadCharacters" />, keeps the stored part (<see cref="HeaderPart" />, or
    ///     <see cref="SuffixPart" /> in a suffix).
    /// </summary>
    private static List<string> ReadingParts(IReadOnlyList<ShadowkeyMenuHead> heads, bool suffix)
    {
        var parts = new List<string>(heads.Count);
        var whenParts = new List<ShadowkeyMenuReading>();
        foreach (var head in heads)
        {
            var reading = LongHead(head) is null ? head.Reading : null;
            var isWhen = head.Kind is ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.Else
                or ShadowkeySimkinBlockKind.Case;
            if (reading is { Text: not null } && isWhen)
            {
                whenParts.Add(reading);
                continue;
            }

            AddWhen(parts, whenParts);
            if (reading is { Text: { } text } && head.Kind == ShadowkeySimkinBlockKind.While)
            {
                parts.Add("repeated while " + text);
            }
            else
            {
                parts.Add(suffix ? SuffixPart(head) : HeaderPart(head));
            }
        }

        AddWhen(parts, whenParts);
        return parts;
    }

    /// <summary>Adds the pending <c>when</c> readings as one part, joined with " and ", and clears them.</summary>
    private static void AddWhen(List<string> parts, List<ShadowkeyMenuReading> whenParts)
    {
        if (whenParts.Count == 0)
        {
            return;
        }

        var several = whenParts.Count > 1;
        parts.Add("when " + string.Join(" and ",
            whenParts.Select(r => several && r.IsOrJoin ? "(" + r.Text + ")" : r.Text)));
        whenParts.Clear();
    }

    private static string VariantHeader(int k, ShadowkeyMenuVariant variant)
    {
        var parts = ReadingParts(variant.Heads, false);
        var firstItem = variant.Entries.FirstOrDefault(static entry => entry.Kind != ShadowkeyMenuEntryKind.Effect);
        if (firstItem is { Cleared: false })
        {
            parts.Add("no ClearMenu before");
        }

        var header = string.Create(CultureInfo.InvariantCulture, $"  {k}, line {variant.Line}");
        return parts.Count == 0 ? header : header + ": " + string.Join("; ", parts);
    }

    private static void AddEntries(List<string> lines, IReadOnlyList<ShadowkeyMenuEntry> entries, int others,
        IReadOnlyList<string>? english)
    {
        foreach (var entry in entries)
        {
            var text = entry.Kind switch
            {
                ShadowkeyMenuEntryKind.StaticItem => LineTextForm(entry.Text, english),
                ShadowkeyMenuEntryKind.Choice => "> " + LineTextForm(entry.Text, english) + " -> " +
                                                 LineTargetForm(entry.Target),
                _ => "! " + entry.Source
            };
            lines.Add("    " + text + Suffix(entry));
        }

        if (others > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"    ({others} other {ShadowkeyMenuReader.Plural(others, "statement", "statements")})"));
        }
    }

    private static string Suffix(ShadowkeyMenuEntry entry)
    {
        var parts = ReadingParts(entry.Within, true);
        if (entry.AfterReturnLine is { } line)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"after the return at line {line}"));
        }

        return parts.Count == 0 ? string.Empty : "  (" + string.Join("; ", parts) + ")";
    }

    /// <summary>An item's text as Lines prints it: a quoted text, else the source in angle brackets.</summary>
    private static string LineTextForm(ShadowkeyMenuText? text, IReadOnlyList<string>? english)
    {
        if (text is null)
        {
            return "<>";
        }

        var culture = CultureInfo.InvariantCulture;
        return text.Kind switch
        {
            ShadowkeyMenuTextKind.StringId when text.Id is { } id && TextOf(english, id) is { } value => Quote(value),
            ShadowkeyMenuTextKind.StringId => string.Create(culture, $"<string {text.Id}>"),
            ShadowkeyMenuTextKind.Literal => Quote(text.Value ?? string.Empty),
            ShadowkeyMenuTextKind.BareName when text.Id is { } id => string.Create(culture,
                $"<{text.Name} = string {id}>"),
            ShadowkeyMenuTextKind.BareName => "<" + text.Name + " = " + Quote(text.Value ?? string.Empty) + ">",
            _ => "<" + text.Source + ">"
        };
    }

    /// <summary>An item's text as Items prints it.</summary>
    private static string ItemTextForm(ShadowkeyMenuText text, IReadOnlyList<string>? english)
    {
        var culture = CultureInfo.InvariantCulture;
        switch (text.Kind)
        {
            case ShadowkeyMenuTextKind.StringId when text.Id is { } id:
                return string.Create(culture, $"string {id}") + IdState(english, id);
            case ShadowkeyMenuTextKind.Literal:
                return "literal " + Quote(text.Value ?? string.Empty);
            case ShadowkeyMenuTextKind.BareName when text.Id is { } id:
                return "bare name " + text.Name + string.Create(culture, $" = string {id}") + IdState(english, id);
            case ShadowkeyMenuTextKind.BareName:
                return "bare name " + text.Name + " = " + Quote(text.Value ?? string.Empty);
            default:
                var builder = new StringBuilder("expression ").Append(text.Source);
                foreach (var named in text.NamedIds)
                {
                    builder.Append(culture, $"; names string {named}");
                    if (TextOf(english, named) is { } value)
                    {
                        builder.Append(", stored text: ").Append(ShadowkeySimkinLines.Escape(value));
                    }
                    else
                    {
                        builder.Append(IdState(english, named));
                    }
                }

                return builder.ToString();
        }
    }

    /// <summary><c> (past the table)</c> or <c> (no table was read)</c> for an id without a text; empty otherwise.</summary>
    private static string IdState(IReadOnlyList<string>? english, int id)
    {
        if (english is null)
        {
            return " (no table was read)";
        }

        return id >= 0 && id < english.Count ? string.Empty : " (past the table)";
    }

    private static string? TextOf(IReadOnlyList<string>? english, int id)
    {
        return english is not null && id >= 0 && id < english.Count ? english[id] : null;
    }

    /// <summary>A choice's target as Lines prints it.</summary>
    private static string LineTargetForm(ShadowkeyMenuTarget? target)
    {
        if (target is null)
        {
            return "<>";
        }

        var written = ShadowkeySimkinLines.Escape(target.Written);
        return target.Kind switch
        {
            ShadowkeyMenuTargetKind.Member => target.MemberName ?? written,
            ShadowkeyMenuTargetKind.NativeMenuMethod => Quote(target.Native!.Name) + (target.Native.Name switch
            {
                "Quit" when target.Receiver != ShadowkeyMenuReceiver.RegisteredScreen => " (menu method: closes this menu)",
                "QuitToMenu" => " (menu method: requests a menu transition)",
                "ActuallySaveGame" => " (menu method: requests a save)",
                _ => " (menu method)"
            }),
            ShadowkeyMenuTargetKind.RegisteredScreenMethod => Quote(target.Native!.Name) +
                (target.MemberLine is not { } line ? " (registered-screen method)" :
                    target.SkippedKind == null ? FormattableString.Invariant($" (registered-screen method; script member on ordinary menu, line {line})") :
                    FormattableString.Invariant($" (registered-screen method; {SkippedReason(target.SkippedKind)} on ordinary menu, line {line})")),
            ShadowkeyMenuTargetKind.SkippedMember => Quote(target.Written) + FormattableString.Invariant(
                $" ({SkippedReason(target.SkippedKind)}, line {target.MemberLine}; BMT's reader keeps no method of it)"),
            ShadowkeyMenuTargetKind.NoMember => Quote(target.Written) + (target.Native == null
                ? " (no script or native menu method found)" : " (no member on ordinary menu)"),
            _ => "<" + target.Written + ">"
        };
    }

    /// <summary>A choice's target as Items prints it: the member with its line, else as Lines prints it.</summary>
    private static string ItemTargetForm(ShadowkeyMenuTarget target)
    {
        var culture = CultureInfo.InvariantCulture;
        return target.Kind switch
        {
            ShadowkeyMenuTargetKind.Member => string.Create(culture,
                $"{target.MemberName} (member, line {target.MemberLine})"),
            _ => LineTargetForm(target)
        };
    }

    private static string SkippedReason(ShadowkeySimkinMemberKind? kind)
    {
        return kind switch
        {
            ShadowkeySimkinMemberKind.Field => "a field of this name",
            ShadowkeySimkinMemberKind.Unfinished => "a member of this name is unfinished",
            _ => "a member of this name has no body"
        };
    }

    private static string Quote(string value)
    {
        return "\"" + ShadowkeySimkinLines.Escape(value) + "\"";
    }

    /// <summary>
    ///     The Summary: the pages, their variants, items and effects, and the other members; or that no member adds an
    ///     item, with the kept methods' count.
    /// </summary>
    private static string SummaryOf(ShadowkeyMenuScript menu, int keptMethods)
    {
        var culture = CultureInfo.InvariantCulture;
        if (keptMethods == 0)
        {
            return "BMT's reading: no member adds an item; no method kept";
        }

        var pages = 0;
        var variants = 0;
        var items = 0;
        var effects = 0;
        foreach (var member in menu.Members)
        {
            if (member.Variants.Count == 0)
            {
                continue;
            }

            pages++;
            variants += member.Variants.Count;
            effects += member.Outside.Count;
            foreach (var variant in member.Variants)
            {
                foreach (var entry in variant.Entries)
                {
                    if (entry.Kind == ShadowkeyMenuEntryKind.Effect)
                    {
                        effects++;
                    }
                    else
                    {
                        items++;
                    }
                }
            }
        }

        var others = keptMethods - pages;
        if (pages == 0)
        {
            return string.Create(culture,
                $"BMT's reading: no member adds an item; {others} {ShadowkeyMenuReader.Plural(others, "member", "members")}");
        }

        var builder = new StringBuilder();
        builder.Append(culture,
            $"BMT's reading: {pages} {ShadowkeyMenuReader.Plural(pages, "page", "pages")}, {variants} {ShadowkeyMenuReader.Plural(variants, "variant", "variants")}, {items} {ShadowkeyMenuReader.Plural(items, "item", "items")}");
        if (effects > 0)
        {
            builder.Append(culture, $", {effects} {ShadowkeyMenuReader.Plural(effects, "effect", "effects")}");
        }

        if (others > 0)
        {
            builder.Append(culture, $"; {others} other {ShadowkeyMenuReader.Plural(others, "member", "members")}");
        }

        return builder.ToString();
    }

    /// <summary>The facts of the menu rule that hold (items, namings, marker calls, an OnDisplay member), joined by "; ".</summary>
    private static string BasisOf(bool addsItems, HashSet<string>? namedBy, List<string> markers, bool onDisplay)
    {
        var parts = new List<string>(4);
        if (addsItems)
        {
            parts.Add("adds items");
        }

        if (namedBy is not null)
        {
            parts.Add("named by a script (" +
                      string.Join(", ", ShadowkeyMenuNames.NamingMethods.Where(namedBy.Contains)) + ")");
        }

        if (markers.Count > 0)
        {
            parts.Add("calls " + string.Join(", ", markers));
        }

        if (onDisplay)
        {
            parts.Add("has a member named OnDisplay");
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    ///     The marker calls a script holds, in Basis order: receiver-less MenuBackground, CreatePopupMenu,
    ///     CreateMenu and SetPrevMenu calls of a structured kept method whose place is closed and in a statement.
    /// </summary>
    private static List<string> Markers(ShadowkeyParsedScript script)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var methods = script.Script.Methods;
        var count = Math.Min(methods.Count, script.Bodies.Count);
        for (var m = 0; m < count; m++)
        {
            var calls = methods[m].Calls;
            foreach (var place in script.Bodies[m].CallPlaces)
            {
                if (place.CallOrdinal >= calls.Count || !place.IsClosed || place.HeadBlockId is not null ||
                    place.StatementOrdinal is null)
                {
                    continue;
                }

                var call = calls[place.CallOrdinal];
                if (call.Receiver.Length == 0 && ShadowkeyMenuNames.MarkerCalls.Contains(call.Method))
                {
                    found.Add(call.Method);
                }
            }
        }

        return ShadowkeyMenuNames.MarkerCalls.Where(found.Contains).ToList();
    }

    /// <summary>
    ///     Per target key, the names of the methods of the namings that lie in a kept method and resolve (the naming rule
    ///     of <see cref="NamingsByTarget" />).
    /// </summary>
    private static Dictionary<string, HashSet<string>> MethodsByTarget(List<ShadowkeyMenuNaming> namings)
    {
        var methods = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var naming in namings)
        {
            if (naming.InSkippedTokens || naming.Target is not { } target)
            {
                continue;
            }

            if (!methods.TryGetValue(target, out var names))
            {
                names = new HashSet<string>(StringComparer.Ordinal);
                methods.Add(target, names);
            }

            names.Add(ShadowkeyMenuOpenings.NameOf(naming.Method));
        }

        return methods;
    }

    /// <summary>
    ///     The Openers field: <c>1 opening call: {caller} {member}</c>, <c>{n} opening calls in {m} scripts (see
    ///     OpenedBy)</c>, or <c>no opening call in this install's scripts</c>.
    /// </summary>
    private static string SourceOpenersOf(List<ShadowkeyMenuNaming> openings)
    {
        if (openings.Count == 0)
        {
            return "no opening call in this install's scripts";
        }

        if (openings.Count == 1)
        {
            var call = openings[0];
            var summary = "1 opening call: " + call.Caller + " " + call.Member;
            return call.Requested is { } path && ShadowkeyMenuNames.InstallKey(path) != call.Target
                ? summary + " (source reference; see requested path in OpenedBy)" : summary;
        }

        var callers = openings.Select(static naming => naming.Caller).Distinct(StringComparer.Ordinal).Count();
        return string.Create(CultureInfo.InvariantCulture,
            $"{openings.Count} opening calls in {callers} {ShadowkeyMenuReader.Plural(callers, "script", "scripts")} (see OpenedBy)");
    }

    /// <summary>
    ///     Every receiver-less call name of the kept methods (heads and unstructured methods included, <c>return</c> left
    ///     out) with its count, by count descending then name ordinal; past <see cref="MaximumCallNames" /> names, how
    ///     many more.
    /// </summary>
    private static string CallsByNameOf(ShadowkeySimkinScript script)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var method in script.Methods)
        {
            foreach (var call in method.Calls)
            {
                if (call.Receiver.Length == 0 && !string.Equals(call.Method, ReturnName, StringComparison.Ordinal))
                {
                    counts[call.Method] = counts.GetValueOrDefault(call.Method) + 1;
                }
            }
        }

        if (counts.Count == 0)
        {
            return "no receiver-less call";
        }

        var culture = CultureInfo.InvariantCulture;
        var ordered = counts.OrderByDescending(static pair => pair.Value)
            .ThenBy(static pair => pair.Key, StringComparer.Ordinal)
            .ToList();
        var shown = string.Join(", ", ordered.Take(MaximumCallNames)
            .Select(pair => string.Create(culture, $"{pair.Key} {pair.Value}")));
        if (ordered.Count <= MaximumCallNames)
        {
            return shown;
        }

        var rest = ordered.Count - MaximumCallNames;
        return shown + string.Create(culture,
            $", ... and {rest} more {ShadowkeyMenuReader.Plural(rest, "name", "names")}");
    }

    /// <summary>The Notes field: at most <see cref="MaximumNoteLines" /> lines, then how many more; null when none.</summary>
    private static string? NotesOf(IReadOnlyList<string> notes)
    {
        if (notes.Count == 0)
        {
            return null;
        }

        if (notes.Count <= MaximumNoteLines)
        {
            return string.Join("\n", notes);
        }

        return string.Join("\n", notes.Take(MaximumNoteLines)) + string.Create(CultureInfo.InvariantCulture,
            $"\n... and {notes.Count - MaximumNoteLines} more");
    }

    /// <summary>
    ///     The FULL name: the first item in print order whose text is a string id with a text, a literal, or a bare name
    ///     with a literal or an id in the table, and whose one-line summary is not empty; null when there is none.
    /// </summary>
    private static string? FullNameOf(ShadowkeyMenuScript menu, IReadOnlyList<string>? english)
    {
        foreach (var member in menu.Members)
        {
            foreach (var variant in member.Variants)
            {
                foreach (var entry in variant.Entries)
                {
                    if (entry.Text is not { } text)
                    {
                        continue;
                    }

                    var value = text.Kind switch
                    {
                        ShadowkeyMenuTextKind.StringId when text.Id is { } id => TextOf(english, id),
                        ShadowkeyMenuTextKind.Literal => text.Value,
                        ShadowkeyMenuTextKind.BareName when text.Id is { } id => TextOf(english, id),
                        ShadowkeyMenuTextKind.BareName => text.Value,
                        _ => null
                    };
                    if (value is not null && ClassicRecordNaming.Summarize(value) is { Length: > 0 } summary)
                    {
                        return summary;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     A field's lines joined by line feeds, null when there is none; past <see cref="MaximumFieldCharacters" /> cut at
    ///     a line end, the last line saying how many lines are not shown, the whole within the bound.
    /// </summary>
    private static string? Field(List<string> lines)
    {
        if (lines.Count == 0)
        {
            return null;
        }

        var whole = 0L;
        foreach (var line in lines)
        {
            whole += line.Length + 1;
        }

        if (whole - 1 <= MaximumFieldCharacters)
        {
            return string.Join("\n", lines);
        }

        var kept = 0;
        var length = 0L;
        while (kept < lines.Count)
        {
            var next = length + (kept > 0 ? 1 : 0) + lines[kept].Length;
            var rest = lines.Count - kept - 1;
            var tail = rest > 0 ? 1 + CutLine(rest).Length : 0;
            if (next + tail > MaximumFieldCharacters)
            {
                break;
            }

            length = next;
            kept++;
        }

        var cut = CutLine(lines.Count - kept);
        return kept == 0 ? cut : string.Join("\n", lines.Take(kept)) + "\n" + cut;
    }

    private static string CutLine(int rest)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"... {rest} more {ShadowkeyMenuReader.Plural(rest, "line", "lines")} not shown (the field's 65536-character budget; the script record holds the source)");
    }

    /// <summary>A script the menu rule keeps, with the facts its Basis states.</summary>
    private sealed record MenuCandidate(
        ShadowkeyParsedScript Script, bool AddsItems, HashSet<string>? NamedBy, List<string> Markers, bool OnDisplay);

    /// <summary>
    ///     The namings of one target, each list by caller key (ordinal) then line: its OpenMenu calls in kept methods, its
    ///     CreateMenu and SetPrevMenu calls in kept methods, its calls in skipped tokens; and whether no naming targets it.
    /// </summary>
    private sealed record TargetNamings(
        List<ShadowkeyMenuNaming> Openings, List<ShadowkeyMenuNaming> Others, List<ShadowkeyMenuNaming> Skipped,
        bool None);

    /// <summary>
    ///     The naming fields of one install's menu records: the namings indexed by target, the menu record set, the zones'
    ///     root scripts and visit order, the parsed scripts by key, and the context's rows.
    /// </summary>
    private sealed class NamingFacts
    {
        private readonly ShadowkeyMenuContext _context;
        private readonly HashSet<string> _menuKeys;
        private readonly Dictionary<string, List<ShadowkeyMenuNaming>> _byTarget = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _zoneRoots = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _zoneOrder = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ShadowkeyParsedScript> _scripts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ShadowkeyMenuNaming>> _otherRequests = new(StringComparer.Ordinal);
        private readonly HashSet<string> _ordinary = new(StringComparer.Ordinal);
        private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
        private readonly HashSet<string> _unknown = new(StringComparer.Ordinal);
        private readonly HashSet<string> _authoredCreateMenu = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Key, string Name), string> _backMembers = [];

        public NamingFacts(ShadowkeyMenuContext context, List<ShadowkeyMenuNaming> namings, HashSet<string> menuKeys)
        {
            _context = context;
            _menuKeys = menuKeys;
            foreach (var naming in namings)
            {
                if (naming.Target is not { } target)
                {
                    continue;
                }

                if (!_byTarget.TryGetValue(target, out var own))
                {
                    own = [];
                    _byTarget.Add(target, own);
                }

                own.Add(naming);
            }

            for (var z = 0; z < context.ZoneStems.Count; z++)
            {
                var stem = context.ZoneStems[z];
                _zoneOrder.TryAdd(stem, z);
                _zoneRoots.TryAdd(ShadowkeyScriptFiles.Normalize(stem + ".s"), stem);
            }

            foreach (var script in context.Scripts)
            {
                _scripts.TryAdd(script.Key, script);
                if (script.Script.Members.Any(child => child.Name == "CreateMenu"))
                {
                    _authoredCreateMenu.Add(script.Key);
                }
            }
            IndexRoutes(namings);
        }

        // Keep the route graph separate from the authored reference index that selects SMNU records.
        private void IndexRoutes(List<ShadowkeyMenuNaming> namings)
        {
            var forwards = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            foreach (var naming in namings)
            {
                if (Installed(naming) is not { } target || !CanDispatch(naming))
                {
                    continue;
                }

                if (target.Key != naming.Target && naming.Method != ShadowkeyMenuNamingMethod.SetPrevMenu)
                {
                    if (!_otherRequests.TryGetValue(target.Key, out var requests))
                    {
                        requests = [];
                        _otherRequests.Add(target.Key, requests);
                    }
                    requests.Add(naming);
                }

                if (naming.Method == ShadowkeyMenuNamingMethod.CreateMenu && OnSelf(naming))
                {
                    _registered.Add(target.Key);
                    if (_authoredCreateMenu.Contains(naming.Caller))
                    {
                        _unknown.Add(target.Key);
                    }
                }

                if (naming.Method != ShadowkeyMenuNamingMethod.OpenMenu)
                {
                    continue;
                }

                if (OnSelf(naming))
                {
                    if (!forwards.TryGetValue(naming.Caller, out var next))
                    {
                        next = [];
                        forwards.Add(naming.Caller, next);
                    }
                    next.Add(target.Key);
                }

                if ((naming.Receiver == "GetPlayer()" || (OnSelf(naming) && (RowsOf(naming.Caller) > 0 || _context.EntityScripts.Contains(naming.Caller)))) &&
                    _ordinary.Add(target.Key))
                {
                    queue.Enqueue(target.Key);
                }
            }

            while (queue.TryDequeue(out var caller))
            {
                if (!forwards.TryGetValue(caller, out var targets))
                {
                    continue;
                }

                foreach (var target in targets)
                {
                    if (_ordinary.Add(target))
                    {
                        queue.Enqueue(target);
                    }
                }
            }

            foreach (var naming in namings)
            {
                if (naming.Method == ShadowkeyMenuNamingMethod.OpenMenu && Installed(naming) is { } target &&
                    (!CanDispatch(naming) || naming.Receiver != "GetPlayer()" &&
                     (!OnSelf(naming) || (!_ordinary.Contains(naming.Caller) && RowsOf(naming.Caller) == 0))))
                {
                    _unknown.Add(target.Key);
                }
            }
        }

        public string OpenersOf(string key, List<ShadowkeyMenuNaming> openings)
        {
            var summary = SourceOpenersOf(openings);
            if (!_otherRequests.TryGetValue(key, out var requests))
            {
                return summary;
            }

            if (openings.Count == 0)
            {
                summary = "no OpenMenu call targets this file by the source-reference rule";
            }

            var readings = requests.Select(naming => FormattableString.Invariant(
                $"Loader spelling from {naming.Caller}, {naming.Member} line {naming.Line}") + OpeningDetail(naming)).ToList();
            return summary + "\n" + Bounded(readings, MaximumListLines, string.Empty);
        }

        public ShadowkeyRollHost RollHostOf(string key)
        {
            var entity = RowsOf(key) > 0 || _context.EntityScripts.Contains(key);
            // A stored CreateMenu name alone cannot prove a native registry miss or its executing receiver.
            var menu = _ordinary.Contains(key);
            if (entity && !menu && !_registered.Contains(key) && !_unknown.Contains(key))
            {
                return ShadowkeyRollHost.Entity;
            }

            return menu && !entity ? ShadowkeyRollHost.Menu : ShadowkeyRollHost.Unknown;
        }

        public ShadowkeyMenuReceiver ReceiverOf(string key)
        {
            if (_unknown.Contains(key) || RowsOf(key) > 0 || _ordinary.Contains(key) == _registered.Contains(key))
            {
                return ShadowkeyMenuReceiver.Unknown;
            }

            return _ordinary.Contains(key) ? ShadowkeyMenuReceiver.Ordinary : ShadowkeyMenuReceiver.RegisteredScreen;
        }

        private static bool OnSelf(ShadowkeyMenuNaming naming) => naming.Receiver is "" or "self";

        private static bool CanDispatch(ShadowkeyMenuNaming naming) =>
            naming.FirstDeclaration && naming.CompleteCall && !naming.InSkippedTokens && !naming.InUnstructuredMember;

        private ShadowkeyParsedScript? Installed(ShadowkeyMenuNaming naming) =>
            naming.Requested is { } path ? _scripts.GetValueOrDefault(ShadowkeyMenuNames.InstallKey(path)) : null;

        private string BackTarget(ShadowkeyParsedScript target, string path)
        {
            var name = ShadowkeyMenuNames.BackName(path);
            var cache = (target.Key, name);
            if (_backMembers.TryGetValue(cache, out var prior))
            {
                return prior;
            }

            var member = target.Script.Members.FirstOrDefault(child => string.Equals(child.Name, name, StringComparison.Ordinal));
            var detail = member == null ? "no exact script member" :
                FormattableString.Invariant($"{(member.Kind == ShadowkeySimkinMemberKind.Method ? "script member" : "first declaration has no kept method")}, line {ShadowkeySimkinLines.LineOf(target.LineStarts, member.SourceStart)}");
            var result = "Back requests " + Quote(name) + " (" + detail + ")";
            _backMembers.Add(cache, result);
            return result;
        }

        private string OpeningDetail(ShadowkeyMenuNaming naming)
        {
            var text = new StringBuilder("; source reference ").Append(Quote(naming.Target ?? ShadowkeyMenuNames.KeyOf(naming.NameAsRead)));
            if (naming.Target == null)
            {
                text.Append(" (no indexed file)");
            }
            if (naming.RawName != null)
            {
                text.Append("; authored ").Append(ShadowkeySimkinLines.Escape(naming.RawName));
            }

            if (naming.Requested is not { } path)
            {
                return text.Append("; requested path unknown; Back target unknown (stored path unknown)").ToString();
            }

            text.Append("; decoded ").Append(Quote(naming.DecodedName!));
            if (naming.Method == ShadowkeyMenuNamingMethod.SetPrevMenu)
            {
                return text.Append("; on a registered screen, this names the previous screen; no script load by this call").ToString();
            }

            var installed = Installed(naming);
            text.Append(naming.Method == ShadowkeyMenuNamingMethod.CreateMenu
                ? "; on a native registry miss, requested " : "; if the loader runs, requested ").Append(Quote(path));
            if (installed == null)
            {
                text.Append(_context.Keys.Contains(ShadowkeyMenuNames.InstallKey(path))
                    ? " (file indexed; script unavailable)" : " (file absent from this install)");
            }
            else
            {
                text.Append(" (install file ").Append(Quote(installed.RelativePath)).Append(')');
                if (!string.Equals(installed.RelativePath.Replace('/', '\\'), path, StringComparison.Ordinal))
                {
                    text.Append("; device matching of this spelling unknown");
                }
            }

            var routeKnown = CanDispatch(naming);
            var isPlayer = naming.Receiver == "GetPlayer()";
            var caller = ReceiverOf(naming.Caller);
            var entity = isPlayer || OnSelf(naming) && RowsOf(naming.Caller) > 0 &&
                         !_registered.Contains(naming.Caller) && !_ordinary.Contains(naming.Caller);
            var ordinary = false;
            if (!routeKnown)
            {
                text.Append("; source call only; receiver route unproven");
            }
            else if (naming.Method == ShadowkeyMenuNamingMethod.CreateMenu)
            {
                text.Append("; a newly loaded registered screen uses mode 0 and a null opener");
                if (_authoredCreateMenu.Contains(naming.Caller) || !OnSelf(naming))
                {
                    text.Append("; this source alone does not establish native dispatch");
                }
            }
            else if (entity)
            {
                text.Append("; entity open; Init(); opener is ").Append(isPlayer ? "the player" : "the receiving entity");
                ordinary = true;
            }
            else if (OnSelf(naming) && caller == ShadowkeyMenuReceiver.Ordinary)
            {
                text.Append("; menu open; Init(), then OnDisplay(); null opener");
                ordinary = true;
            }
            else if (OnSelf(naming) && caller == ShadowkeyMenuReceiver.RegisteredScreen)
            {
                text.Append("; registered screen; existing screen selected on a hit; a miss can delegate to ordinary OpenMenu");
            }
            else
            {
                text.Append("; opening receiver unknown");
            }

            return ordinary && installed != null
                ? text.Append("; if this request opens the file, ").Append(BackTarget(installed, path)).ToString()
                : text.Append("; Back target unknown (stored path unknown)").ToString();
        }

        /// <summary>The namings that target <paramref name="key" />.</summary>
        public TargetNamings Of(string key)
        {
            var openings = new List<ShadowkeyMenuNaming>();
            var others = new List<ShadowkeyMenuNaming>();
            var skipped = new List<ShadowkeyMenuNaming>();
            if (!_byTarget.TryGetValue(key, out var all))
            {
                return new TargetNamings(openings, others, skipped, true);
            }

            foreach (var naming in all.OrderBy(static naming => naming.Caller, StringComparer.Ordinal)
                         .ThenBy(static naming => naming.Line))
            {
                if (naming.InSkippedTokens)
                {
                    skipped.Add(naming);
                }
                else if (naming.Method == ShadowkeyMenuNamingMethod.OpenMenu)
                {
                    openings.Add(naming);
                }
                else
                {
                    others.Add(naming);
                }
            }

            return new TargetNamings(openings, others, skipped, false);
        }

        /// <summary>
        ///     Adds OpenedBy, OpenerNames and Where (when an OpenMenu call names the script), AlsoNamedBy,
        ///     NamedInSkippedTokens and NamedByNothing, each when it has a line.
        /// </summary>
        public void AddFields(Dictionary<string, object?> fields, string key, TargetNamings named)
        {
            if (Bounded(named.Openings.Select(OpenedByLine).ToList(), MaximumListLines, string.Empty) is { } openedBy)
            {
                fields[OpenedByField] = openedBy;
                if (Bounded(OpenerNamesOf(named.Openings), MaximumListLines, string.Empty) is { } names)
                {
                    fields[OpenerNamesField] = names;
                }

                if (Bounded(WhereOf(named.Openings), MaximumWhereZones, " zones") is { } where)
                {
                    fields[WhereField] = where;
                }
            }

            if (Bounded(named.Others.Select(AlsoNamedByLine).ToList(), MaximumListLines, string.Empty) is { } also)
            {
                fields[AlsoNamedByField] = also;
            }

            if (Bounded(named.Skipped.Select(SkippedLine).ToList(), MaximumListLines, string.Empty) is { } skipped)
            {
                fields[NamedInSkippedTokensField] = skipped;
            }

            if (named.None)
            {
                fields[NamedByNothingField] = _otherRequests.ContainsKey(key)
                    ? "no naming found by the source-reference rule; a loader spelling is listed in Openers"
                    : NamedByNothingSentence;
            }
        }

        private string AlsoNamedByLine(ShadowkeyMenuNaming naming)
        {
            return naming.Caller + ", " + naming.Member +
                   string.Create(CultureInfo.InvariantCulture, $" line {naming.Line}: ") +
                   ShadowkeyMenuOpenings.NameOf(naming.Method) + "(" + Quote(naming.NameAsRead) + ")" + OpeningDetail(naming);
        }

        private static string SkippedLine(ShadowkeyMenuNaming naming)
        {
            return naming.Caller + string.Create(CultureInfo.InvariantCulture,
                $" line {naming.Line}: OpenMenu in tokens BMT's reader skipped (see that script's Skipped)");
        }

        /// <summary>
        ///     One OpenedBy line: <c>{caller}, {member} line {L}</c>, <c> ({receiver}.OpenMenu)</c> when there is a
        ///     receiver, <c>: </c> and the caller's facts, then the heads around the call or that its member is unstructured.
        /// </summary>
        private string OpenedByLine(ShadowkeyMenuNaming naming)
        {
            var builder = new StringBuilder();
            builder.Append(naming.Caller).Append(", ").Append(naming.Member)
                .Append(CultureInfo.InvariantCulture, $" line {naming.Line}");
            if (naming.Receiver.Length > 0)
            {
                builder.Append(" (").Append(ShadowkeySimkinLines.Escape(naming.Receiver)).Append(".OpenMenu)");
            }

            builder.Append(": ").Append(CallerFacts(naming.Caller)).Append(OpeningDetail(naming));
            if (naming.InUnstructuredMember)
            {
                builder.Append("; within an unstructured member (see its script record)");
            }
            else if (naming.Heads.Count > 0)
            {
                builder.Append("; within ").Append(string.Join("; ", naming.Heads.Select(HeaderPart)));
            }

            return builder.ToString();
        }

        /// <summary>
        ///     The facts of a caller, joined by "; ": <c>zone {stem}'s root script</c>, <c>has a menu record</c>, then
        ///     <c>loaded by {n} rows</c> or <c>loaded by no row</c>.
        /// </summary>
        private string CallerFacts(string caller)
        {
            var parts = new List<string>(3);
            if (_zoneRoots.TryGetValue(caller, out var stem))
            {
                parts.Add("zone " + stem + "'s root script");
            }

            if (_menuKeys.Contains(caller))
            {
                parts.Add("has a menu record");
            }

            var rows = RowsOf(caller);
            parts.Add(rows == 0
                ? "loaded by no row"
                : string.Create(CultureInfo.InvariantCulture,
                    $"loaded by {rows} {ShadowkeyMenuReader.Plural(rows, "row", "rows")}"));
            return string.Join("; ", parts);
        }

        private int RowsOf(string caller)
        {
            return _context.Rows.TryGetValue(caller, out var zones) ? zones.Sum(static zone => zone.Rows) : 0;
        }

        /// <summary>One OpenerNames line per distinct caller, in the openings' order.</summary>
        private List<string> OpenerNamesOf(List<ShadowkeyMenuNaming> openings)
        {
            var lines = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var naming in openings)
            {
                if (seen.Add(naming.Caller))
                {
                    lines.Add(OpenerNamesLine(naming.Caller));
                }
            }

            return lines;
        }

        /// <summary>
        ///     <c>{caller}: </c> and the receiver-less SetUseText and SetName call statements of the caller's Init (the first
        ///     kept method of that name without case, as <see cref="ShadowkeySimkinScript.Method" /> finds it), in source
        ///     order; of an unstructured Init, its receiver-less SetUseText and SetName calls as the reader lists them;
        ///     else <c>no SetName or SetUseText in Init</c> or <c>no Init</c>; then the row default when it applies.
        /// </summary>
        private string OpenerNamesLine(string caller)
        {
            var builder = new StringBuilder(caller).Append(": ");
            var setsName = false;
            if (!_scripts.TryGetValue(caller, out var script) || IndexOfInit(script) is not { } index)
            {
                builder.Append("no Init");
            }
            else
            {
                var method = script.Script.Methods[index];
                var body = index < script.Bodies.Count ? script.Bodies[index] : null;
                var parts = new List<string>();
                if (body is { Unstructured: null } cut)
                {
                    foreach (var statement in cut.Statements)
                    {
                        if (statement.Kind == ShadowkeySimkinStatementKind.Call && statement.CallOrdinal is { } call &&
                            call >= 0 && call < method.Calls.Count)
                        {
                            setsName |= AddNamePart(parts, script, method, call);
                        }
                    }
                }
                else
                {
                    for (var call = 0; call < method.Calls.Count; call++)
                    {
                        setsName |= AddNamePart(parts, script, method, call);
                    }
                }

                builder.Append(parts.Count == 0 ? "no SetName or SetUseText in Init" : string.Join("; ", parts));
                if (body is { Unstructured: not null })
                {
                    builder.Append(" (Init is unstructured)");
                }
            }

            if (!setsName && RowsOf(caller) > 0)
            {
                builder.Append(UnnamedSuffix);
            }

            return builder.ToString();
        }

        /// <summary>
        ///     Adds <c>{Method}({arguments})</c>, the text of an integer first argument within the table in quotes, the
        ///     call's line and <c>, conditional</c> when the reader marks it so, for a receiver-less SetUseText or SetName
        ///     call; returns whether the call is a SetName.
        /// </summary>
        private bool AddNamePart(List<string> parts, ShadowkeyParsedScript script, ShadowkeySimkinMethod method, int c)
        {
            var call = method.Calls[c];
            var isSetName = string.Equals(call.Method, SetNameName, StringComparison.Ordinal);
            if (call.Receiver.Length > 0 ||
                (!isSetName && !string.Equals(call.Method, SetUseTextName, StringComparison.Ordinal)))
            {
                return false;
            }

            var arguments = string.Join(", ", call.Arguments);
            var builder = new StringBuilder(call.Method).Append('(')
                .Append(ShadowkeySimkinLines.OneLine(arguments, 0, arguments.Length)).Append(')');
            if (call.Arguments.Count > 0 && call.Arguments[0] is { Kind: ShadowkeySimkinArgumentKind.Integer } first &&
                first.Value is >= 0 and <= int.MaxValue && TextOf(_context.English, (int)first.Value) is { } text)
            {
                builder.Append(' ').Append(Quote(text));
            }

            builder.Append(CultureInfo.InvariantCulture, $", line {ShadowkeyMenuOpenings.LineOfCall(script, method, c)}");
            if (call.IsConditional)
            {
                builder.Append(", conditional");
            }

            parts.Add(builder.ToString());
            return isSetName;
        }

        /// <summary>
        ///     The Where lines: the rows that load any caller of the openings (each caller once), per zone in visit order,
        ///     the kinds ascending; <c>no row loads an opener</c> when there is none.
        /// </summary>
        private List<string> WhereOf(List<ShadowkeyMenuNaming> openings)
        {
            var zones = new Dictionary<string, SortedDictionary<int, int>>(StringComparer.Ordinal);
            var callers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var naming in openings)
            {
                if (!callers.Add(naming.Caller) || !_context.RowKinds.TryGetValue(naming.Caller, out var rows))
                {
                    continue;
                }

                foreach (var (zone, kind, count) in rows)
                {
                    if (!zones.TryGetValue(zone, out var kinds))
                    {
                        kinds = new SortedDictionary<int, int>();
                        zones.Add(zone, kinds);
                    }

                    kinds[kind] = kinds.GetValueOrDefault(kind) + count;
                }
            }

            if (zones.Count == 0)
            {
                return ["no row loads an opener"];
            }

            return zones.OrderBy(pair => _zoneOrder.GetValueOrDefault(pair.Key, int.MaxValue))
                .ThenBy(static pair => pair.Key, StringComparer.Ordinal)
                .Select(static pair => WhereLine(pair.Key, pair.Value))
                .ToList();
        }

        /// <summary><c>{zone}: {n} rows (entity kind {k} x{c}, kind {k2} x{c2})</c>, or <c>(entity kind {k})</c> when one kind holds them all.</summary>
        private static string WhereLine(string zone, SortedDictionary<int, int> kinds)
        {
            var culture = CultureInfo.InvariantCulture;
            var rows = kinds.Values.Sum();
            var builder = new StringBuilder(zone);
            builder.Append(culture, $": {rows} {ShadowkeyMenuReader.Plural(rows, "row", "rows")} (");
            var first = true;
            foreach (var (kind, count) in kinds)
            {
                builder.Append(first ? "entity kind " : ", kind ").Append(KindText(kind));
                if (kinds.Count > 1)
                {
                    builder.Append(culture, $" x{count}");
                }

                first = false;
            }

            return builder.Append(')').ToString();
        }

        private static string KindText(int kind)
        {
            return kind == UnknownKind ? "?" : kind.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The Init child eligible to supply the opener's name.</summary>
        private static int? IndexOfInit(ShadowkeyParsedScript script)
        {
            var index = ShadowkeyMenuReader.FirstMethodIndex(script.Script, InitName);
            return index >= 0 ? index : null;
        }
    }
}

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
    IReadOnlyList<string> ZoneStems, Dictionary<string, List<ShadowkeyScriptZoneRows>> Rows);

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
///         <c>Basis</c> (which facts of the rule hold), <c>Lines</c> (the members in print order with their variants,
///         items and effects), <c>Conditions</c> (per variant with a head, each stored head with its keyword's line),
///         <c>Items</c> (one line per item), <c>CallsByName</c>, <c>Notes</c> (when any) and <c>Reading</c>
///         (<see cref="ReadingSentence" />). A multi-line field is its lines joined with a line feed. Every line number
///         counts CR LF, LF and a lone CR each as one line end. The FULL name is the first item text in print order,
///         else the relative path.
///     </para>
///     <para>
///         Bounds: <c>Lines</c>, <c>Conditions</c> and <c>Items</c> hold at most <see cref="MaximumFieldCharacters" />
///         each, cut at a line end with a last line that says how many lines are not shown; a head longer than
///         <see cref="MaximumHeadCharacters" /> is named by its length; the records together keep at most
///         <see cref="MaximumTotalCharacters" /> of those three fields, in key order, and from the first record that would
///         pass it each of its three fields says so; <c>CallsByName</c> lists at most <see cref="MaximumCallNames" />
///         names and <c>Notes</c> at most <see cref="MaximumNoteLines" /> lines, then how many more.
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

    /// <summary>The Reading field of every menu record.</summary>
    public const string ReadingSentence =
        "BMT's reading of the script's text, not of the game's program. A script has a menu record when its text adds an item, a script names it in OpenMenu, CreateMenu or SetPrevMenu, or it calls MenuBackground, CreatePopupMenu, CreateMenu or SetPrevMenu or has a member named OnDisplay (BMT's rule; Basis names which hold). A page is a member that adds an item; a variant is the outermost block that directly holds one; Init is printed first (else OnDisplay). A text in quotes is the item's string, or the stringtable.eng entry of the item's integer, read as a 0-based id; the lines marked ! (effects) are the statements BMT shows (calls of the player, the level, the opener, the menu calls and the script's own members, and returns); what the game does with either is not read. Lines are counted with CR LF, LF and a lone CR as line ends; where a target names no member of the script, what the game runs is not read.";

    private const string ScriptField = "Script";
    private const string SummaryField = "Summary";
    private const string BasisField = "Basis";
    private const string LinesField = "Lines";
    private const string ConditionsField = "Conditions";
    private const string ItemsField = "Items";
    private const string CallsByNameField = "CallsByName";
    private const string NotesField = "Notes";
    private const string ReadingField = "Reading";
    private const string MenuSuffix = "_Menu";
    private const string OnDisplayName = "OnDisplay";
    private const string ReturnName = "return";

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
    ///     Per target key, the naming methods (OpenMenu, CreateMenu, SetPrevMenu) whose calls name it: every call of every
    ///     kept method, any receiver, in a head or not, closed or not, unstructured methods included, whose first argument
    ///     is one string that <see cref="ShadowkeyMenuNames.Resolve" /> finds among the keys. This method holds the naming
    ///     rule: the record set, Basis and <see cref="NamedKeys" /> all read it, so a later change of the rule replaces
    ///     this body.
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
        var namings = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var script in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var method in script.Script.Methods)
            {
                foreach (var call in method.Calls)
                {
                    if (!IsNamingMethod(call.Method) || call.Arguments.Count == 0 ||
                        call.Arguments[0].Kind != ShadowkeySimkinArgumentKind.String ||
                        ShadowkeyMenuNames.Resolve(call.Arguments[0].Text, keys) is not { } target)
                    {
                        continue;
                    }

                    if (!namings.TryGetValue(target, out var methods))
                    {
                        methods = new HashSet<string>(StringComparer.Ordinal);
                        namings.Add(target, methods);
                    }

                    methods.Add(call.Method);
                }
            }
        }

        return namings;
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

        var namings = NamingsByTarget(context.Scripts, context.Keys, cancellationToken);
        var records = new List<GenericEsmRecord>();
        var kept = 0L;
        var spent = false;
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

            var menu = ShadowkeyMenuReader.Read(script, context.English, cancellationToken);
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
                [BasisField] = BasisOf(addsItems, namedBy, markers, onDisplay),
                [LinesField] = lines
            };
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

    /// <summary>The lines of the Conditions field: per variant with a head, its heads with their keyword lines.</summary>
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
                          string.Join("; ", parts));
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

    private static string VariantHeader(int k, ShadowkeyMenuVariant variant)
    {
        var parts = variant.Heads.Select(HeaderPart).ToList();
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
        var parts = entry.Within.Select(SuffixPart).ToList();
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
            ShadowkeyMenuTargetKind.MemberOtherCase =>
                target.MemberName + " (the member's name differs in case: " + written + ")",
            ShadowkeyMenuTargetKind.SkippedMember => Quote(target.Written) + " (" + SkippedReason(target.SkippedKind) +
                                                    "; BMT's reader keeps no method of it)",
            ShadowkeyMenuTargetKind.NoMember => Quote(target.Written) + " (no member of this name)",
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
            ShadowkeyMenuTargetKind.MemberOtherCase => string.Create(culture,
                $"{target.MemberName} (member, line {target.MemberLine}; written ") +
                ShadowkeySimkinLines.Escape(target.Written) + ")",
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

    private static bool IsNamingMethod(string method)
    {
        foreach (var name in ShadowkeyMenuNames.NamingMethods)
        {
            if (string.Equals(name, method, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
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
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     A record's Papyrus script data as record-detail sections: "Papyrus Scripts" (each attached script with its
///     properties as <c>name: Type = value</c>), "Papyrus Fragments" (the fragment block) and "Papyrus Alias Scripts"
///     (a quest's alias scripts). Section titles, slot names and stated messages are resources; script, property and
///     function names, Papyrus type names and literals (None, True, False) are data and stay verbatim. Each script
///     and fragment row carries a <see cref="PapyrusScriptLink" />. Ours, labeled so: object values print EditorID
///     first (owner decision O2's default, <c>ObjectText</c>), the script path follows
///     <see cref="PapyrusScriptLocator" />, and quest fragments are listed by stage, then log entry (xEdit sorts them
///     so; the record stores them in another order).
/// </summary>
internal static class PapyrusScriptSections
{
    /// <summary>The sections in order: "Papyrus Fragments" with a fragment block, the alias one with aliases.</summary>
    internal static List<RecordDetailSection> Build(VmadData data, BethesdaGame game, FormIdResolver? resolver,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(strings);
        var text = new SectionText(game, resolver, strings);
        var sections = new List<RecordDetailSection> { ScriptsSection(data, text) };
        if (data.Fragments is { } fragments)
        {
            sections.Add(FragmentsSection(fragments, text));
            if (fragments.Aliases.Count > 0)
            {
                sections.Add(AliasSection(fragments.Aliases, text));
            }
        }

        return sections;
    }

    /// <summary>The CLI panel: the sections under the record's signature and editor id.</summary>
    internal static RecordDetailModel Model(GenericEsmRecord record, VmadData data, BethesdaGame game,
        FormIdResolver? resolver, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(strings);
        return new RecordDetailModel
        {
            RecordSignature = record.RecordType,
            FormId = record.FormId,
            EditorId = record.EditorId,
            DisplayName = strings.GetString(Keys.PanelTitle),
            Sections = Build(data, game, resolver, strings)
        };
    }

    /// <summary>
    ///     The Stages section (<see cref="QuestStageEntrySection.Title" />) with each "[n]" row followed by
    ///     "; Papyrus F1, F2" for stage n's fragments in log entry order; the same model instance when nothing matched.
    ///     "Papyrus" here is the proper name, not a resource: AppendFor's callers pass no catalog.
    /// </summary>
    internal static RecordDetailModel AnnotateStages(RecordDetailModel model, VmadData data)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(data);
        if (data.Fragments is not { Kind: VmadFragmentKind.Quest } fragments)
        {
            return model;
        }

        var byStage = fragments.Items
            .Where(fragment => fragment.Slot == VmadFragmentSlot.Stage)
            .GroupBy(fragment => fragment.Index)
            .ToDictionary(group => $"[{group.Key.ToString(CultureInfo.InvariantCulture)}]",
                group => string.Join(", ", group.OrderBy(fragment => fragment.EntryIndex)
                    .Select(fragment => fragment.FunctionName)),
                StringComparer.Ordinal);
        if (byStage.Count == 0)
        {
            return model;
        }

        var changed = false;
        var sections = new List<RecordDetailSection>();
        foreach (var section in model.Sections)
        {
            if (section.Title != QuestStageEntrySection.Title)
            {
                sections.Add(section);
                continue;
            }

            var entries = new List<RecordDetailEntry>();
            foreach (var entry in section.Entries)
            {
                if (entry is not { Kind: RecordDetailEntryKind.List, Items: { } items })
                {
                    entries.Add(entry);
                    continue;
                }

                var annotated = new List<RecordDetailListItem>();
                foreach (var item in items)
                {
                    if (byStage.TryGetValue(item.Label, out var functions))
                    {
                        annotated.Add(item with { Value = $"{item.Value}; Papyrus {functions}" });
                        changed = true;
                    }
                    else
                    {
                        annotated.Add(item);
                    }
                }

                entries.Add(entry with { Items = annotated });
            }

            sections.Add(section with { Entries = entries });
        }

        return changed ? model with { Sections = sections } : model;
    }

    /// <summary>
    ///     The INFO panel's and <c>dialogue topic</c>'s rows for a record's script data: the fragment rows when it
    ///     was read, the stated "not read here" row when its stored bytes cannot be read, nothing otherwise.
    /// </summary>
    internal static List<(string Label, string Value)> InfoRows(RecordScriptRead read, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(strings);
        if (read.Data is { } data)
        {
            return InfoRows(data, strings);
        }

        var rows = new List<(string Label, string Value)>();
        if (read.Status == RecordScriptStatus.NotReadable)
        {
            rows.Add(NotReadRow(strings));
        }

        return rows;
    }

    /// <summary>
    ///     The INFO panel's and <c>dialogue topic</c>'s rows, one per Begin, End or Change fragment:
    ///     ("Papyrus Fragment (Begin)", "Fragment_0 in TIF__00015465"); a Partial read gives one
    ///     ("Papyrus Fragment (Not decoded)", reason) row instead, never silence.
    /// </summary>
    internal static List<(string Label, string Value)> InfoRows(VmadData data, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(strings);
        var rows = new List<(string Label, string Value)>();
        if (data.Status == VmadReadStatus.Partial)
        {
            rows.Add((strings.Format(Keys.InfoRow, strings.GetString(Keys.NotDecoded)), data.Problem ?? ""));
            return rows;
        }

        if (data.Fragments is not { } fragments)
        {
            return rows;
        }

        foreach (var fragment in fragments.Items)
        {
            var slotKey = fragment.Slot switch
            {
                VmadFragmentSlot.Begin => Keys.Begin,
                VmadFragmentSlot.End => Keys.End,
                VmadFragmentSlot.Change => Keys.Change,
                _ => null
            };
            if (slotKey is null)
            {
                continue;
            }

            rows.Add((strings.Format(Keys.InfoRow, strings.GetString(slotKey)),
                strings.Format(Keys.FragmentIn, fragment.FunctionName, fragment.ScriptName)));
        }

        return rows;
    }

    /// <summary>
    ///     The stated row of a record whose script data cannot be read here (its file is closed, or no file is behind
    ///     it): ("Papyrus script data", "not read here: ..."). The views keep their raw rows beside it.
    /// </summary>
    internal static (string Label, string Value) NotReadRow(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return (strings.GetString(Keys.PanelTitle), strings.GetString(Keys.NotRead));
    }

    /// <summary>The "Papyrus Scripts" section title, for a row a view adds under it.</summary>
    internal static string ScriptsTitle(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(Keys.ScriptsSection);
    }

    private static RecordDetailSection ScriptsSection(VmadData data, SectionText text)
    {
        var entries = new List<RecordDetailEntry>();

        // Only a header that was read is reported (a VMAD of 0 to 3 bytes has none).
        if (data.Version is { } version && data.ObjectFormat is { } objectFormat)
        {
            entries.Add(Scalar(text.Get(Keys.ScriptData), text.Strings.Format(Keys.ScriptDataValue,
                Invariant(version), Invariant(objectFormat))));
        }

        foreach (var script in data.Scripts)
        {
            entries.Add(ListEntry(script.Name + text.ScriptStatus(script.Status), ScriptItems(script, text)));
        }

        if (data.Status == VmadReadStatus.Partial)
        {
            entries.Add(Scalar(text.Get(Keys.NotDecoded), text.Strings.Format(Keys.NotDecodedValue,
                data.Problem ?? "", Invariant(data.BytesRead), Invariant(data.BytesRead + data.Unread.Length),
                Hex(data.Unread, int.MaxValue))));
        }

        return new RecordDetailSection { Title = text.Get(Keys.ScriptsSection), Entries = entries };
    }

    private static RecordDetailSection FragmentsSection(VmadFragments fragments, SectionText text)
    {
        var blockScript = fragments.Script.Name;
        var namedBlock = blockScript.Length > 0;
        var items = new List<RecordDetailListItem>();
        if (namedBlock)
        {
            items.Add(PathItem(blockScript, text));
        }

        foreach (var property in fragments.Script.Properties)
        {
            PropertyItems("", property, text, items);
        }

        // Quest fragments by stage, then log entry (ours, as xEdit lists them); every other block in stored order.
        var ordered = fragments.Kind == VmadFragmentKind.Quest
            ? fragments.Items.OrderBy(fragment => fragment.Index).ThenBy(fragment => fragment.EntryIndex).ToList()
            : fragments.Items.ToList();
        foreach (var fragment in ordered)
        {
            // A block that names no script (a Fallout 4 and later quest storing none) adds no " in <script>".
            var function = !namedBlock || string.Equals(fragment.ScriptName, blockScript, StringComparison.Ordinal)
                ? fragment.FunctionName
                : text.Strings.Format(Keys.FragmentIn, fragment.FunctionName, fragment.ScriptName);
            items.Add(new RecordDetailListItem
            {
                Label = $"{text.SlotLabel(fragment)}: {function}",
                ScriptLink = new PapyrusScriptLink(fragment.ScriptName, fragment.FunctionName)
            });
        }

        var entries = new List<RecordDetailEntry>
        {
            ListEntry(namedBlock ? blockScript : text.Get(Keys.NoBlockScript), items)
        };
        if (fragments.TrailingUnknown.Length > 0)
        {
            entries.Add(Scalar(text.Get(Keys.TrailingUnknown), Hex(fragments.TrailingUnknown, int.MaxValue)));
        }

        return new RecordDetailSection { Title = text.Get(Keys.FragmentsSection), Entries = entries };
    }

    private static RecordDetailSection AliasSection(IReadOnlyList<VmadQuestAlias> aliases, SectionText text)
    {
        var entries = new List<RecordDetailEntry>();
        foreach (var alias in aliases)
        {
            var items = new List<RecordDetailListItem>();
            foreach (var script in alias.Scripts)
            {
                items.AddRange(ScriptItems(script, text));
            }

            entries.Add(ListEntry(text.Strings.Format(Keys.Alias, Invariant(alias.Alias.Alias)), items));
        }

        return new RecordDetailSection { Title = text.Get(Keys.AliasSection), Entries = entries };
    }

    /// <summary>A script's items: the path link, then each property, or "(no properties)".</summary>
    private static List<RecordDetailListItem> ScriptItems(VmadScript script, SectionText text)
    {
        var items = new List<RecordDetailListItem> { PathItem(script.Name, text) };
        if (script.Properties.Count == 0)
        {
            items.Add(new RecordDetailListItem { Label = text.Get(Keys.NoProperties) });
        }

        foreach (var property in script.Properties)
        {
            PropertyItems("", property, text, items);
        }

        return items;
    }

    private static RecordDetailListItem PathItem(string scriptName, SectionText text)
    {
        return new RecordDetailListItem
        {
            Label = PapyrusScriptLocator.CandidatePath(text.Game, scriptName) ?? scriptName,
            ScriptLink = new PapyrusScriptLink(scriptName, null)
        };
    }

    /// <summary>
    ///     One property as items. An object's whole text is its Label (the panel shows only a link's label) and it
    ///     links to its FormID; a struct and an array of objects or structs add their members after their own item.
    /// </summary>
    private static void PropertyItems(string prefix, VmadProperty property, SectionText text,
        List<RecordDetailListItem> items)
    {
        var label = prefix + property.Name;
        var status = text.PropertyStatus(property.Status);
        switch (property.Value)
        {
            case VmadObjectValue value:
                items.Add(ObjectItem($"{label}: Object = {text.ObjectText(value)}{status}", value));
                break;
            case VmadStructValue value:
                items.Add(new RecordDetailListItem
                {
                    Label = label,
                    Value = text.Strings.Format(Keys.StructMembers, Invariant(value.Members.Count)) + status
                });
                foreach (var member in value.Members)
                {
                    PropertyItems(label + ".", member, text, items);
                }

                break;
            case VmadArrayValue value:
                ArrayItems(label, property.Type, value, status, text, items);
                break;
            default:
                items.Add(new RecordDetailListItem
                {
                    Label = label,
                    Value = $"{TypeName(property.Type)} = {text.ScalarText(property.Value)}{status}"
                });
                break;
        }
    }

    private static void ArrayItems(string label, VmadPropertyType type, VmadArrayValue value, string status,
        SectionText text, List<RecordDetailListItem> items)
    {
        var count = Invariant(value.Elements.Count);
        switch (type)
        {
            case VmadPropertyType.ObjectArray:
                items.Add(new RecordDetailListItem { Label = label, Value = $"Object[{count}]{status}" });
                for (var i = 0; i < value.Elements.Count; i++)
                {
                    if (value.Elements[i] is VmadObjectValue element)
                    {
                        items.Add(ObjectItem($"{label}[{Invariant(i)}]: Object = {text.ObjectText(element)}",
                            element));
                    }
                }

                break;
            case VmadPropertyType.StructArray:
                items.Add(new RecordDetailListItem { Label = label, Value = $"Struct[{count}]{status}" });
                for (var i = 0; i < value.Elements.Count; i++)
                {
                    if (value.Elements[i] is not VmadStructValue element)
                    {
                        continue;
                    }

                    foreach (var member in element.Members)
                    {
                        PropertyItems($"{label}[{Invariant(i)}].", member, text, items);
                    }
                }

                break;
            default:
                var body = value.Elements.Count == 0
                    ? text.Get(Keys.Empty)
                    : string.Join(", ", value.Elements.Select(text.ScalarText));
                items.Add(new RecordDetailListItem
                {
                    Label = label,
                    Value = $"{TypeName(type)}[{count}] = {body}{status}"
                });
                break;
        }
    }

    private static RecordDetailListItem ObjectItem(string label, VmadObjectValue value)
    {
        return new RecordDetailListItem
        {
            Label = label,
            LinkedFormId = value.FormId == 0 ? null : value.FormId
        };
    }

    /// <summary>Papyrus type names (xEdit's enum, Cited): data, never translated.</summary>
    private static string TypeName(VmadPropertyType type) => type switch
    {
        VmadPropertyType.None => "None",
        VmadPropertyType.Object or VmadPropertyType.ObjectArray => "Object",
        VmadPropertyType.String or VmadPropertyType.StringArray => "String",
        VmadPropertyType.Int32 or VmadPropertyType.Int32Array => "Int32",
        VmadPropertyType.Float or VmadPropertyType.FloatArray => "Float",
        VmadPropertyType.Bool or VmadPropertyType.BoolArray => "Bool",
        VmadPropertyType.Struct or VmadPropertyType.StructArray => "Struct",
        _ => $"type {Invariant((int)type)}"
    };

    /// <summary>PexDecompiler.FormatFloat's rule: the shortest round trip, ".0" added to a whole number.</summary>
    private static string FormatFloat(float value)
    {
        var formatted = value.ToString("R", CultureInfo.InvariantCulture);
        return !float.IsFinite(value) || formatted.IndexOfAny(['.', 'E', 'e']) >= 0 ? formatted : formatted + ".0";
    }

    private static string Hex(byte[] bytes, int limit)
    {
        var shown = string.Join(" ", bytes.Take(limit).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
        return bytes.Length > limit ? shown + "..." : shown;
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static RecordDetailEntry Scalar(string label, string value)
    {
        return new RecordDetailEntry { Kind = RecordDetailEntryKind.Scalar, Label = label, Value = value };
    }

    private static RecordDetailEntry ListEntry(string label, List<RecordDetailListItem> items)
    {
        return new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.List,
            Label = label,
            Items = items,
            ExpandByDefault = items.Count <= 8
        };
    }

    /// <summary>The resource keys (English values in Resources.resw).</summary>
    private static class Keys
    {
        internal const string ScriptsSection = "PapyrusScripts_ScriptsSection";
        internal const string FragmentsSection = "PapyrusScripts_FragmentsSection";
        internal const string AliasSection = "PapyrusScripts_AliasSection";
        internal const string PanelTitle = "PapyrusScripts_PanelTitle";
        internal const string ScriptData = "PapyrusScripts_ScriptData";
        internal const string ScriptDataValue = "PapyrusScripts_ScriptDataValue";
        internal const string NoProperties = "PapyrusScripts_NoProperties";
        internal const string Empty = "PapyrusScripts_Empty";
        internal const string NotDecoded = "PapyrusScripts_NotDecoded";
        internal const string NotDecodedValue = "PapyrusScripts_NotDecodedValue";
        internal const string StatusInherited = "PapyrusScripts_StatusInherited";
        internal const string StatusRemoved = "PapyrusScripts_StatusRemoved";
        internal const string StatusInheritedRemoved = "PapyrusScripts_StatusInheritedRemoved";
        internal const string StatusOther = "PapyrusScripts_StatusOther";
        internal const string BoolStored = "PapyrusScripts_BoolStored";
        internal const string StructMembers = "PapyrusScripts_StructMembers";
        internal const string Begin = "PapyrusScripts_Begin";
        internal const string End = "PapyrusScripts_End";
        internal const string Change = "PapyrusScripts_Change";
        internal const string PhaseStart = "PapyrusScripts_PhaseStart";
        internal const string PhaseCompletion = "PapyrusScripts_PhaseCompletion";
        internal const string PhaseFlags = "PapyrusScripts_PhaseFlags";
        internal const string Stage = "PapyrusScripts_Stage";
        internal const string Indexed = "PapyrusScripts_Indexed";
        internal const string FragmentIn = "PapyrusScripts_FragmentIn";
        internal const string Alias = "PapyrusScripts_Alias";
        internal const string AliasOn = "PapyrusScripts_AliasOn";
        internal const string TrailingUnknown = "PapyrusScripts_TrailingUnknown";
        internal const string InfoRow = "PapyrusScripts_InfoRow";
        internal const string NotRead = "PapyrusScripts_NotRead";
        internal const string NoBlockScript = "PapyrusScripts_NoBlockScript";
    }

    /// <summary>What every text of one build shares: the game, the resolver and the catalog.</summary>
    private sealed class SectionText(BethesdaGame game, FormIdResolver? resolver, IStringCatalog strings)
    {
        internal BethesdaGame Game { get; } = game;

        internal IStringCatalog Strings { get; } = strings;

        internal string Get(string key) => Strings.GetString(key);

        /// <summary>" (Inherited)", " (Removed)", " (Inherited and Removed)" or " (status N)"; nothing for 0.</summary>
        internal string ScriptStatus(byte status) => status switch
        {
            0 => "",
            1 => $" ({Get(Keys.StatusInherited)})",
            2 => $" ({Get(Keys.StatusRemoved)})",
            3 => $" ({Get(Keys.StatusInheritedRemoved)})",
            _ => $" ({Strings.Format(Keys.StatusOther, Invariant(status))})"
        };

        /// <summary>Nothing for 1 (edited, as retail stores almost every property), " (Removed)" for 3.</summary>
        internal string PropertyStatus(byte status) => status switch
        {
            1 => "",
            3 => $" ({Get(Keys.StatusRemoved)})",
            _ => $" ({Strings.Format(Keys.StatusOther, Invariant(status))})"
        };

        /// <summary>
        ///     "EditorID (0xFORMID)", else the resolver's best name, else "0xFORMID"; FormID 0 is "None (0x00000000)";
        ///     an alias is "alias N on" that. EditorID first is ours (owner decision O2's default): Papyrus properties
        ///     are filled by editor id in the Creation Kit.
        /// </summary>
        internal string ObjectText(VmadObjectValue value)
        {
            var hex = $"0x{value.FormId:X8}";
            string target;
            if (value.FormId == 0)
            {
                target = $"None ({hex})";
            }
            else if (resolver?.GetEditorId(value.FormId) is { Length: > 0 } editorId)
            {
                target = $"{editorId} ({hex})";
            }
            else if (resolver?.GetBestNameWithRefChain(value.FormId) is { Length: > 0 } name)
            {
                target = $"{name} ({hex})";
            }
            else
            {
                target = hex;
            }

            return value.Alias == -1 ? target : Strings.Format(Keys.AliasOn, Invariant(value.Alias), target);
        }

        /// <summary>A scalar value's text: Papyrus literals verbatim, floats by PexDecompiler's rule.</summary>
        internal string ScalarText(VmadValue value) => value switch
        {
            VmadStringValue text => $"\"{text.Text}\"",
            VmadIntValue number => Invariant(number.Value),
            VmadFloatValue number => FormatFloat(number.Value),
            VmadBoolValue { Stored: 0 } => "False",
            VmadBoolValue { Stored: 1 } => "True",
            VmadBoolValue flag => Strings.Format(Keys.BoolStored, Invariant(flag.Stored)),
            VmadObjectValue reference => ObjectText(reference),
            _ => "None"
        };

        /// <summary>"Begin", "Phase 3 start", "Stage 10, entry 0", "Fragment 2" and the like.</summary>
        internal string SlotLabel(VmadFragment fragment) => fragment.Slot switch
        {
            VmadFragmentSlot.Begin => Get(Keys.Begin),
            VmadFragmentSlot.End => Get(Keys.End),
            VmadFragmentSlot.Change => Get(Keys.Change),
            VmadFragmentSlot.PhaseStart => Strings.Format(Keys.PhaseStart, Invariant(fragment.Index)),
            VmadFragmentSlot.PhaseCompletion => Strings.Format(Keys.PhaseCompletion, Invariant(fragment.Index)),
            VmadFragmentSlot.PhaseOther => Strings.Format(Keys.PhaseFlags, Invariant(fragment.Index),
                fragment.EntryIndex),
            VmadFragmentSlot.Stage => Strings.Format(Keys.Stage, Invariant(fragment.Index),
                Invariant(fragment.EntryIndex)),
            _ => Strings.Format(Keys.Indexed, Invariant(fragment.Index))
        };
    }
}

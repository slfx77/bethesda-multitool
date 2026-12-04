using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     Adapts a schema-decoded <see cref="DecodedNode" /> tree (produced for games read by the
///     schema-driven parser — Oblivion, Skyrim, FO4, and FO76) into the
///     <see cref="EsmPropertyEntry" /> rows the detail panel renders. Member order is preserved (the
///     schema's order is the meaningful one), struct/array
///     nodes become expandable sub-trees, and FormID nodes resolve to a name at display time via the
///     <see cref="FormIdResolver" /> so references render as clickable links. A Morrowind (TES3) tree has no FormID
///     nodes: with a <see cref="Tes3IdIndex" />, its string leaves that <see cref="Tes3ReferenceFields" /> names as
///     references resolve as editor ids in their field's record types instead. A leaf that is a script's text is
///     code (<see cref="CodeKindOf" />, R2-1): a SCPT's source shown whole, a Morrowind INFO's result capped, an INFO's
///     result script source capped. A console split INFO the parser read as one record names its two stored records in
///     Identity (<see cref="StoredAsLabel" />).
/// </summary>
internal static class DecodedTreePropertyAdapter
{
    /// <summary>
    ///     The Identity row of a console split INFO read as one record (the Skyrim and Oblivion Xbox 360 masters;
    ///     ConsoleSplitInfo): its value is <see cref="StoredAsText" />. No other record has the row.
    /// </summary>
    internal const string StoredAsLabel = "Stored As";

    /// <summary>
    ///     The name of a SCPT's SCTX row that the decoder kept as raw bytes (Oblivion's: the generated schema has no
    ///     arm for xEdit's wbStringScript): xEdit's TES4 name for the member, "Script Source"
    ///     (wbDefinitionsTES4.pas:3542). Its value is the stored text.
    /// </summary>
    internal const string ScriptSourceKey = "Records_ScriptSource";

    /// <summary>
    ///     The name of the same row in an INFO or a QUST log entry: "Result script source" (wbResultScript, :1671;
    ///     INFO :2609, QUST :3251).
    /// </summary>
    internal const string ResultScriptSourceKey = "Records_ResultScriptSource";

    // The Records model's words are English throughout (QuestStageFlagNames's rule).
    private static readonly Lazy<IStringCatalog> RecordModelWords =
        new(() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    public static List<EsmPropertyEntry> Convert(
        GenericEsmRecord record, IReadOnlyList<DecodedNode> tree, FormIdResolver? resolver,
        Tes3IdIndex? tes3Ids = null, BethesdaGame game = BethesdaGame.Unknown)
    {
        var entries = new List<EsmPropertyEntry>
        {
            new() { Name = "Record Type", Value = record.RecordType, Category = "Identity" },
            new()
            {
                Name = "Form ID",
                Value = $"0x{record.FormId:X8}",
                Category = "Identity",
                LinkedFormId = record.FormId == 0 ? null : record.FormId
            }
        };

        if (!string.IsNullOrEmpty(record.EditorId))
        {
            entries.Add(new EsmPropertyEntry { Name = "Editor ID", Value = record.EditorId, Category = "Identity" });
        }

        if (!string.IsNullOrEmpty(record.FullName))
        {
            entries.Add(new EsmPropertyEntry { Name = "Name", Value = record.FullName, Category = "Identity" });
        }

        // A clone the FormID rebaser made (the Skyrim records view reads every record through the load-order selection
        // view) keeps the response half on its origin; its Offset is the base half's, as the original's is.
        if ((record.SplitResponseDescriptor ?? record.RebasedOrigin?.SplitResponseDescriptor) is { } responseHalf)
        {
            entries.Add(new EsmPropertyEntry
            {
                Name = StoredAsLabel,
                Value = StoredAsText(record.Offset, responseHalf.Offset),
                Category = "Identity"
            });
        }

        // Both measured Oblivion masters, including Xbox 360, store these TES4 fields little-endian.
        var oblivionScripts = game == BethesdaGame.Oblivion && !record.IsBigEndian &&
            record.RecordType is "SCPT" or "INFO" or "QUST";
        foreach (var node in tree)
        {
            entries.Add(ConvertNode(node, resolver, tes3Ids, record, null, oblivionScripts));
        }

        return entries;
    }

    private static EsmPropertyEntry ConvertNode(DecodedNode node, FormIdResolver? resolver, Tes3IdIndex? tes3Ids,
        GenericEsmRecord record, string? parentSignature, bool oblivionScripts)
    {
        var recordType = record.RecordType;
        var signature = node.Signature ?? parentSignature;
        if (node.Children.Count > 0)
        {
            return new EsmPropertyEntry
            {
                Name = node.Label,
                Value = node.Value ?? "",
                Category = "Fields",
                IsExpandable = true,
                SubItems = node.Children.Select(c => ConvertNode(c, resolver, tes3Ids, record, signature, oblivionScripts)).ToList()
            };
        }

        if (tes3Ids != null && node.RawValue is string { Length: > 0 } id &&
            Tes3ReferenceFields.Targets(recordType, signature, node.Label) is { } types)
        {
            var resolution = tes3Ids.Resolve(id, types);
            return new EsmPropertyEntry
            {
                Name = node.Label,
                Value = tes3Ids.Display(resolution),
                Category = "Fields",
                LinkedFormId = resolution.FormId
            };
        }

        // Oblivion schemas leave SCTX unmatched in standalone scripts, responses and quest stages.
        // The record tree retains its bytes for inspection. Fields displays the source in game text encoding.
        if (tes3Ids == null && node is { IsRaw: true, Signature: "SCTX", RawValue: byte[] stored } &&
            recordType is "SCPT" or "INFO" or "QUST")
        {
            var source = EsmStringUtils.ReadNullTermString(stored);
            return new EsmPropertyEntry
            {
                Name = RecordModelWords.Value.GetString(recordType == "SCPT" ? ScriptSourceKey : ResultScriptSourceKey),
                Value = source,
                Category = "Fields",
                IsCode = source.Length > 0,
                CodeKind = recordType == "SCPT" ? CodeBlockKind.RecordSource : CodeBlockKind.Inline
            };
        }

        if (oblivionScripts && node is { IsRaw: true, RawValue: byte[] bytes })
        {
            if (node.Signature == "SCHR" && bytes.Length == OblivionScriptFields.HeaderLength)
            {
                return new EsmPropertyEntry
                {
                    Name = "Basic Script Data",
                    Category = "Fields",
                    IsExpandable = true,
                    SubItems = OblivionScriptFields.HeaderEntries(bytes).Select(field => new EsmPropertyEntry
                    {
                        Name = field.Label,
                        Value = field.Value ?? "",
                        Category = "Fields",
                        CodeMeaning = field.CodeMeaning,
                        CodeText = field.CodeText
                    }).ToList()
                };
            }

            if (node.Signature == "SCRO" && bytes.Length == sizeof(uint))
            {
                var storedId = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
                node = ResolveScriptReference(node, record, storedId, "Global Reference");
            }
        }
        else if (oblivionScripts && record.RebasedOrigin != null &&
                 node is { Signature: "SCRO", IsRaw: false, FormId: { } storedReference })
        {
            // The generated SCPT References array has already decoded the stored ID and indexed its label.
            node = ResolveScriptReference(node, record, storedReference, node.Label);
        }

        var value = node.Value ?? "";
        uint? linked = null;
        if (node.FormId is { } formId && formId != 0)
        {
            linked = formId;
            var name = resolver?.GetBestNameWithRefChain(formId);
            if (!string.IsNullOrEmpty(name))
            {
                value = $"{name} ({value})";
            }
        }

        // An enum or flags value the decoder marked (DecodedNode.CodeMeaning): the record panel shows the meaning and
        // puts the code in its Advanced area (PanelRowRules, top-level rows only). The value text stays as decoded.
        var code = node.IsRaw ? null : CodeKindOf(recordType, signature, tes3Ids != null);
        return new EsmPropertyEntry
        {
            Name = node.Label,
            Value = value,
            Category = "Fields",
            LinkedFormId = linked,
            CodeMeaning = linked is null ? node.CodeMeaning : null,
            CodeText = linked is null ? node.CodeText : null,
            IsCode = code is not null && value.Length > 0,
            CodeKind = code ?? CodeBlockKind.Inline
        };
    }

    private static DecodedNode ResolveScriptReference(DecodedNode node, GenericEsmRecord record, uint storedId,
        string label)
    {
        uint? mappedId = storedId != 0 && record.RebasedOrigin is { } origin
            ? origin.MapScriptReference(storedId)
            : storedId;
        return node with
        {
            Label = label,
            RawValue = mappedId ?? storedId,
            IsRaw = false,
            Value = storedId == 0 ? "0x00000000 (none)" : $"0x{mappedId ?? storedId:X8}",
            FormId = mappedId == 0 ? null : mappedId
        };
    }

    /// <summary>
    ///     The two stored records of a console split INFO: the base half's file offset (the lower one: the INFO without
    ///     its responses) and the response half's, which holds the responses.
    /// </summary>
    internal static string StoredAsText(long baseOffset, long responseOffset)
    {
        var first = baseOffset.ToString("X8", CultureInfo.InvariantCulture);
        var second = responseOffset.ToString("X8", CultureInfo.InvariantCulture);
        return $"Two records, at file offsets 0x{first} and 0x{second} (the second holds the responses)";
    }

    /// <summary>
    ///     The code kind of a decoded leaf, or null when it is no script text: a SCPT's SCTX is the record's own source
    ///     (shown whole); a Morrowind INFO's BNAM is its result script (inline, capped). Every other leaf: null.
    /// </summary>
    internal static CodeBlockKind? CodeKindOf(string recordType, string? signature, bool isTes3) =>
        (recordType, signature, isTes3) switch
        {
            ("SCPT", "SCTX", _) => CodeBlockKind.RecordSource,
            ("INFO", "BNAM", true) => CodeBlockKind.Inline,
            _ => null
        };
}

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

/// <summary>One raw subrecord handed to the decoder: its 4-char signature and its data bytes.</summary>
public readonly record struct RawSubrecord(string Signature, byte[] Data);

/// <summary>
///     Schema-driven record decoder: turns a record's raw subrecords into an ordered, labeled
///     <see cref="DecodedNode" /> tree using a generated <see cref="RecordDef" />. One engine serves every
///     game — the per-game schema supplies the layout. Generated form-version bounds skip inactive members
///     without consuming bytes; remaining optional layout differences are handled by length-bounded
///     struct decoding. Anything the schema cannot model yet is surfaced as raw data rather than guessed,
///     so coverage gaps stay visible.
///     <para>
///         PC plugins are little-endian; pass <c>bigEndian: true</c> for an unconverted Xbox 360 record.
///     </para>
///     <para>
///         Localized string fields resolve through the plugin's own tables when the caller passes them
///         (<see cref="LStringFieldKinds" />). A Skyrim, Fallout 4 or Fallout 76 GMST DATA takes its arm by the EDID's
///         first character (TrySelectGameSettingVariant), so a string setting resolves as those fields do.
///     </para>
///     <para>
///         In Skyrim, Fallout 4 and Fallout 76 a group also walks its unsigned arrays and structs
///         (QUEST-LOG-NESTED), so a quest's stages hold their log entries and the log text (an lstring) resolves; the
///         older games walk only a group's signed children (DecodeOneGroup).
///     </para>
///     <para>
///         Starfield records (SF-SCHEMA; docs/formats/starfield-record-layouts-20261029.md) take their own walk, entered
///         only when the game is Starfield, so every other game decodes exactly as before (R-D9): members are matched in
///         record order with a cursor, out-of-order subrecords falling back to the first accepting member (R-D5); a signed
///         array holds all its elements in one subrecord (R-D1; C10: 218,200 of 924,823 signed-array subrecords in
///         Starfield.esm hold more than one); inline arrays honor xEdit's counts, -1/-2/-4 prefixes and sibling count
///         paths (R-D2); length-prefixed strings read their prefix (R-D3); BFCB..BFCE component blocks pick their variant
///         by the next subrecord's signature and their DATA/DAT2 arm by the block's name (R-D4; C9); GMST DATA takes its
///         arm by the EDID's first character (R-D6; C12); a VMAD is read by <see cref="VmadReader" /> under
///         Starfield's own layout, never by xEdit's generated struct (SF-VMAD-WALK); and an optional
///         <see cref="SchemaDecodeDiagnostics" /> counts what the decode left unexplained (R-D8).
///     </para>
/// </summary>
public static class SchemaRecordDecoder
{
    /// <summary>Resolves a FormID to a display name (EditorID / FULL), or null. Optional.</summary>
    public delegate string? FormIdNameResolver(uint formId);

    private static readonly (string?, object?, uint?) NoValue = (null, null, null);

    /// <summary>Decodes one record's subrecords by its schema into the tree of decoded nodes.</summary>
    /// <param name="tes3Text">
    ///     Morrowind (TES3) text rules, passed by Tes3RecordParser only: a string field decodes as Windows-1252 (the
    ///     app's game-text decode, EsmStringUtils.DecodeGameText) instead of ASCII, and a localized-string field (the
    ///     schema's BOOK TEXT) holds its text, since no Morrowind plugin has string tables. Every other caller
    ///     leaves it false and decodes exactly as before.
    /// </param>
    public static IReadOnlyList<DecodedNode> Decode(
        RecordDef schema,
        IReadOnlyList<RawSubrecord> subrecords,
        bool bigEndian = false,
        FormIdNameResolver? resolveName = null,
        BethesdaGame game = BethesdaGame.Unknown,
        ushort? formVersion = null,
        Action<SchemaFormIdObservation>? observeFormId = null,
        LocalizedStringTables? localizedStrings = null,
        SchemaDecodeDiagnostics? diagnostics = null,
        bool tes3Text = false)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(subrecords);

        var ctx = new DecodeContext(bigEndian, resolveName, game, schema.Signature, formVersion, localizedStrings)
        {
            Tes3Text = tes3Text,
            Tes3SkillIndex = tes3Text && schema.Signature == "SKIL" ? Tes3SkillIndexOf(subrecords) : null
        };
        ctx.Observations = observeFormId is null ? null : [];

        var output = new List<DecodedNode>();
        if (ctx.IsStarfield)
        {
            // SF-SCHEMA rules R-D1 to R-D8: the ordered walk with whole-payload arrays, component blocks and the
            // GMST decider. Every other game takes the HEAD walk below, byte for byte (R-D9).
            ctx.Diagnostics = diagnostics;
            DecodeStarfieldRecord(schema, subrecords, ctx, output);
        }
        else
        {
            DecodeRecord(schema, subrecords, ctx, output);
        }

        if (observeFormId != null)
        {
            foreach (var observation in ctx.Observations!)
            {
                // CIS text replaces the corresponding CTDA placeholder. Do not turn its old bits
                // into an edge, even though they were read before the authoritative sibling arrived.
                var cis = observation.Field == "Parameter #1" ? "CIS1" :
                    observation.Field == "Parameter #2" ? "CIS2" : null;
                if (observation.SubrecordSignature == "CTDA" && cis != null &&
                    subrecords.Skip(observation.SubrecordOrdinal + 1)
                        .TakeWhile(s => s.Signature is "CIS1" or "CIS2").Any(s => s.Signature == cis))
                {
                    continue;
                }
                observeFormId(observation);
            }
        }
        return output;
    }

    /// <summary>The record walk every game but Starfield takes (each signature bound to its first top-level member).</summary>
    private static void DecodeRecord(
        RecordDef schema, IReadOnlyList<RawSubrecord> subrecords, DecodeContext ctx, List<DecodedNode> output)
    {
        // Map each entry-point signature to the top-level member that consumes it. Arrays map via their
        // element's signature(s); a plain signed member maps directly.
        var bySignature = new Dictionary<string, MemberDef>(StringComparer.Ordinal);
        foreach (var member in schema.Members)
        {
            foreach (var sig in EntrySignatures(member, ctx))
            {
                bySignature.TryAdd(sig, member);
            }
        }

        var i = 0;
        while (i < subrecords.Count)
        {
            var sub = subrecords[i];
            ctx.SubrecordOrdinal = i;
            ctx.SubrecordSignature = sub.Signature;
            if (!bySignature.TryGetValue(sub.Signature, out var member))
            {
                output.Add(RawNode(sub.Signature, sub.Signature, sub.Data));
                i++;
                continue;
            }

            var iBefore = i;
            switch (member)
            {
                case ArrayDef array:
                    output.Add(DecodeArray(array, subrecords, ref i, ctx));
                    break;
                case StructDef group when string.IsNullOrEmpty(group.Signature):
                {
                    // A group struct whose children each own their own subrecord (e.g. Model =
                    // MODL + MODB + MODT). Consume one group, decoding each child from its own subrecord.
                    var before = i;
                    var children = DecodeOneGroup(group, subrecords, ref i, ctx);
                    if (i == before)
                    {
                        output.Add(RawNode(sub.Signature, sub.Signature, sub.Data));
                        i++;
                        break;
                    }

                    output.Add(new DecodedNode { Label = group.Name ?? "Group", Children = children });
                    break;
                }
                default:
                    output.Add(DecodeSignedMember(member, sub.Signature, sub.Data, ctx));
                    i++;
                    break;
            }

            // Safety net: a matched member must always consume at least the current subrecord. If some
            // schema edge case leaves i unmoved, force progress so the decode can never stall.
            if (i == iBefore)
            {
                i++;
            }
        }
    }

    /// <summary>The signatures that, when seen in the subrecord stream, begin this member.</summary>
    private static IEnumerable<string> EntrySignatures(MemberDef member, DecodeContext ctx)
    {
        if (!IsMemberActive(member, ctx))
        {
            yield break;
        }

        if (member.Signature is { Length: > 0 } sig)
        {
            // An outer-signed repeating array has no physical entry in a layout where its element is
            // version-gated out. Leave an unexpected old/new subrecord visible as a top-level raw node
            // instead of manufacturing an "array with one raw element" as if the schema consumed it.
            if (member is ArrayDef outerSignedArray && !IsMemberActive(outerSignedArray.Element, ctx))
            {
                yield break;
            }

            yield return sig;
            yield break;
        }

        if (member is ArrayDef array)
        {
            foreach (var s in EntrySignatures(array.Element, ctx))
            {
                yield return s;
            }
        }
        else if (member is StructDef structDef)
        {
            // Element-per-group struct (e.g. MAST + DATA): its children own the signatures.
            foreach (var child in structDef.Members)
            {
                if (IsMemberActive(child, ctx) && child.Signature is { Length: > 0 } cs)
                {
                    yield return cs;
                }
            }
        }
        else if (member is UnionDef union)
        {
            // A subrecord-level union (e.g. a TESConditionItem serialized as either a CTDA or a CTDT
            // subrecord): each variant contributes its own entry signature.
            foreach (var variant in union.Variants)
            {
                foreach (var s in EntrySignatures(variant, ctx))
                {
                    yield return s;
                }
            }
        }
    }

    private static DecodedNode DecodeArray(
        ArrayDef array, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        var element = array.Element;
        var children = new List<DecodedNode>();

        // The repeating subrecord's signature lives on the array itself when its element is an inline
        // field (ENAM eyes, KFFZ animations), or on the element when it owns a framed struct/field
        // (SNAM faction, CNTO item, PKID package). Either way each matching subrecord is one element.
        var elementSig = !string.IsNullOrEmpty(array.Signature) ? array.Signature : element.Signature;
        if (!string.IsNullOrEmpty(elementSig))
        {
            var index = 0;
            while (i < subrecords.Count && subrecords[i].Signature == elementSig)
            {
                var sub = subrecords[i];
                ctx.SubrecordOrdinal = i;
                ctx.SubrecordSignature = sub.Signature;
                if (ctx is { Tes3Text: true, RecordSignature: "PGRD" } &&
                    array is { Signature: "PGRP" or "PGRC", Count: -1 })
                {
                    children.AddRange(DecodeTes3PathGrid(array, sub, ctx));
                    i++;
                    continue;
                }

                // Original Skyrim OTFT stores its items together in one INAM payload (for example
                // PlayerHousecarlOutfit has four FormIDs in sixteen bytes), rather than one physical
                // subrecord per item. Keep this correction local to the exact known schema shape.
                if (ctx.Game == BethesdaGame.Skyrim && ctx.RecordSignature == "OTFT" &&
                    array is { Signature: "INAM", Count: -1, Element: FormIdDef { Signature: null } form } &&
                    IsMemberActive(form, ctx))
                {
                    if (sub.Data.Length == 0 || sub.Data.Length % 4 != 0)
                    {
                        children.Add(RawNode($"{form.Name ?? "Item"} [{index++}]", sub.Signature, sub.Data));
                    }
                    else
                    {
                        var leMap = ctx.BigEndian
                            ? SubrecordSchemaRegistry.GetFixedLeLayout(ctx.Game, sub.Signature,
                                ctx.RecordSignature, sub.Data.Length) : null;
                        for (var offset = 0; offset < sub.Data.Length; offset += 4)
                        {
                            var label = $"{form.Name ?? "Item"} [{index++}]";
                            ctx.Field = label;
                            var (value, raw, formId) = DecodeFormId(sub.Data, offset, sub.Data.Length, ctx, leMap);
                            children.Add(new DecodedNode
                            {
                                Label = label, Value = value, RawValue = raw, FormId = formId,
                                Signature = sub.Signature
                            });
                        }
                    }
                    i++;
                    continue;
                }
                var node = IsMemberActive(element, ctx)
                    ? DecodeSignedMember(element, sub.Signature, sub.Data, ctx)
                    : RawNode(sub.Signature, sub.Signature, sub.Data);
                children.Add(node with { Label = $"{ElementLabel(element, node.Label)} [{index}]" });
                index++;
                i++;
            }
        }
        else if (element is UnionDef union)
        {
            // Each element is one of several signed-struct variants (e.g. a Condition that is a CTDA or a
            // CTDT subrecord); pick the variant whose signature matches the next subrecord.
            var index = 0;
            while (i < subrecords.Count)
            {
                var sub = subrecords[i];
                ctx.SubrecordOrdinal = i;
                ctx.SubrecordSignature = sub.Signature;
                var variant =
                    union.Variants.FirstOrDefault(v => IsMemberActive(v, ctx) && v.Signature == sub.Signature);
                if (variant is null)
                {
                    break;
                }

                var node = DecodeSignedMember(variant, sub.Signature, sub.Data, ctx);
                children.Add(node with { Label = $"{ElementLabel(variant, node.Label)} [{index}]" });
                index++;
                i++;
            }
        }
        else if (element is StructDef groupStruct)
        {
            // Multi-subrecord element group (e.g. MAST filename + DATA size). Each call to DecodeOneGroup
            // consumes one element; repeat while the group's signed children keep appearing.
            var index = 0;
            while (i < subrecords.Count && GroupContainsSignature(groupStruct, subrecords[i].Signature, ctx))
            {
                var before = i;
                var groupChildren = DecodeOneGroup(groupStruct, subrecords, ref i, ctx);
                if (i == before)
                {
                    break; // no progress — avoid an infinite loop on a malformed stream
                }

                children.Add(new DecodedNode
                {
                    Label = $"{groupStruct.Name ?? "Item"} [{index}]",
                    Children = groupChildren
                });
                index++;
            }
        }

        return new DecodedNode
        {
            Label = array.Name ?? "Array",
            Value = $"{children.Count} item(s)",
            Children = children
        };
    }

    /// <summary>
    ///     Morrowind's path grid packs every point in one PGRP (16 bytes a point) and every connection in one PGRC (a
    ///     u32 point index), each point's run as long as its Connection Count, as xEdit reads them (wbCalcPGRCSize;
    ///     wbDefinitionsTES3.pas:107-122 and 1961-1984). In the three masters' 1,386 grids both fit exactly and all
    ///     156,145 connections come back mirrored (with the counts moved one point along, 54 percent do). A payload
    ///     that does not fit stays raw.
    /// </summary>
    private static List<DecodedNode> DecodeTes3PathGrid(ArrayDef array, RawSubrecord sub, DecodeContext ctx)
    {
        var data = sub.Data;
        var nodes = new List<DecodedNode>();
        if (array is { Signature: "PGRP", Element: StructDef point } && data.Length % 16 == 0)
        {
            var counts = new List<int>();
            for (var offset = 0; offset < data.Length; offset += 16)
            {
                var fields = new List<DecodedNode>();
                DecodeStructInto(point, data, offset, offset + 16, ctx, null, fields);
                counts.Add(data[offset + 13]);
                nodes.Add(new DecodedNode
                {
                    Label = $"{point.Name ?? "Point"} [{offset / 16}]",
                    Children = fields,
                    Signature = sub.Signature
                });
            }

            ctx.Tes3PathConnectionCounts = counts;
            return nodes;
        }

        if (array.Signature == "PGRC" && ctx.Tes3PathConnectionCounts is { } runs && data.Length == 4 * runs.Sum())
        {
            var offset = 0;
            for (var index = 0; index < runs.Count; index++)
            {
                var targets = new List<string>();
                for (var link = 0; link < runs[index]; link++, offset += 4)
                {
                    targets.Add(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset))
                        .ToString(CultureInfo.InvariantCulture));
                }

                nodes.Add(new DecodedNode
                {
                    Label = $"Point Connection [{index}]",
                    Value = targets.Count == 0 ? "none" : string.Join(", ", targets),
                    Signature = sub.Signature
                });
            }

            return nodes;
        }

        nodes.Add(RawNode(sub.Signature, sub.Signature, data));
        return nodes;
    }

    private static bool GroupContainsSignature(StructDef group, string signature, DecodeContext ctx)
    {
        return group.Members.Any(m => IsMemberActive(m, ctx) && m.Signature == signature);
    }

    /// <summary>
    ///     Consumes one group element: walks the struct's signed children in order, decoding each from its
    ///     own consecutive subrecord (skipping absent optional children). Advances <paramref name="i" />.
    ///     <para>
    ///         Skyrim, Fallout 4 and Fallout 76 (QUEST-LOG-NESTED, <c>DecodeContext.WalksNestedGroups</c>) also
    ///         walk the group's unsigned arrays and structs in their place (<see cref="DecodeNestedMember" />), so a
    ///         quest stage holds its log entries (QSDT, their conditions, the CNAM log text, NAM0) and a naming rule
    ///         its names (WNAM). Every other game walks only the signed children, as before: the subrecords of an
    ///         unsigned child fall back to the record's walk, where most stay top-level raw nodes.
    ///     </para>
    /// </summary>
    private static List<DecodedNode> DecodeOneGroup(
        StructDef group, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        var children = new List<DecodedNode>();
        foreach (var child in group.Members)
        {
            if (!IsMemberActive(child, ctx) || i >= subrecords.Count)
            {
                continue;
            }

            if (child.Signature is not { Length: > 0 } cs)
            {
                if (ctx.WalksNestedGroups && DecodeNestedMember(child, subrecords, ref i, ctx) is { } nested)
                {
                    children.Add(nested);
                }

                continue;
            }

            if (subrecords[i].Signature != cs)
            {
                continue;
            }

            var sub = subrecords[i];
            ctx.SubrecordOrdinal = i;
            ctx.SubrecordSignature = sub.Signature;
            children.Add(DecodeSignedMember(child, sub.Signature, sub.Data, ctx));
            i++;
        }

        ApplyConditionStringAuthority(children);
        return children;
    }

    /// <summary>
    ///     An unsigned array or struct inside a group (Skyrim, Fallout 4 and Fallout 76): decoded where the next
    ///     subrecord is one of its entry signatures, an array by <see cref="DecodeArray" /> and a struct as one more
    ///     group. Null when the next subrecord does not begin it, for any other member kind (an unsigned union is left
    ///     as before), and when the decode consumed nothing, so the subrecord stays for a later sibling or the
    ///     enclosing walk. Measured on the retail masters by an emulation of both walks (QUEST-LOG-NESTED
    ///     measure/moves-*.txt): no subrecord is left without a node that had one, and every move is a subrecord into
    ///     the nested member that declares it (Skyrim.esm: QUST, AVIF and MESG, 9,655 subrecords; Fallout4.esm: QUST,
    ///     ARMA, INNR, TERM, NOCM and MESG, 32,536; SeventySix.esm: 15 types, 105,771).
    /// </summary>
    private static DecodedNode? DecodeNestedMember(
        MemberDef member, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        if (member is not (ArrayDef or StructDef) ||
            !EntrySignatures(member, ctx).Contains(subrecords[i].Signature, StringComparer.Ordinal))
        {
            return null;
        }

        var before = i;
        DecodedNode node;
        if (member is ArrayDef array)
        {
            node = DecodeArray(array, subrecords, ref i, ctx);
        }
        else
        {
            var children = DecodeOneGroup((StructDef)member, subrecords, ref i, ctx);
            node = new DecodedNode
            {
                Label = member.Name ?? "Group",
                Children = children
            };
        }

        return i > before ? node : null;
    }

    /// <summary>
    ///     A physical CIS1/CIS2 sibling carries the authoritative string for the corresponding CTDA
    ///     parameter. The four-byte CTDA slot remains useful forensic evidence, but it is only placeholder
    ///     storage and must not keep an inferred FormID link or a resolver-derived display name. This pass is
    ///     deliberately group-local: malformed/orphan CIS subrecords decoded into a group without CTDA are
    ///     left untouched rather than attached to an earlier condition.
    /// </summary>
    private static void ApplyConditionStringAuthority(List<DecodedNode> groupChildren)
    {
        var ctdaIndex = groupChildren.FindIndex(static node => node.Signature == "CTDA");
        if (ctdaIndex < 0)
        {
            return;
        }

        var ctda = groupChildren[ctdaIndex];
        var ctdaChildren = ctda.Children.ToList();
        var changedCtda = false;

        for (var parameterNumber = 1; parameterNumber <= 2; parameterNumber++)
        {
            var cisSignature = $"CIS{parameterNumber}";
            var cisIndex = groupChildren.FindIndex(
                ctdaIndex + 1,
                node => string.Equals(node.Signature, cisSignature, StringComparison.Ordinal));
            if (cisIndex < 0)
            {
                continue;
            }

            var parameterLabel = $"Parameter #{parameterNumber}";
            var placeholderIndex =
                ctdaChildren.FindIndex(node => string.Equals(node.Label, parameterLabel, StringComparison.Ordinal));
            if (placeholderIndex >= 0)
            {
                var placeholder = ctdaChildren[placeholderIndex];
                ctdaChildren[placeholderIndex] = placeholder with
                {
                    Label = $"{parameterLabel} (CTDA placeholder)",
                    Value = FormatConditionPlaceholderBits(placeholder.RawValue, placeholder.Value),
                    FormId = null
                };
                changedCtda = true;
            }

            var cis = groupChildren[cisIndex];
            groupChildren[cisIndex] = cis with
            {
                Label = $"{parameterLabel} ({cisSignature} authoritative string)",
                Value = cis.RawValue is string { Length: 0 } ? "(empty string)" : cis.Value
            };
        }

        if (changedCtda)
        {
            groupChildren[ctdaIndex] = ctda with { Children = ctdaChildren };
        }
    }

    /// <summary>Displays the exact scalar bits without retaining a FormID resolver's friendly name.</summary>
    private static string? FormatConditionPlaceholderBits(object? rawValue, string? fallback)
    {
        return rawValue switch
        {
            byte value => $"0x{value:X2}",
            sbyte value => $"0x{unchecked((byte)value):X2}",
            ushort value => $"0x{value:X4}",
            short value => $"0x{unchecked((ushort)value):X4}",
            uint value => $"0x{value:X8}",
            int value => $"0x{unchecked((uint)value):X8}",
            ulong value => $"0x{value:X16}",
            long value => $"0x{unchecked((ulong)value):X16}",
            byte[] value => Convert.ToHexString(value),
            _ => fallback
        };
    }

    private static string ElementLabel(MemberDef element, string fallback)
    {
        return element.Name ?? (string.IsNullOrEmpty(fallback) ? "Item" : fallback);
    }

    /// <summary>Decodes a member that owns a whole framed subrecord (its <see cref="MemberDef.Signature" />).</summary>
    private static DecodedNode DecodeSignedMember(MemberDef member, string sig, byte[] data, DecodeContext ctx)
    {
        var label = member.Name is { Length: > 0 } name ? name : sig;

        // For a big-endian (Xbox 360) record, ask which byte offsets in THIS subrecord the record's game stores
        // little-endian even on Xbox (scoped by game: the conversion schema for Fallout 3 and New Vegas, Skyrim's
        // own measured fields for Skyrim), so the reads below can skip the byte-swap for exactly those fields.
        // Null (the common case) means no override; on a PC/LE record we never even ask, so the decode is
        // byte-identical to before.
        var leMap = ctx.BigEndian
            ? SubrecordSchemaRegistry.GetFixedLeLayout(ctx.Game, sig, ctx.RecordSignature, data.Length)
            : null;

        switch (member)
        {
            case FieldDef field:
                {
                    var (value, raw, formId) = DecodeScalar(field, data, 0, data.Length, ctx, leMap, out _);
                    if (sig == "EDID" && value is not null)
                    {
                        // The GMST DATA decider reads the setting's first character (TrySelectGameSettingVariant).
                        ctx.EditorId = value;
                    }

                    return new DecodedNode
                    {
                        Label = label,
                        Value = value,
                        RawValue = raw,
                        FormId = formId,
                        Signature = sig,
                        StringTable = StringTableOf(field, raw, ctx),
                        CodeMeaning = CodedParts(field, raw).Meaning,
                        CodeText = CodedParts(field, raw).Code
                    };
                }
            case FormIdDef:
            {
                ctx.Field = label;
                var (value, raw, formId) = DecodeFormId(data, 0, data.Length, ctx, leMap);
                return new DecodedNode
                    { Label = label, Value = value, RawValue = raw, FormId = formId, Signature = sig };
            }
            case StructDef structDef:
            {
                var children = new List<DecodedNode>();
                DecodeStructInto(structDef, data, 0, data.Length, ctx, leMap, children);
                return new DecodedNode { Label = label, Children = children, Signature = sig };
            }
            case UnionDef { DeciderName: "wbNPCDataDecider", Variants: [var full, var autoCalculated] }:
                // Morrowind's NPC_ NPDT: 12 bytes are the autocalculated layout (level, disposition, reputation,
                // rank, gold) and any other size the full 52-byte one, as xEdit's decider chooses
                // (wbDefinitionsTES3.pas:378-384); the three masters store only these two sizes.
                var npcData = DecodeSignedMember(data.Length == 12 ? autoCalculated : full, sig, data, ctx);
                return npcData with { Label = label, Signature = sig };
            case UnionDef union when TrySelectSignedFormVersionVariant(
                union, data.Length, ctx, out var selected):
            {
                // A direct one-threshold wbFormVersionDecider is fully represented by complementary
                // gates on its two arms. Decode only when a known header version selects exactly one
                // exact-size arm; unknown/general/malformed layouts keep the historical whole-subrecord
                // raw fallback.
                var decoded = DecodeSignedMember(selected, sig, data, ctx);
                return decoded with { Label = label, Signature = sig };
            }
            case UnionDef union when TrySelectGameSettingVariant(union, data.Length, ctx, out var setting):
                {
                    // Skyrim, Fallout 4 and Fallout 76 GMST DATA: the arm the setting's name selects, labeled "Value".
                    var decoded = DecodeSignedMember(setting, sig, data, ctx);
                    return decoded with { Label = label, Signature = sig };
                }
            case EmptyDef:
                return new DecodedNode { Label = label, Value = "(present)", Signature = sig };
            default:
                return RawNode(label, sig, data);
        }
    }

    /// <summary>A Morrowind skill record's INDX (its skill index), or null when it stores none of four bytes.</summary>
    private static int? Tes3SkillIndexOf(IReadOnlyList<RawSubrecord> subrecords)
    {
        foreach (var subrecord in subrecords)
        {
            if (subrecord is { Signature: "INDX", Data.Length: 4 })
            {
                return BitConverter.ToInt32(subrecord.Data, 0);
            }
        }

        return null;
    }

    /// <summary>
    ///     Morrowind's SKIL SKDT: four use values, named per skill as the Construction Set names them
    ///     (Tes3RecordLabels.SkillUses); a slot no use names is not shown, as the editor shows none.
    /// </summary>
    private static DecodedNode DecodeTes3SkillUses(
        UnionDef union, int skill, byte[] data, int offset, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap)
    {
        var uses = Tes3RecordLabels.SkillUses[skill];
        var actions = new StructDef(
        [
            .. uses.Select(use => new FieldDef(PrimType.Float) { Name = use }),
            new UnusedDef(16 - (4 * uses.Count))
        ]);
        var values = new List<DecodedNode>();
        DecodeStructInto(actions, data, offset, offset + 16, ctx, leMap, values);
        return new DecodedNode { Label = union.Name ?? "Actions", Children = values };
    }

    private static bool TrySelectSignedFormVersionVariant(
        UnionDef union, int payloadLength, DecodeContext ctx, out MemberDef selected)
    {
        selected = null!;
        if (ctx.FormVersion is null ||
            !string.Equals(union.DeciderName, "wbFormVersionDecider", StringComparison.Ordinal) ||
            union.Variants.Count != 2)
        {
            return false;
        }

        var below = union.Variants[0];
        var from = union.Variants[1];
        if (below.MinFormVersion is not null ||
            below.MaxFormVersionExclusive is not { } threshold ||
            from.MinFormVersion != threshold ||
            from.MaxFormVersionExclusive is not null)
        {
            return false;
        }

        MemberDef? active = null;
        foreach (var variant in union.Variants)
        {
            if (!IsMemberActive(variant, ctx))
            {
                continue;
            }

            if (active is not null)
            {
                return false;
            }

            active = variant;
        }

        if (active is null || TryFixedSize(active, ctx) != payloadLength)
        {
            return false;
        }

        selected = active;
        return true;
    }

    /// <summary>
    ///     The arm of a Skyrim, Fallout 4 or Fallout 76 GMST DATA (VIEWS-FO4-REST; Skyrim since SK-VIEWS-2): xEdit's
    ///     wbGMSTUnionDecider (Sample/Reference_Code/TES5Edit/Core/wbDefinitionsCommon.pas lines 4272 to 4296) by the
    ///     EDID's first character, case-sensitive: 's' the localized string, 'i' the S32, 'f' the float, 'b' the U32
    ///     boolean (xEdit reads 'b' from Skyrim on), 'u' the U32 (Fallout 76 only; Skyrim and Fallout 4 read 'u' as the
    ///     S32, as xEdit does), anything else the S32. Only a 4-byte DATA is decoded (every retail one: 2,039 in
    ///     Fallout4.esm, 2,824 in SeventySix.esm, 1,583 in the original and Xbox 360 Skyrim.esm and 1,584 in Special
    ///     Edition's, measured), and a string setting only with the plugin's own tables, where it resolves like every
    ///     other lstring (.STRINGS); without them it stays raw, as before. The Xbox 360 Skyrim master's DATA words are
    ///     big-endian (1,582 of 1,582 paired with PC equal so), read in the record's byte order like every field. Every
    ///     other game keeps HEAD's raw DATA (owner call 7.2 of SF-SCHEMA scoped the decider to Starfield; this extends
    ///     it to Skyrim, Fallout 4 and Fallout 76 only).
    /// </summary>
    private static bool TrySelectGameSettingVariant(
        UnionDef union, int payloadLength, DecodeContext ctx, out MemberDef variant)
    {
        variant = null!;
        if (ctx.Game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76) ||
            payloadLength != 4 ||
            !string.Equals(union.DeciderName, "wbGMSTUnionDecider", StringComparison.Ordinal))
        {
            return false;
        }

        var index = (ctx.EditorId is { Length: > 0 } editorId ? editorId[0] : '\0') switch
        {
            's' => 0,
            'f' => 2,
            'b' => 3,
            'u' when ctx.Game == BethesdaGame.Fallout76 => 4,
            _ => 1
        };
        if ((index == 0 && ctx.LocalizedStrings is null) || index >= union.Variants.Count)
        {
            return false;
        }

        variant = union.Variants[index];
        return true;
    }

    /// <summary>
    ///     Length-bounded sequential struct decode within <paramref name="data" />[offset..limit].
    ///     Trailing members that run past the available bytes are simply absent (the key to absorbing
    ///     version differences). Returns the offset reached.
    /// </summary>
    private static int DecodeStructInto(
        StructDef structDef, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap, List<DecodedNode> output)
    {
        foreach (var member in structDef.Members)
        {
            // A form-version gate is a layout decision, not a length check: inactive members occupy
            // exactly zero bytes even when later active fields remain in this same framed subrecord.
            if (!IsMemberActive(member, ctx))
            {
                continue;
            }

            if (offset >= limit)
            {
                break; // remaining members are absent in this (shorter) framed subrecord
            }

            switch (member)
            {
                case FieldDef field:
                    {
                        var (value, raw, formId) = DecodeScalar(field, data, offset, limit, ctx, leMap, out var size);
                        if (size < 0)
                        {
                            // Variable/undecodable inline field — preserve the remainder verbatim and stop.
                            output.Add(RawNode(field.Name ?? "Data", null, data[offset..limit]));
                            return limit;
                        }

                        output.Add(new DecodedNode
                        {
                            Label = field.Name ?? "Field",
                            Value = value,
                            RawValue = raw,
                            FormId = formId,
                            StringTable = StringTableOf(field, raw, ctx),
                            CodeMeaning = CodedParts(field, raw).Meaning,
                            CodeText = CodedParts(field, raw).Code
                        });
                        offset += size;
                        break;
                    }
                case FormIdDef formIdDef:
                {
                    if (limit - offset < 4)
                    {
                        return offset;
                    }

                    ctx.Field = formIdDef.Name ?? "FormID";
                    var (value, raw, formId) = DecodeFormId(data, offset, limit, ctx, leMap);
                    output.Add(new DecodedNode
                        { Label = formIdDef.Name ?? "FormID", Value = value, RawValue = raw, FormId = formId });
                    offset += 4;
                    break;
                }
                case UnusedDef unused:
                    offset += unused.Size;
                    break;
                case StructDef nested:
                {
                    var children = new List<DecodedNode>();
                    var reached = DecodeStructInto(nested, data, offset, limit, ctx, leMap, children);
                    output.Add(new DecodedNode { Label = nested.Name ?? "Struct", Children = children });
                    offset = reached;
                    break;
                }
                case ArrayDef inlineArray when inlineArray.Count > 0:
                {
                    if (!IsMemberActive(inlineArray.Element, ctx))
                    {
                        break;
                    }

                    var children = new List<DecodedNode>();
                    for (var n = 0; n < inlineArray.Count && offset < limit; n++)
                    {
                        offset = DecodeInlineElement(inlineArray.Element, data, offset, limit, ctx, leMap, n, children);
                    }

                    output.Add(new DecodedNode
                    {
                        Label = inlineArray.Name ?? "Array", Value = $"{children.Count} item(s)", Children = children
                    });
                    break;
                }
                case UnionDef union when union.Variants.Count > 0 &&
                                         !union.Variants.Any(variant => IsMemberActive(variant, ctx)):
                    // Every arm is version-gated out: the union occupies zero bytes in this layout.
                    // An actually empty CTDA parameter union is different: its physical slot is still
                    // four bytes and TryDecodeConditionUnion below preserves those bits for alignment.
                    // Emit no placeholder node here, so a later active sibling starts at this offset.
                    break;
                case UnionDef { DeciderName: "wbSkillDecider" } union
                    when ctx.Tes3SkillIndex is int skill and >= 0 and < 27 && limit - offset == 16:
                    output.Add(DecodeTes3SkillUses(union, skill, data, offset, ctx, leMap));
                    offset = limit;
                    break;
                case UnionDef { DeciderName: "wbPKDTSpecificFlagsDecider" } union
                    when ctx.Game == BethesdaGame.FalloutNewVegas && FindSiblingRawValue(output, "Type") == 14
                         && limit - offset == 4:
                {
                    // GECK dialog 3301 binds Remain Near Reference to mask 4. The generated Guard arm
                    // assigns it to mask 8. Keep this word separate from the following two unused bytes.
                    var stored = ctx.ReadU16(data, offset);
                    output.Add(new DecodedNode
                    {
                        Label = union.Name ?? "Type Specific Flags", RawValue = (long)stored, Value = $"0x{stored:X4}"
                    });
                    offset += 2;
                    break;
                }
                case UnionDef union when TryDecodeConditionUnion(union, data, offset, limit, ctx, leMap, output,
                    out var conditionNode):
                {
                    // CTDA deciders resolved from the ALREADY-DECODED siblings: the Function index
                    // picks each Parameter's numeric-vs-FormID interpretation via the game's
                    // condition-function table, and the Type flags pick float-vs-GLOB for the
                    // comparison value. Run On plus Function select whether offset 24 is a semantic
                    // Reference FormID. Every variant is 4 bytes.
                    output.Add(conditionNode);
                    offset += 4;
                    break;
                }
                case UnionDef union when TryUniformVariantSize(union, ctx, out var usize) && offset + usize <= limit:
                {
                    // An inline value union (e.g. CTDA Comparison Value / Parameter #1) — every variant is the
                    // same width, so the struct stays aligned whichever one the data is. Without a game
                    // (or for non-condition unions), decode the first variant as a representative.
                    output.Add(DecodeInlineUnion(union, data, offset, limit, ctx, leMap));
                    offset += usize;
                    break;
                }
                default:
                    // Union (non-uniform) / dynamic array / RawMemberDef / unmodeled — preserve the tail
                    // verbatim. For a trailing member this is the conditional-absent case (0 bytes);
                    // mid-struct it stops here.
                    output.Add(RawNode(member.Name ?? member.GetType().Name, null, data[offset..limit]));
                    return limit;
            }
        }

        return offset;
    }

    private static int DecodeInlineElement(
        MemberDef element, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap, int index, List<DecodedNode> output)
    {
        if (!IsMemberActive(element, ctx))
        {
            return offset;
        }

        switch (element)
        {
            case FieldDef field:
                {
                    var (value, raw, formId) = DecodeScalar(field, data, offset, limit, ctx, leMap, out var size);
                    if (size < 0)
                    {
                        return limit;
                    }

                    output.Add(new DecodedNode
                    {
                        Label = $"{field.Name ?? "Item"} [{index}]",
                        Value = value,
                        RawValue = raw,
                        FormId = formId,
                        StringTable = StringTableOf(field, raw, ctx),
                        CodeMeaning = CodedParts(field, raw).Meaning,
                        CodeText = CodedParts(field, raw).Code
                    });
                    return offset + size;
                }
            case FormIdDef formIdDef:
            {
                if (limit - offset < 4)
                {
                    return limit;
                }

                ctx.Field = $"{formIdDef.Name ?? "Item"} [{index}]";
                var (value, raw, formId) = DecodeFormId(data, offset, limit, ctx, leMap);
                output.Add(new DecodedNode
                    { Label = $"Item [{index}]", Value = value, RawValue = raw, FormId = formId });
                return offset + 4;
            }
            case StructDef structDef:
            {
                var children = new List<DecodedNode>();
                var reached = DecodeStructInto(structDef, data, offset, limit, ctx, leMap, children);
                output.Add(new DecodedNode { Label = $"{structDef.Name ?? "Item"} [{index}]", Children = children });
                return reached;
            }
            default:
                return limit;
        }
    }

    private static (string? Value, object? Raw, uint? FormId) DecodeFormId(
        byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap = null)
    {
        if (limit - offset < 4)
        {
            return (null, null, null);
        }

        // A FormID marked fixed-LE by the conversion schema is stored little-endian even on Xbox — read it
        // little-endian regardless of ctx.BigEndian. leMap is only populated on big-endian records.
        var forceLe = leMap is not null && leMap.TryGetValue(offset, out var kind) && kind == LeFieldKind.LittleEndian;
        var value = ctx.BigEndian && !forceLe
            ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));

        if (value == 0)
        {
            return ("0x00000000 (none)", value, null);
        }

        ctx.Observations?.Add(new SchemaFormIdObservation(ctx.SubrecordSignature, ctx.SubrecordOrdinal,
            ctx.Field, offset, value, ctx.Origin));

        var name = ctx.ResolveName?.Invoke(value);
        var display = name is { Length: > 0 }
            ? $"{name} (0x{value:X8})"
            : $"0x{value:X8}";
        return (display, value, value);
    }

    /// <summary>
    ///     Fallback for an inline value union whose specialized decider did not select a variant: decode
    ///     the first uniform-width variant so the enclosing struct remains aligned. A purely opaque
    ///     four-byte first variant is surfaced as a u32 rather than only "&lt;4 bytes&gt;".
    /// </summary>
    private static DecodedNode DecodeInlineUnion(UnionDef union, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap)
    {
        var priorOrigin = ctx.Origin;
        ctx.Origin = SchemaFormIdOrigin.UnionFallback;
        try
        {
            return DecodeInlineUnionCore(union, data, offset, limit, ctx, leMap);
        }
        finally
        {
            ctx.Origin = priorOrigin;
        }
    }

    private static DecodedNode DecodeInlineUnionCore(UnionDef union, byte[] data, int offset, int limit,
        DecodeContext ctx, IReadOnlyDictionary<int, LeFieldKind>? leMap)
    {
        var label = union.Name ?? "Value";
        ctx.Field = label;
        var repr = union.Variants.First(v => IsMemberActive(v, ctx));
        if (repr is FieldDef { Type: PrimType.ByteArray } opaque)
        {
            repr = new FieldDef(PrimType.U32) { Name = opaque.Name };
        }

        switch (repr)
        {
            case FormIdDef:
            {
                var (value, raw, fid) = DecodeFormId(data, offset, limit, ctx, leMap);
                return new DecodedNode { Label = label, Value = value, RawValue = raw, FormId = fid };
            }
            case FieldDef field:
                {
                    var (value, raw, fid) = DecodeScalar(field, data, offset, limit, ctx, leMap, out _);
                    return new DecodedNode
                    {
                        Label = label,
                        Value = value,
                        RawValue = raw,
                        FormId = fid,
                        StringTable = StringTableOf(field, raw, ctx),
                        CodeMeaning = CodedParts(field, raw).Meaning,
                        CodeText = CodedParts(field, raw).Code
                    };
                }
            default:
                return RawNode(label, null, data[offset..limit]);
        }
    }

    /// <summary>
    ///     Typed CTDA union decode (S2): resolves the condition deciders from the game's
    ///     condition-function table plus the struct's already-decoded sibling nodes.
    ///     <c>wbConditionParam1/2Decider</c> classify their 4-byte value as FormID-vs-numeric by the
    ///     sibling <c>Function</c> index; <c>wbConditionCompValueDecider</c> picks GLOB-vs-float by
    ///     the sibling <c>Type</c>'s UseGlobal flag (0x04); <c>wbConditionReferenceDecider</c> uses the
    ///     preceding <c>Function</c> and <c>Run On</c> fields with the explicit game-aware Reference
    ///     policy. <c>wbConditionRunOnDecider</c> repairs FNV's omitted sparse body-selector labels, and
    ///     <c>wbConditionParam3Decider</c> selects the generated signed variant by Run On. Parameter
    ///     metadata misses consume the physically fixed 4-byte slot as a raw u32 so
    ///     later Run On / Reference members remain aligned; non-semantic Reference storage falls back
    ///     to the schema's raw first variant without manufacturing a FormID link.
    /// </summary>
    private static bool TryDecodeConditionUnion(
        UnionDef union, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap, List<DecodedNode> siblings, out DecodedNode node)
    {
        node = null!;
        if (limit - offset < 4)
        {
            return false;
        }

        var label = union.Name ?? "Value";
        ctx.Field = label;
        switch (union.DeciderName)
        {
            case "wbPxDTLocationDecider":
            {
                if (FindSiblingRawValue(siblings, "Type") is not { } type || type < 0 || type >= union.Variants.Count)
                {
                    return false;
                }
                switch (union.Variants[(int)type])
                {
                    case FormIdDef:
                        var (value, raw, formId) = DecodeFormId(data, offset, limit, ctx, leMap);
                        node = new DecodedNode { Label = label, Value = value, RawValue = raw, FormId = formId };
                        break;
                    case FieldDef field:
                        var (scalar, scalarRaw, _) = DecodeScalar(field, data, offset, limit, ctx, leMap, out _);
                        node = new DecodedNode { Label = label, Value = scalar, RawValue = scalarRaw };
                        break;
                    case UnusedDef:
                        node = DecodeRawConditionValue(label, data, offset, limit, ctx, leMap);
                        break;
                    default:
                        return false;
                }
                return true;
            }
            case "wbConditionRunOnDecider":
            {
                // FNV gives two functions a second meaning for this word: it is a sparse
                // animation-body selector, not the ordinary Subject/Target/Reference enum.
                // The generated second variant currently has no enum members, so recover the
                // function-aware labels from the same policy used by typed dialogue displays.
                if (ctx.Game != BethesdaGame.FalloutNewVegas ||
                    !TryUniformVariantSize(union, ctx, out var runOnSize) ||
                    runOnSize != 4 ||
                    FindSiblingRawValue(siblings, "Type") is not { } typeRaw ||
                    typeRaw is < byte.MinValue or > byte.MaxValue ||
                    FindSiblingRawValue(siblings, "Function") is not { } functionRaw ||
                    functionRaw is < ushort.MinValue or > ushort.MaxValue)
                {
                    return false;
                }

                var rawNode = DecodeRawConditionValue(label, data, offset, limit, ctx, leMap);
                var runOn = Convert.ToUInt32(rawNode.RawValue, CultureInfo.InvariantCulture);
                var semantic = DialogueConditionRunOnPolicy.Format(
                    (byte)typeRaw, (ushort)functionRaw, runOn, ctx.Game);
                node = rawNode with
                {
                    Value = semantic.StartsWith("Unknown (", StringComparison.Ordinal)
                        ? semantic
                        : $"{semantic} ({runOn})"
                };
                return true;
            }
            case "wbConditionParam3Decider":
            {
                if (FindSiblingRawValue(siblings, "Run On") is not { } runOnRaw ||
                    runOnRaw < 0 ||
                    runOnRaw >= union.Variants.Count ||
                    union.Variants[(int)runOnRaw] is not FieldDef selected ||
                    !IsMemberActive(selected, ctx) ||
                    FixedPrimSize(selected) != 4)
                {
                    // The uniform fallback preserves today's generic signed-int interpretation
                    // when Run On is absent, corrupt, or outside the generated schema's domain.
                    return false;
                }

                var (value, raw, fid) = DecodeScalar(selected, data, offset, limit, ctx, leMap, out _);
                var selectedLabel = selected.Name is { Length: > 0 } name &&
                                    !string.Equals(name, label, StringComparison.Ordinal)
                    ? $"{label} ({name})"
                    : label;
                node = new DecodedNode
                {
                    Label = selectedLabel,
                    Value = value,
                    RawValue = raw,
                    FormId = fid
                };
                return true;
            }
            case "wbConditionReferenceDecider":
            {
                if (FindSiblingRawValue(siblings, "Function") is not { } functionRaw ||
                    FindSiblingRawValue(siblings, "Run On") is not { } runOnRaw ||
                    !DialogueConditionReferencePolicy.IsSemanticReferenceSlot(
                        (ushort)functionRaw, (uint)runOnRaw, ctx.Game))
                {
                    // Variant 0 is the raw/unused u32. The uniform-union fallback preserves
                    // nonzero ignored storage without manufacturing a FormID link.
                    return false;
                }

                var (value, raw, fid) = DecodeFormId(data, offset, limit, ctx, leMap);
                node = new DecodedNode { Label = label, Value = value, RawValue = raw, FormId = fid };
                return true;
            }
            case "wbConditionCompValueDecider":
            {
                if (ctx.ConditionTable is null ||
                    FindSiblingRawValue(siblings, "Type") is not { } typeRaw)
                {
                    return false;
                }

                if ((typeRaw & 0x04) != 0)
                {
                    var (value, raw, fid) = DecodeFormId(data, offset, limit, ctx, leMap);
                    node = new DecodedNode { Label = label, Value = value, RawValue = raw, FormId = fid };
                }
                else
                {
                    var f = ctx.BigEndian
                        ? BinaryPrimitives.ReadSingleBigEndian(data.AsSpan(offset, 4))
                        : BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset, 4));
                    node = new DecodedNode
                    {
                        Label = label,
                        Value = f.ToString(CultureInfo.InvariantCulture),
                        RawValue = f
                    };
                }

                return true;
            }
            case "wbConditionParam1Decider":
            case "wbConditionParam2Decider":
            {
                if (ctx.ConditionTable is not { } table ||
                    FindSiblingRawValue(siblings, "Function") is not { } functionRaw)
                {
                    node = DecodeRawConditionValue(label, data, offset, limit, ctx, leMap);
                    return true;
                }

                var paramIndex = union.DeciderName == "wbConditionParam1Decider" ? 0 : 1;
                var functionIndex = (ushort)functionRaw;
                if (FindSiblingRawValue(siblings, "Type") is not { } rawType)
                {
                    node = DecodeRawConditionValue(label, data, offset, limit, ctx, leMap);
                    return true;
                }

                var conditionType = (byte)rawType;
                uint? runOn = null;
                if (ctx.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
                {
                    // FO4-family CTDA is exactly 32 bytes. At param1/param2 the later Run On field is
                    // respectively 8/4 bytes ahead. Read it only when the full modern tail remains;
                    // truncated/older layouts leave it unknown so the one Run-On-dependent exception
                    // fails closed rather than borrowing bytes from an adjacent field.
                    var runOnDelta = paramIndex == 0 ? 8 : 4;
                    var requiredRemaining = paramIndex == 0 ? 20 : 16;
                    if (limit - offset >= requiredRemaining)
                    {
                        runOn = ctx.BigEndian
                            ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + runOnDelta, 4))
                            : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + runOnDelta, 4));
                    }
                }

                uint? parameter1Value = null;
                var parameter1Raw = FindSiblingRawValue(siblings, "Parameter #1");
                if (paramIndex == 1 && parameter1Raw is >= 0 and <= uint.MaxValue)
                {
                    parameter1Value = (uint)parameter1Raw.Value;
                }

                if (!table.TryClassifyParam(
                        functionIndex,
                        paramIndex,
                        conditionType,
                        runOn,
                        parameter1Value,
                        out var paramKind))
                {
                    // xEdit's generated CTDA schemas sometimes leave this union empty (or nest an
                    // unmodeled decider) even though the on-disk parameter slot is always one u32.
                    // Stopping at that union would misalign every following field. Preserve the exact
                    // bits without attaching FormID semantics, then continue through Run On/Reference.
                    node = DecodeRawConditionValue(label, data, offset, limit, ctx, leMap);
                    return true;
                }

                if (paramKind == ConditionParamKind.FormId)
                {
                    var (value, raw, fid) = DecodeFormId(data, offset, limit, ctx, leMap);
                    node = new DecodedNode { Label = label, Value = value, RawValue = raw, FormId = fid };
                }
                else
                {
                    var v = ctx.BigEndian
                        ? BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset, 4))
                        : BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
                    node = new DecodedNode
                    {
                        Label = label,
                        Value = v.ToString(CultureInfo.InvariantCulture),
                        RawValue = v
                    };
                }

                return true;
            }
            default:
                return false;
        }
    }

    private static DecodedNode DecodeRawConditionValue(
        string label, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap)
    {
        var (value, raw, _) = DecodeScalar(
            new FieldDef(PrimType.U32), data, offset, limit, ctx, leMap, out _);
        return new DecodedNode { Label = label, Value = value, RawValue = raw };
    }

    /// <summary>
    ///     An already-decoded sibling's numeric raw value by label, searching backwards (the
    ///     decider fields precede the unions they steer in every CTDA layout).
    /// </summary>
    private static long? FindSiblingRawValue(List<DecodedNode> siblings, string label)
    {
        for (var i = siblings.Count - 1; i >= 0; i--)
        {
            if (string.Equals(siblings[i].Label, label, StringComparison.Ordinal) &&
                siblings[i].RawValue is { } raw)
            {
                return raw switch
                {
                    byte b => b,
                    sbyte sb => sb,
                    ushort us => us,
                    short s => s,
                    uint u => u,
                    int n => n,
                    long l => l,
                    _ => null
                };
            }
        }

        return null;
    }

    /// <summary>
    ///     True when every union variant has the same known fixed width (so decoding any one keeps the
    ///     enclosing struct byte-aligned). Returns false for variable/mixed-width unions (e.g. GMST DATA).
    /// </summary>
    private static bool TryUniformVariantSize(UnionDef union, DecodeContext ctx, out int size)
    {
        size = 0;
        int? common = null;
        foreach (var variant in union.Variants)
        {
            if (!IsMemberActive(variant, ctx))
            {
                continue;
            }

            if (TryFixedSize(variant, ctx) is not { } s)
            {
                return false;
            }

            common ??= s;
            if (common != s)
            {
                return false;
            }
        }

        size = common ?? 0;
        return size > 0;
    }

    /// <summary>The fixed byte width of a member, or null when it is variable/unknown (strings, dynamic arrays).</summary>
    private static int? TryFixedSize(MemberDef member, DecodeContext ctx)
    {
        if (!IsMemberActive(member, ctx))
        {
            return 0;
        }

        return member switch
        {
            FormIdDef => 4,
            UnusedDef unused => unused.Size,
            FieldDef field => FixedPrimSize(field),
            StructDef structDef => SumFixedSizes(structDef.Members, ctx),
            ArrayDef { Count: > 0 } array when TryFixedSize(array.Element, ctx) is { } elementSize =>
                checked(array.Count * elementSize),
            _ => null
        };
    }

    private static int? SumFixedSizes(IReadOnlyList<MemberDef> members, DecodeContext ctx)
    {
        var total = 0;
        foreach (var m in members)
        {
            if (TryFixedSize(m, ctx) is not { } s)
            {
                return null;
            }

            total += s;
        }

        return total;
    }

    private static int? FixedPrimSize(FieldDef field)
    {
        return field.Type switch
        {
            PrimType.U8 or PrimType.S8 => 1,
            PrimType.U16 or PrimType.S16 or PrimType.Half => 2,
            PrimType.U24 => 3,
            PrimType.U32 or PrimType.S32 or PrimType.Float or PrimType.FormId or PrimType.LString => 4,
            PrimType.U64 or PrimType.S64 or PrimType.Double => 8,
            PrimType.ByteArray => field.FixedSize,
            _ => null
        };
    }

    /// <summary>
    ///     Reads a u32 honoring a conversion-schema fixed-LE override at this offset: <c>WordSwapped</c>
    ///     reconstructs the middle-endian value (two big-endian u16 words in LE order,
    ///     <c>(BE16@o+2 &lt;&lt; 16) | BE16@o</c>, matching <c>SubrecordSchemaReader.ReadUInt32WordSwapped</c>);
    ///     <c>LittleEndian</c> forces a plain LE read; otherwise the context's endianness applies.
    /// </summary>
    private static uint ReadU32Overridden(byte[] data, int offset, DecodeContext ctx, LeFieldKind? le)
    {
        return le switch
        {
            LeFieldKind.WordSwapped =>
                ((uint)BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset + 2, 2)) << 16)
                | BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2)),
            LeFieldKind.LittleEndian => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4)),
            _ => ctx.ReadU32(data, offset)
        };
    }

    /// <summary>Signed counterpart of <see cref="ReadU32Overridden" /> (Int32LittleEndian fields).</summary>
    private static int ReadS32Overridden(byte[] data, int offset, DecodeContext ctx, LeFieldKind? le)
    {
        return le switch
        {
            LeFieldKind.LittleEndian => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4)),
            LeFieldKind.WordSwapped => unchecked((int)ReadU32Overridden(data, offset, ctx, LeFieldKind.WordSwapped)),
            _ => ctx.ReadS32(data, offset)
        };
    }

    /// <summary>
    ///     16-bit counterpart of <see cref="ReadU32Overridden" /> (UInt16LittleEndian fields; no
    ///     word-swapped u16 exists, so only the plain-LE override applies).
    /// </summary>
    private static ushort ReadU16Overridden(byte[] data, int offset, DecodeContext ctx, LeFieldKind? le)
    {
        return le == LeFieldKind.LittleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2))
            : ctx.ReadU16(data, offset);
    }

    /// <summary>Signed counterpart of <see cref="ReadU16Overridden" />.</summary>
    private static short ReadS16Overridden(byte[] data, int offset, DecodeContext ctx, LeFieldKind? le)
    {
        return le == LeFieldKind.LittleEndian
            ? BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset, 2))
            : ctx.ReadS16(data, offset);
    }

    private static (string? Value, object? Raw, uint? FormId) DecodeScalar(
        FieldDef field, byte[] data, int offset, int limit, DecodeContext ctx,
        IReadOnlyDictionary<int, LeFieldKind>? leMap, out int size)
    {
        ctx.Field = field.Name ?? "Field";
        var available = limit - offset;

        // A fixed-LE override for the field starting at this offset (word-swap or plain little-endian even
        // on Xbox). Null in the overwhelmingly common case — then the reads below use ctx's endianness.
        var le = leMap is not null && leMap.TryGetValue(offset, out var kind) ? (LeFieldKind?)kind : null;

        switch (field.Type)
        {
            case PrimType.U8:
                return Fits(1, available, out size) ? Integer(field, data[offset]) : NoValue;
            case PrimType.S8:
                return Fits(1, available, out size) ? Integer(field, (sbyte)data[offset]) : NoValue;
            case PrimType.U16:
                return Fits(2, available, out size)
                    ? Integer(field, ReadU16Overridden(data, offset, ctx, le))
                    : NoValue;
            case PrimType.S16:
                return Fits(2, available, out size)
                    ? Integer(field, ReadS16Overridden(data, offset, ctx, le))
                    : NoValue;
            case PrimType.U24:
                return Fits(3, available, out size) ? Integer(field, ctx.ReadU24(data, offset)) : NoValue;
            case PrimType.U32:
                return Fits(4, available, out size)
                    ? Integer(field, ReadU32Overridden(data, offset, ctx, le))
                    : NoValue;
            case PrimType.S32:
                return Fits(4, available, out size)
                    ? Integer(field, ReadS32Overridden(data, offset, ctx, le))
                    : NoValue;
            case PrimType.U64:
                return Fits(8, available, out size) ? Integer(field, (long)ctx.ReadU64(data, offset)) : NoValue;
            case PrimType.S64:
                return Fits(8, available, out size) ? Integer(field, ctx.ReadS64(data, offset)) : NoValue;
            case PrimType.FormId:
                return Fits(4, available, out size) ? DecodeFormId(data, offset, limit, ctx, leMap) : NoValue;
            case PrimType.Float:
                return Fits(4, available, out size) ? Scalar(ctx.ReadFloat(data, offset)) : NoValue;
            case PrimType.Double:
                return Fits(8, available, out size) ? Scalar(ctx.ReadDouble(data, offset)) : NoValue;
            case PrimType.Half:
                return Fits(2, available, out size) ? Scalar((float)ctx.ReadHalf(data, offset)) : NoValue;
            case PrimType.ZString:
            case PrimType.StringKC:
                {
                    // FixedSize 0 (or null) marks a variable-length / null-terminated string — read what's
                    // available (for a signed member that's the whole subrecord). Only a POSITIVE FixedSize is a
                    // fixed-width field. (Treating 0 literally would read an empty string, silently dropping every
                    // EDID/FULL/NNAM/DESC value.)
                    size = field.FixedSize is { } fs and > 0 ? fs : available;
                    var count = Math.Min(size, Math.Max(available, 0));
                    // Morrowind: a fixed-width field ends at its first NUL, as Tes3Cursor reads it (the bytes after it are
                    // stale: 196 such fields in Morrowind.esm); a variable-length one keeps its inner NULs (SCVR lists).
                    var s = ctx.Tes3Text
                        ? DecodeGameString(data, offset, count, field.FixedSize is > 0)
                        : DecodeString(data, offset, count);
                    return (s, s, null);
                }
            case PrimType.LString when ctx.Tes3Text:
                {
                    // Morrowind has no string tables: the field (BOOK TEXT, the only one the TES3 schema declares) holds
                    // its text, read like a zstring. Without this it showed "<lstring #n>" from the text's first bytes.
                    size = field.FixedSize is { } lfs and > 0 ? lfs : available;
                    var text = DecodeGameString(data, offset, Math.Min(size, Math.Max(available, 0)),
                        field.FixedSize is > 0);
                    return (text, text, null);
                }
            case PrimType.LString:
            {
                // Localized string: a 4-byte string-table id on lstring plugins. With the plugin's own tables and
                // a read rule for the game, the field reads the table of its loader class (LStringFieldKinds; R1,
                // R2): id 0 is "" and an id the table does not hold shows the engine's "LOOKUP FAILED!" with the
                // table and id (R5). The id stays the raw value, read in the plugin's byte order. Without tables,
                // or for a game with no rule, the id is surfaced as a placeholder as before.
                if (!Fits(4, available, out size))
                {
                    return NoValue;
                }

                if (ctx.LocalizedStrings is { } tables && ctx.StringTable() is { } lstringKind)
                {
                    var stringId = tables.ReadStringId(data.AsSpan(offset, 4));
                    var text = tables.Resolve(stringId, lstringKind) ??
                               LStringFieldKinds.NotFoundDisplay(stringId, lstringKind);
                    return (text, stringId, null);
                }

                var idx = ctx.ReadU32(data, offset);
                return ($"<lstring #{idx}>", idx, null);
            }
            case PrimType.LenString:
            {
                // wbLenString (SF-SCHEMA R-D3; only the Starfield schema declares it): a 1, 2 or 4-byte
                // little-endian length, then that many bytes, shown like a zstring (ASCII, trailing NULs trimmed).
                var width = field.LengthPrefix is 1 or 2 ? field.LengthPrefix.Value : 4;
                if (available < width)
                {
                    size = -1;
                    return NoValue;
                }

                long length = width switch
                {
                    1 => data[offset],
                    2 => ctx.ReadU16(data, offset),
                    _ => ctx.ReadU32(data, offset)
                };
                if (length > available - width)
                {
                    size = -1;
                    return NoValue;
                }

                size = width + (int)length;
                var text = DecodeString(data, offset + width, (int)length);
                return (text, text, null);
            }
            default:
                // PrimType.ByteArray and any unmodeled type surface as raw bytes.
                size = field.FixedSize ?? available;
                var len = Math.Min(size, Math.Max(available, 0));
                return ($"<{len} bytes>", data[offset..(offset + len)], null);
        }
    }

    /// <summary>Sets <paramref name="size" /> to the needed width when it fits, else -1 (undecodable).</summary>
    private static bool Fits(int need, int available, out int size)
    {
        if (available >= need)
        {
            size = need;
            return true;
        }

        size = -1;
        return false;
    }

    /// <summary>
    ///     The table a decoded localized string field was resolved against: set only when the field is an lstring,
    ///     the decode had tables and a rule (<c>DecodeContext.StringTable</c>), and an id was read, so a node
    ///     that carries a table always holds its <see cref="uint" /> id (a subrecord too short for one has none).
    /// </summary>
    private static LStringKind? StringTableOf(FieldDef field, object? raw, DecodeContext ctx)
    {
        return field.Type == PrimType.LString && raw is uint && ctx.LocalizedStrings is not null
            ? ctx.StringTable()
            : null;
    }

    private static (string? Value, object? Raw, uint? FormId) Scalar(object value)
    {
        return (Convert.ToString(value, CultureInfo.InvariantCulture), value, null);
    }

    /// <summary>
    ///     The meaning and the code of an integer whose field declares an enum or flags, in the words
    ///     <see cref="Integer" /> puts into the node's value: an enum member's label and the value; the set bits'
    ///     labels (joined by ", ") and the value in hex. (null, null) when the value has no label, when a set bit has
    ///     none, for a zero flags value, and for a field that declares neither (DecodedNode.CodeMeaning).
    /// </summary>
    internal static (string? Meaning, string? Code) CodedParts(FieldDef field, object? raw)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (raw is not long value)
        {
            return (null, null);
        }

        if (field.InlineEnum is { } e)
        {
            var label = e.Members.FirstOrDefault(m => m.Value == value)?.Label;
            return label is { Length: > 0 } ? (label, value.ToString(CultureInfo.InvariantCulture)) : (null, null);
        }

        if (field.InlineFlags is not { } f || value == 0)
        {
            return (null, null);
        }

        var labels = new List<string>();
        for (var bit = 0; bit < 64; bit++)
        {
            if ((value & (1L << bit)) == 0)
            {
                continue;
            }

            var label = f.Bits.FirstOrDefault(member => member.Bit == bit)?.Label;
            if (string.IsNullOrEmpty(label))
            {
                return (null, null);
            }

            labels.Add(label);
        }

        return (string.Join(", ", labels), "0x" + value.ToString("X", CultureInfo.InvariantCulture));
    }

    /// <summary>Formats an integer with its enum label / flag breakdown when the field declares one.</summary>
    private static (string? Value, object? Raw, uint? FormId) Integer(FieldDef field, long value)
    {
        if (field.InlineEnum is { } e)
        {
            var label = e.Members.FirstOrDefault(m => m.Value == value)?.Label;
            return (label is { Length: > 0 } ? $"{label} ({value})" : value.ToString(CultureInfo.InvariantCulture),
                value, null);
        }

        if (field.InlineFlags is { } f)
        {
            var set = f.Bits.Where(b => (value & (1L << b.Bit)) != 0).Select(b => b.Label).ToList();
            var labels = set.Count > 0 ? string.Join(", ", set) : "(none)";
            return ($"0x{value:X} [{labels}]", value, null);
        }

        return (value.ToString(CultureInfo.InvariantCulture), value, null);
    }

    private static DecodedNode RawNode(string label, string? sig, byte[] data)
    {
        return new DecodedNode
        {
            Label = label,
            Value = $"<{data.Length} bytes>",
            RawValue = data,
            Signature = sig,
            IsRaw = true
        };
    }

    private static string DecodeString(byte[] data, int offset, int count)
    {
        if (count <= 0 || offset >= data.Length)
        {
            return string.Empty;
        }

        count = Math.Min(count, data.Length - offset);
        var len = count;
        while (len > 0 && data[offset + len - 1] == 0)
        {
            len--; // trim trailing NUL padding
        }

        return Encoding.ASCII.GetString(data, offset, len);
    }

    /// <summary>
    ///     <see cref="DecodeString" /> for Morrowind text (<see cref="DecodeContext.Tes3Text" />): the same bounds and
    ///     trailing-NUL trim, decoded as Windows-1252 by the app's game-text decode. With
    ///     <paramref name="cutAtFirstNul" /> (a fixed-width field) the text ends at its first NUL instead.
    /// </summary>
    private static string DecodeGameString(byte[] data, int offset, int count, bool cutAtFirstNul)
    {
        if (count <= 0 || offset >= data.Length)
        {
            return string.Empty;
        }

        count = Math.Min(count, data.Length - offset);
        var len = count;
        if (cutAtFirstNul && Array.IndexOf(data, (byte)0, offset, count) is var nul and >= 0)
        {
            len = nul - offset;
        }

        while (len > 0 && data[offset + len - 1] == 0)
        {
            len--; // trim trailing NUL padding
        }

        return EsmStringUtils.DecodeGameText(data.AsSpan(offset, len));
    }

    // ---- Starfield (SF-SCHEMA R-D1 to R-D8; reached only when the context's game is Starfield) ----

    /// <summary>
    ///     R-D5 at record level: the members are an ordered list walked with a cursor. A subrecord goes to the first
    ///     member at or after the cursor that accepts it; a repeating member (a greedy array) keeps the cursor, anything
    ///     else moves it past. A subrecord no member at or after the cursor accepts falls back to the first member
    ///     anywhere that accepts it (HEAD's map, SA-3) and is counted OutOfOrder; one no member accepts is a raw node
    ///     counted Unmatched.
    /// </summary>
    private static void DecodeStarfieldRecord(
        RecordDef schema, IReadOnlyList<RawSubrecord> subrecords, DecodeContext ctx, List<DecodedNode> output)
    {
        var members = schema.Members;
        var cursor = 0;
        var i = 0;
        while (i < subrecords.Count)
        {
            var sub = subrecords[i];
            ctx.SubrecordOrdinal = i;
            ctx.SubrecordSignature = sub.Signature;
            var index = FindAccepting(members, cursor, members.Count, sub.Signature, ctx);
            var outOfOrder = false;
            if (index < 0)
            {
                index = FindAccepting(members, 0, members.Count, sub.Signature, ctx);
                if (index < 0)
                {
                    ctx.Report(sub.Signature, SchemaDecodeIssue.Unmatched, sub.Data.Length);
                    output.Add(RawNode(sub.Signature, sub.Signature, sub.Data));
                    i++;
                    continue;
                }

                outOfOrder = true;
                ctx.Report(sub.Signature, SchemaDecodeIssue.OutOfOrder, sub.Data.Length);
            }

            var before = i;
            var node = DecodeStarfieldMemberAt(members[index], subrecords, ref i, ctx);
            if (i == before)
            {
                // Defensive: an accepting member that consumed nothing. Keep the bytes visible and move on.
                ctx.Report(sub.Signature, SchemaDecodeIssue.Unmatched, sub.Data.Length);
                output.Add(RawNode(sub.Signature, sub.Signature, sub.Data));
                i++;
                continue;
            }

            output.Add(node);
            if (!outOfOrder)
            {
                cursor = IsRepeating(members[index]) ? index : index + 1;
            }
        }
    }

    /// <summary>
    ///     A greedy <c>wbRArray</c> (no signature of its own) repeats; a signed array is ONE subrecord (R-D1) and, like
    ///     every other member, does not.
    /// </summary>
    private static bool IsRepeating(MemberDef member)
    {
        return member is ArrayDef array && string.IsNullOrEmpty(array.Signature);
    }

    private static int FindAccepting(IReadOnlyList<MemberDef> members, int from, int to, string signature,
        DecodeContext ctx)
    {
        for (var k = Math.Max(from, 0); k < Math.Min(to, members.Count); k++)
        {
            if (Accepts(members[k], signature, ctx))
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Whether a member can begin with a subrecord of this signature: HEAD's entry signatures (a signed member its
    ///     own; an array its element's; a struct its signed children's; a union its variants'), and for Starfield a
    ///     struct also through its unsigned array and struct children (except for a leading marker union, variants of
    ///     unsigned unions are only reached inside the struct, so a component block cannot claim a record's own DATA).
    /// </summary>
    private static bool Accepts(MemberDef member, string signature, DecodeContext ctx)
    {
        if (!IsMemberActive(member, ctx))
        {
            return false;
        }

        if (member.Signature is { Length: > 0 } own)
        {
            return string.Equals(own, signature, StringComparison.Ordinal) &&
                   !(member is ArrayDef outer && !IsMemberActive(outer.Element, ctx));
        }

        switch (member)
        {
            case ArrayDef array:
                return Accepts(array.Element, signature, ctx);
            case StructDef structDef:
                // SF1 SECH Echo starts with an ECHO/ECHD marker union (SF1.pas:17345-17352).
                // Only its leading markers may open the group; later fields belong inside an opened group.
                if (structDef.Members.Count > 0 &&
                    structDef.Members[0] is UnionDef { Signature: null or "", Variants.Count: > 0 } markers &&
                    markers.Variants.All(variant => variant is EmptyDef { Signature.Length: > 0 }))
                {
                    return Accepts(markers, signature, ctx);
                }

                foreach (var child in structDef.Members)
                {
                    if (!IsMemberActive(child, ctx))
                    {
                        continue;
                    }

                    if (child.Signature is { Length: > 0 } childSignature)
                    {
                        if (string.Equals(childSignature, signature, StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                    else if (child is ArrayDef or StructDef && Accepts(child, signature, ctx))
                    {
                        return true;
                    }
                }

                return false;
            case UnionDef union:
                return union.Variants.Any(variant => Accepts(variant, signature, ctx));
            default:
                return false;
        }
    }

    /// <summary>Decodes the member that accepted <c>subrecords[i]</c>, advancing <paramref name="i" />.</summary>
    private static DecodedNode DecodeStarfieldMemberAt(
        MemberDef member, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        switch (member)
        {
            case ArrayDef array when string.IsNullOrEmpty(array.Signature):
                return DecodeStarfieldRepeatingArray(array, subrecords, ref i, ctx);
            case StructDef group when string.IsNullOrEmpty(group.Signature):
                return new DecodedNode
                {
                    Label = group.Name ?? "Group", Children = DecodeStarfieldGroup(group, subrecords, ref i, ctx)
                };
            case UnionDef union when string.IsNullOrEmpty(union.Signature):
            {
                // R-D4: an unsigned union (wbRUnion) takes its FIRST variant that accepts the next subrecord
                // (wbInterface.pas:12707-12722, :12256-12264; C9). An unsigned union with a named decider BMT
                // does not implement is resolved the same way (stated approximation).
                var signature = subrecords[i].Signature;
                var variant = union.Variants.FirstOrDefault(v => Accepts(v, signature, ctx));
                if (variant is not null)
                {
                    return DecodeStarfieldMemberAt(variant, subrecords, ref i, ctx);
                }

                var sub = subrecords[i];
                ctx.Report(sub.Signature, SchemaDecodeIssue.Unmatched, sub.Data.Length);
                i++;
                return RawNode(sub.Signature, sub.Signature, sub.Data);
            }
            default:
            {
                var sub = subrecords[i];
                ctx.SubrecordOrdinal = i;
                ctx.SubrecordSignature = sub.Signature;
                var node = DecodeStarfieldSignedMember(member, sub.Signature, sub.Data, ctx);
                i++;
                return node;
            }
        }
    }

    /// <summary>A greedy array: consecutive subrecords its element accepts, one element each (or one group each).</summary>
    private static DecodedNode DecodeStarfieldRepeatingArray(
        ArrayDef array, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        var element = array.Element;
        var children = new List<DecodedNode>();
        var index = 0;
        while (i < subrecords.Count && Accepts(element, subrecords[i].Signature, ctx))
        {
            var before = i;
            DecodedNode node;
            if (element is StructDef group && string.IsNullOrEmpty(group.Signature))
            {
                node = new DecodedNode
                {
                    Label = $"{group.Name ?? "Item"} [{index}]",
                    Children = DecodeStarfieldGroup(group, subrecords, ref i, ctx)
                };
            }
            else
            {
                var decoded = DecodeStarfieldMemberAt(element, subrecords, ref i, ctx);
                node = decoded with { Label = $"{ElementLabel(element, decoded.Label)} [{index}]" };
            }

            if (i == before)
            {
                break;
            }

            children.Add(node);
            index++;
        }

        return new DecodedNode
        {
            Label = array.Name ?? "Array",
            Value = $"{children.Count} item(s)",
            Children = children
        };
    }

    /// <summary>
    ///     R-D5 inside a group: the same cursor walk, ending at the first subrecord no member at or after the cursor
    ///     accepts (counted GroupEnded when one of the group's own members after its first would have taken it before
    ///     the cursor). A group whose first member is BFCB is a component block (R-D4): its string names the component
    ///     the DATA and DAT2 deciders read until the block ends.
    /// </summary>
    private static List<DecodedNode> DecodeStarfieldGroup(
        StructDef group, IReadOnlyList<RawSubrecord> subrecords, ref int i, DecodeContext ctx)
    {
        var children = new List<DecodedNode>();
        var members = group.Members;
        var setsComponent = members.Count > 0 && members[0] is FieldDef { Signature: "BFCB" };
        var previousComponent = ctx.ComponentName;
        var gameplayOptionData = GameplayOptionDataUnion(group, ctx);
        byte? gameplayOptionType = null;
        try
        {
            var cursor = 0;
            // A completed group must not inspect a sibling subrecord with a reused signature.
            while (i < subrecords.Count && cursor < members.Count)
            {
                var signature = subrecords[i].Signature;
                var index = FindAccepting(members, cursor, members.Count, signature, ctx);
                if (index < 0)
                {
                    if (FindAccepting(members, 1, cursor, signature, ctx) >= 0)
                    {
                        ctx.Report($"{group.Name ?? "Group"}\\{signature}", SchemaDecodeIssue.GroupEnded, 0);
                    }

                    break;
                }

                var member = members[index];
                if (ReferenceEquals(member, gameplayOptionData))
                {
                    // The anonymous xEdit callback reads this group's TNAM, not the value's payload length.
                    // Without a valid selector, leave the data to the record-level unmatched diagnostic.
                    if (gameplayOptionType is not (0 or 1))
                    {
                        break;
                    }

                    member = gameplayOptionData!.Variants[gameplayOptionType.Value];
                    if (!IsMemberActive(member, ctx))
                    {
                        break;
                    }
                }

                var before = i;
                var node = DecodeStarfieldMemberAt(member, subrecords, ref i, ctx);
                if (i == before)
                {
                    break;
                }

                children.Add(node);
                if (gameplayOptionData is not null && index == 0 && subrecords[before].Data.Length == 1)
                {
                    gameplayOptionType = subrecords[before].Data[0];
                }

                if (setsComponent && index == 0)
                {
                    ctx.ComponentName = node.Value;
                }

                cursor = IsRepeating(members[index]) ? index : index + 1;
            }
        }
        finally
        {
            if (setsComponent)
            {
                ctx.ComponentName = previousComponent;
            }
        }

        ApplyConditionStringAuthority(children);
        return children;
    }

    /// <summary>
    ///     The exact GPOF layout selected by its TNAM byte (SF1.pas:19489-19532). The opaque anonymous callback's
    ///     generated name is not executable authority; qualify the record, group and both retained layouts instead.
    /// </summary>
    private static UnionDef? GameplayOptionDataUnion(StructDef group, DecodeContext ctx)
    {
        if (ctx.RecordSignature != "GPOF" || group.Name != "Type Data" || group.Members.Count != 2 ||
            group.Members[0] is not FieldDef { Signature: "TNAM", Type: PrimType.U8 } ||
            group.Members[1] is not UnionDef
                { Signature: null or "", Name: "Type Dependent Data", Variants.Count: 2 } union ||
            union.Variants[0] is not StructDef { Signature: null or "", Members.Count: 3 } boolean ||
            union.Variants[1] is not StructDef { Signature: null or "", Members.Count: 3 } floating)
        {
            return null;
        }

        return boolean.Members[0] is FieldDef { Signature: "VNAM", Type: PrimType.U8 } &&
               boolean.Members[1] is FieldDef { Signature: "WNAM", Type: PrimType.U8 } &&
               boolean.Members[2] is UnusedDef { Signature: "GPOD", Size: 0 } &&
               floating.Members[0] is FieldDef { Signature: "VNAM", Type: PrimType.Float } &&
               floating.Members[1] is FieldDef { Signature: "WNAM", Type: PrimType.Float } &&
               floating.Members[2] is StructDef { Signature: "GPOD", Members.Count: 3 } range &&
               range.Members.All(member => member is FieldDef { Signature: null or "", Type: PrimType.Float })
            ? union
            : null;
    }

    /// <summary>A member that owns one whole subrecord (Starfield).</summary>
    private static DecodedNode DecodeStarfieldSignedMember(MemberDef member, string sig, byte[] data, DecodeContext ctx)
    {
        var label = member.Name is { Length: > 0 } name ? name : sig;
        var previousPath = ctx.Path;
        var previousOpaqueTail = ctx.OpaqueTail;
        var previousCountValues = ctx.CountValues;
        ctx.Path = ctx.ComponentName is { Length: > 0 } component ? $"{component}\\{sig}" : sig;
        ctx.OpaqueTail = false;
        ctx.CountValues = null;
        try
        {
            if (sig == "VMAD" && VmadLayout.For(BethesdaGame.Starfield) is { } vmadLayout)
            {
                return DecodeStarfieldVmad(label, data, vmadLayout, ctx);
            }

            switch (member)
            {
                case FieldDef field:
                    {
                        var (value, raw, formId) = DecodeStarfieldScalar(field, data, 0, data.Length, ctx, out var size);
                        if (size < 0)
                        {
                            ctx.Report(null, SchemaDecodeIssue.Truncated, data.Length);
                        }
                        else if (size < data.Length && field.Type != PrimType.ByteArray)
                        {
                            ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length - size);
                        }

                        if (field.Type == PrimType.ByteArray && field.FixedSize is not > 0)
                        {
                            ctx.Report(null, SchemaDecodeIssue.Opaque, data.Length);
                        }

                        if (sig == "EDID" && value is not null)
                        {
                            ctx.EditorId = value;
                        }

                        return new DecodedNode
                        {
                            Label = label,
                            Value = value,
                            RawValue = raw,
                            FormId = formId,
                            Signature = sig,
                            StringTable = StringTableOf(field, raw, ctx),
                            CodeMeaning = CodedParts(field, raw).Meaning,
                            CodeText = CodedParts(field, raw).Code
                        };
                    }
                case FormIdDef:
                {
                    ctx.Field = label;
                    if (data.Length < 4)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Truncated, data.Length);
                    }
                    else if (data.Length > 4)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length - 4);
                    }

                    var (value, raw, formId) = DecodeFormId(data, 0, data.Length, ctx);
                    return new DecodedNode
                        { Label = label, Value = value, RawValue = raw, FormId = formId, Signature = sig };
                }
                case StructDef structDef:
                {
                    var children = new List<DecodedNode>();
                    var reached = DecodeStarfieldStructInto(structDef, data, 0, data.Length, ctx, children);
                    if (sig == "OPDS" && structDef.Name == "Object Palette Defaults" &&
                        children is [{ Label: "Flags", RawValue: long flags } first, ..])
                    {
                        children[0] = StarfieldPlacementFlags.Describe(first, (byte)flags);
                    }

                    if (reached < data.Length)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length - reached);
                    }

                    return new DecodedNode { Label = label, Children = children, Signature = sig };
                }
                case ArrayDef array:
                {
                    // R-D1: a signed array is ONE subrecord holding all its elements (R-D2 counts).
                    var children = new List<DecodedNode>();
                    var reached = DecodeStarfieldInlineArray(array, data, 0, data.Length, ctx, [], children);
                    if (reached < data.Length)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length - reached);
                    }

                    return new DecodedNode
                    {
                        Label = label, Value = $"{children.Count} item(s)", Children = children, Signature = sig
                    };
                }
                case UnionDef union when TrySelectSignedFormVersionVariant(union, data.Length, ctx, out var selected):
                {
                    var decoded = DecodeStarfieldSignedMember(selected, sig, data, ctx);
                    return decoded with { Label = label, Signature = sig };
                }
                case UnionDef union when TrySelectStarfieldVariant(union, ctx, out var variant):
                {
                    var decoded = DecodeStarfieldSignedMember(variant, sig, data, ctx);
                    return decoded with { Label = label, Signature = sig };
                }
                case EmptyDef:
                    if (data.Length > 0)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length);
                    }

                    return new DecodedNode { Label = label, Value = "(present)", Signature = sig };
                case UnusedDef unused:
                {
                    var consumed = StarfieldUnusedSize(unused, data, 0, data.Length, ctx);
                    if (consumed < 0)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Truncated, data.Length);
                    }
                    else if (consumed < data.Length)
                    {
                        ctx.Report(null, SchemaDecodeIssue.Leftover, data.Length - consumed);
                    }

                    return RawNode(label, sig, data);
                }
                default:
                    ctx.Report(null, SchemaDecodeIssue.Opaque, data.Length);
                    return RawNode(label, sig, data);
            }
        }
        finally
        {
            ctx.Path = previousPath;
            ctx.OpaqueTail = previousOpaqueTail;
            ctx.CountValues = previousCountValues;
        }
    }

    /// <summary>
    ///     A Starfield VMAD (SF-VMAD-WALK): read by <see cref="VmadReader" /> under Starfield's own layout (Fallout 4's
    ///     shape plus TMLM's fragments), which reads every VMAD of the 14 masters to its last byte, never by xEdit's
    ///     generated struct, which misreads some of them (SF-SCHEMA O-1). The node counts the scripts and fragments;
    ///     the record's Papyrus sections show them. A VMAD the reader stops in is Leftover by its unread bytes and
    ///     shown raw.
    /// </summary>
    private static DecodedNode DecodeStarfieldVmad(string label, byte[] data, VmadLayout layout, DecodeContext ctx)
    {
        var vmad = VmadReader.Read(data, ctx.RecordSignature, layout, ctx.BigEndian);
        if (vmad.Status != VmadReadStatus.Complete)
        {
            ctx.Report(null, SchemaDecodeIssue.Leftover, vmad.Unread.Length);
            return RawNode(label, "VMAD", data);
        }

        var value = vmad.Fragments is { } fragments
            ? string.Create(CultureInfo.InvariantCulture,
                $"{vmad.Scripts.Count} script(s), {fragments.Items.Count} fragment(s)")
            : string.Create(CultureInfo.InvariantCulture, $"{vmad.Scripts.Count} script(s)");
        var children = vmad.Scripts.Select(script => new DecodedNode { Label = "Script", Value = script.Name })
            .ToList();
        return new DecodedNode { Label = label, Value = value, Children = children, Signature = "VMAD" };
    }

    /// <summary>
    ///     The arm a Starfield-specific decider selects: R-D6 GMST DATA by the EDID's first character, R-D4 component
    ///     DATA and DAT2 by the block's BFCB name (wbDefinitionsCommon.pas:4272-4295; SF1.pas:1738-1810). False for any
    ///     other decider, or an arm the union does not have.
    /// </summary>
    private static bool TrySelectStarfieldVariant(UnionDef union, DecodeContext ctx, out MemberDef variant)
    {
        variant = null!;
        int index;
        switch (union.DeciderName)
        {
            case "wbGMSTUnionDecider":
                // Pascal "case lEditorID[1] of": case-sensitive; no EDID, an empty one or another character is arm 1.
                index = ctx.EditorId is { Length: > 0 } editorId
                    ? editorId[0] switch
                    {
                        's' => 0,
                        'i' => 1,
                        'f' => 2,
                        'b' => 3,
                        'u' => 4,
                        _ => 1
                    }
                    : 1;
                break;
            case "wbBFCDATADecider":
                // The name compare is ordinal and exact (Pascal string '=').
                index = ctx.ComponentName switch
                {
                    "BGSStarDataComponent_Component" => 1,
                    "BGSOrbitedDataComponent_Component" => 2,
                    "BGSOrbitalDataComponent_Component" => 3,
                    "UniqueOverlayList_Component" => 4,
                    "UniquePatternPlacementInfo_Component" => 5,
                    "BGSOverlayDesignatedPlacementInfo_Component" => 6,
                    _ => 0
                };
                break;
            case "wbBFCDAT2Decider":
                index = ctx.ComponentName switch
                {
                    "BlockHeightAdjustment_Component" => 1,
                    "SurfaceTreePatternSwapInfo_Component" => 2,
                    "BGSBlockEditorMetaData_Component" => 3,
                    _ => 0
                };
                break;
            default:
                return false;
        }

        if (index >= union.Variants.Count)
        {
            return false;
        }

        variant = union.Variants[index];
        return true;
    }

    /// <summary>
    ///     A scalar read the Starfield way: an unsized zstring stops after its first NUL (xEdit's wbString), and a byte
    ///     array takes its fixed width, the rest of its data for width 0 or none, a -1/-2/-4 length prefix, or nothing
    ///     for -255 (wbUnused(-255)). A width that does not fit gives size -1. Everything else is HEAD's
    ///     <see cref="DecodeScalar" /> (LenString included).
    /// </summary>
    private static (string? Value, object? Raw, uint? FormId) DecodeStarfieldScalar(
        FieldDef field, byte[] data, int offset, int limit, DecodeContext ctx, out int size)
    {
        var available = limit - offset;
        switch (field.Type)
        {
            case PrimType.ZString or PrimType.StringKC when field.FixedSize is not > 0:
            {
                ctx.Field = field.Name ?? "Field";
                var nul = available > 0 ? Array.IndexOf(data, (byte)0, offset, available) : -1;
                size = nul >= 0 ? nul - offset + 1 : Math.Max(available, 0);
                var text = DecodeString(data, offset, size);
                return (text, text, null);
            }
            case PrimType.ZString or PrimType.StringKC when field.FixedSize > available:
                ctx.Field = field.Name ?? "Field";
                size = -1;
                return NoValue;
            case PrimType.ByteArray:
            {
                ctx.Field = field.Name ?? "Field";
                var start = offset;
                int length;
                switch (field.FixedSize)
                {
                    case null or 0:
                        length = Math.Max(available, 0);
                        break;
                    case int fixedSize when fixedSize > 0:
                        if (fixedSize > available)
                        {
                            size = -1;
                            return NoValue;
                        }

                        length = fixedSize;
                        break;
                    case int code when code is -1 or -2 or -4:
                    {
                        var width = PrefixWidth(code);
                        if (available < width)
                        {
                            size = -1;
                            return NoValue;
                        }

                        long prefixed = width switch
                        {
                            1 => data[offset],
                            2 => ctx.ReadU16(data, offset),
                            _ => ctx.ReadU32(data, offset)
                        };
                        if (prefixed > available - width)
                        {
                            size = -1;
                            return NoValue;
                        }

                        start = offset + width;
                        length = (int)prefixed;
                        break;
                    }
                    case -255:
                        length = 0;
                        break;
                    default:
                        length = Math.Max(available, 0);
                        break;
                }

                size = start - offset + length;
                var bytes = data[start..(start + length)];
                return ($"<{length} bytes>", bytes, null);
            }
            default:
                return DecodeScalar(field, data, offset, limit, ctx, null, out size);
        }
    }

    /// <summary>The width in bytes of a -1/-2/-4 length prefix code: -1 is 4 bytes, -2 is 2, -4 is 1.</summary>
    private static int PrefixWidth(int code)
    {
        return code switch
        {
            -1 => 4,
            -2 => 2,
            _ => 1
        };
    }

    /// <summary>
    ///     The bytes a <c>wbUnused</c> takes: its size, the rest of the data for 0, nothing for -255, a -1/-2/-4 length
    ///     prefix; -1 when its size does not fit.
    /// </summary>
    private static int StarfieldUnusedSize(UnusedDef unused, byte[] data, int offset, int limit, DecodeContext ctx)
    {
        var available = limit - offset;
        switch (unused.Size)
        {
            case > 0:
                return unused.Size <= available ? unused.Size : -1;
            case 0:
                return Math.Max(available, 0);
            case -1 or -2 or -4:
            {
                var width = PrefixWidth(unused.Size);
                if (available < width)
                {
                    return -1;
                }

                long length = width switch
                {
                    1 => data[offset],
                    2 => ctx.ReadU16(data, offset),
                    _ => ctx.ReadU32(data, offset)
                };
                return length <= available - width ? width + (int)length : -1;
            }
            case -255:
                return 0;
            default:
                return Math.Max(available, 0);
        }
    }

    /// <summary>
    ///     Whether a member may take zero bytes at the end of its data (so a struct that ends before it is not
    ///     truncated): an inactive member, a count-0 array, a byte array or unused block without a positive width, an
    ///     unsized zstring, a marker, a struct whose members all may, a union with an arm that may.
    /// </summary>
    private static bool CanBeEmpty(MemberDef member, DecodeContext ctx)
    {
        if (!IsMemberActive(member, ctx))
        {
            return true;
        }

        return member switch
        {
            ArrayDef array => array.Count == 0,
            UnusedDef unused => unused.Size <= 0 && unused.Size is not (-1 or -2 or -4),
            EmptyDef => true,
            FieldDef { Type: PrimType.ByteArray } bytes => bytes.FixedSize is null or 0 or -255,
            FieldDef { Type: PrimType.ZString or PrimType.StringKC } text => text.FixedSize is not > 0,
            StructDef structDef => structDef.Members.Select((m, k) => (m, k)).All(entry =>
                (structDef.OptionalFromElement is { } optional && entry.k >= optional) || CanBeEmpty(entry.m, ctx)),
            UnionDef union => union.Variants.Any(variant => CanBeEmpty(variant, ctx)),
            _ => false
        };
    }

    /// <summary>
    ///     R-D2, R-D3 and R-D8 inside a payload: the struct's members in order, each from the bytes after the previous
    ///     one. A struct whose data ends before a member it requires (below <see cref="StructDef.OptionalFromElement" />,
    ///     or any when it has none) that cannot be empty is reported Truncated; a member BMT cannot model ends the walk
    ///     with the rest of the data as one raw node (Opaque). Returns the offset reached.
    /// </summary>
    private static int DecodeStarfieldStructInto(
        StructDef structDef, byte[] data, int offset, int limit, DecodeContext ctx, List<DecodedNode> output)
    {
        var members = structDef.Members;
        for (var k = 0; k < members.Count; k++)
        {
            var member = members[k];
            if (!IsMemberActive(member, ctx))
            {
                continue;
            }

            if (offset >= limit)
            {
                // After an opaque raw tail took the rest of the subrecord, nothing is missing: the walk gave up there.
                for (var rest = k; rest < members.Count && !ctx.OpaqueTail; rest++)
                {
                    var required = structDef.OptionalFromElement is not { } optional || rest < optional;
                    if (required && !CanBeEmpty(members[rest], ctx))
                    {
                        ctx.Report(members[rest].Name ?? members[rest].GetType().Name, SchemaDecodeIssue.Truncated, 0);
                        break;
                    }
                }

                break;
            }

            var leaf = member.Name ?? member.GetType().Name;
            switch (member)
            {
                case FieldDef field:
                    {
                        var (value, raw, formId) = DecodeStarfieldScalar(field, data, offset, limit, ctx, out var size);
                        if (size < 0)
                        {
                            ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                            output.Add(RawNode(field.Name ?? "Data", null, data[offset..limit]));
                            return limit;
                        }

                        if (field.Type == PrimType.ByteArray && field.FixedSize is not > 0)
                        {
                            ctx.Report(leaf, SchemaDecodeIssue.Opaque, size);
                        }

                        if (raw is long integer && field.Name is { Length: > 0 } countName)
                        {
                            (ctx.CountValues ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase))[countName] =
                                integer;
                        }

                        output.Add(new DecodedNode
                        {
                            Label = field.Name ?? "Field",
                            Value = value,
                            RawValue = raw,
                            FormId = formId,
                            StringTable = StringTableOf(field, raw, ctx),
                            CodeMeaning = CodedParts(field, raw).Meaning,
                            CodeText = CodedParts(field, raw).Code
                        });
                        offset += size;
                        break;
                    }
                case FormIdDef formIdDef:
                {
                    if (limit - offset < 4)
                    {
                        ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                        output.Add(RawNode(formIdDef.Name ?? "FormID", null, data[offset..limit]));
                        return limit;
                    }

                    ctx.Field = formIdDef.Name ?? "FormID";
                    var (value, raw, formId) = DecodeFormId(data, offset, limit, ctx);
                    output.Add(new DecodedNode
                        { Label = formIdDef.Name ?? "FormID", Value = value, RawValue = raw, FormId = formId });
                    offset += 4;
                    break;
                }
                case UnusedDef unused:
                {
                    var consumed = StarfieldUnusedSize(unused, data, offset, limit, ctx);
                    if (consumed < 0)
                    {
                        ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                        return limit;
                    }

                    offset += consumed;
                    break;
                }
                case StructDef nested:
                {
                    var children = new List<DecodedNode>();
                    var previousPath = ctx.Path;
                    ctx.Path = ctx.Path.Length == 0 ? leaf : $"{ctx.Path}\\{leaf}";
                    try
                    {
                        offset = DecodeStarfieldStructInto(nested, data, offset, limit, ctx, children);
                    }
                    finally
                    {
                        ctx.Path = previousPath;
                    }

                    output.Add(new DecodedNode { Label = nested.Name ?? "Struct", Children = children });
                    break;
                }
                case ArrayDef inlineArray:
                {
                    var children = new List<DecodedNode>();
                    var previousPath = ctx.Path;
                    ctx.Path = ctx.Path.Length == 0 ? leaf : $"{ctx.Path}\\{leaf}";
                    try
                    {
                        offset = DecodeStarfieldInlineArray(inlineArray, data, offset, limit, ctx, output, children);
                    }
                    finally
                    {
                        ctx.Path = previousPath;
                    }

                    output.Add(new DecodedNode
                    {
                        Label = inlineArray.Name ?? "Array", Value = $"{children.Count} item(s)", Children = children
                    });
                    break;
                }
                case UnionDef union when union.Variants.Count > 0 &&
                                         !union.Variants.Any(variant => IsMemberActive(variant, ctx)):
                    // Every arm is version-gated out: the union occupies zero bytes in this layout.
                    break;
                case UnionDef union when TryDecodeConditionUnion(union, data, offset, limit, ctx, null, output,
                    out var conditionNode):
                    output.Add(conditionNode);
                    offset += 4;
                    break;
                case UnionDef union when TrySelectStarfieldVariant(union, ctx, out var variant):
                {
                    var children = new List<DecodedNode>();
                    offset = DecodeStarfieldStructInto(new StructDef([variant]) { Name = union.Name }, data, offset,
                        limit, ctx, children);
                    output.Add(children.Count == 1
                        ? children[0] with { Label = union.Name ?? children[0].Label }
                        : new DecodedNode { Label = union.Name ?? "Value", Children = children });
                    break;
                }
                case UnionDef union when TryUniformVariantSize(union, ctx, out var usize) && offset + usize <= limit:
                    // A union whose decider BMT does not implement but whose arms share one width: the first arm
                    // keeps the struct aligned (HEAD's representative read).
                    ctx.Report(leaf, SchemaDecodeIssue.Opaque, usize);
                    output.Add(DecodeInlineUnion(union, data, offset, limit, ctx, null));
                    offset += usize;
                    break;
                default:
                    ctx.Report(leaf, SchemaDecodeIssue.Opaque, limit - offset);
                    ctx.OpaqueTail = true;
                    output.Add(RawNode(member.Name ?? member.GetType().Name, null, data[offset..limit]));
                    return limit;
            }
        }

        return offset;
    }

    /// <summary>
    ///     R-D2: an inline array's elements from <paramref name="offset" />. A <see cref="ArrayDef.CountRef" /> naming a
    ///     sibling decoded earlier in the same struct gives the count; else Count &gt; 0 that many, 0 to the limit,
    ///     -1/-2/-4 a little-endian u32/u16/u8 count prefix; any other negative count (varint, terminator) is one opaque
    ///     node. Elements cut by the end of data are reported Truncated. Returns the offset reached.
    /// </summary>
    private static int DecodeStarfieldInlineArray(ArrayDef array, byte[] data, int offset, int limit,
        DecodeContext ctx, List<DecodedNode> siblings, List<DecodedNode> children)
    {
        long? count = null;
        var position = offset;
        if (array.CountRef is { Length: > 0 } countRef && !countRef.Contains('\\') &&
            (FindSiblingRawValue(siblings, countRef) ??
             (ctx.CountValues is { } decoded && decoded.TryGetValue(countRef, out var enclosing)
                 ? (long?)enclosing
                 : null))
            is { } fromSibling && fromSibling >= 0)
        {
            count = fromSibling;
        }
        else if (array.Count > 0)
        {
            count = array.Count;
        }
        else if (array.Count is -1 or -2 or -4)
        {
            var width = PrefixWidth(array.Count);
            if (limit - position < width)
            {
                ctx.Report("count", SchemaDecodeIssue.Truncated, limit - position);
                return limit;
            }

            count = width switch
            {
                1 => data[position],
                2 => ctx.ReadU16(data, position),
                _ => ctx.ReadU32(data, position)
            };
            position += width;
        }
        else if (array.Count < 0)
        {
            ctx.Report(null, SchemaDecodeIssue.Opaque, limit - position);
            ctx.OpaqueTail = true;
            children.Add(RawNode(array.Name ?? "Array", null, data[position..limit]));
            return limit;
        }

        var element = array.Element;
        if (!IsMemberActive(element, ctx))
        {
            return position;
        }

        var index = 0;
        while (count is not { } known || index < known)
        {
            if (position >= limit)
            {
                if (count is not null && !ctx.OpaqueTail && !CanBeEmpty(element, ctx))
                {
                    ctx.Report(element.Name ?? "element", SchemaDecodeIssue.Truncated, 0);
                }

                break;
            }

            var before = position;
            position = DecodeStarfieldInlineElement(element, data, position, limit, ctx, index, children);
            index++;
            if (position <= before)
            {
                break; // a zero-width element: stop rather than loop
            }
        }

        return position;
    }

    private static int DecodeStarfieldInlineElement(MemberDef element, byte[] data, int offset, int limit,
        DecodeContext ctx, int index, List<DecodedNode> output)
    {
        var leaf = element.Name ?? element.GetType().Name;
        switch (element)
        {
            case FieldDef field:
                {
                    var (value, raw, formId) = DecodeStarfieldScalar(field, data, offset, limit, ctx, out var size);
                    if (size < 0)
                    {
                        ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                        output.Add(RawNode($"{field.Name ?? "Item"} [{index}]", null, data[offset..limit]));
                        return limit;
                    }

                    if (field.Type == PrimType.ByteArray && field.FixedSize is not > 0)
                    {
                        ctx.Report(leaf, SchemaDecodeIssue.Opaque, size);
                    }

                    output.Add(new DecodedNode
                    {
                        Label = $"{field.Name ?? "Item"} [{index}]",
                        Value = value,
                        RawValue = raw,
                        FormId = formId,
                        StringTable = StringTableOf(field, raw, ctx),
                        CodeMeaning = CodedParts(field, raw).Meaning,
                        CodeText = CodedParts(field, raw).Code
                    });
                    return offset + size;
                }
            case FormIdDef formIdDef:
            {
                if (limit - offset < 4)
                {
                    ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                    output.Add(RawNode($"{formIdDef.Name ?? "Item"} [{index}]", null, data[offset..limit]));
                    return limit;
                }

                ctx.Field = $"{formIdDef.Name ?? "Item"} [{index}]";
                var (value, raw, formId) = DecodeFormId(data, offset, limit, ctx);
                output.Add(new DecodedNode
                    { Label = $"Item [{index}]", Value = value, RawValue = raw, FormId = formId });
                return offset + 4;
            }
            case StructDef structDef:
            {
                var children = new List<DecodedNode>();
                var reached = DecodeStarfieldStructInto(structDef, data, offset, limit, ctx, children);
                output.Add(new DecodedNode { Label = $"{structDef.Name ?? "Item"} [{index}]", Children = children });
                return reached;
            }
            case ArrayDef nested:
            {
                var children = new List<DecodedNode>();
                var reached = DecodeStarfieldInlineArray(nested, data, offset, limit, ctx, [], children);
                output.Add(new DecodedNode
                {
                    Label = $"{nested.Name ?? "Array"} [{index}]", Value = $"{children.Count} item(s)",
                    Children = children
                });
                return reached;
            }
            case UnusedDef unused:
            {
                var consumed = StarfieldUnusedSize(unused, data, offset, limit, ctx);
                if (consumed < 0)
                {
                    ctx.Report(leaf, SchemaDecodeIssue.Truncated, limit - offset);
                    return limit;
                }

                return offset + consumed;
            }
            case UnionDef union when TryUniformVariantSize(union, ctx, out var usize) && offset + usize <= limit:
            {
                ctx.Report(leaf, SchemaDecodeIssue.Opaque, usize);
                var node = DecodeInlineUnion(union, data, offset, limit, ctx, null);
                output.Add(node with { Label = $"{node.Label} [{index}]" });
                return offset + usize;
            }
            default:
                ctx.Report(leaf, SchemaDecodeIssue.Opaque, limit - offset);
                ctx.OpaqueTail = true;
                output.Add(RawNode($"{leaf} [{index}]", null, data[offset..limit]));
                return limit;
        }
    }

    /// <summary>Endian-aware primitive reads, captured once so the scalar switch stays terse.</summary>
    private static bool IsMemberActive(MemberDef member, DecodeContext ctx)
    {
        // Unknown header versions deliberately preserve the historical length-bounded behavior. Once
        // the version is known (including zero), both bounds apply: minimum inclusive, maximum exclusive.
        if (ctx.FormVersion is not { } actual)
        {
            return true;
        }

        return (member.MinFormVersion is not { } minimum || actual >= minimum) &&
               (member.MaxFormVersionExclusive is not { } maximumExclusive || actual < maximumExclusive);
    }

    private sealed class DecodeContext(
        bool bigEndian,
        FormIdNameResolver? resolveName,
        BethesdaGame game,
        string recordSignature,
        ushort? formVersion,
        LocalizedStringTables? localizedStrings)
    {
        private ConditionFunctionTable? _conditionTable;

        public List<SchemaFormIdObservation>? Observations { get; set; }
        public string SubrecordSignature { get; set; } = "";
        public int SubrecordOrdinal { get; set; }
        public string Field { get; set; } = "";
        public SchemaFormIdOrigin Origin { get; set; }

        public bool BigEndian { get; } = bigEndian;
        public FormIdNameResolver? ResolveName { get; } = resolveName;
        public BethesdaGame Game { get; } = game;
        public ushort? FormVersion { get; } = formVersion;

        /// <summary>Whether the Starfield rules apply (SF-SCHEMA R-D9: every other game keeps HEAD's decode).</summary>
        public bool IsStarfield => Game == BethesdaGame.Starfield;

        /// <summary>
        ///     Whether a group's unsigned arrays and structs are walked in place (DecodeOneGroup, QUEST-LOG-NESTED):
        ///     Skyrim, Fallout 4 and Fallout 76, whose quest log entries (QUST CNAM), naming rules (INNR WNAM) and
        ///     public event rewards (Fallout 76 QUST PEWR) are lstrings nested so. Oblivion, Fallout 3 and New Vegas
        ///     keep the signed-children walk their record views read (QuestProfile's flat stage read, the Oblivion
        ///     quest fields), and Starfield has its own walk.
        /// </summary>
        public bool WalksNestedGroups =>
            Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76;

        /// <summary>
        ///     Morrowind's text rules (Decode's <c>tes3Text</c>): strings decode as Windows-1252 and a
        ///     localized-string field holds its text. False for every other caller.
        /// </summary>
        public bool Tes3Text { get; init; }

        /// <summary>A Morrowind skill's INDX, read before the walk: it names the SKDT use values.</summary>
        public int? Tes3SkillIndex { get; init; }

        /// <summary>A Morrowind path grid's connection count of each point, read from its PGRP for its PGRC.</summary>
        public IReadOnlyList<int>? Tes3PathConnectionCounts { get; set; }

        /// <summary>
        ///     The BFCB string of the component block being decoded (Starfield, R-D4), or null outside a block. Read by
        ///     the <c>wbBFCDATADecider</c> and <c>wbBFCDAT2Decider</c> unions.
        /// </summary>
        public string? ComponentName { get; set; }

        /// <summary>
        ///     The last EDID string the walk decoded: the GMST DATA deciders read its first character (Starfield, R-D6;
        ///     Skyrim, Fallout 4 and Fallout 76, TrySelectGameSettingVariant).
        /// </summary>
        public string? EditorId { get; set; }

        /// <summary>The optional issue sink (Starfield only, R-D8); null when the caller passes none.</summary>
        public SchemaDecodeDiagnostics? Diagnostics { get; set; }

        /// <summary>The member path the diagnostics report under (signature, then member names).</summary>
        public string Path { get; set; } = "";

        /// <summary>
        ///     True once an opaque raw tail took the rest of the current subrecord (Starfield): a member or element the
        ///     data then lacks is not reported Truncated, since the walk gave up there (counted Opaque instead).
        /// </summary>
        public bool OpaqueTail { get; set; }

        /// <summary>
        ///     The integers decoded so far in the current subrecord, by field name (ignoring case; the last one wins):
        ///     a count path whose sibling sits in an enclosing struct is found here (Starfield, R-D2).
        /// </summary>
        public Dictionary<string, long>? CountValues { get; set; }

        /// <summary>Counts an issue under the current path, extended by <paramref name="leaf" /> when given.</summary>
        public void Report(string? leaf, SchemaDecodeIssue issue, int bytes)
        {
            if (Diagnostics is null)
            {
                return;
            }

            string path;
            if (leaf is null)
            {
                path = Path;
            }
            else if (Path.Length == 0)
            {
                path = leaf;
            }
            else
            {
                path = $"{Path}\\{leaf}";
            }

            Diagnostics.Record(RecordSignature, path, issue, bytes);
        }

        /// <summary>
        ///     The top-level record signature (e.g. "WEAP", "RGDL"), used with <see cref="Game" /> to resolve
        ///     the per-subrecord fixed-LE layout for big-endian records.
        /// </summary>
        public string RecordSignature { get; } = recordSignature;

        /// <summary>
        ///     The string tables of the plugin whose record is being decoded, or null (a non-localized plugin, a
        ///     localized plugin whose tables are missing, a caller that passes none).
        /// </summary>
        public LocalizedStringTables? LocalizedStrings { get; } = localizedStrings;

        /// <summary>
        ///     The table the current subrecord's localized string field reads, or null without tables or without a
        ///     read rule for the game. Keyed by the top-level record and the subrecord being decoded, which every
        ///     signed-member walk keeps in <see cref="SubrecordSignature" />.
        /// </summary>
        public LStringKind? StringTable()
        {
            return LocalizedStrings is null
                ? null
                : LStringFieldKinds.For(Game, RecordSignature, SubrecordSignature);
        }

        /// <summary>
        ///     The game's condition-function table, or null when the game is unknown.
        ///     Unknown parameter semantics remain visible as raw four-byte values.
        /// </summary>
        public ConditionFunctionTable? ConditionTable =>
            Game == BethesdaGame.Unknown
                ? null
                : _conditionTable ??= ConditionFunctionTable.For(Game);

        public ushort ReadU16(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o, 2))
                : BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o, 2));
        }

        public short ReadS16(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(o, 2))
                : BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(o, 2));
        }

        public int ReadU24(byte[] d, int o)
        {
            return BigEndian
                ? (d[o] << 16) | (d[o + 1] << 8) | d[o + 2]
                : d[o] | (d[o + 1] << 8) | (d[o + 2] << 16);
        }

        public uint ReadU32(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o, 4))
                : BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o, 4));
        }

        public int ReadS32(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o, 4))
                : BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o, 4));
        }

        public ulong ReadU64(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(o, 8))
                : BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(o, 8));
        }

        public long ReadS64(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadInt64BigEndian(d.AsSpan(o, 8))
                : BinaryPrimitives.ReadInt64LittleEndian(d.AsSpan(o, 8));
        }

        public float ReadFloat(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadSingleBigEndian(d.AsSpan(o, 4))
                : BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o, 4));
        }

        public double ReadDouble(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadDoubleBigEndian(d.AsSpan(o, 8))
                : BinaryPrimitives.ReadDoubleLittleEndian(d.AsSpan(o, 8));
        }

        public Half ReadHalf(byte[] d, int o)
        {
            return BigEndian
                ? BinaryPrimitives.ReadHalfBigEndian(d.AsSpan(o, 2))
                : BinaryPrimitives.ReadHalfLittleEndian(d.AsSpan(o, 2));
        }
    }
}

using EsmSchemaGen;
using EsmSchemaGen.Ir;
using Xunit;

namespace EsmSchemaGen.Tests;

/// <summary>
///     The Starfield generator forms over the real xEdit wbDefinitionsSF1.pas (checkout e0e529a2; skipped when the file
///     is absent, as <see cref="Tes3RealFileTests" /> skips; no game data). The expectations are the confirmed facts of
///     SF-SCHEMA: 202 records (C5, the verifier's interpreter; the C# count is Inferred until this test runs), the records
///     HEAD loses (C2), the eight ReferenceRecord instances (P5), the signatures a case-insensitive prefix it-type test
///     would drop (P10), and the fixed sizes the masters store (C4, C6, C7, C14). Near misses: the case-sensitive it-type
///     reading's sizes (C4) and Fallout 76's (C6; the generator project does not reference the runtime library, so they
///     are written here as literals with their source).
/// </summary>
public class Sf1DefinitionsRealFileTests
{
    private const ushort StarfieldFormVersion = 581; // 3,829,234 of 3,829,247 Starfield.esm records (D9)

    [Fact]
    public void Sf1_ParsesEveryRecord_WithTheStoredFixedSizes()
    {
        var path = TestPaths.FindRepoFile("Sample/Reference_Code/TES5Edit/Core/wbDefinitionsSF1.pas");
        Assert.SkipUnless(path is not null, "wbDefinitionsSF1.pas not found under the repo.");

        var parser = DefinitionsFileParser.LoadWithCommon(path!);
        var records = parser.Records.ToDictionary(r => r.Signature, StringComparer.Ordinal);

        Assert.True(parser.Builder.IsStarfield);
        Assert.Equal(0, parser.ParseFailures);
        Assert.Equal(202, parser.Records.Count);
        Assert.Equal(202, records.Count);

        // C2's lost records, and P5's ReferenceRecord instances (without the inline procedure form the count is 194).
        foreach (var signature in new[]
                 {
                     "NPC_", "BMOD", "GPOF", "GPOG", "PNDT", "STBH", "REFR", "ACHR", "PARW", "PBAR", "PBEA", "PCON",
                     "PFLA", "PGRE", "PHZD", "PMIS"
                 })
        {
            Assert.True(records.ContainsKey(signature), $"{signature} is missing");
        }

        // P10: the signatures a case-insensitive it-type PREFIX would take for it-types keep them.
        Assert.Equal(PrimType.LString, SignedField(records["MESG"], "ITXT").Type);
        Assert.Equal(PrimType.U32, SignedField(records["AVMD"], "ITMC").Type);
        Assert.Equal(PrimType.U32, SignedField(records["SDLT"], "ITMC").Type);
        Assert.NotNull(SignedField(records["TMLM"], "ITXT"));
        Assert.Equal(PrimType.U16, SignedField(records["TMLM"], "ITID").Type);

        // Fixed sizes at form version 581, with the near misses that must not match.
        (string Record, string Subrecord, int Stored, int[] NearMisses)[] sizes =
        [
            ("STAT", "OBND", 24, [12]), // C6: Fallout 76 OBND 12
            ("NPC_", "ACBS", 16, [20]), // C6: Fallout 76 ACBS 20
            ("NPC_", "AIDT", 7, [24]), // C6: Fallout 76 AIDT 24
            ("LCTN", "DATA", 8, [14]), // C4: case-sensitive itu8 reads 14
            ("GRAS", "DNAM", 38, [41]), // C4: case-sensitive itu8 reads 41
            ("BIOM", "GNAM", 84, []), // C7 (no Fallout 76 record)
            ("PNDT", "ENAM", 72, []), // C7, C14 (doubles; no Fallout 76 record)
            ("BOOK", "DNAM", 17, [13]), // C6: Fallout 76 BOOK DNAM 13
            ("QUST", "QSTA", 12, [14]), // C6: Fallout 76 QSTA 14
            ("SPEL", "SPIT", 27, [36]) // C6: Fallout 76 SPIT 36
        ];
        foreach (var (record, subrecord, stored, nearMisses) in sizes)
        {
            var member = FindMember(records[record], subrecord);
            Assert.True(member is not null, $"{record} {subrecord} is missing");
            var size = FixedSize(member!);
            Assert.True(size == stored, $"{record} {subrecord}: declared {size}, stored {stored}");
            Assert.DoesNotContain(stored, nearMisses);
        }

        // Inspect the whole emitted tree: a zero top-level count misses fields lost inside arrays/structs.
        // SA-6 permits only wbRecursive beneath VMAD, not arbitrary unknown nodes in that subrecord.
        var unresolved = parser.Records.SelectMany(record =>
            SchemaCoverage.FindUnknownMembers(record, allowOpaqueVmad: true)).ToList();
        Assert.NotEmpty(unresolved);
        Assert.All(unresolved, item => Assert.True(item.DocumentedOpaque,
            $"Unresolved structural member {item.Path}: {item.Member.CallName}"));
        Assert.Equal(PrimType.ZString, SignedField(records["TES4"], "MAST").Type);

        // These structural builders must also be recognized when encountered in symbol declarations.
        foreach (var structural in new[]
                 {
                     "wbLenString", "wbBaseFormComponents", "wbSoundReference", "wbGUID", "wbStructs", "wbRStructsSK",
                     "wbMarker", "wbHalf", "wbStructExSK", "wbRefRecord"
                 })
        {
            Assert.False(parser.Builder.UnknownCalls.ContainsKey(structural),
                $"{structural} is still unmapped ({parser.Builder.UnknownCalls.GetValueOrDefault(structural)} uses)");
        }
    }

    /// <summary>The record's member with this signature: a top-level one first, else nested outside component blocks.</summary>
    private static MemberDef? FindMember(RecordDef record, string signature)
    {
        return record.Members.FirstOrDefault(m => m.Signature == signature && IsActive(m)) ??
               record.Members.Where(m => !IsComponentArray(m)).Select(m => FindNested(m, signature))
                   .FirstOrDefault(m => m is not null);
    }

    private static MemberDef? FindNested(MemberDef member, string signature)
    {
        if (member.Signature == signature && IsActive(member))
        {
            return member;
        }

        IEnumerable<MemberDef> children = member switch
        {
            StructDef structDef => structDef.Members,
            ArrayDef array => [array.Element],
            UnionDef union => union.Variants,
            _ => []
        };
        return children.Select(child => FindNested(child, signature)).FirstOrDefault(m => m is not null);
    }

    private static bool IsComponentArray(MemberDef member)
    {
        return member is ArrayDef { Element: StructDef element } &&
               element.Members.FirstOrDefault()?.Signature == "BFCB";
    }

    private static FieldDef SignedField(RecordDef record, string signature)
    {
        return Assert.IsType<FieldDef>(FindMember(record, signature));
    }

    private static bool IsActive(MemberDef member)
    {
        return (member.MinFormVersion is not { } minimum || StarfieldFormVersion >= minimum) &&
               (member.MaxFormVersionExclusive is not { } maximum || StarfieldFormVersion < maximum);
    }

    /// <summary>The fixed byte width of a member at form version 581, or null when it is variable.</summary>
    private static int? FixedSize(MemberDef member)
    {
        if (!IsActive(member))
        {
            return 0;
        }

        switch (member)
        {
            case FieldDef field:
                return field.Type switch
                {
                    PrimType.U8 or PrimType.S8 => 1,
                    PrimType.U16 or PrimType.S16 or PrimType.Half => 2,
                    PrimType.U24 => 3,
                    PrimType.U32 or PrimType.S32 or PrimType.Float or PrimType.FormId or PrimType.LString => 4,
                    PrimType.U64 or PrimType.S64 or PrimType.Double => 8,
                    PrimType.ByteArray => field.FixedSize is > 0 ? field.FixedSize : null,
                    _ => null
                };
            case FormIdDef:
                return 4;
            case UnusedDef unused:
                return unused.Size >= 0 ? unused.Size : unused.Size == -255 ? 0 : null;
            case EmptyDef:
                return 0;
            case StructDef structDef:
            {
                if (structDef.OptionalFromElement is not null)
                {
                    return null;
                }

                var total = 0;
                foreach (var child in structDef.Members)
                {
                    if (FixedSize(child) is not { } width)
                    {
                        return null;
                    }

                    total += width;
                }

                return total;
            }
            case ArrayDef { Count: > 0 } array when FixedSize(array.Element) is { } elementWidth:
                return array.Count * elementWidth;
            case UnionDef union:
            {
                var widths = union.Variants.Where(IsActive).Select(FixedSize).Distinct().ToList();
                return widths is [{ } only] ? only : null;
            }
            default:
                return null;
        }
    }
}

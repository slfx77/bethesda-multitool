using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     SF-SCHEMA Bucket B (Facts 1 and 2). Fact 1 decodes every record of every gated type
///     (<see cref="StarfieldSchemaGate" />) in Starfield.esm and, when present beside it, the other 13 masters, streamed
///     one record at a time (<see cref="PluginRecordStream" />; no master is mapped or loaded whole), and requires BMT's
///     own decode to leave no Unmatched, Leftover or Truncated issue (admission, R-G2), then checks the design's pins:
///     record counts (D6), GMST arms (C12), LCTN (C4, C13, D2), DIAL TIFL (D1), COBJ FVPA (D3), GRAS DNAM (C4), BIOM GNAM
///     (C7), component blocks (D5), LENS DNAM sizes (D4) and the localized-string control (C13 extended), each beside the
///     near miss the design names. Counts that depend on the gate are recomputed over the final gate (owner call 7.4).
///     Fact 2 loads the small SFBGS004.esm through the real loader.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldSchemaParseIntegrationTests(ITestOutputHelper output)
{
    private static readonly string[] OtherMasters =
    [
        "BlueprintShips-SFBGS050.esm", "BlueprintShips-Starfield.esm", "Constellation.esm", "OldMars.esm",
        "SFBGS003.esm", "SFBGS004.esm", "SFBGS006.esm", "SFBGS007.esm", "SFBGS008.esm", "SFBGS00D.esm",
        "SFBGS047.esm", "SFBGS050.esm", "ShatteredSpace.esm"
    ];

    /// <summary>
    ///     D6: records per gated type, (Starfield.esm, all 14 masters), from the verifier's histogram and gate
    ///     (SF-SCHEMA verify/_cache/Starfield.vhist.json reccount, verify/gate_verify.json per_type).
    /// </summary>
    private static readonly Dictionary<string, (int Starfield, int AllMasters)> RecordsPerType = new(StringComparer.Ordinal)
    {
        ["AACT"] = (222, 222), ["AAMD"] = (6, 7), ["AAPD"] = (22, 22), ["AFFE"] = (1360, 1593),
        ["AMBS"] = (292, 369), ["AMDL"] = (110, 126), ["AMMO"] = (150, 154), ["AOPF"] = (18, 20),
        ["AOPS"] = (21, 21), ["AORU"] = (11, 11), ["AVIF"] = (1107, 1267), ["AVMD"] = (6154, 6530),
        ["BIOM"] = (431, 434), ["BMOD"] = (491, 529), ["BNDS"] = (14, 14), ["BPTD"] = (27, 27),
        ["CAMS"] = (272, 276), ["CHAL"] = (8, 10), ["CLAS"] = (8, 8), ["CLFM"] = (12, 12), ["CLMT"] = (47, 48),
        ["CNDF"] = (899, 1055), ["COBJ"] = (3009, 3518), ["COLL"] = (62, 62), ["CPTH"] = (148, 152),
        ["CSTY"] = (161, 177), ["DEBR"] = (2, 3), ["DFOB"] = (1211, 1273), ["DIAL"] = (68154, 87031),
        ["DLBR"] = (79, 135), ["DMGT"] = (11, 11), ["DOBJ"] = (1, 1), ["EQUP"] = (25, 25), ["FACT"] = (812, 953),
        ["FLST"] = (1142, 1415), ["FSTP"] = (91, 134), ["FXPD"] = (31, 31), ["GBFT"] = (8, 8), ["GCVR"] = (96, 98),
        ["GLOB"] = (2677, 3319), ["GMST"] = (2312, 2418), ["GPOF"] = (0, 31), ["GPOG"] = (0, 4),
        ["GRAS"] = (189, 193), ["HDPT"] = (230, 236), ["IDLE"] = (1158, 1302), ["IDLM"] = (18, 18),
        ["INNR"] = (5, 8), ["IPDS"] = (274, 356), ["IRES"] = (332, 333), ["KEYM"] = (242, 343),
        ["KSSM"] = (500, 591), ["LAYR"] = (6348, 10424), ["LCRT"] = (3053, 4779), ["LCTN"] = (6017, 7316),
        ["LENS"] = (23, 26), ["LGTM"] = (6, 6), ["LSCR"] = (304, 393), ["LTEX"] = (416, 429), ["LVLB"] = (356, 373),
        ["LVLP"] = (51, 52), ["LVSC"] = (6, 20), ["MAAM"] = (1, 1), ["MATT"] = (249, 255), ["MESG"] = (1149, 2671),
        ["MOVT"] = (43, 43), ["MRPH"] = (998, 1145), ["MUSC"] = (83, 117), ["MUST"] = (235, 279), ["NAVI"] = (1, 8),
        ["NOCM"] = (1, 1), ["OMOD"] = (2682, 3330), ["OSWP"] = (3, 3), ["OTFT"] = (596, 698), ["OVIS"] = (1, 1),
        ["PCBN"] = (336, 379), ["PCCN"] = (1805, 2148), ["PCMT"] = (5, 5), ["PGRE"] = (1268, 2599),
        ["PHZD"] = (375, 450), ["PMFT"] = (75, 75), ["PTST"] = (46, 47), ["RACE"] = (31, 47), ["REGN"] = (4, 4),
        ["REVB"] = (41, 41), ["RSGD"] = (32, 32), ["RSPJ"] = (82, 82), ["SCCO"] = (0, 1), ["SCOL"] = (15, 15),
        ["SDLT"] = (2, 2), ["SECH"] = (30, 32), ["SFBK"] = (1753, 1877), ["SFPC"] = (61, 62), ["SFPT"] = (258, 264),
        ["SFTR"] = (1505, 1514), ["SMBN"] = (140, 173), ["SMEN"] = (20, 22), ["SMQN"] = (354, 471),
        ["SOUN"] = (649, 1133), ["SPCH"] = (160, 197), ["SPEL"] = (584, 662), ["SPGD"] = (1, 1), ["STAG"] = (11, 30),
        ["STBH"] = (87, 103), ["STMP"] = (655, 696), ["STND"] = (148, 183), ["TRAV"] = (23, 23),
        ["TRNS"] = (712, 733), ["TXST"] = (23, 23), ["VTYP"] = (683, 915), ["WATR"] = (15, 19), ["WBAR"] = (6, 6),
        ["WKMF"] = (79, 81), ["WWED"] = (489, 681), ["ZOOM"] = (118, 141),
        // SF-VMAD-WALK (December 17, 2026), counted outside BMT by its oracle/sf_counts.py, which gives the counts of
        // the 115 types above exactly (129,965 and 165,273; 1,690 and 2,109 component blocks):
        ["INFO"] = (126347, 162028),
        ["LVLI"] = (5556, 6543),
        ["LVLN"] = (243, 298),
        ["NPC_"] = (7131, 8447),
        ["PACK"] = (3548, 4578),
        ["TMLM"] = (700, 974)
    };

    /// <summary>D5: BFCB blocks per gated type in Starfield.esm (design measure.txt, vcomp blocks_by_type).</summary>
    private static readonly Dictionary<string, int> ComponentBlocksPerType = new(StringComparer.Ordinal)
    {
        ["AVMD"] = 3, ["BMOD"] = 6, ["CHAL"] = 8, ["COBJ"] = 77, ["DIAL"] = 4, ["FACT"] = 1, ["FLST"] = 44,
        ["GCVR"] = 14, ["GLOB"] = 1, ["GRAS"] = 23, ["HDPT"] = 2, ["LCRT"] = 6, ["LVLP"] = 13, ["OMOD"] = 32,
        ["PCBN"] = 254, ["PCCN"] = 104, ["SCOL"] = 3, ["SFBK"] = 472, ["SFPT"] = 328, ["SFTR"] = 32, ["STBH"] = 18,
        ["STMP"] = 224, ["STND"] = 21,
        // SF-VMAD-WALK oracle/sf_counts.py:
        ["INFO"] = 6,
        ["LVLI"] = 136,
        ["NPC_"] = 87
    };

    [Fact]
    public void Starfield_GatedTypes_DecodeExactly()
    {
        var starfield = RealAssetPaths.Masters.Starfield();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(starfield is not null,
            "Starfield.esm not found (set BETHESDA_TEST_DATA_ROOT or install Starfield).");

        var index = EsmSchemas.IndexForGame(BethesdaGame.Starfield)!;
        var gate = StarfieldSchemaGate.Types;
        Assert.Equal(gate.Count, index.Count);
        Assert.All(gate, type => Assert.True(RecordsPerType.ContainsKey(type), $"{type} has no D6 count"));

        var masters = new List<string> { starfield! };
        var folder = Path.GetDirectoryName(starfield!)!;
        masters.AddRange(OtherMasters.Select(name => Path.Combine(folder, name)).Where(File.Exists));
        var allMasters = masters.Count == 1 + OtherMasters.Length;
        var cancellation = TestContext.Current.CancellationToken;

        var admission = new SchemaDecodeDiagnostics();
        var tally = new Tally();
        var starfieldTally = new Tally();
        var countKeys = CountedKeys(index);
        var nearMisses = index.Values.Where(r => countKeys.Any(k => k.Record == r.Signature))
            .ToDictionary(r => r.Signature, r => NearMiss(r), StringComparer.Ordinal);
        var keyInstances = countKeys.ToDictionary(k => k, _ => (Total: 0, NearMissClean: 0));
        var bindingDifferences = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var master in masters)
        {
            var isStarfield = string.Equals(master, starfield, StringComparison.OrdinalIgnoreCase);
            var tables = LocalizedStringTables.TryLoad(master);
            foreach (var record in PluginRecordStream.Read(master, index.ContainsKey))
            {
                cancellation.ThrowIfCancellationRequested();
                if (!index.TryGetValue(record.Signature, out var schema))
                {
                    continue;
                }

                var diagnostics = new SchemaDecodeDiagnostics();
                var tree = SchemaRecordDecoder.Decode(schema, record.Subrecords, game: BethesdaGame.Starfield,
                    formVersion: record.FormVersion, localizedStrings: tables, diagnostics: diagnostics);
                admission.Add(diagnostics);
                tally.Add(record, tree, tables);
                if (nearMisses.TryGetValue(record.Signature, out var nearMiss))
                {
                    CountNearMiss(record, nearMiss, tables, countKeys, keyInstances);
                }

                if (isStarfield)
                {
                    var moved = BindingDifferences(schema, record.Subrecords);
                    bindingDifferences[record.Signature] = bindingDifferences.GetValueOrDefault(record.Signature) + moved;
                }
                if (isStarfield)
                {
                    starfieldTally.Add(record, tree, tables);
                }
            }
        }

        Report(admission, starfieldTally, masters.Count, bindingDifferences, keyInstances);

        // Admission (R-G2): no Unmatched, Leftover or Truncated anywhere.
        var failures = admission.Entries
            .Where(e => e.Key.Issue is SchemaDecodeIssue.Unmatched or SchemaDecodeIssue.Leftover or
                SchemaDecodeIssue.Truncated)
            .OrderBy(e => e.Key.RecordType, StringComparer.Ordinal)
            .Select(e => $"{e.Key.RecordType} {e.Key.Path} {e.Key.Issue} x{e.Value.Count}")
            .ToList();
        Assert.True(failures.Count == 0,
            "Gated types BMT does not decode exactly (remove them from StarfieldSchemaGate, owner call 7.4):\n" +
            string.Join("\n", failures.Take(200)));

        // D6: records of the gated types (129,965 and 165,273 for the design's 115 types; 273,490 and 348,141 for
        // the 121 since SF-VMAD-WALK).
        foreach (var type in gate)
        {
            Assert.True(RecordsPerType[type].Starfield == starfieldTally.Records.GetValueOrDefault(type),
                $"{type}: Starfield.esm {starfieldTally.Records.GetValueOrDefault(type)}, D6 {RecordsPerType[type].Starfield}");
        }

        Assert.Equal(gate.Sum(t => RecordsPerType[t].Starfield), starfieldTally.Records.Values.Sum());
        if (allMasters)
        {
            Assert.Equal(gate.Sum(t => RecordsPerType[t].AllMasters), tally.Records.Values.Sum());
        }

        // D5: component blocks in gated types (1,690 in Starfield.esm; 2,109 over the 14 for the design's 115 types;
        // 1,919 and 2,446 for the 121 since SF-VMAD-WALK).
        Assert.Equal(gate.Sum(t => ComponentBlocksPerType.GetValueOrDefault(t)), starfieldTally.ComponentBlocks);
        if (allMasters && gate.Count == 121)
        {
            Assert.Equal(2446, tally.ComponentBlocks);
        }

        // C12: GMST arms by prefix and the s strings.
        if (gate.Contains("GMST"))
        {
            Assert.Equal(2312, starfieldTally.Records["GMST"]);
            Assert.Equal(1009, starfieldTally.GmstPrefixes.GetValueOrDefault('s'));
            Assert.Equal(1167, starfieldTally.GmstPrefixes.GetValueOrDefault('f'));
            Assert.Equal(94, starfieldTally.GmstPrefixes.GetValueOrDefault('i'));
            Assert.Equal(36, starfieldTally.GmstPrefixes.GetValueOrDefault('u'));
            Assert.Equal(6, starfieldTally.GmstPrefixes.GetValueOrDefault('b'));
            Assert.Equal(995, starfieldTally.GmstStringsResolved);
            Assert.Equal(14, starfieldTally.GmstStringsZero);
        }

        // C4, C13, D2: LCTN (near miss: one keyword per subrecord, 5,772).
        if (gate.Contains("LCTN"))
        {
            Assert.Equal(6017, starfieldTally.LocationDataWithLevels);
            Assert.Equal(5863, starfieldTally.LocationNamesResolved);
            Assert.Equal(5772, starfieldTally.LocationKeywordSubrecords);
            Assert.Equal(9416, starfieldTally.LocationKeywordItems);
        }

        // D1: DIAL TIFL (near miss: 68,154 element nodes).
        if (gate.Contains("DIAL"))
        {
            Assert.Equal(68154, starfieldTally.TopicInfoSubrecords);
            Assert.Equal(126347, starfieldTally.TopicInfoItems);
            Assert.Equal(4694, starfieldTally.TopicInfoEmpty);
        }

        // D3: COBJ FVPA (near miss 1,993).
        if (gate.Contains("COBJ"))
        {
            Assert.Equal(1993, starfieldTally.RecipeComponentSubrecords);
            Assert.Equal(5384, starfieldTally.RecipeComponentItems);
        }

        // C4: GRAS DNAM 38 bytes (near miss 41); C7: BIOM GNAM 84 bytes.
        if (gate.Contains("GRAS"))
        {
            Assert.Equal(189, starfieldTally.SubrecordSizes.GetValueOrDefault(("GRAS", "DNAM", 38)));
        }

        if (gate.Contains("BIOM"))
        {
            Assert.Equal(49855, starfieldTally.SubrecordSizes.GetValueOrDefault(("BIOM", "GNAM", 84)));
        }

        // D4: LENS DNAM sizes only (positions not measured, O-11: the binding is printed).
        if (gate.Contains("LENS"))
        {
            var lens = starfieldTally.SubrecordSizes.Where(s => s.Key.Record == "LENS" && s.Key.Subrecord == "DNAM")
                .ToList();
            Assert.Equal(328, lens.Sum(s => s.Value));
            Assert.Equal(23, lens.Where(s => s.Key.Size == 4).Sum(s => s.Value));
        }

        // C13 extended: no nonzero id is found only in a table other than the one the field reads.
        Assert.Equal(0, tally.StringsOnlyInAnotherTable);
    }

    /// <summary>
    ///     The gated keys whose generated member uses a -1/-2/-4 count prefix, a sibling count path or a 1- or 2-byte
    ///     length prefix (R-D2, R-D3; listed from the generated schema at run time, not from the design's text).
    /// </summary>
    private static List<(string Record, string Subrecord)> CountedKeys(IReadOnlyDictionary<string, RecordDef> index)
    {
        var keys = new List<(string Record, string Subrecord)>();
        foreach (var record in index.Values)
        {
            foreach (var (signature, member) in SignedMembers(record.Members))
            {
                if (UsesCountRule(member) && !keys.Contains((record.Signature, signature)))
                {
                    keys.Add((record.Signature, signature));
                }
            }
        }

        return keys;
    }

    private static IEnumerable<(string Signature, MemberDef Member)> SignedMembers(IEnumerable<MemberDef> members)
    {
        foreach (var member in members)
        {
            if (member.Signature is { Length: > 0 } signature)
            {
                yield return (signature, member);
                continue;
            }

            IEnumerable<MemberDef> children = member switch
            {
                StructDef structDef => structDef.Members,
                ArrayDef array => [array.Element],
                UnionDef union => union.Variants,
                _ => []
            };
            foreach (var nested in SignedMembers(children))
            {
                yield return nested;
            }
        }
    }

    private static bool UsesCountRule(MemberDef member)
    {
        return member switch
        {
            ArrayDef array => array.Count is -1 or -2 or -4 || array.CountRef is not null || UsesCountRule(array.Element),
            FieldDef { Type: PrimType.LenString } text => text.LengthPrefix is 1 or 2,
            StructDef structDef => structDef.Members.Any(UsesCountRule),
            UnionDef union => union.Variants.Any(UsesCountRule),
            _ => false
        };
    }

    /// <summary>The near miss for R-D2/R-D3: every prefix read at another width and every sibling count ignored.</summary>
    private static RecordDef NearMiss(RecordDef record)
    {
        return record with { Members = record.Members.Select(NearMiss).ToList() };
    }

    private static MemberDef NearMiss(MemberDef member)
    {
        return member switch
        {
            ArrayDef array => array with
            {
                Element = NearMiss(array.Element),
                CountRef = null,
                Count = array.Count switch
                {
                    -1 => -2,
                    -2 => -4,
                    -4 => -1,
                    var other => other
                }
            },
            FieldDef { Type: PrimType.LenString } text => text with
            {
                LengthPrefix = text.LengthPrefix switch
                {
                    1 => 2,
                    2 => 4,
                    _ => 1
                }
            },
            StructDef structDef => structDef with { Members = structDef.Members.Select(NearMiss).ToList() },
            UnionDef union => union with { Variants = union.Variants.Select(NearMiss).ToList() },
            _ => member
        };
    }

    private static void CountNearMiss(PluginRecordStream.Record record, RecordDef nearMiss,
        LocalizedStringTables? tables, List<(string Record, string Subrecord)> keys,
        Dictionary<(string Record, string Subrecord), (int Total, int NearMissClean)> instances)
    {
        var diagnostics = new SchemaDecodeDiagnostics();
        SchemaRecordDecoder.Decode(nearMiss, record.Subrecords, game: BethesdaGame.Starfield,
            formVersion: record.FormVersion, localizedStrings: tables, diagnostics: diagnostics);
        var failedSegments = diagnostics.Entries
            .Where(e => e.Key.Issue is SchemaDecodeIssue.Truncated or SchemaDecodeIssue.Leftover)
            .SelectMany(e => e.Key.Path.Split('\\'))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var key in keys.Where(k => k.Record == record.Signature))
        {
            var count = record.Subrecords.Count(s => s.Signature == key.Subrecord);
            if (count == 0)
            {
                continue;
            }

            var (total, clean) = instances[key];
            instances[key] = (total + count, clean + (failedSegments.Contains(key.Subrecord) ? 0 : count));
        }
    }

    /// <summary>
    ///     R-D5's near miss, an estimate printed beside the order counts: how many top-level subrecords an ordered
    ///     cursor walk binds to another member than HEAD's first-member map would (top-level signatures only).
    /// </summary>
    private static int BindingDifferences(RecordDef schema, IReadOnlyList<RawSubrecord> subrecords)
    {
        var members = schema.Members;
        var signatures = members.Select(m => TopSignatures(m).ToHashSet(StringComparer.Ordinal)).ToList();
        var firstMember = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var k = 0; k < members.Count; k++)
        {
            foreach (var signature in signatures[k])
            {
                firstMember.TryAdd(signature, k);
            }
        }

        var cursor = 0;
        var moved = 0;
        foreach (var sub in subrecords)
        {
            var index = -1;
            for (var k = cursor; k < members.Count && index < 0; k++)
            {
                if (signatures[k].Contains(sub.Signature))
                {
                    index = k;
                }
            }

            if (index < 0)
            {
                continue; // the fallback binds as HEAD's map does
            }

            if (firstMember.TryGetValue(sub.Signature, out var head) && head != index)
            {
                moved++;
            }

            cursor = members[index] is ArrayDef { Signature: null or "" } ? index : index + 1;
        }

        return moved;
    }

    private static IEnumerable<string> TopSignatures(MemberDef member)
    {
        if (member.Signature is { Length: > 0 } own)
        {
            return [own];
        }

        return member switch
        {
            ArrayDef array => TopSignatures(array.Element),
            StructDef structDef => structDef.Members.Where(m => m is not UnionDef).SelectMany(TopSignatures),
            UnionDef union => union.Variants.SelectMany(TopSignatures),
            _ => []
        };
    }

    [Fact]
    public async Task Starfield_SmallMaster_LoadsSchemaPrimary()
    {
        var starfield = RealAssetPaths.Masters.Starfield();
        BucketBTestGuard.SkipUnlessEnabled();
        var small = starfield is null ? null : Path.Combine(Path.GetDirectoryName(starfield)!, "SFBGS004.esm");
        Assert.SkipUnless(small is not null && File.Exists(small),
            "SFBGS004.esm not found beside Starfield.esm (set BETHESDA_TEST_DATA_ROOT or install Starfield).");

        var result = await RealAssetEsmCache.LoadAsync(small!, TestContext.Current.CancellationToken);

        // The detection of a DLC master loaded alone is Assumed; a detection regression fails here rather than
        // silencing the assertions below.
        Assert.True(result.Records.Game == BethesdaGame.Starfield,
            $"SFBGS004.esm loaded alone was detected as {result.Records.Game} (detection Assumed; see the docs file)");
        var settings = result.Records.GenericRecords.Where(r => r.RecordType == "GMST").ToList();
        Assert.Equal(52, settings.Count); // design measure.txt, from verify/_cache/SFBGS004.vhist.json
        Assert.All(settings, s => Assert.NotNull(s.DecodedTree));
        Assert.NotEmpty(result.Records.GameSettings); // the typed list the 3D view reads rides the bridge
    }

    [Fact]
    public void Starfield_GameplayOptionsAndEchoMarkers_DecodeOriginalVariants()
    {
        var starfield = RealAssetPaths.Masters.Starfield();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(starfield is not null,
            "Starfield.esm not found (set BETHESDA_TEST_DATA_ROOT or install Starfield).");
        var folder = Path.GetDirectoryName(starfield!)!;
        var inputs = new[]
        {
            (File: "SFBGS007.esm", Type: "GPOF", Count: 18),
            (File: "ShatteredSpace.esm", Type: "SECH", Count: 2)
        };
        foreach (var input in inputs)
        {
            Assert.SkipUnless(File.Exists(Path.Combine(folder, input.File)),
                $"{input.File} not found beside Starfield.esm.");
        }

        var index = EsmSchemas.IndexForGame(BethesdaGame.Starfield)!;
        var echoStarts = new List<string>();
        foreach (var input in inputs)
        {
            var count = 0;
            foreach (var record in PluginRecordStream.Read(Path.Combine(folder, input.File), type => type == input.Type))
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                if (record.Signature != input.Type)
                {
                    continue;
                }

                count++;
                var diagnostics = new SchemaDecodeDiagnostics();
                var tree = SchemaRecordDecoder.Decode(index[input.Type], record.Subrecords,
                    game: BethesdaGame.Starfield, formVersion: record.FormVersion, diagnostics: diagnostics);
                Assert.Empty(diagnostics.Entries.Where(entry => entry.Key.Issue is
                    SchemaDecodeIssue.Unmatched or SchemaDecodeIssue.Leftover or SchemaDecodeIssue.Truncated));
                if (input.Type == "GPOF")
                {
                    var selector = Assert.Single(record.Subrecords, sub => sub.Signature == "TNAM");
                    Assert.Single(selector.Data);
                    Assert.True(selector.Data[0] is 0 or 1);
                    var group = Assert.Single(tree, node => node.Label == "Type Data");
                    var selected = group.Children[1];
                    Assert.Equal(selector.Data[0] == 0 ? "Bool Data" : "Float Data", selected.Label);
                    foreach (var signature in new[] { "VNAM", "WNAM" })
                    {
                        var raw = Assert.Single(record.Subrecords, sub => sub.Signature == signature);
                        var decoded = Assert.Single(selected.Children, node => node.Signature == signature);
                        if (selector.Data[0] == 0)
                        {
                            Assert.Single(raw.Data);
                            Assert.Equal((long)raw.Data[0], Assert.IsType<long>(decoded.RawValue));
                        }
                        else
                        {
                            Assert.Equal(4, raw.Data.Length);
                            Assert.Equal(BinaryPrimitives.ReadInt32LittleEndian(raw.Data),
                                BitConverter.SingleToInt32Bits(Assert.IsType<float>(decoded.RawValue)));
                        }
                    }
                }
                else
                {
                    var echoes = Assert.Single(tree, node => node.Label == "Echos");
                    var markers = record.Subrecords.Where(sub => sub.Signature is "ECHO" or "ECHD").ToArray();
                    Assert.All(markers, marker => Assert.Empty(marker.Data));
                    Assert.Equal(markers.Select(marker => marker.Signature),
                        echoes.Children.Select(echo => echo.Children[0].Signature));
                    Assert.Equal(markers.Length, record.Subrecords.Count(sub => sub.Signature == "ECHE"));
                    Assert.All(echoes.Children, echo =>
                    {
                        Assert.Equal("ECHE", echo.Children[^1].Signature);
                        Assert.Single(echo.Children, child => child.Signature is "ECHO" or "ECHD");
                        Assert.Single(echo.Children, child => child.Signature == "ECHE");
                    });
                    echoStarts.AddRange(markers.Select(marker => marker.Signature));
                }
            }

            Assert.Equal(input.Count, count);
            output.WriteLine($"{input.File}: {count} original {input.Type} records decoded.");
        }

        Assert.Equal(2, echoStarts.Count(marker => marker == "ECHO"));
        Assert.Equal(2, echoStarts.Count(marker => marker == "ECHD"));
    }

    private void Report(SchemaDecodeDiagnostics admission, Tally starfield, int masterCount,
        Dictionary<string, int> bindingDifferences,
        Dictionary<(string Record, string Subrecord), (int Total, int NearMissClean)> keyInstances)
    {
        output.WriteLine($"masters decoded: {masterCount}");
        foreach (var (key, (total, clean)) in keyInstances.OrderBy(k => k.Key.Record + k.Key.Subrecord,
                     StringComparer.Ordinal))
        {
            var note = total > 0 && clean == total ? " (near miss also exact: not discriminating)" : "";
            output.WriteLine($"count/length-prefix key {key.Record} {key.Subrecord}: {total} instance(s), near miss " +
                             $"exact on {clean}{note}");
        }

        foreach (var (type, moved) in bindingDifferences.Where(b => b.Value > 0)
                     .OrderBy(b => b.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"{type}: {moved} top-level subrecord(s) bound unlike HEAD's first-member map (estimate)");
        }
        foreach (var group in admission.Entries.GroupBy(e => e.Key.RecordType).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var counts = Enum.GetValues<SchemaDecodeIssue>()
                .Select(issue => $"{issue} {group.Where(e => e.Key.Issue == issue).Sum(e => e.Value.Count)}");
            output.WriteLine($"{group.Key}: {string.Join(", ", counts)}");
        }

        // R-D5's control is Inferred: the out-of-order and group-ended counts above are printed, not asserted.
        output.WriteLine("LENS DNAM sizes: " + string.Join(", ", starfield.SubrecordSizes
            .Where(s => s.Key.Record == "LENS" && s.Key.Subrecord == "DNAM")
            .OrderBy(s => s.Key.Size).Select(s => $"{s.Key.Size} B x{s.Value}")));
        output.WriteLine($"LENS DNAM bound to the record's float: {starfield.LensRecordDnam}; to sprites: " +
                         $"{starfield.LensSpriteDnam}");
        foreach (var (table, count) in starfield.StringsByTable.OrderBy(t => t.Key.ToString(), StringComparer.Ordinal))
        {
            output.WriteLine($"localized ids read from {table}: {count}");
        }
    }

    /// <summary>The counts the pins read, gathered from each decoded record.</summary>
    private sealed class Tally
    {
        public Dictionary<string, int> Records { get; } = new(StringComparer.Ordinal);
        public Dictionary<(string Record, string Subrecord, int Size), int> SubrecordSizes { get; } = new();
        public Dictionary<char, int> GmstPrefixes { get; } = new();
        public Dictionary<string, int> StringsByTable { get; } = new(StringComparer.Ordinal);
        public int ComponentBlocks { get; private set; }
        public int GmstStringsResolved { get; private set; }
        public int GmstStringsZero { get; private set; }
        public int LocationDataWithLevels { get; private set; }
        public int LocationNamesResolved { get; private set; }
        public int LocationKeywordSubrecords { get; private set; }
        public int LocationKeywordItems { get; private set; }
        public int TopicInfoSubrecords { get; private set; }
        public int TopicInfoItems { get; private set; }
        public int TopicInfoEmpty { get; private set; }
        public int RecipeComponentSubrecords { get; private set; }
        public int RecipeComponentItems { get; private set; }
        public int StringsOnlyInAnotherTable { get; private set; }
        public int LensRecordDnam { get; private set; }
        public int LensSpriteDnam { get; private set; }

        public void Add(PluginRecordStream.Record record, IReadOnlyList<DecodedNode> tree,
            LocalizedStringTables? tables)
        {
            var type = record.Signature;
            Records[type] = Records.GetValueOrDefault(type) + 1;
            foreach (var sub in record.Subrecords)
            {
                var key = (type, sub.Signature, sub.Data.Length);
                SubrecordSizes[key] = SubrecordSizes.GetValueOrDefault(key) + 1;
                if (sub.Signature == "BFCB")
                {
                    ComponentBlocks++;
                }
            }

            switch (type)
            {
                case "GMST":
                    CountGameSetting(tree, tables);
                    break;
                case "LCTN":
                    LocationDataWithLevels += tree.Count(n => n.Signature == "DATA" && Find(n, "Min Level") is not null &&
                                                              Find(n, "Max Level") is not null);
                    LocationNamesResolved += tree.Count(n => n.Signature == "FULL" && n.RawValue is uint id && id != 0 &&
                                                             tables?.Resolve(id, LStringKind.Strings) is not null);
                    foreach (var keywords in All(tree).Where(n => n.Signature == "KWDA"))
                    {
                        LocationKeywordSubrecords++;
                        LocationKeywordItems += keywords.Children.Count;
                    }

                    break;
                case "DIAL":
                    foreach (var infos in tree.Where(n => n.Signature == "TIFL"))
                    {
                        TopicInfoSubrecords++;
                        TopicInfoItems += infos.Children.Count;
                        TopicInfoEmpty += infos.Children.Count == 0 ? 1 : 0;
                    }

                    break;
                case "COBJ":
                    foreach (var components in tree.Where(n => n.Signature == "FVPA"))
                    {
                        RecipeComponentSubrecords++;
                        RecipeComponentItems += components.Children.Count;
                    }

                    break;
                case "LENS":
                    LensRecordDnam += tree.Count(n => n.Signature == "DNAM");
                    LensSpriteDnam += All(tree).Count(n => n.Signature == "DNAM") - tree.Count(n => n.Signature == "DNAM");
                    break;
            }

            foreach (var node in All(tree).Where(n => n.StringTable is not null && n.RawValue is uint id && id != 0))
            {
                var id = (uint)node.RawValue!;
                var chosen = node.StringTable!.Value;
                StringsByTable[chosen.ToString()] = StringsByTable.GetValueOrDefault(chosen.ToString()) + 1;
                if (tables is not null && tables.Resolve(id, chosen) is null &&
                    Enum.GetValues<LStringKind>().Any(other => other != chosen && tables.Resolve(id, other) is not null))
                {
                    StringsOnlyInAnotherTable++;
                }
            }
        }

        private void CountGameSetting(IReadOnlyList<DecodedNode> tree, LocalizedStringTables? tables)
        {
            var editorId = tree.FirstOrDefault(n => n.Signature == "EDID")?.Value;
            if (editorId is not { Length: > 0 })
            {
                return;
            }

            GmstPrefixes[editorId[0]] = GmstPrefixes.GetValueOrDefault(editorId[0]) + 1;
            if (editorId[0] != 's' || tree.FirstOrDefault(n => n.Signature == "DATA") is not { } data)
            {
                return;
            }

            if (data.RawValue is uint id && id == 0)
            {
                GmstStringsZero++;
            }
            else if (data.RawValue is uint nonzero && tables?.Resolve(nonzero, LStringKind.Strings) is not null &&
                     data.StringTable == LStringKind.Strings)
            {
                GmstStringsResolved++;
            }
        }

        private static IEnumerable<DecodedNode> All(IEnumerable<DecodedNode> nodes)
        {
            foreach (var node in nodes)
            {
                yield return node;
                foreach (var child in All(node.Children))
                {
                    yield return child;
                }
            }
        }

        private static DecodedNode? Find(DecodedNode node, string label)
        {
            return All([node]).FirstOrDefault(n => n.Label == label);
        }
    }
}

using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Nested localized strings over retail plugins (NG-LSTRINGS): every decoded node that names a string table is
///     listed as <c>record, subrecord, FormID, id, table, outcome</c>, sorted, and the SHA-256 of those lines is pinned
///     with the per-table counts. Each plugin is loaded alone, so each record resolves against its own plugin's tables,
///     as Fallout4.exe resolves them (claims R3, R4).
///     <para>
///         The figures were first the review's reachable pins (review/design/pins_reachable.json), with the lstring
///         pairs the decoder did not reach (QUST CNAM, INNR WNAM, Fallout 76 QUST PEWR: open item O-9) counted apart
///         as raw nodes. Since QUEST-LOG-NESTED the decoder walks a group's unsigned arrays in Skyrim, Fallout 4 and
///         Fallout 76, so those pairs resolve and no lstring pair stays raw (the raw count pins 0). The new figures
///         were predicted by an emulation of the decoder's walk over the generated schemas (QUEST-LOG-NESTED
///         tools/lstrings.py, measure/lstrings-*.txt), which reproduces the four earlier pins exactly under the old
///         walk; not from a run of BMT: on a failure the test prints the per-pair counts, to compare with those files.
///     </para>
///     <para>
///         Each pin names its plugin and string tables by size and SHA-256 and skips on another file (a Steam depot
///         update; the tables through <see cref="StringTableIdentity" />, shared with QuestLogEntriesRetailTests), so
///         only the pinned files can fail the counts. Three controls re-resolve the walked ids: the kind by signature
///         (it changes shown texts on the Fallout 4, Fallout 76 and Update.esm pins; on the Skyrim.esm quest pins it
///         reads FULL, NNAM and CNAM as the rule does, so there it pins 0 and does not discriminate), for an override
///         record the master's tables (read alone through <see cref="LocalizedStringTables.TryLoad" />; the master
///         itself is not loaded), and the quest log entries (QUST CNAM) read from .STRINGS, the table every other
///         nested lstring reads, which changes every log entry's text.
///         GMST is excluded from this test (owner call 7.5): its DATA is a union that Skyrim, Fallout 4 and Fallout 76
///         decode by xEdit's decider (Fallout4GameSettingDecodeTests, Fallout4PackageTopicRetailTests and
///         SkyrimGameSettingDecodeTests pin those string settings). SeventySix.esm needs about 9 GB to load and is not
///         pinned here (its 2,841 log entries, 161 PEWR and 1,643 INNR WNAM were measured outside BMT: QUEST-LOG-NESTED
///         measure/lstrings-seventysix-qust-innr.txt). Skyrim.esm and its Xbox 360 master are pinned on their quests
///         only; the two give the same lines (the console's ids are big-endian, its tables the PC's).
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public class LocalizedNestedStringRetailTests
{
    private static readonly Pin Fallout4Master = new(
        "Fallout4.esm", BethesdaGame.Fallout4, RealAssetPaths.Masters.Fallout4,
        330_776_576, "a3fa1e66d75f80f33f864bf471d25b27f48c1cdbb97acb55c4df83b64ccee1d9",
        StringTableIdentity.Fallout4,
        ["MESG", "LSCR", "DOOR", "BOOK", "QUST", "INNR"],
        new Counts(7993, 4909, 2317, 0, 767, 0), 0,
        "a5d7c2fb8647a98398f306bc4df65260180fe94fa08a156d89fd48727e627621", 359, null, 921,
        [
            new Text("MESG", 0x0024A41E, "FULL", 0x00036CB7, LStringKind.Strings, "Weapon Paint Job - Enclave"),
            new Text("MESG", 0x0024A41D, "FULL", 0x00036CB9, LStringKind.Strings, "Armor Paint Job - Enclave"),
            new Text("LSCR", 0x00249C70, "DESC", 0x00036497, LStringKind.Strings,
                "Grown attached to a weapon? Give it a custom name at any Weapons Workbench."),
            new Text("DOOR", 0x00035E81, "CNAM", 0x0003424A, LStringKind.Strings, "Open"),
            // MQ103's first log entry (stage 10) and dn_VaultSuit's first name: lstrings the decoder reaches since
            // QUEST-LOG-NESTED.
            new Text("QUST", 0x000229E5, "CNAM", 0x0002CA1E, LStringKind.DlStrings,
                "Diamond City is the largest settlement in the Commonwealth. It's the best place to begin the search " +
                "for Shaun."),
            new Text("INNR", 0x0023C063, "WNAM", 0x00034EDF, LStringKind.Strings, "Insulated")
        ]);

    private static readonly Pin DlcRobot = new(
        "DLCRobot.esm", BethesdaGame.Fallout4, () => RealAssetPaths.SteamGameFile("Fallout 4", @"Data\DLCRobot.esm"),
        8_011_568, "465b904603caf18cdde9f721f82cd82b6414f2d33b4f5275f19e7ea455bf641e",
        new StringTableIdentity.Tables("0e9e8f735fc17db30e65db7aeea081dafa1efb3519bf9f5fef9933c22771a5d5",
            "4af412e4f4a3e90a740cd3cdba5d229180479919798ca04a3d2ccdbed70d6c65",
            "dc005718ed68aa161763dd06f0ccb6e00661098f2768a45d70c6a490175a5cdd"),
        null,
        new Counts(8168, 3574, 680, 2547, 1366, 1), 0,
        "910dfe31ee5d2652720cc20f744ff476f90cd5511433a88c5a1d40436d40da1d", 6,
        new MasterControl(RealAssetPaths.Masters.Fallout4, StringTableIdentity.Fallout4, 51), 46,
        [
            new Text("INFO", 0x01002C5B, "NAM1", 0x00001F90, LStringKind.IlStrings,
                "LOOKUP FAILED! (.ILSTRINGS 0x00001F90)"),
            // An override of a Fallout4.esm keyword: its own table says "Top Slot", the master's "Yellow 1".
            new Text("KYWD", 0x00047E2C, "FULL", 0x00000281, LStringKind.Strings, "Top Slot")
        ]);

    private static readonly Pin Nw = new(
        "NW.esm", BethesdaGame.Fallout76, () => RealAssetPaths.SteamGameFile("Fallout76", @"Data\NW.esm"),
        28_614_294, "c2cc8098cc011abf8589b78898b7ed9ea9a33ad85b1b8320f8bf54ed571fd5cd",
        StringTableIdentity.Fallout76Nw,
        null,
        new Counts(46738, 44303, 323, 1, 2093, 18), 0,
        "98987dad8e541432a8d4467a8f2ee0fc1c498a469e0c40963dd99c0002be7989", 14,
        new MasterControl(RealAssetPaths.Masters.SeventySix,
            new StringTableIdentity.Tables("6101571c6e67e860d6467267d53df4655bbcc3d6bca3c7065698511392c33f94",
                "46075a073b2dc471fdab1910e3e30fc4ad2a51ab932f926f0e626b659fade83f",
                "4710a5808d386a938d82da10cffed8a04c58518fec165558b3cfaeb53400465d"), 273), 230,
        [
            // QUST NAM1 is .STRINGS in Fallout 76 (the kind by signature reads it from .ILSTRINGS).
            new Text("QUST", 0x00002315, "NAM1", 0x00040EFD, LStringKind.Strings,
                "Find the uplink that Madigan failed to set up."),
            // The same quest's first log entry (stage 50), reached since QUEST-LOG-NESTED.
            new Text("QUST", 0x00002315, "CNAM", 0x00040EEE, LStringKind.DlStrings,
                "I discovered an old bunker in the Mire. When I entered, a voice recording came over an intercom " +
                "system. I should listen to it and find out what the creator was up to."),
            // The December 11, 2026 update overrides nine SeventySix.esm races; their FULL and SNAM ids are the
            // master's (this one is "Dog" in its table) and not in the plugin's own, so all 18 show the engine's lookup
            // failure.
            new Text("RACE", 0x0077D825, "FULL", 0x6102BC03, LStringKind.Strings,
                "LOOKUP FAILED! (.STRINGS 0x6102BC03)")
        ]);

    private static readonly Pin Update = new(
        "Update.esm", BethesdaGame.Skyrim, () => RealAssetPaths.SteamGameFile("Skyrim", @"Data\Update.esm"),
        1_518_686, "b033d2820f129af34b134b79b925318cbc48dd5510a58aaee9d5de2e0b0ba0f4",
        new StringTableIdentity.Tables("c4f94af29699c3f47f26bc2dea68d5232ee9aa058a9720ba8012935e2d5a86a1",
            "745ae03f1b3fc788b8fe2106c3b6b6fdc6150390fdc1bc0829eefbd9d5b3719d",
            "235f619b9272ebae3b36f91cffc0616626ea766f008fdb8ef274941a25a672bb"),
        null,
        new Counts(1050, 645, 198, 122, 85, 0), 0,
        "5cc454bb3a6bbb0631e039184a8d286b4fb90d547abe0a4b98a8ae14aba07586", 3,
        new MasterControl(RealAssetPaths.Masters.Skyrim, StringTableIdentity.Skyrim, 4), 155,
        [
            new Text("INFO", 0x00092A41, "NAM1", 0x0000B34D, LStringKind.IlStrings,
                "You'll never see the sun again. No one escapes Cidhna Mine. No one."),
            new Text("LSCR", 0x0010D656, "DESC", 0x00011C2C, LStringKind.Strings,
                "Those with the blood of a werewolf can never gain resting bonuses from sleeping.")
        ]);

    // Skyrim.esm's quests (QUEST-LOG-NESTED): FULL, the objectives' NNAM and the 771 log entries (CNAM), all resolved.
    // The kind by signature reads all three as the rule does (0 changes); the log entry control changes 771.
    private static readonly Text[] SkyrimQuestTexts =
    [
        new Text("QUST", 0x00029940, "CNAM", 0x00011838, LStringKind.DlStrings,
            "I will help General Tullius quell the Stormcloak rebellion and reunite Skyrim by restoring Imperial " +
            "control."),
        new Text("QUST", 0x000934FB, "CNAM", 0x0000255E, LStringKind.DlStrings,
            "I have killed Astrid, the leader of the Dark Brotherhood. I should report her death to a guard."),
        new Text("QUST", 0x0010D9F4, "NNAM", 0x00011E06, LStringKind.Strings, "Retrieve your posessions")
    ];

    private static readonly Pin SkyrimMaster = new(
        "Skyrim.esm", BethesdaGame.Skyrim, RealAssetPaths.Masters.Skyrim,
        249_371_467, "bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed",
        StringTableIdentity.Skyrim,
        ["QUST"],
        new Counts(3509, 2727, 771, 0, 11, 0), 0,
        "9e85f8b4dde7af567b365ac960182ff7b8a08e9f16059afb8c9cefe8d7ec8556", 0, null, 771, SkyrimQuestTexts);

    // The Xbox 360 master: its ids big-endian (read in the plugin's order), its tables in Skyrim - Interface.bsa and
    // byte-identical to the PC's loose ones (QUEST-LOG-NESTED measure/identity.txt), so its lines are the PC's.
    private static readonly Pin SkyrimXbox360Master = new(
        "Skyrim.esm (Xbox 360)", BethesdaGame.Skyrim, RealAssetPaths.Consoles.SkyrimX360Master,
        356_830_925, "726e4e760dcddf9a7e2abe8d6a5c0460da6648e9f449cf6e471c7f4bd20777b5",
        StringTableIdentity.Skyrim,
        ["QUST"],
        new Counts(3509, 2727, 771, 0, 11, 0), 0,
        "9e85f8b4dde7af567b365ac960182ff7b8a08e9f16059afb8c9cefe8d7ec8556", 0, null, 771, SkyrimQuestTexts);

    [Fact]
    public Task Fallout4Esm_SixRecordTypes_MatchThePin()
    {
        return RunAsync(Fallout4Master);
    }

    [Fact]
    public Task DlcRobot_MatchesThePin()
    {
        return RunAsync(DlcRobot);
    }

    [Fact]
    public Task Fallout76Nw_MatchesThePin()
    {
        return RunAsync(Nw);
    }

    [Fact]
    public Task SkyrimUpdate_MatchesThePin()
    {
        return RunAsync(Update);
    }

    [Fact]
    public Task SkyrimEsm_Quests_MatchThePin()
    {
        return RunAsync(SkyrimMaster);
    }

    [Fact]
    public Task SkyrimXbox360Esm_Quests_MatchThePin()
    {
        return RunAsync(SkyrimXbox360Master);
    }

    private static async Task RunAsync(Pin pin)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = pin.Resolve();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(pin.Plugin));
        var (size, sha256) = PluginIdentity(path);
        Assert.SkipWhen(size != pin.Size || !string.Equals(sha256, pin.Sha256, StringComparison.Ordinal),
            $"{path} is not the pinned file ({pin.Size:N0} B, {pin.Sha256}); the pin needs re-measuring.");
        var tables = StringTableIdentity.Of(path);
        Assert.SkipWhen(tables != pin.Tables,
            $"{pin.Plugin}'s string tables are not the pinned ones ({tables}); the pin needs re-measuring.");

        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var schema = EsmSchemas.IndexForGame(pin.Game);
        Assert.NotNull(schema);

        var lines = new List<string>();
        var perPair = new SortedDictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawPairNodes = 0;
        var walked = new List<(string Record, string Signature, uint FormId, uint Id, LStringKind Kind)>();
        var texts = new Dictionary<(string, uint, string), DecodedNode>();
        foreach (var record in result.Records.GenericRecords)
        {
            if ((pin.Types is { } types && !types.Contains(record.RecordType)) ||
                record.RecordType == "GMST" ||
                record.DecodedTree is not { } tree)
            {
                continue;
            }

            var lstringSignatures = new HashSet<string>(StringComparer.Ordinal);
            if (schema.TryGetValue(record.RecordType, out var def))
            {
                lstringSignatures.UnionWith(SignedLStrings(def.Members));
            }

            foreach (var node in Walk(tree))
            {
                if (node.IsRaw && node.Signature is { } rawSignature && lstringSignatures.Contains(rawSignature))
                {
                    rawPairNodes++;
                    Tally(perPair, $"{record.RecordType} {rawSignature}", "raw");
                    continue;
                }

                if (node.StringTable is not { } kind)
                {
                    continue;
                }

                Assert.True(node.Signature is not null,
                    $"{record.RecordType} {record.FormId:X8}: a node names a table but no signature");
                var id = Assert.IsType<uint>(node.RawValue);
                var outcome = Outcome(id, node.Value, kind);
                var tally = outcome == "Resolved" ? kind.ToString() : outcome;
                lines.Add($"{record.RecordType}\t{node.Signature}\t{record.FormId:X8}\t{id:X8}\t{kind}\t{outcome}\n");
                Tally(perPair, $"{record.RecordType} {node.Signature}", tally);
                counts[tally] = counts.GetValueOrDefault(tally) + 1;
                walked.Add((record.RecordType, node.Signature!, record.FormId, id, kind));
                texts.TryAdd((record.RecordType, record.FormId, node.Signature!), node);
            }
        }

        lines.Sort(StringComparer.Ordinal);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines))));
        var observed = new Counts(lines.Count, counts.GetValueOrDefault("Strings"),
            counts.GetValueOrDefault("DlStrings"), counts.GetValueOrDefault("IlStrings"),
            counts.GetValueOrDefault("Empty"), counts.GetValueOrDefault("NotFound"));
        var report = string.Join("\n", perPair.Select(pair => $"  {pair.Key}: " + string.Join(", ",
            pair.Value.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key} {kv.Value}"))));
        Assert.True(observed == pin.Counts && rawPairNodes == pin.RawPairNodes && digest == pin.Digest,
            $"{pin.Plugin}: {observed}, raw lstring-pair nodes {rawPairNodes}, sha256 {digest}; pinned {pin.Counts}, " +
            $"raw {pin.RawPairNodes}, {pin.Digest}. Per pair:\n{report}");

        foreach (var text in pin.Texts)
        {
            Assert.True(texts.TryGetValue((text.Record, text.FormId, text.Signature), out var node),
                $"{text.Record} {text.FormId:X8} {text.Signature}: no node names a table");
            Assert.Equal(text.Id, node.RawValue);
            Assert.Equal(text.Kind, node.StringTable);
            Assert.Equal(text.Value, node.Value);
        }

        // Control 1: the kind by signature changes this many shown texts (nonzero, so discriminating, on the Fallout 4,
        // Fallout 76 and Update.esm pins; 0 on the Skyrim.esm quest pins: a pin there, not a falsifier).
        var own = LocalizedStringTables.TryLoad(path) ??
                  throw new InvalidOperationException(pin.Plugin + ": its string tables did not load");
        var bySignature = walked.Count(value =>
            !string.Equals(own.Resolve(value.Id, BySignature(value.Signature)), own.Resolve(value.Id, value.Kind),
                StringComparison.Ordinal));
        Assert.Equal(pin.SignatureNearMiss, bySignature);

        // Control 2: resolving an override record's ids against its master's tables changes this many.
        if (pin.Master is { } master)
        {
            var masterPath = master.Resolve();
            Assert.SkipWhen(masterPath is null, RealAssetPaths.SkipMessage("the master of " + pin.Plugin));
            var masterTables = StringTableIdentity.Of(masterPath);
            Assert.SkipWhen(masterTables != master.Tables,
                $"the master's string tables are not the pinned ones ({masterTables}); the control needs re-measuring.");
            var masterStrings = LocalizedStringTables.TryLoad(masterPath) ??
                                throw new InvalidOperationException(masterPath + ": its string tables did not load");
            var byMaster = walked.Count(value => value.FormId >> 24 == 0 &&
                                                 !string.Equals(masterStrings.Resolve(value.Id, value.Kind),
                                                     own.Resolve(value.Id, value.Kind), StringComparison.Ordinal));
            Assert.Equal(master.NearMiss, byMaster);
        }

        // Control 3 (QUEST-LOG-NESTED): a quest log entry read from .STRINGS, the table every other nested lstring
        // reads, changes this many shown texts (every log entry of the pinned plugins, measured).
        var logEntries = walked.Count(value => value.Record == "QUST" && value.Signature == "CNAM" &&
                                               !string.Equals(own.Resolve(value.Id, LStringKind.Strings),
                                                   own.Resolve(value.Id, value.Kind), StringComparison.Ordinal));
        Assert.Equal(pin.LogEntryNearMiss, logEntries);
    }

    private static void Tally(SortedDictionary<string, Dictionary<string, int>> perPair, string pair, string tally)
    {
        if (!perPair.TryGetValue(pair, out var row))
        {
            row = new Dictionary<string, int>(StringComparer.Ordinal);
            perPair[pair] = row;
        }

        row[tally] = row.GetValueOrDefault(tally) + 1;
    }

    private static string Outcome(uint id, string? value, LStringKind kind)
    {
        if (id == 0)
        {
            return "Empty";
        }

        return value == LStringFieldKinds.NotFoundDisplay(id, kind) ? "NotFound" : "Resolved";
    }

    private static IEnumerable<DecodedNode> Walk(IReadOnlyList<DecodedNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Walk(node.Children))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<string> SignedLStrings(IEnumerable<MemberDef> members)
    {
        foreach (var member in members)
        {
            switch (member)
            {
                case FieldDef { Type: PrimType.LString, Signature: { Length: 4 } signature }:
                    yield return signature;
                    break;
                case StructDef structDef:
                    foreach (var nested in SignedLStrings(structDef.Members))
                    {
                        yield return nested;
                    }

                    break;
                case ArrayDef array:
                    foreach (var nested in SignedLStrings([array.Element]))
                    {
                        yield return nested;
                    }

                    break;
                case UnionDef union:
                    foreach (var nested in SignedLStrings(union.Variants))
                    {
                        yield return nested;
                    }

                    break;
            }
        }
    }

    private static LStringKind BySignature(string signature)
    {
        return signature switch
        {
            "DESC" or "CNAM" => LStringKind.DlStrings,
            "NAM1" => LStringKind.IlStrings,
            _ => LStringKind.Strings
        };
    }

    private static (long Size, string Sha256) PluginIdentity(string path)
    {
        using var stream = File.OpenRead(path);
        return (stream.Length, Convert.ToHexStringLower(SHA256.HashData(stream)));
    }

    private sealed record Counts(int Values, int Strings, int DlStrings, int IlStrings, int Empty, int NotFound);

    private sealed record Text(string Record, uint FormId, string Signature, uint Id, LStringKind Kind, string Value);

    private sealed record MasterControl(Func<string?> Resolve, StringTableIdentity.Tables Tables, int NearMiss);

    private sealed record Pin(
        string Plugin,
        BethesdaGame Game,
        Func<string?> Resolve,
        long Size,
        string Sha256,
        StringTableIdentity.Tables Tables,
        IReadOnlyCollection<string>? Types,
        Counts Counts,
        int RawPairNodes,
        string Digest,
        int SignatureNearMiss,
        MasterControl? Master,
        int LogEntryNearMiss,
        IReadOnlyList<Text> Texts);
}

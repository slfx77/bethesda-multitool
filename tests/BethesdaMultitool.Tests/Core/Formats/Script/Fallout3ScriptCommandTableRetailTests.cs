using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Script;

/// <summary>
///     Retail controls for Fallout 3's own script command table (FO3-IDENTITY R3). The masters are the staged builds:
///     Sample/Builds/Fallout 3 (2026-2-15, Steam - Final) (its Fallout3.esm is the installed one byte for byte) and
///     Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final), the files the verifier measured (not the installed
///     New Vegas master, a different file). On Fallout 3's own data the two tables are expected to decode identically
///     (Inferred from C13: every differing command's site stores one parameter, and no SCDA holds an FNV-only opcode;
///     and from D-6 and the design review: no SCTX names a moved console command; no SCDA scan looked for console opcodes
///     0x0138-0x01CC), which the first test measures; the controls that do discriminate are New Vegas's: it compiles
///     EnableFastTravel and AddPerk with more parameters than Fallout 3's table holds, holds FNV-only opcode
///     candidates and uses condition functions Fallout 3 has no callback for. The site and condition counts repeat the
///     verifier's own raw walk (verify/s22_scpt.py) exactly, so a different count fails rather than being tuned.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout3ScriptCommandTableRetailTests
{
    /// <summary>The verifier's 19 record types for the CTDA census (s22_scpt.py).</summary>
    private static readonly HashSet<string> ConditionRecordTypes =
    [
        "SCPT", "INFO", "QUST", "PACK", "PERK", "MGEF", "IDLE", "NOTE", "CPTH", "MESG", "TERM", "RCPE", "CHAL", "IMAD",
        "LSCR", "SCOL", "ALOC", "MUSC", "DIAL"
    ];

    /// <summary>The six shared commands whose parameter count differs between Fallout 3 and the FNV PC 1.4 binary (C13).</summary>
    private static readonly ushort[] DifferingCommands = [0x1111, 0x1176, 0x1186, 0x118E, 0x11A8, 0x11C1];

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public Fallout3ScriptCommandTableRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     Every compiled SCPT, INFO result script, PACK event script and TERM menu-item script of each Fallout 3 master
    ///     decompiles to the same text under Fallout 3's table and under New Vegas's. A difference fails and names the
    ///     script.
    /// </summary>
    [Theory]
    [InlineData("Fallout3.esm")]
    [InlineData("Anchorage.esm")]
    [InlineData("ThePitt.esm")]
    [InlineData("BrokenSteel.esm")]
    [InlineData("PointLookout.esm")]
    [InlineData("Zeta.esm")]
    public async Task Fallout3Masters_DecompileIdenticallyUnderEitherTable(string master)
    {
        var path = RealAssetPaths.Fallout3Builds.Steam2026(master);
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"the Fallout 3 build's {master}"));
        var records = (await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken)).Records;
        var fallout3 = ScriptFunctionTables.For(BethesdaGame.Fallout3);
        var newVegas = ScriptFunctionTables.For(BethesdaGame.FalloutNewVegas);

        var compiled = 0;
        var differences = new List<string>();
        void Compare(string owner, byte[]? bytecode, List<ScriptVariableInfo> variables, List<uint> references,
            bool bigEndian)
        {
            if (bytecode is not { Length: > 0 })
            {
                return;
            }

            compiled++;
            var underFallout3 = new ScriptDecompiler(variables, references, _ => null, bigEndian, owner, null, fallout3)
                .Decompile(bytecode);
            var underNewVegas = new ScriptDecompiler(variables, references, _ => null, bigEndian, owner, null, newVegas)
                .Decompile(bytecode);
            if (!string.Equals(underFallout3, underNewVegas, StringComparison.Ordinal))
            {
                differences.Add(owner);
            }
        }

        foreach (var script in records.Scripts)
        {
            Compare($"SCPT {script.FormId:X8} {script.EditorId}", script.CompiledData, script.Variables,
                script.ReferencedObjects, script.IsBigEndianBytecode);
        }

        foreach (var info in records.Dialogues)
        {
            foreach (var result in info.ResultScripts)
            {
                Compare($"INFO {info.FormId:X8}", result.CompiledData, result.Variables, result.ReferencedObjects,
                    result.IsBigEndianBytecode);
            }
        }

        foreach (var package in records.Packages)
        {
            foreach (var action in new[] { package.OnBegin, package.OnEnd, package.OnChange })
            {
                foreach (var result in action?.Scripts ?? new List<DialogueResultScript>())
                {
                    Compare($"PACK {package.FormId:X8}", result.CompiledData, result.Variables,
                        result.ReferencedObjects, result.IsBigEndianBytecode);
                }
            }
        }

        foreach (var terminal in records.Terminals)
        {
            foreach (var item in terminal.MenuItems)
            {
                Compare($"TERM {terminal.FormId:X8}", item.CompiledData, item.Variables, item.ReferencedObjects,
                    item.IsBigEndianBytecode);
            }
        }

        Assert.True(compiled > 0, $"{master} holds no compiled script.");
        Assert.True(differences.Count == 0,
            $"{differences.Count} of {compiled} scripts in {master} decompile differently: {string.Join(", ", differences.Take(20))}");
    }

    /// <summary>
    ///     The discriminating control. Over every SCPT whose SCTX names a differing command (whole word, case folded),
    ///     the SCDA byte sites of that opcode (little-endian, a length of 2..64 and a stored count of at most 4) store
    ///     one parameter in Fallout3.esm and up to three in FalloutNV.esm, where Fallout 3's table declares one.
    /// </summary>
    [Fact]
    public void FalloutNewVegas_StoresCountsTheFo3TableCannotHold()
    {
        var fallout3Path = RealAssetPaths.Fallout3Builds.Steam2026();
        var newVegasPath = RealAssetPaths.NewVegasBuilds.Steam2022();
        Assert.SkipUnless(fallout3Path is not null, RealAssetPaths.SkipMessage("the Fallout 3 build's Fallout3.esm"));
        Assert.SkipUnless(newVegasPath is not null, RealAssetPaths.SkipMessage("the 2022 New Vegas build's FalloutNV.esm"));
        var fallout3 = ScriptFunctionTables.For(BethesdaGame.Fallout3);

        var fo3 = ScanSites(File.ReadAllBytes(fallout3Path), fallout3);
        var fnv = ScanSites(File.ReadAllBytes(newVegasPath), fallout3);

        Assert.Equal(1257, fo3.ScriptCount);
        Assert.Equal(2576, fnv.ScriptCount);
        AssertSites(fo3, "AddPerk", 4, 4, (1, 4));
        AssertSites(fo3, "RemovePerk", 3, 3, (1, 3));
        AssertSites(fo3, "IsLimbGone", 15, 1, (1, 15));
        AssertSites(fo3, "HasPerk", 10, 10, (1, 10));
        AssertSites(fo3, "EnableFastTravel", 2, 1, (1, 2));
        Assert.Equal(5, fo3.Sites.Count);
        AssertSites(fnv, "EnableFastTravel", 43, 33, (1, 33), (2, 4), (3, 6));
        AssertSites(fnv, "AddPerk", 45, 26, (1, 44), (2, 1));
        AssertSites(fnv, "RemovePerk", 90, 17, (1, 90));
        AssertSites(fnv, "HasPerk", 41, 39, (1, 41));
        AssertSites(fnv, "IsLimbGone", 7, 4, (1, 7));
        Assert.Equal(5, fnv.Sites.Count);

        // The property that matters: New Vegas stores counts Fallout 3's own definitions cannot hold.
        var fastTravel = fallout3.Get(0x1111)!;
        var addPerk = fallout3.Get(0x1176)!;
        Assert.Single(fastTravel.Params);
        Assert.Single(addPerk.Params);
        Assert.Contains(fnv.Sites["EnableFastTravel"], site => site.Count > fastTravel.Params.Length);
        Assert.Contains(fnv.Sites["AddPerk"], site => site.Count > addPerk.Params.Length);
        Assert.All(fo3.Sites.Values.SelectMany(sites => sites), site => Assert.Equal(1, site.Count));

        // FNV-only opcodes 0x1238-0x127F (the FNV PC 1.4 binary's 72): no candidate site in Fallout 3, 914 in New Vegas.
        Assert.Equal(0, fo3.FnvOnlyCandidates);
        Assert.Equal(914, fnv.FnvOnlyCandidates);
    }

    /// <summary>
    ///     CTDA function indices 0x01A4 GetObjectiveCompleted, 0x01A5 GetObjectiveDisplayed and 0x01CE IsPlayerTagSkill
    ///     carry a condition callback in New Vegas only (C13): Fallout3.esm never uses them, FalloutNV.esm uses the first
    ///     two (and not the third) over the verifier's 19 record types.
    /// </summary>
    [Fact]
    public void Fallout3Conditions_NeverUseFnvOnlyConditionFunctions()
    {
        var fallout3Path = RealAssetPaths.Fallout3Builds.Steam2026();
        var newVegasPath = RealAssetPaths.NewVegasBuilds.Steam2022();
        Assert.SkipUnless(fallout3Path is not null, RealAssetPaths.SkipMessage("the Fallout 3 build's Fallout3.esm"));
        Assert.SkipUnless(newVegasPath is not null, RealAssetPaths.SkipMessage("the 2022 New Vegas build's FalloutNV.esm"));
        ushort[] fnvOnly = [0x01A4, 0x01A5, 0x01CE];
        foreach (var index in fnvOnly)
        {
            Assert.Null(ScriptFunctionTables.For(BethesdaGame.Fallout3).GetConditionFunction(index));
            Assert.NotNull(ScriptFunctionTables.For(BethesdaGame.FalloutNewVegas).GetConditionFunction(index));
        }

        var (fo3Total, fo3Uses) = CountConditions(File.ReadAllBytes(fallout3Path), fnvOnly);
        var (fnvTotal, fnvUses) = CountConditions(File.ReadAllBytes(newVegasPath), fnvOnly);

        Assert.Equal(51250, fo3Total);
        Assert.Equal(67498, fnvTotal);
        Assert.Equal(new[] { 0, 0, 0 }, fo3Uses);
        Assert.Equal(new[] { 1050, 792, 0 }, fnvUses);
    }

    private static void AssertSites(SiteScan scan, string command, int sites, int scripts,
        params (int Count, int Sites)[] byCount)
    {
        Assert.True(scan.Sites.ContainsKey(command), $"no {command} site");
        var found = scan.Sites[command];
        Assert.Equal(sites, found.Count);
        Assert.Equal(scripts, found.Select(site => site.FormId).Distinct().Count());
        var counts = found.GroupBy(site => site.Count).OrderBy(group => group.Key)
            .Select(group => (group.Key, group.Count())).ToArray();
        Assert.Equal(byCount, counts);
    }

    private static SiteScan ScanSites(byte[] data, ScriptFunctionSet fallout3)
    {
        var commands = DifferingCommands.Select(opcode => (Opcode: opcode, Name: fallout3.Get(opcode)!.Name)).ToArray();
        var patterns = commands.ToDictionary(
            command => command.Opcode,
            command => new Regex("(?<![a-z0-9_])" + Regex.Escape(command.Name.ToLowerInvariant()) + "(?![a-z0-9_])",
                RegexOptions.CultureInvariant));
        var sites = new Dictionary<string, List<Site>>(StringComparer.Ordinal);
        var scripts = 0;
        var fnvOnly = 0;
        foreach (var record in RawRecords(data, new HashSet<string>(StringComparer.Ordinal) { "SCPT" }))
        {
            scripts++;
            var sourceText = Latin1Lower(record.Concat("SCTX"));
            var bytecode = record.Concat("SCDA");
            foreach (var (opcode, name) in commands)
            {
                if (!patterns[opcode].IsMatch(sourceText))
                {
                    continue;
                }

                foreach (var position in NonOverlappingMatches(bytecode, opcode))
                {
                    if (position + 6 <= bytecode.Length)
                    {
                        var length = BinaryPrimitives.ReadUInt16LittleEndian(bytecode.AsSpan(position + 2));
                        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytecode.AsSpan(position + 4));
                        if (length is >= 2 and <= 64 && count <= 4)
                        {
                            if (!sites.TryGetValue(name, out var list))
                            {
                                sites[name] = list = [];
                            }

                            list.Add(new Site(record.FormId, count));
                        }
                    }
                }
            }

            for (var opcode = 0x1238; opcode <= 0x127F; opcode++)
            {
                foreach (var position in NonOverlappingMatches(bytecode, (ushort)opcode))
                {
                    if (position > 0 && position + 6 <= bytecode.Length)
                    {
                        var length = BinaryPrimitives.ReadUInt16LittleEndian(bytecode.AsSpan(position + 2));
                        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytecode.AsSpan(position + 4));
                        if (length is >= 2 and <= 64 && count <= 4)
                        {
                            fnvOnly++;
                        }
                    }
                }
            }
        }

        return new SiteScan(scripts, sites, fnvOnly);
    }

    private static (int Total, int[] Uses) CountConditions(byte[] data, ushort[] indices)
    {
        var total = 0;
        var uses = new int[indices.Length];
        foreach (var record in RawRecords(data, ConditionRecordTypes))
        {
            foreach (var (signature, payload) in record.Subrecords)
            {
                if (signature != "CTDA" || payload.Length < 12)
                {
                    continue;
                }

                total++;
                var function = (ushort)(BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(8)) & 0xFFFF);
                var slot = Array.IndexOf(indices, function);
                if (slot >= 0)
                {
                    uses[slot]++;
                }
            }
        }

        return (total, uses);
    }

    /// <summary>The byte offsets of the opcode's little-endian pair, each search resuming after the previous match.</summary>
    private static IEnumerable<int> NonOverlappingMatches(byte[] bytecode, ushort opcode)
    {
        var low = (byte)(opcode & 0xFF);
        var high = (byte)(opcode >> 8);
        for (var position = 0; position + 1 < bytecode.Length;)
        {
            if (bytecode[position] == low && bytecode[position + 1] == high)
            {
                yield return position;
                position += 2;
            }
            else
            {
                position++;
            }
        }
    }

    private static string Latin1Lower(byte[] bytes)
    {
        return Encoding.Latin1.GetString(bytes).ToLowerInvariant();
    }

    /// <summary>
    ///     A minimal little-endian FO3/FNV walk with the verifier's rules: every GRUP entered, every record of a wanted
    ///     type yielded (deleted ones included), a compressed body (flag 0x00040000) inflated after its 4-byte size, and
    ///     XXXX carrying the next subrecord's 32-bit length.
    /// </summary>
    private static IEnumerable<RawRecord> RawRecords(byte[] data, HashSet<string> wanted)
    {
        var stack = new Stack<(int Start, int End)>();
        stack.Push((0, data.Length));
        while (stack.Count > 0)
        {
            var (offset, end) = stack.Pop();
            while (offset < end)
            {
                var signature = Encoding.ASCII.GetString(data, offset, 4);
                var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
                if (signature == "GRUP")
                {
                    // Walk the group's body before the rest of this level, in file order.
                    stack.Push((offset + size, end));
                    stack.Push((offset + 24, offset + size));
                    break;
                }

                var bodyStart = offset + 24;
                offset += 24 + size;
                if (!wanted.Contains(signature))
                {
                    continue;
                }

                yield return ReadRecord(data, signature, bodyStart - 24, size);
            }
        }
    }

    private static RawRecord ReadRecord(byte[] data, string signature, int headerStart, int size)
    {
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(headerStart + 8));
        var formId = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(headerStart + 12));
        var body = data.AsSpan(headerStart + 24, size);
        var payload = (flags & 0x00040000) != 0 ? Inflate(body[4..]) : body.ToArray();
        return new RawRecord(signature, formId, Subrecords(payload));
    }

    private static byte[] Inflate(ReadOnlySpan<byte> compressed)
    {
        using var input = new MemoryStream(compressed.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    private static List<(string Signature, byte[] Payload)> Subrecords(byte[] payload)
    {
        var subrecords = new List<(string, byte[])>();
        uint? extended = null;
        for (var position = 0; position < payload.Length;)
        {
            var signature = Encoding.ASCII.GetString(payload, position, 4);
            var size = (int)BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(position + 4));
            position += 6;
            if (signature == "XXXX")
            {
                extended = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(position));
                position += size;
                continue;
            }

            if (extended is { } large)
            {
                size = (int)large;
                extended = null;
            }

            subrecords.Add((signature, payload.AsSpan(position, size).ToArray()));
            position += size;
        }

        return subrecords;
    }

    private sealed record RawRecord(string Signature, uint FormId, List<(string Signature, byte[] Payload)> Subrecords)
    {
        public byte[] Concat(string signature)
        {
            return Subrecords.Where(subrecord => subrecord.Signature == signature)
                .SelectMany(subrecord => subrecord.Payload).ToArray();
        }
    }

    private sealed record Site(uint FormId, int Count);

    private sealed record SiteScan(int ScriptCount, Dictionary<string, List<Site>> Sites, int FnvOnlyCandidates);
}

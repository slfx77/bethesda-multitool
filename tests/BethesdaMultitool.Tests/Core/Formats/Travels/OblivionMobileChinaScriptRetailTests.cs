using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the script, atlas and text readers on the two China J2ME builds of
///     Oblivion mobile, read from their JARs through the shared <see cref="ArchiveReader" />.
///     <para>
///         Every case 0 to 78 reads the same operands in the English, China 2007-9-20 and China 2007-9-10 interpreters, and
///         79 has a case only in China 2007-9-10 (Read in the javap listings); the tiling pinned here is the Measured
///         companion. The counts were Measured on 2026-11-11 by an independent Python mirror of the readers
///         (<c>TestOutput/mobile-20261111/OBL-CHINA/design/measure/</c>); the builds are fixed files, so they are exact.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileChinaScriptRetailTests
{
    /// <summary>
    ///     Every instruction the China 2007-9-10 scripts decode to, by opcode in ascending order: 65 opcodes, 3,971
    ///     instructions.
    /// </summary>
    private static readonly (byte Opcode, int Count)[] China0910OpcodeCensus =
    [
        (0, 1), (2, 398), (3, 43), (5, 1), (6, 1), (7, 2), (8, 31), (9, 6), (10, 5), (11, 232),
        (12, 31), (15, 282), (16, 5), (17, 122), (18, 120), (19, 167), (20, 9), (21, 88), (22, 92),
        (23, 177), (24, 3), (25, 20), (26, 101), (27, 14), (29, 36), (32, 28), (34, 283), (35, 1),
        (36, 33), (37, 75), (39, 87), (40, 64), (41, 64), (42, 70), (43, 1), (44, 1), (45, 11),
        (46, 9), (47, 7), (49, 40), (50, 105), (51, 44), (52, 15), (53, 167), (56, 25), (58, 53),
        (59, 8), (60, 1), (61, 1), (64, 18), (65, 1), (66, 1), (67, 50), (68, 143), (69, 33),
        (70, 20), (71, 40), (72, 291), (73, 31), (74, 31), (75, 25), (76, 93), (77, 1), (78, 12),
        (79, 1)
    ];

    /// <summary>The China 2007-9-10 definition blocks by kind.</summary>
    private static readonly Dictionary<OblivionMobileBlockKind, int> China0910BlockCensus = new()
    {
        [OblivionMobileBlockKind.ActorTemplate] = 23,
        [OblivionMobileBlockKind.Armor] = 41,
        [OblivionMobileBlockKind.Potion] = 10,
        [OblivionMobileBlockKind.Weapon] = 36,
        [OblivionMobileBlockKind.PlayerClass] = 8,
        [OblivionMobileBlockKind.Pickup] = 248,
        [OblivionMobileBlockKind.ShopStock] = 14,
        [OblivionMobileBlockKind.Spell] = 9,
        [OblivionMobileBlockKind.LevelGenerator] = 13,
        [OblivionMobileBlockKind.LootDrop] = 172
    };

    /// <summary>China 2007-9-20 per table: record count, lowest id, highest id (the English tables' figures).</summary>
    private static readonly (int Index, int Count, int MinId, int MaxId)[] China0920LangTables =
    [
        (0, 305, 1, 574), (1, 34, 43, 550), (2, 46, 57, 399), (3, 9, 98, 345),
        (4, 16, 106, 362), (5, 6, 217, 565), (6, 42, 220, 494), (7, 20, 235, 546),
        (8, 16, 245, 495), (9, 30, 255, 495), (10, 9, 264, 495), (11, 7, 270, 409),
        (12, 6, 275, 547)
    ];

    /// <summary>The first four instructions of China 2007-9-10 <c>end_16.scr</c> label 6: offset and mnemonic.</summary>
    private static readonly (int Offset, string Mnemonic)[] Akatosh0910 =
    [
        (609, "SPAWN"), (625, "TOGGLEINVULN"), (627, "SETWINGS"), (630, "SETATTR")
    ];

    /// <summary>
    ///     All 32 China 2007-9-10 scripts decode and tile their files exactly; every chunk ends in RET; the opcode and
    ///     block censuses match; every CALL names a label of its own script. Before this package <c>end_16.scr</c>
    ///     stopped the build at "unknown opcode 79 at byte 627".
    /// </summary>
    [Fact]
    public void China0910_EveryScriptDecodes_WithTheMeasuredCensuses()
    {
        var loaded = LoadEveryScript("2007-9-10");

        Assert.Equal(32, loaded.Count);
        var opcodes = new Dictionary<byte, int>();
        var blocks = new Dictionary<OblivionMobileBlockKind, int>();
        var calls = 0;
        foreach (var (name, bytes, script) in loaded)
        {
            var covered = 1
                          + OblivionMobileScript.LabelEntryLength * script.Labels.Count
                          + script.Blocks.Sum(b => b.Length)
                          + script.Chunks.Sum(c => OblivionMobileScript.MarkerLength + c.Length);
            Assert.Equal(bytes.Length, covered);
            Assert.Equal(bytes.Length, script.Size);

            foreach (var chunk in script.Chunks)
            {
                Assert.NotEmpty(chunk.Instructions);
                Assert.Equal(OblivionMobileScriptOpcodes.Return, chunk.Instructions[^1].Opcode);
            }

            foreach (var (opcode, count) in script.OpcodeCensus)
            {
                opcodes[opcode] = opcodes.GetValueOrDefault(opcode) + count;
            }

            foreach (var (kind, count) in script.BlockCensus)
            {
                blocks[kind] = blocks.GetValueOrDefault(kind) + count;
            }

            var ids = script.Labels.Select(l => l.Id).ToHashSet();
            foreach (var instruction in script.Chunks
                         .SelectMany(c => c.Instructions)
                         .Where(i => i.Opcode == OblivionMobileScriptOpcodes.Call))
            {
                calls++;
                var target = (byte)instruction.Operands[0].Value;
                Assert.True(ids.Contains(target), $"{name}: CALL {target} at byte {instruction.Offset} has no label.");
            }
        }

        Assert.Equal(China0910OpcodeCensus, opcodes.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));
        Assert.Equal(China0910BlockCensus.OrderBy(p => p.Key), blocks.OrderBy(p => p.Key));
        Assert.Equal(3_971, opcodes.Values.Sum());
        Assert.Equal(177, calls);
    }

    /// <summary>
    ///     Every block of both China builds is read: 570 (2007-9-20) and 574 (2007-9-10) blocks
    ///     (<c>TestOutput/mobile-20261111/OM-BLOCKS/measure/measure-out.txt</c> lines 89 and 177), and no script ends its
    ///     block section at a kind the engine has no reader for. No byte the reader now takes signed (class lists, shop
    ///     stock pairs) is negative, so the signed reads move no value (<c>TestOutput/mobile-20261111/OBL-BLOCKS/RESULT.md</c>
    ///     lines 305 to 308, Measured there: 0 to 14 and 0 to 39 in the three builds). Shop stock: 13 and 14 blocks, three of 52 data bytes and the rest of 50
    ///     (measure-out.txt lines 127 to 141 and 215 to 230). A check, not a control: the old reader gives the same
    ///     numbers; the synthetic tests carry the signed reads and the stop.
    /// </summary>
    [Theory]
    [InlineData("2007-9-20", 570, 13)]
    [InlineData("2007-9-10", 574, 14)]
    public void EveryBlock_IsRead_AndTheSignedReadsMoveNoValue(string date, int blockCount, int shopCount)
    {
        var loaded = LoadEveryScript(date);

        var blocks = loaded.SelectMany(l => l.Script.Blocks).ToList();
        Assert.Equal(blockCount, blocks.Count);
        Assert.DoesNotContain(loaded, l => l.Script.UnreadBlockKind is not null || l.Script.UnreadDefinitionBytes != 0);
        var signed = blocks.SelectMany(b => b.Fields)
            .Where(f => f.ValueKind is OblivionMobileValueKind.SignedListItem or OblivionMobileValueKind.RawByte)
            .ToList();
        Assert.NotEmpty(signed);
        Assert.DoesNotContain(signed, f => f.Value < 0);
        var shops = blocks.Where(b => b.Kind == OblivionMobileBlockKind.ShopStock).Select(b => b.Fields.Count).ToList();
        Assert.Equal(shopCount, shops.Count);
        Assert.Equal(3, shops.Count(n => n == 52));
        Assert.Equal(shopCount - 3, shops.Count(n => n == 50));
    }

    /// <summary>
    ///     Opcode 79 occurs once, in <c>end_16.scr</c> at byte 627 (<c>4F 02 01</c>): a slot byte and a value byte, and the
    ///     next instruction is the SETATTR at 630 whose u16 argument is 200. Near miss: a row with one operand byte
    ///     still tiles here but decodes the value byte as opcode 1, which the census above does not contain.
    /// </summary>
    [Fact]
    public void China0910_Opcode79_DecodesAtItsOneUse()
    {
        var loaded = LoadEveryScript("2007-9-10");

        var uses = loaded
            .SelectMany(l => l.Script.Chunks.Select(c => (l.Name, Chunk: c)))
            .SelectMany(p => p.Chunk.Instructions.Select((instruction, index) => (p.Name, p.Chunk, index, instruction)))
            .Where(p => p.instruction.Opcode == 79)
            .ToList();

        var (name, chunk, index, op79) = Assert.Single(uses);
        Assert.Equal("end_16.scr", name, true);
        Assert.Equal(6, chunk.Label);
        Assert.Equal(627, op79.Offset);
        Assert.Equal(3, op79.Length);
        Assert.Equal(OblivionMobileOperandKind.ObjectSlot, op79.Operands[0].Kind);
        Assert.Equal(2, op79.Operands[0].Value);
        Assert.Equal(OblivionMobileOperandKind.UInt8, op79.Operands[1].Kind);
        Assert.Equal(1, op79.Operands[1].Value);

        var next = chunk.Instructions[index + 1];
        Assert.Equal(OblivionMobileScriptOpcodes.SetAttribute, next.Opcode);
        Assert.Equal(630, next.Offset);
        Assert.Equal(200, next.Operands[1].SubArgument);
    }

    /// <summary>
    ///     China 2007-9-10 <c>end_16.scr</c> label 6 opens with the Akatosh scene: spawn slot 2 named
    ///     "Akatosh", make it invulnerable, give it wings, write one attribute. Measured 2026-11-12
    ///     (<c>OBL-OPNAMES/design/measure/</c>). Near miss: the old table reads DIALOG, OP75 and OP79.
    /// </summary>
    [Fact]
    public void China0910_AkatoshScene_ReadsByTheAuditedNames()
    {
        var loaded = LoadEveryScript("2007-9-10");

        var end16 = Assert.Single(loaded, l => l.Name.Equals("end_16.scr", StringComparison.OrdinalIgnoreCase));
        var chunk = end16.Script.FindChunk(6);

        Assert.NotNull(chunk);
        Assert.Equal(Akatosh0910, chunk.Instructions.Take(4).Select(i => (i.Offset, i.Mnemonic)));
        Assert.Equal("Akatosh", chunk.Instructions[0].Operands[0].Text);
    }

    /// <summary>
    ///     The opcodes the China 2007-9-10 scripts decode to are exactly the 65 rows the table flags as observed: the
    ///     English 61 plus 5, 6, 65 and 79.
    /// </summary>
    [Fact]
    public void China0910_DecodedOpcodes_AreExactlyTheObservedRows()
    {
        var loaded = LoadEveryScript("2007-9-10");

        var decoded = loaded.SelectMany(l => l.Script.OpcodeCensus.Keys).Distinct().Order().ToList();
        var observed = Enumerable.Range(0, OblivionMobileScriptOpcodes.MaxOpcode + 1)
            .Select(c => (byte)c)
            .Where(c => OblivionMobileScriptOpcodes.Find(c)!.Observed)
            .ToList();

        Assert.Equal(65, observed.Count);
        Assert.Equal(observed, decoded);
    }

    /// <summary>
    ///     A repeated atlas id keeps its first definition, as every build's engine does: <c>l14_l14.cml</c> tile 22 is
    ///     <c>/wood.png</c> at (18, 32), 16 x 16 (its later definition is cut from <c>/ts5.png</c>), and
    ///     <c>l03_l3.cml</c> tile 63 is <c>/brown.png</c> at (80, 50), 12 x 48 (its later one at (134, 79)).
    /// </summary>
    [Fact]
    public void China0910_RepeatedAtlasIds_KeepTheirFirstDefinition()
    {
        using var reader = OpenJar("2007-9-10");

        var wood = OblivionMobileAtlas.Parse(Read(reader, "l14_l14.cml"), "l14_l14.cml");
        Assert.True(wood.TryGetTile(22, out var woodFrame, out var woodSheet));
        Assert.Equal("/wood.png", woodSheet);
        Assert.Equal(18, woodFrame.SourceX);
        Assert.Equal(32, woodFrame.SourceY);
        Assert.Equal(16, woodFrame.Width);
        Assert.Equal(16, woodFrame.Height);
        Assert.Equal((byte)22, Assert.Single(wood.RepeatedTileIds));

        var brown = OblivionMobileAtlas.Parse(Read(reader, "l03_l3.cml"), "l03_l3.cml");
        Assert.True(brown.TryGetTile(63, out var brownFrame, out var brownSheet));
        Assert.Equal("/brown.png", brownSheet);
        Assert.Equal(80, brownFrame.SourceX);
        Assert.Equal(50, brownFrame.SourceY);
        Assert.Equal(12, brownFrame.Width);
        Assert.Equal(48, brownFrame.Height);
        Assert.Equal((byte)63, Assert.Single(brown.RepeatedTileIds));
    }

    /// <summary>
    ///     China 2007-9-20 ships the English scripts and maps byte for byte, so the English script and map pins hold for
    ///     it. Skips unless both JARs are staged.
    /// </summary>
    [Fact]
    public void China0920_ScriptsAndMaps_AreTheEnglishBytes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var english = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(english is null, RealAssetPaths.SkipMessage("the Oblivion mobile JAR"));
        using var china = OpenJar("2007-9-20");
        using var reader = ArchiveReader.Open(english);

        foreach (var extension in new[] { ".scr", ".jtm" })
        {
            var names = china.EnumerateFilePaths()
                .Where(p => p.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Assert.Equal(extension == ".scr" ? 32 : 17, names.Count);
            foreach (var name in names)
            {
                var englishBytes = reader.ReadFile(name);
                Assert.True(englishBytes is not null, $"{name} is absent from the English JAR.");
                Assert.Equal(englishBytes, Read(china, name));
            }
        }
    }

    /// <summary>
    ///     The China 2007-9-20 tables: <c>lang_0.dat</c> to <c>lang_12.dat</c> keyed by their stored ids, with the English
    ///     tables' counts and id ranges, ascending and unique.
    /// </summary>
    [Fact]
    public void China0920_LangTables_HaveTheEnglishIds()
    {
        using var reader = OpenJar("2007-9-20");

        Assert.Equal(5_360, Read(reader, "lang_0.dat").Length);
        foreach (var (index, count, minId, maxId) in China0920LangTables)
        {
            var name = $"lang_{index}.dat";
            var table = OblivionMobileLang.ParseBinary(Read(reader, name), name);

            Assert.Equal(index, table.Index);
            Assert.False(table.LookupByPosition);
            Assert.Equal(count, table.Strings.Count);
            Assert.Equal(minId, table.Strings[0].Id);
            Assert.Equal(maxId, table.MaxId);
            Assert.True(
                table.Strings.Zip(table.Strings.Skip(1)).All(p => p.First.Id < p.Second.Id),
                $"{name}: ids are not ascending.");
            Assert.All(table.Strings, s => Assert.Equal(s.Id, s.StoredId));
        }
    }

    /// <summary>
    ///     The China 2007-9-10 <c>lang.dat</c>: 20,113 bytes, 574 records, looked up by 1-based position; record k stores
    ///     id k (so its lookup id is the stored id plus one).
    /// </summary>
    [Fact]
    public void China0910_LangDat_IsOneTableKeyedByPosition()
    {
        using var reader = OpenJar("2007-9-10");
        var bytes = Read(reader, "lang.dat");

        var table = OblivionMobileLang.ParseBinary(bytes, "lang.dat");

        Assert.Equal(20_113, bytes.Length);
        Assert.Equal(574, table.Strings.Count);
        Assert.Equal(0, table.Index);
        Assert.True(table.LookupByPosition);
        for (var k = 0; k < table.Strings.Count; k++)
        {
            Assert.Equal(k + 1, table.Strings[k].Id);
            Assert.Equal(k, table.Strings[k].StoredId);
        }

        Assert.Equal("\u8BED\u8A00", table.Find(1));
        Assert.Null(table.Find(575));
    }

    private static ArchiveHandle OpenJar(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile China {date} JAR"));
        return ArchiveReader.Open(jar);
    }

    private static byte[] Read(ArchiveHandle reader, string name)
    {
        var bytes = reader.ReadFile(name);
        Assert.True(bytes is not null, $"'{name}' is absent from the staged JAR.");
        return bytes;
    }

    /// <summary>Every <c>.scr</c> in a China JAR, paired with the bytes it was decoded from.</summary>
    private static List<(string Name, byte[] Bytes, OblivionMobileScript Script)> LoadEveryScript(string date)
    {
        using var reader = OpenJar(date);
        var loaded = new List<(string Name, byte[] Bytes, OblivionMobileScript Script)>();
        foreach (var entry in reader.ListFiles()
                     .Where(e => e.FullPath.EndsWith(".scr", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var bytes = reader.Extract(entry);
            loaded.Add((entry.Name, bytes, OblivionMobileScript.Parse(bytes, entry.Name)));
        }

        return loaded;
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the OMSC <c>Listing</c> field on the three Oblivion mobile J2ME builds,
///     read from their JARs through <see cref="ArchiveFileSystem" /> as <see cref="OblivionMobileRecordSource" /> reads
///     them. The counts come from the main session's independent decoder of the same bytes
///     (<c>TestOutput/mobile-20261111/OM-LISTING/measure/m2-m1-out.txt</c> and <c>f7-out.txt</c>, Measured 2026-11-16);
///     the builds are fixed files, so each count is exact. Where an expectation could not be worked by hand it is marked
///     FIRST-RUN with what the first run must confirm.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileScriptListingRetailTests
{
    private const string English = "2006-7-14";

    /// <summary>
    ///     English startup.scr label 1 after its label line, as the byte offset past the label's start and the rest of the
    ///     line (DESIGN.md worked example 1, from the mnemonics and operand values of OBL-OPNAMES/design/measure/
    ///     measure-out.txt:98; widths from the reader: LOADUI 1 + 1 + 12, SPLASH 1 + 1 + 3, WAIT 1 + 2, WAITKEY 1, FREEIMG
    ///     1 + 2 + 6, LOADSCR 1 + 1 + 13, RET 1; 104 bytes). FIRST-RUN: the four fill colors and the order of frames 1 to 5
    ///     are the design's reading of that output; the main session pins what its first run prints if they differ.
    /// </summary>
    private static readonly (int Delta, string Text)[] StartupLabel1 =
    [
        (0, "LOADUI       sprites=\"/startup.cml\""),
        (14, "SPLASH       frame=1, fill=0x000000"),
        (19, "WAIT         ms=2000"),
        (22, "SPLASH       frame=2, fill=0x000000"),
        (27, "WAIT         ms=2000"),
        (30, "SPLASH       frame=3, fill=0xFFFFFF"),
        (35, "WAIT         ms=2000"),
        (38, "SPLASH       frame=4, fill=0x000000  ; 2006-7-14: frame 4 opens the copyright page instead"),
        (43, "WAIT         ms=2000"),
        (46, "SPLASH       frame=5, fill=0xF5F2E2"),
        (51, "WAITKEY"),
        (52, "FREEIMG      prefix=\"/1.png\""),
        (61, "FREEIMG      prefix=\"/2.png\""),
        (70, "FREEIMG      prefix=\"/3.png\""),
        (79, "FREEIMG      prefix=\"/4.png\""),
        (88, "LOADSCR      script=\"/startup2.scr\""),
        (103, "RET")
    ];

    /// <summary>
    ///     R1, each build: every OMSC record carries a listing whose instruction lines number its <c>Instructions</c> field
    ///     and hold, line by line, the offset and mnemonic of the reader's own instruction at the same position (the
    ///     script parsed from the same JAR), and whose mnemonics, counted, give its <c>OpcodeCensus</c> field; only l04_4b
    ///     has unreachable lines, 4 of them; no lang reference lacks a text (every build resolves every id, as the record
    ///     source tests pin). The 5 dead bytes are Measured in the English and 2007-9-10 builds; that they decode as 4
    ///     instructions (ERR0, SETCOLLIDE or NOP6, MSGCLR, RET) is Inferred from the reader's widths. Near misses: a text
    ///     with a line break (one instruction on two lines); a skipped label; every offset shifted by a constant; the
    ///     dead-byte boundary one instruction off.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void EveryListing_HasOneLinePerInstruction(string build)
    {
        var (records, parsed) = Load(build);
        var scripts = OfType(records, OblivionMobileRecordSource.ScriptRecordType);
        var opcodeOf = Enumerable.Range(0, OblivionMobileScriptOpcodes.MaxOpcode + 1)
            .ToDictionary(code => OblivionMobileScriptOpcodes.Find((byte)code)!.Mnemonic, code => code, StringComparer.Ordinal);

        Assert.Equal(32, scripts.Count);
        var unreachable = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var record in scripts)
        {
            var lines = Field<string>(record, "Listing").Split('\n');
            var instructions = lines.Where(IsInstruction).ToList();
            Assert.Equal(Field<int>(record, "Instructions"), instructions.Count);

            var file = Field<string>(record, "File");
            var script = Assert.Single(parsed, candidate =>
                string.Equals(candidate.Name, file, StringComparison.OrdinalIgnoreCase));
            var expected = script.Chunks.SelectMany(static chunk => chunk.Instructions)
                .Select(static instruction => (instruction.Offset, instruction.Mnemonic));
            Assert.Equal(expected, instructions.Select(static line => (OffsetOf(line), MnemonicOf(line))));

            var census = instructions.GroupBy(MnemonicOf, StringComparer.Ordinal)
                .OrderBy(group => opcodeOf[group.Key])
                .Select(group => $"{group.Key}={group.Count()}");
            Assert.Equal(Field<string>(record, "OpcodeCensus"), string.Join(", ", census));

            // The phrase is the listing's own (OblivionMobileScriptListing.NoTextInForce), not a generic word.
            Assert.DoesNotContain(lines, line => line.Contains(OblivionMobileScriptListing.NoTextInForce, StringComparison.Ordinal));

            var dead = instructions.Count(line => line.Contains(OblivionMobileScriptListing.UnreachableNote, StringComparison.Ordinal));
            if (dead > 0)
            {
                unreachable[record.EditorId!] = dead;
            }
        }

        // FIRST-RUN: the 4 unreachable instructions of l04_4b are Inferred from the dead bytes in every build; the
        // 2007-9-20 dead bytes are stated nowhere read (Inferred equal to the English ones, its scripts being the English
        // bytes). The main session pins the count and script its first run prints for each build.
        var only = Assert.Single(unreachable);
        Assert.Equal("l04_4b", only.Key);
        Assert.Equal(4, only.Value);
    }

    /// <summary>
    ///     M2 (ANSWERS Q5): COMBATAI and SETWINGS instructions, 12, 12 and 13, and every second byte is 0 or 1, so each line
    ///     carries the in-step note and none the other. Near miss: the opcode-N note on a flag of 0 or 1.
    /// </summary>
    [Theory]
    [InlineData(English, 12)]
    [InlineData("2007-9-20", 12)]
    [InlineData("2007-9-10", 13)]
    public void CombatAiAndSetWings_FlagsAreZeroOrOne(string build, int expected)
    {
        var (records, scripts) = Load(build);

        var uses = scripts.SelectMany(static script => script.Chunks)
            .SelectMany(static chunk => chunk.Instructions)
            .Where(static instruction => instruction.Opcode is 78 or 79)
            .ToList();
        Assert.Equal(expected, uses.Count);
        Assert.All(uses, static instruction => Assert.InRange(instruction.Operands[1].Value, 0, 1));

        var lines = ListingLines(records);
        Assert.Equal(expected, lines.Count(static line =>
            line.Contains(OblivionMobileScriptOperandMeanings.EmptySlotInStepNote, StringComparison.Ordinal)));
        Assert.Equal(expected, lines.Count(static line =>
            line.Contains("the second byte is read only when the slot holds an actor", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     F7: EFFECTLOOP instructions, 25, 25 and 33, none with seconds above 32; effect kind 3 occurs only in 2007-9-10, 6
    ///     times, and prints as effect 15 there (Measured, f7-out.txt). Near misses: kind 3 mapped to 15 in the English
    ///     listing; the kind-3 gloss of another build.
    /// </summary>
    [Theory]
    [InlineData(English, 25, 0)]
    [InlineData("2007-9-20", 25, 0)]
    [InlineData("2007-9-10", 33, 6)]
    public void Effects_SecondsStayInRange_AndKindThreeFollowsTheBuild(string build, int loops, int kindThree)
    {
        var (records, scripts) = Load(build);

        var instructions = scripts.SelectMany(static script => script.Chunks)
            .SelectMany(static chunk => chunk.Instructions)
            .ToList();
        var loopUses = instructions.Where(static instruction => instruction.Opcode == 69).ToList();
        Assert.Equal(loops, loopUses.Count);
        Assert.All(loopUses, static instruction => Assert.InRange(instruction.Operands[3].Value, 0, 32));
        Assert.Equal(kindThree, instructions.Count(static instruction =>
            instruction.Opcode is 68 or 69 && instruction.Operands[0].Value == 3));

        var lines = ListingLines(records);
        Assert.Equal(kindThree, lines.Count(static line =>
            line.Contains("kind=3 (effect 15: /oh_magic.cml sprite 15)", StringComparison.Ordinal)));
        Assert.Equal(kindThree, lines.Count(static line => line.Contains("kind=3 (", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     M1, in FILE order (the reader's decode of label 1, not a walk through its CALLs): in no script of any build does a
    ///     lang reference stand in label 1 before that label's first LOADLANG, so the one overlay the listing resolves a
    ///     script by is the one in force at each of those references. Measured 0, 0, 0 by the independent decoder
    ///     (m2-m1-out.txt:12, 24, 36). A script whose label 1 holds no LOADLANG is not counted. FIRST-RUN: should the main
    ///     session's first run print another number, it pins that number with the scripts.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void LabelOne_HasNoTextBeforeItsFirstLoadLang(string build)
    {
        var (_, scripts) = Load(build);

        // FIRST-RUN: Measured 0 in each build by the independent decoder; if the first run lists scripts, the main
        // session pins that list here.
        var before = new List<string>();
        foreach (var script in scripts)
        {
            if (script.FindChunk(1) is not { } chunk)
            {
                continue;
            }

            var loadLang = -1;
            for (var i = 0; i < chunk.Instructions.Count && loadLang < 0; i++)
            {
                if (chunk.Instructions[i].Opcode == OblivionMobileScriptOpcodes.LoadLang)
                {
                    loadLang = i;
                }
            }

            for (var i = 0; i < loadLang; i++)
            {
                var instruction = chunk.Instructions[i];
                if (instruction.Operands.Any(static operand => operand.Kind == OblivionMobileOperandKind.LangId))
                {
                    before.Add($"{script.Name} @{instruction.Offset}");
                }
            }
        }

        Assert.Empty(before);
    }

    /// <summary>
    ///     R5: no listing of any build carries the opcode-79 build note: the English and 2007-9-20 scripts hold no 79, and
    ///     2007-9-10, whose one 79 is end_16.scr's, has a case for it. M3: every text of every table fits the cut. Near miss:
    ///     the 79 note printed on 2007-9-10.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void NoBuildNoteFor79_AndEveryTextFitsTheCut(string build)
    {
        var (records, _) = Load(build);

        Assert.Equal(0, ListingLines(records).Count(static line =>
            line.Contains(OblivionMobileScriptOperandMeanings.NoCase79Note, StringComparison.Ordinal)));
        var texts = OfType(records, OblivionMobileRecordSource.TextRecordType);
        Assert.NotEmpty(texts);
        Assert.All(texts, static text => Assert.InRange(Field<int>(text, "Length"), 0,
            OblivionMobileScriptListing.MaximumTextChars));
    }

    /// <summary>
    ///     R2: English startup.scr label 1 is the 17 lines of the worked example, label 1's offset L read from the parsed
    ///     script. Near misses: a width off by one moves every later offset; frame 4's build note missing.
    /// </summary>
    [Fact]
    public void English_StartupLabel1_IsTheWorkedExample()
    {
        var (records, scripts) = Load(English);
        var startup = Assert.Single(scripts, static script => script.Name.Equals("startup.scr", StringComparison.OrdinalIgnoreCase));
        var chunk = startup.FindChunk(1);
        Assert.NotNull(chunk);
        var start = chunk.Offset;

        // FIRST-RUN: the 104-byte length, every delta of StartupLabel1, the four fill colors and the frame order come
        // from the design's reading of OBL-OPNAMES/design/measure/measure-out.txt:98, not from bytes seen here; the main
        // session pins the lines its first run prints if they differ.
        var lines = ListingOf(records, "startup.scr");
        var label = Array.FindIndex(lines, line => line.StartsWith($"label 1 at {start}, 104 bytes; ", StringComparison.Ordinal));
        Assert.True(label >= 0, "startup.scr: no label 1 line of 104 bytes.");
        Assert.Contains(OblivionMobileScriptListing.EntryReach, lines[label], StringComparison.Ordinal);
        for (var i = 0; i < StartupLabel1.Length; i++)
        {
            var (delta, rest) = StartupLabel1[i];
            Assert.Equal((start + delta).ToString(CultureInfo.InvariantCulture).PadLeft(7) + "  " + rest,
                lines[label + 1 + i]);
        }
    }

    /// <summary>
    ///     R3: 2007-9-10 end_16.scr label 6 opens with the Akatosh scene at 609, 625, 627 and 630 (offsets and mnemonics
    ///     pinned by OblivionMobileChinaScriptRetailTests; the SETATTR's key 7 and 200 by the reader's synthetic copy of
    ///     those bytes); template 22's sprite set read from the parsed startup.scr. FIRST-RUN: x=3792 and y=4018 are the
    ///     design's reading of OBL-OPNAMES/design/measure/measure-out.txt:121. Near miss: SETWINGS without its note.
    /// </summary>
    [Fact]
    public void China0910_End16Label6_OpensWithTheAkatoshScene()
    {
        var (records, scripts) = Load("2007-9-10");
        var startup = Assert.Single(scripts, static script => script.Name.Equals("startup.scr", StringComparison.OrdinalIgnoreCase));
        var row22 = Assert.Single(OblivionMobileActorTemplates.Read(startup), static template => template.Row == 22);

        // FIRST-RUN: x=3792 and y=4018 are the design's reading of measure-out.txt:121; the main session pins the SPAWN
        // line its first run prints if they differ.
        var lines = ListingOf(records, "end_16.scr");
        var label = Array.FindIndex(lines, static line => line.StartsWith("label 6 at 609, ", StringComparison.Ordinal));
        Assert.True(label >= 0, "end_16.scr: no label 6 line at 609.");
        Assert.Equal(
            "    609  SPAWN        name=\"Akatosh\", slot=2, template=22 (" + row22.SpriteSetText + "), x=3792, y=4018",
            lines[label + 1]);
        Assert.Equal("    625  TOGGLEINVULN slot=2", lines[label + 2]);
        Assert.Equal("    627  SETWINGS     slot=2, wings=1  ; " + OblivionMobileScriptOperandMeanings.EmptySlotInStepNote,
            lines[label + 3]);
        Assert.Equal("    630  SETATTR      slot=2, Speed (key 7)=200", lines[label + 4]);
    }

    /// <summary>
    ///     R4: English l02_2.scr's TRIGRECT over cells (10,10)..(10,12) with enter label 6, leave label 7 and action label
    ///     12 (the level-start reading's example, OBL-MARKERS/re/PLACEMENT.md:172). FIRST-RUN: the line's text is that
    ///     reading's; the main session pins what its first run prints if the labels or cells differ.
    /// </summary>
    [Fact]
    public void English_L022_ListsItsTriggerRectangle()
    {
        var (records, _) = Load(English);

        // FIRST-RUN: the operand text is the reading's (PLACEMENT.md:172); the main session pins the TRIGRECT line its
        // first run prints if the cells or labels differ.
        var lines = ListingOf(records, "l02_2.scr");
        Assert.Contains(lines, static line => line.Contains(
            "TRIGRECT     cells=(10,10)..(10,12), enter=label 6, leave=label 7, action=label 12", StringComparison.Ordinal));
    }

    private static (RecordCollection Records, List<OblivionMobileScript> Scripts) Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = build == English
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(build);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {build} JAR"));

        var records = new RecordCollection();
        var scripts = new List<OblivionMobileScript>();
        using var install = new ArchiveFileSystem(jar);
        OblivionMobileRecordSource.Populate(install, records);
        foreach (var entry in install.EnumerateFiles()
                     .Where(static entry => entry.Path.EndsWith(".scr", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(static entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            var bytes = install.TryReadAllBytes(entry.Path);
            Assert.True(bytes is not null, $"'{entry.Path}' could not be read.");
            scripts.Add(OblivionMobileScript.Parse(bytes, Path.GetFileName(entry.Path.Replace('\\', '/'))));
        }

        Assert.Equal(32, scripts.Count);
        return (records, scripts);
    }

    private static List<GenericEsmRecord> OfType(RecordCollection records, string recordType)
    {
        return [.. records.GenericRecords.Where(r => r.RecordType == recordType)];
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    /// <summary>Every line of every script listing of the build.</summary>
    private static List<string> ListingLines(RecordCollection records)
    {
        return
        [
            .. OfType(records, OblivionMobileRecordSource.ScriptRecordType)
                .SelectMany(static record => Field<string>(record, "Listing").Split('\n'))
        ];
    }

    /// <summary>The listing of the script whose <c>File</c> field is <paramref name="file" />.</summary>
    private static string[] ListingOf(RecordCollection records, string file)
    {
        var record = Assert.Single(OfType(records, OblivionMobileRecordSource.ScriptRecordType),
            r => string.Equals(Field<string>(r, "File"), file, StringComparison.OrdinalIgnoreCase));
        return Field<string>(record, "Listing").Split('\n');
    }

    /// <summary>An instruction line: the offset right-aligned in 7 columns, then two spaces, then the mnemonic.</summary>
    private static bool IsInstruction(string line)
    {
        if (line.Length < 10 || line[7] != ' ' || line[8] != ' ' || !char.IsAsciiLetterUpper(line[9]))
        {
            return false;
        }

        var digits = line[..7].TrimStart(' ');
        return digits.Length > 0 && digits.All(char.IsAsciiDigit);
    }

    private static int OffsetOf(string line)
    {
        return int.Parse(line[..7].TrimStart(' '), CultureInfo.InvariantCulture);
    }

    private static string MnemonicOf(string line)
    {
        var rest = line[9..];
        var space = rest.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? rest : rest[..space];
    }
}

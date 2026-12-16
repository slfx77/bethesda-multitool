using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Redguard's scripts as text, over scripts assembled here by hand from RG.EXE's layout
///     (docs/formats/reference/redguard.md): every command's bytes, the blocks made from jumps, the names from a small
///     definitions file, the refusals, and the way from a map to its record and to <c>export scripts</c>.
/// </summary>
public sealed class RedguardScriptListingTests : IDisposable
{
    /// <summary>Attributes 0 to 43, then the one whose value is an animation group.</summary>
    private static readonly string Definitions = string.Join('\n',
    [
        "[functions]", "; a comment", "task showObj parms 3 ; its arguments", "function HaveItem parms 1",
        "task RTX parms 1", "task rtxAnim parms 4", "function SetAttribute parms 2", "task PushAnimation parms 2",
        "function ActiveItem parms 0", "task Wait parms 1", "function HandItem parms 1",
        "[refs]", "x", "y",
        "[equates]", "one = 1", "auto", .. Enumerable.Range(0, 44).Select(i => $"attr_number{i}"),
        "attr_again = attr_number3", "attr_panic_group", "endauto",
        "auto", "anim_panic", "first_land_group", "anim_land = first_land_group", "anim_talk1", "number_anim_groups",
        "endauto", "auto", "err_no_error", "err_task_not_completed", "endauto",
        "[flags]", "number timeofday 1 ;1 day", "bool talking 0"
    ]);

    private static readonly RedguardScriptNames Names = RedguardScriptNames.Parse(Definitions,
        new Dictionary<int, string> { [0] = "Compass", [2] = "Torch" },
        new Dictionary<string, string> { ["?ask"] = "Where is\r\nthe harbor?" });

    private static readonly string[] Strings = ["door", "guard"];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-redguard-scripts-");

    public void Dispose() => _root.Delete(recursive: true);

    /// <summary>
    ///     The definitions: functions, references and flags in file order, an alias taking no number (the 45th
    ///     attribute is the panic group), a group by its anim_ name, and the count of the groups no group.
    /// </summary>
    [Fact]
    public void Names_AreNumberedAsTheDefinitionsList()
    {
        Assert.Equal(("showObj", 9), (Names.Functions[0], Names.Functions.Count));
        Assert.Equal(["x", "y"], Names.References);
        Assert.Equal(["timeofday", "talking"], Names.Flags);
        Assert.Equal(("attr_number3", "attr_panic_group", 45),
            (Names.Attributes[3], Names.Attributes[44], Names.Attributes.Count));
        Assert.Equal(["anim_panic", "anim_land", "anim_talk1"], Names.Groups);
        Assert.Equal(["err_no_error", "err_task_not_completed"], Names.Results);
    }

    /// <summary>
    ///     A script of both parts: the jump over an else becomes the else, a block's end an endif, a jump elsewhere
    ///     keeps its label, the main part is named start, and a line's text and an item's name follow the instruction.
    /// </summary>
    [Fact]
    public void Script_IsListedAsBlocksAndLabels()
    {
        var script = new Assembler();
        // if HaveItem(2) = 1 and talking = 0, else go to "other"
        script.Add(3, 2, 2, 0, 1, 7, 2, 0, 0, 0, 0, 7, 1, 0, 0, 0, 1, 6, 1, 0, 0, 0, 7, 0, 0, 0, 0, 0).Jump("other");
        script.Add(0, 3, 0, 1, 7).Add("?ask"u8).Add(4).Jump("after");
        script.Mark("other");
        script.Add(23, 2).Add(3, 10, 3, 0, 1, 7, 5, 0, 0, 0, 0).Jump("after");
        script.Add(2, 5, 0, 2, 7, 44, 0, 0, 0, 7, 1, 0, 0, 0);
        script.Mark("after").Add(19);
        var start = script.Length;
        script.Mark("start").Add(17).Jump("sub");
        script.Add(25, 4, 0, 1, 8, 0, 1, 7, 12, 0, 0, 0);
        script.Add(0, 4, 0, 4, 7).Add("zzzz"u8).Add(7, 2, 0, 0, 0, 7, 0, 0, 0, 0, 7, 2, 0, 0, 0);
        script.Add(5).Jump("start");
        script.Mark("sub").Add(13, 3).Add(18);

        var listing = RedguardScriptListing.Format(script.ToArray(), start, Strings, Names);

        Assert.Equal(
        [
            "if HaveItem(2) = 1 and talking = 0  ; Torch",
            "    RTX('?ask')  ; Where is the harbor?",
            "else",
            "    command23 2",
            "    if local3 <> 5",
            "        SetAttribute(attr_panic_group, anim_land)",
            "    endif",
            "endif",
            "endint",
            "start:",
            "gosub label1",
            "@\"door\".Wait(12)",
            "rtxAnim('zzzz', anim_talk1, anim_panic, anim_talk1)",
            "end start",
            "label1:",
            "local3++",
            "return"
        ], listing.Split('\n'));
    }

    /// <summary>
    ///     An else that holds one if and nothing else continues the chain as elseif. A jump to that if needs its label,
    ///     so there the else and the if stay apart.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chain_IsWrittenAsElseif_UnlessSomethingJumpsIntoIt(bool jumped)
    {
        var script = new Assembler();
        script.Add(3, 10, 1, 0, 0, 7, 1, 0, 0, 0, 0).Jump("second").Add(13, 1).Add(4).Jump("after").Mark("second");
        script.Add(3, 10, 1, 0, 0, 7, 2, 0, 0, 0, 0).Jump("third").Add(13, 2).Add(4).Jump("after").Mark("third");
        script.Add(13, 3).Mark("after");
        script.Add(4).Jump(jumped ? "second" : "after");

        string[] expected = jumped
            ?
            [
                "start:", "if local1 = 1", "    local1++", "else", "label1:", "    if local1 = 2", "        local2++",
                "    else", "        local3++", "    endif", "endif", "goto label1"
            ]
            :
            [
                "start:", "if local1 = 1", "    local1++", "elseif local1 = 2", "    local2++", "else",
                "    local3++", "endif", "label1:", "goto label1"
            ];
        Assert.Equal(expected, RedguardScriptListing.Format(script.ToArray(), 0, Strings, Names).Split('\n'));
    }

    /// <summary>Every command's bytes and words, each followed by the end of the main part.</summary>
    [Theory]
    [InlineData("showObj()", 0, 1, 0, 0)]
    [InlineData("@showObj()", 1, 1, 0, 0)]
    [InlineData("showObj(timeofday, local2, player.y)", 2, 1, 0, 3, 6, 0, 0, 9, 9, 10, 2, 9, 9, 9, 20, 1, 0, 1, 0)]
    [InlineData("showObj(\"guard\", &talking, -1)", 0, 1, 0, 3, 21, 1, 9, 9, 9, 22, 1, 0, 9, 9, 7, 255, 255, 255, 255)]
    [InlineData("SetAttribute(attr_number3, 1)", 2, 5, 0, 2, 7, 3, 0, 0, 0, 7, 1, 0, 0, 0)]
    [InlineData("PushAnimation(anim_talk1, 1)", 0, 6, 0, 2, 7, 2, 0, 0, 0, 7, 1, 0, 0, 0)]
    [InlineData("HandItem(2)  ; Torch", 2, 9, 0, 1, 7, 2, 0, 0, 0)]
    [InlineData("HandItem(0)", 2, 9, 0, 1, 7, 0, 0, 0, 0)]
    [InlineData("function99()", 0, 99, 0, 0)]
    [InlineData("talking = local3++", 6, 1, 0, 10, 3, 10, 0)]
    [InlineData("local3 = 5 * 2 - timeofday", 10, 3, 7, 5, 0, 0, 0, 3, 7, 2, 0, 0, 0, 2, 6, 0, 0, 0)]
    [InlineData("local1 = ActiveItem() & \"door\".HaveItem(2)  ; Torch",
        10, 1, 2, 7, 0, 0, 7, 26, 4, 0, 2, 0, 1, 7, 2, 0, 0, 0, 0)]
    [InlineData("talking++", 11, 1, 0)]
    [InlineData("talking--", 12, 1, 0)]
    [InlineData("local3++", 13, 3)]
    [InlineData("local3--", 14, 3)]
    [InlineData("player.y++", 15, 1, 0, 1, 0)]
    [InlineData("\"door\".x--", 16, 4, 0, 0, 0)]
    [InlineData("me.y = 1", 20, 0, 0, 1, 0, 7, 1, 0, 0, 0, 0)]
    [InlineData("command23 2", 23, 2)]
    [InlineData("\"door\".Wait(12)", 25, 4, 0, 0, 8, 0, 1, 7, 12, 0, 0, 0)]
    [InlineData("local5.ActiveItem()", 26, 10, 5, 2, 7, 0, 0)]
    [InlineData("camera.ActiveItem()", 26, 2, 0, 2, 7, 0, 0)]
    [InlineData("stop start", 27, 0, 0, 0, 0)]
    [InlineData("pause start", 28, 0, 0, 0, 0)]
    [InlineData("resume start", 29, 0, 0, 0, 0)]
    [InlineData("on err_task_not_completed goto start", 30, 1, 4, 0, 0, 0, 0)]
    [InlineData("on err_no_error gosub start", 30, 0, 17, 0, 0, 0, 0)]
    public void Command_IsWrittenInTheGamesWords(string expected, params int[] code)
    {
        var listing = RedguardScriptListing.Format([.. code.Select(b => (byte)b), 5, 0, 0, 0, 0], 0, Strings, Names);

        Assert.Equal("start:\n" + expected + "\nend start", listing);
    }

    /// <summary>The item a script compares the player's choice with is named too; without names numbers stay.</summary>
    [Fact]
    public void Condition_NamesTheActiveItem_AndWithoutNamesTheNumbersStay()
    {
        // if player.ActiveItem() = 2 or talking++ >= 3, with an empty block
        byte[] code = [3, 26, 1, 0, 7, 0, 0, 0, 7, 2, 0, 0, 0, 2, 6, 1, 0, 10, 5, 7, 3, 0, 0, 0, 0, 29, 0, 0, 0, 18];

        Assert.Equal("start:\nif player.ActiveItem() = 2 or talking++ >= 3  ; Torch\nendif\nreturn",
            RedguardScriptListing.Format(code, 0, Strings, Names));
        Assert.Equal("start:\nif player.function7() = 2 or flag1++ >= 3\nendif\nreturn",
            RedguardScriptListing.Format(code, 0, [], RedguardScriptNames.None));
    }

    /// <summary>
    ///     An if that leads out of the block around it cannot be one itself: it keeps its jump, and the block's end
    ///     stays where the outer if put it.
    /// </summary>
    [Fact]
    public void If_ThatLeavesItsBlock_KeepsItsJump()
    {
        var script = new Assembler();
        script.Add(3, 10, 1, 0, 0, 7, 1, 0, 0, 0, 0).Jump("outer");
        script.Add(3, 10, 2, 0, 0, 7, 1, 0, 0, 0, 0).Jump("beyond").Add(18);
        script.Mark("outer").Add(18).Mark("beyond").Add(18);

        Assert.Equal(
            ["start:", "if local1 = 1", "    if local2 = 1 else goto label1", "    return", "endif", "return",
                "label1:", "return"],
            RedguardScriptListing.Format(script.ToArray(), 0, Strings, Names).Split('\n'));
    }

    /// <summary>An unknown byte, a script cut short and a jump into an instruction are refused.</summary>
    [Theory]
    [InlineData("Unknown command 31 at 0", 31)]
    [InlineData("Unknown command 7 at 1", 18, 7)]
    [InlineData("Unknown operand 9 at 2", 10, 1, 9, 0)]
    [InlineData("Unknown argument type 8 at 4", 0, 1, 0, 1, 8, 0, 0, 0, 0)]
    [InlineData("Unknown comparison 6 at 4", 3, 10, 1, 0, 6, 10, 1, 0, 0, 0, 0, 0, 0)]
    [InlineData("Unknown object kind 3 at 1", 25, 3, 0, 0, 1, 0, 0)]
    [InlineData("Unknown call kind 1 at 3", 26, 1, 0, 1, 1, 0, 0)]
    [InlineData("ends inside the instruction at 1 of 2 bytes", 0, 1)]
    [InlineData("ends inside the instruction at 4 of 8 bytes", 0, 1, 0, 1, 7, 0, 0, 0)]
    [InlineData("The script instruction at 0 names 1, where no instruction starts", 4, 1, 0, 0, 0)]
    public void Script_ThatDoesNotRead_IsRefusedWithItsPlace(string message, params int[] code)
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            RedguardScriptListing.Format([.. code.Select(b => (byte)b)], 0, Strings, Names));

        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    /// <summary>The main part has to start at an instruction.</summary>
    [Fact]
    public void Start_InsideAnInstruction_IsRefused()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            RedguardScriptListing.Format([5, 0, 0, 0, 0], 1, Strings, Names));

        Assert.Contains("starts at 1", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     From an install's map: the object's record holds its listing, shown as code; an object that does nothing has
    ///     none, and one whose script does not read says why. The export writes the one listing and no more.
    /// </summary>
    [Fact]
    public async Task Install_ShowsAndExportsItsScripts()
    {
        WriteInstall();
        var records = new RecordCollection { Game = BethesdaGame.Redguard };
        RedguardMapRecordSource.Populate(_root.FullName, records, TestContext.Current.CancellationToken);
        var byId = records.GenericRecords.ToDictionary(record => record.EditorId!, StringComparer.Ordinal);

        const string listing = "endint\nstart:\nRTX('?ask')  ; Where is the harbor?\nend start";
        Assert.Equal(listing, byId["PORT_GUIDE"].Fields["Listing"]);
        Assert.DoesNotContain("Listing", byId["PORT_SILENT"].Fields.Keys);
        Assert.DoesNotContain("ScriptProblem", byId["PORT_SILENT"].Fields.Keys);
        Assert.DoesNotContain("Listing", byId["PORT_BROKEN"].Fields.Keys);
        Assert.Equal("Unknown command 31 at 0 of the script.", byId["PORT_BROKEN"].Fields["ScriptProblem"]);

        Assert.True(ClassicRecordViews.TryBuild(byId["PORT_GUIDE"], records, out var model));
        var code = Assert.Single(model!.Sections.SelectMany(section => section.Entries),
            entry => entry.Kind == RecordDetailEntryKind.CodeBlock);
        Assert.Equal(listing, code.Value);

        var output = Path.Combine(_root.FullName, "out");
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        using var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await ExportScriptsCommand.RunAsync(
            new ExportScriptsCommand.Request { InputPath = _root.FullName, OutputDirectory = output },
            ConsoleOver(text), ConsoleOver(error), log, TestContext.Current.CancellationToken);

        Assert.True(exit == 0, error.ToString());
        Assert.Equal("PORT_GUIDE.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(output))));
        Assert.Equal(listing, await File.ReadAllTextAsync(Path.Combine(output, "PORT_GUIDE.txt"),
            TestContext.Current.CancellationToken));
        Assert.Contains("Files written: 1; no manifest", text.ToString(), StringComparison.Ordinal);
    }

    private static IAnsiConsole ConsoleOver(StringWriter writer)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
        });
        console.Profile.Width = 400;
        return console;
    }

    private void WriteInstall()
    {
        File.WriteAllText(Path.Combine(_root.FullName, "WORLD.INI"), "[world]\nworld_map[0]=MAPS\\port.rgm");
        File.WriteAllText(Path.Combine(_root.FullName, "SYSTEM.INI"), "[system]\nrtx_filename=ENGLISH.RTX");
        File.WriteAllBytes(Path.Combine(_root.FullName, "ENGLISH.RTX"), RedguardRtxFileTests.Build(
            ("?ask", RedguardRtxFileTests.Payload("Where is the harbor?"))));
        File.WriteAllText(Path.Combine(_root.CreateSubdirectory("soup386").FullName, "SOUP386.DEF"), Definitions);
        File.WriteAllBytes(Path.Combine(_root.CreateSubdirectory("maps").FullName, "PORT.RGM"), BuildMap(
            ("SILENT", 0, [5, 0, 0, 0, 0]),
            ("GUIDE", 1, [19, 0, 3, 0, 1, 7, .. "?ask"u8, 5, 1, 0, 0, 0]),
            ("BROKEN", 0, [31])));
    }

    private static byte[] BuildMap(params (string Label, int Start, byte[] Script)[] objects)
    {
        var table = new byte[RedguardRgmFile.ObjectTableHeaderLength +
                             objects.Length * RedguardRgmFile.ObjectRecordLength];
        BinaryPrimitives.WriteInt32LittleEndian(table, objects.Length);
        var scripts = new List<byte>();
        for (var i = 0; i < objects.Length; i++)
        {
            var record = table.AsSpan(RedguardRgmFile.ObjectTableHeaderLength + i * RedguardRgmFile.ObjectRecordLength);
            System.Text.Encoding.ASCII.GetBytes(objects[i].Label).CopyTo(record[4..]);
            BinaryPrimitives.WriteInt32LittleEndian(record[77..], objects[i].Script.Length);
            BinaryPrimitives.WriteInt32LittleEndian(record[81..], scripts.Count);
            BinaryPrimitives.WriteInt32LittleEndian(record[85..], objects[i].Start);
            scripts.AddRange(objects[i].Script);
        }

        return [.. Chunk("RAHD"u8, table), .. Chunk("RASC"u8, [.. scripts]), .. "END "u8];
    }

    private static byte[] Chunk(ReadOnlySpan<byte> tag, byte[] payload)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, payload.Length);
        return [.. tag, .. length, .. payload];
    }

    /// <summary>Bytes with named places; a jump's four bytes are filled in when its place is known.</summary>
    private sealed class Assembler
    {
        private readonly List<byte> _bytes = [];
        private readonly Dictionary<string, int> _places = new(StringComparer.Ordinal);
        private readonly List<(int At, string Place)> _jumps = [];

        public int Length => _bytes.Count;

        public Assembler Add(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public Assembler Add(ReadOnlySpan<byte> bytes) => Add(bytes.ToArray());

        public Assembler Mark(string place)
        {
            _places.Add(place, _bytes.Count);
            return this;
        }

        public Assembler Jump(string place)
        {
            _jumps.Add((_bytes.Count, place));
            return Add(0, 0, 0, 0);
        }

        public byte[] ToArray()
        {
            var bytes = _bytes.ToArray();
            foreach (var (at, place) in _jumps)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), _places[place]);
            }

            return bytes;
        }
    }
}

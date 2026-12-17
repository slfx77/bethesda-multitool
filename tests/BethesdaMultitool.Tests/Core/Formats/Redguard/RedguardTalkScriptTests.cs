using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The menus of a Redguard script: from a compiled script to its options, lines and end, which forms are a menu,
///     and what an answer's ends and names become. How an answer is followed: <see cref="RedguardTalkWalkTests" />.
/// </summary>
public sealed class RedguardTalkScriptTests
{
    // Menu at zero, one item guarded by global[5] == 0, local[9] receives menuSelection.
    // Answer 19 jumps to offset 78 and calls RTXp("pl01"), RTX("ac01"), then jumps back to menu zero.
    private static byte[] Script() => Convert.FromHexString(
        "02230000" + "03060500000007000000000027000000" + "02250003073F61736B0A050000000713000000" +
        "002400000A090226000000" + "030A0900000713000000004E0000000A0C070100000000044E000000" +
        "002A000107706C3031" + "002700010761633031" + "0400000000");

    private static readonly RedguardScriptNames Names = RedguardScriptNames.Parse(
        string.Join('\n', SupportedDefinitions()).Replace("number hour 1",
            "bool a 0\nbool b 0\nbool c 0\nbool d 0\nbool e 0\nbool rescued 0", StringComparison.Ordinal));

    // One-based function slots are assigned by declaration order. Unused names are deliberate fillers.
    internal static string[] SupportedDefinitions()
    {
        var lines = Enumerable.Repeat("task unused parms 0", 304).ToArray();
        lines[0] = "[functions]";
        var slots = new (int Id, string Declaration)[]
        {
            (20, "task showObjRot parms 8"), (21, "task showObj parms 3"), (22, "task showObjLoc parms 3"),
            (23, "task showObjPan parms 4"), (24, "task showObjPanLoc parms 4"), (25, "task lookObj parms 1"),
            (26, "task showPlayer parms 0"), (27, "task showPlayerPan parms 1"), (28, "task lookCyrus parms 1"),
            (29, "task showCyrus parms 3"), (30, "task showCyrusLoc parms 3"), (31, "task showCyrusPan parms 4"),
            (32, "task showCyrusPanLoc parms 4"), (34, "function lockoutPlayer parms 1"),
            (35, "function menuNew parms 0"), (36, "task menuProc parms 0"), (37, "function menuAddItem parms 3"),
            (38, "function menuSelection parms 0"), (39, "task RTX parms 1"), (40, "task rtxAnim parms 4"),
            (41, "task RTXpAnim parms 4"), (42, "task RTXp parms 1"), (60, "task Wait parms 1"),
            (83, "function SetAttribute parms 2"), (303, "function HaveItem parms 1")
        };
        foreach (var (id, declaration) in slots)
        {
            lines[id] = declaration;
        }

        return [.. lines, "[flags]", "; game flag slots are zero-based", "number hour 1", "bool talking false ; latch",
            "counter steps 0", "flipflop switch false", "[other]", "bool ignored false"];
    }

    private static RedguardRtxEntry? Find(string tag) => tag switch
    {
        "?ask" => new(0, tag, 0, 0, "Ask about the harbor", null, 0),
        "pl01" => new(1, tag, 0, 0, "Where is the harbor?", null, 0),
        "ac01" => new(2, tag, 0, 0, "Below the tower.", null, 0),
        _ => null
    };

    private static RedguardTalkSource Source(Dictionary<int, string>? items = null) =>
        new("PORT", "GUIDE", Find, items ?? [], static name => name.ToUpperInvariant());

    private static List<RedguardTalkMenu> Read(byte[] script, Dictionary<int, string>? items = null) =>
        RedguardTalkScript.Read(Source(items), RedguardScriptReader.Read(script, [], Names), 0,
            TestContext.Current.CancellationToken);

    private static List<RedguardTalkMenu> Read(string program, Dictionary<int, string>? items = null) =>
        RedguardTalkScript.Read(Source(items), RedguardTalkProgram.Read(program), 0,
            TestContext.Current.CancellationToken);

    /// <summary>From the compiled bytes to the option, its two lines at their offsets, and the menu it opens.</summary>
    [Fact]
    public void Menu_IsReadFromItsCompiledScript()
    {
        var menu = Assert.Single(Read(Script()));
        Assert.Equal(("PORT", "GUIDE", 0), (menu.Map, menu.Actor, menu.Offset));
        var choice = Assert.Single(menu.Choices);
        Assert.Equal((19, "?ask", "Ask about the harbor", "rescued = 0"),
            (choice.Answer, choice.Tag, choice.Text, choice.Condition));
        Assert.Equal(RedguardTextRecordSource.TextFormId("?ask"), choice.RecordId);
        Assert.Collection(choice.Lines,
            first => Assert.Equal(("pl01", "Where is the harbor?", true, 78),
                (first.Tag, first.Text, first.Player, first.Offset)),
            second => Assert.Equal(("ac01", "Below the tower.", false, 87),
                (second.Tag, second.Text, second.Player, second.Offset)));
        Assert.True(choice.ReplyComplete);
        Assert.Equal(0, Assert.Single(choice.Ends).MenuOffset);
    }

    /// <summary>One byte changed, and the code is no menu any more: nothing is listed for it.</summary>
    [Theory]
    [InlineData(16, 43)] // The item's condition jumps past menuProc.
    [InlineData(52, 3)] // The dispatch examines a different local.
    [InlineData(56, 2)] // The dispatch has an answer the menu never offers.
    public void Menu_NeedsMatchingConditionAndDispatch(int position, int value)
    {
        var bytes = Script();
        bytes[position] = (byte)value;

        Assert.Empty(Read(bytes));
    }

    internal static byte[] InventoryScript()
    {
        var original = Script();
        // Replace global[5] with HaveItem(11). The operand grows by five bytes,
        // so both guard and dispatch addresses move within the same object.
        byte[] script = [.. original[..5], 2, 0x2f, 1, 1, 7, 11, 0, 0, 0, .. original[9..]];
        script[21] = 44;
        script[66] = 83;
        script[79] = 83;
        return script;
    }

    /// <summary>The menu's condition names the item a number stands for; without a name the number stays.</summary>
    [Fact]
    public void Condition_NamesItsItem()
    {
        Assert.Equal("HaveItem(11) = 0", Assert.Single(Assert.Single(Read(InventoryScript())).Choices).Condition);
        Assert.Equal("HaveItem(11, Amulet) = 0", Assert.Single(Assert.Single(
            Read(InventoryScript(), new Dictionary<int, string> { [11] = "Amulet" })).Choices).Condition);
    }

    /// <summary>
    ///     An option without a condition, two arms in another order than the options, another object's line under a
    ///     condition, and a tag the text database does not have (the shipped <c>?kjr</c>), which reads as itself.
    /// </summary>
    [Fact]
    public void Options_AreAnsweredByTheirOwnArms()
    {
        var menu = Assert.Single(Read("""
            menuNew()
            menuAddItem('?ask', local3, 0)
            if HaveItem(2) < 100 -> 4
            menuAddItem('?kjr', local3, 1)
            menuProc()
            local5 = menuSelection()
            if local5 = 1 -> 9
            local3 = 1
            goto -> 12
            if local5 = 0 -> 19
            local3 = 1
            goto -> 16
            if HaveItem(2) < 100 -> 14
            "guard".RTX('d2dc')
            lockoutPlayer(0)
            end -> 0
            RTXp('pl01')
            RTX('ac01')
            goto -> 0
            end -> 19
            """, new Dictionary<int, string> { [2] = "Gold" }));

        Assert.Equal(["?ask", "?kjr"], menu.Choices.Select(static choice => choice.Tag));
        var (ask, missing) = (menu.Choices[0], menu.Choices[1]);
        Assert.Null(ask.Condition);
        Assert.Equal(["pl01", "ac01"], ask.Lines.Select(static line => line.Tag));
        Assert.Equal(0, Assert.Single(ask.Ends).MenuOffset);
        Assert.Equal(("?kjr", (uint?)null, "HaveItem(2, Gold) < 100"),
            (missing.Text, missing.RecordId, missing.Condition));
        var line = Assert.Single(missing.Lines);
        Assert.Equal(("d2dc", "d2dc", (uint?)null, false, "GUARD"),
            (line.Tag, line.Text, line.RecordId, line.Voiced, line.Speaker));
        Assert.Equal(["HaveItem(2, Gold) < 100"], line.Conditions);
        Assert.Null(Assert.Single(missing.Ends).MenuOffset);
    }

    /// <summary>
    ///     A place is listed once, with every way that leads there; an answer that always ends at one place has no
    ///     condition on it, however many ways there are.
    /// </summary>
    [Theory]
    [InlineData("goto -> 0", "0: ")]
    [InlineData("end -> 12", "over: y = 1 or (y <> 1 and z = 1) | 0: y <> 1 / z <> 1")]
    public void End_HasTheWaysThatLeadThere(string first, string expected)
    {
        var choice = Assert.Single(Assert.Single(Read($"""
            menuNew()
            menuAddItem('?ask', local3, 0)
            menuProc()
            local5 = menuSelection()
            if local5 = 0 -> 12
            local3 = 1
            goto -> 7
            if y = 1 -> 9
            {first}
            if z = 1 -> 11
            {first}
            goto -> 0
            end -> 12
            """)).Choices);

        Assert.Equal(expected, string.Join(" | ", choice.Ends.Select(static end =>
            (end.MenuOffset?.ToString(CultureInfo.InvariantCulture) ?? "over") + ": " +
            string.Join(" / ", end.Conditions))));
    }

    /// <summary>An answer that was not followed to its end keeps its lines and names no place.</summary>
    [Fact]
    public void AnswerWithoutAnEnd_KeepsItsLines()
    {
        var script = Script();
        script[^4] = 78; // The last jump goes back to the answer's first line.

        var choice = Assert.Single(Assert.Single(Read(script)).Choices);

        Assert.Equal(2, choice.Lines.Count);
        Assert.False(choice.ReplyComplete);
        Assert.Empty(choice.Ends);
    }

    /// <summary>A script calls its functions by number, so definitions in another order name other functions.</summary>
    [Fact]
    public void Definitions_MustGiveTheConversationFunctionsTheirNumbers()
    {
        var definitions = SupportedDefinitions();
        Assert.True(RedguardTalkScript.SupportsFunctions(Parse(definitions)));
        Assert.Equal(["hour", "talking", "steps", "switch"], Parse(definitions).Flags);
        (definitions[35], definitions[36]) = (definitions[36], definitions[35]);
        Assert.False(RedguardTalkScript.SupportsFunctions(Parse(definitions)));
        Assert.False(RedguardTalkScript.SupportsFunctions(RedguardScriptNames.None));

        static RedguardScriptNames Parse(string[] lines) => RedguardScriptNames.Parse(string.Join('\n', lines));
    }

    /// <summary>Stopping the read reaches the caller.</summary>
    [Fact]
    public void Cancellation_Propagates()
    {
        Assert.Throws<OperationCanceledException>(() => RedguardTalkScript.Read(Source(),
            RedguardTalkProgram.Read("menuNew()"), 0, new CancellationToken(true)));
    }
}

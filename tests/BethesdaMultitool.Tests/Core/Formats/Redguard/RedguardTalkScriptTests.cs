using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class RedguardTalkScriptTests
{
    // Menu at zero, one item guarded by global[5] == 0, local[9] receives menuSelection.
    // Answer 19 jumps to offset 78 and calls RTXp("pl01"), RTX("ac01"), then jumps back to menu zero.
    private static byte[] Script() => Convert.FromHexString(
        "02230000" + "03060500000007000000000027000000" + "02250003073F61736B0A050000000713000000" +
        "002400000A090226000000" + "030A0900000713000000004E0000000A0C070100000000044E000000" +
        "002A000107706C3031" + "002700010761633031" + "0400000000");

    private static readonly string[] FlagNames = ["a", "b", "c", "d", "e", "rescued"];
    private static readonly string[] MenuNewOnly = ["[functions]", "function menuNew parms 0"];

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

    [Fact]
    public void BranchUsesItsOwnLocalAnswerAndResolvesEachCallAgainstTheDatabase()
    {
        var menu = Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", Script(), Find, FlagNames, null,
            TestContext.Current.CancellationToken));
        var choice = Assert.Single(menu.Choices);
        Assert.Equal(19, choice.Answer);
        Assert.Equal("Ask about the harbor", choice.Text);
        Assert.Equal("rescued == 0", choice.Condition);
        Assert.Collection(choice.Lines,
            first => Assert.Equal(("pl01", true, 78), (first.Tag, first.Player, first.Offset)),
            second => Assert.Equal(("ac01", false, 87), (second.Tag, second.Player, second.Offset)));
        Assert.True(choice.ReplyComplete);
        Assert.Equal(0, choice.NextMenuOffset);
    }

    [Theory]
    [InlineData(16, 38)] // False branch lands inside the menu item's final argument.
    [InlineData(25, 0)] // The literal caption no longer binds an RTX record.
    [InlineData(52, 3)] // The dispatch examines a different local.
    [InlineData(56, 2)] // The dispatch chooses an answer the menu never registered.
    [InlineData(74, 200)] // The true edge leaves the owner script.
    public void AMenuNeedsMatchingCaptionConditionAndDispatch(int position, int value)
    {
        var bytes = Script();
        bytes[position] = (byte)value;
        Assert.Empty(RedguardTalkScript.Read("PORT", "GUIDE", bytes, Find, FlagNames, null,
            TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0x03)] // A new conditional needs the game's current state.
    [InlineData(0x1a)] // An explicitly qualified receiver cannot borrow the menu actor's identity.
    public void UnsupportedBranchPreservesOnlyItsDefinitePrefix(int opcode)
    {
        var bytes = Script();
        bytes[87] = (byte)opcode;
        var menu = Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", bytes, Find, FlagNames, null,
            TestContext.Current.CancellationToken));
        var choice = Assert.Single(menu.Choices);
        Assert.Equal("pl01", Assert.Single(choice.Lines).Tag);
        Assert.False(choice.ReplyComplete);
        Assert.Null(choice.NextMenuOffset);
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

    [Fact]
    public void MenuInventoryPredicateComparesTheCountToTheAuthoredValue()
    {
        var script = InventoryScript();
        var menu = Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", script, Find, FlagNames, null,
            TestContext.Current.CancellationToken));
        Assert.Equal("HaveItem(11) == 0", Assert.Single(menu.Choices).Condition);
        var named = Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", script, Find, FlagNames,
            new Dictionary<int, string> { [11] = "Amulet" }, TestContext.Current.CancellationToken));
        Assert.Equal("HaveItem(11, Amulet) == 0", Assert.Single(named.Choices).Condition);
        script[6] = 0x30; // A different function cannot borrow HaveItem's meaning.
        Assert.Empty(RedguardTalkScript.Read("PORT", "GUIDE", script, Find, FlagNames, null,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DefinitionsRequireTheExpectedCallableKindsAndAritiesAndPreserveFlagOrder()
    {
        var definitions = SupportedDefinitions();
        Assert.True(RedguardTalkScript.SupportsFunctions(definitions));
        Assert.Equal(["hour", "talking", "steps", "switch"], RedguardTalkScript.ReadFlagNames(definitions));
        definitions[83] = "task SetAttribute parms 2";
        Assert.False(RedguardTalkScript.SupportsFunctions(definitions));
        definitions[83] = "function SetAttribute parms 1";
        Assert.False(RedguardTalkScript.SupportsFunctions(definitions));
        Assert.False(RedguardTalkScript.SupportsFunctions(MenuNewOnly));
    }

    [Theory]
    [InlineData("02530002073100000007A0000000", true)] // SetAttribute(49,160)
    [InlineData("02520002073100000007A0000000", false)] // Different function
    [InlineData("00530002073100000007A0000000", false)] // Task opcode
    [InlineData("02530001073100000007A0000000", false)] // Wrong arity
    [InlineData("0253000207310000000AA0000000", false)] // Argument from a local
    [InlineData("1A010002530002073100000007A0000000", false)] // Qualified receiver
    public void OnlyAnUnqualifiedTwoLiteralAttributeCallContinuesToTheNextLine(string call, bool continues)
    {
        var original = Script();
        byte[] script = [.. original[..87], .. Convert.FromHexString(call), .. original[87..]];
        var choice = Assert.Single(Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", script, Find,
            FlagNames, null, TestContext.Current.CancellationToken)).Choices);
        Assert.Equal(continues ? 2 : 1, choice.Lines.Count);
        Assert.Equal("pl01", choice.Lines[0].Tag);
        Assert.Equal(continues, choice.ReplyComplete);
        if (continues)
        {
            Assert.Equal(("ac01", 101), (choice.Lines[1].Tag, choice.Lines[1].Offset));
            Assert.Equal(0, choice.NextMenuOffset);
        }
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("001A0000", true)] // Kotaro's showPlayer()
    [InlineData("001B0000", false)]
    [InlineData("001A0000001A0000", false)]
    public void AnEndingRequiresThePlayerReleaseUnlockBothResetsAndAnInObjectYield(string camera, bool complete)
    {
        var release = Convert.FromHexString("1A010002530002072C0000000700000000" + camera +
            "022200010700000000" + "0A03070000000000" + "060100070000000000" + "0500000000");
        byte[] script = [.. Script()[..87], .. release];
        var flags = RedguardTalkScript.ReadFlagNames(SupportedDefinitions());
        RedguardTalkChoice Choice(byte[] source) => Assert.Single(Assert.Single(RedguardTalkScript.Read(
            "PORT", "GUIDE", source, Find, flags, null, TestContext.Current.CancellationToken)).Choices);

        var choice = Choice(script);
        Assert.Equal("pl01", Assert.Single(choice.Lines).Tag);
        Assert.Equal(complete, choice.ReplyComplete);
        Assert.Null(choice.NextMenuOffset);
        if (!complete)
        {
            return;
        }

        // Each near miss starts from the complete spelling. All must remain unresolved.
        int[] mutations = [88, script.Length - 27, script.Length - 19, script.Length - 13,
            script.Length - 10, script.Length - 5, script.Length - 1];
        foreach (int index in mutations)
        {
            var changed = (byte[])script.Clone();
            changed[index] = 0xff;
            Assert.False(Choice(changed).ReplyComplete);
        }
        Assert.False(Choice(script[..^1]).ReplyComplete);
    }

    [Fact]
    public void JumpingBackToAnAlreadyWalkedReplyDoesNotRepeatItsLinesOrLinkToAMenu()
    {
        var script = Script();
        script[^4] = 78;
        var choice = Assert.Single(Assert.Single(RedguardTalkScript.Read("PORT", "GUIDE", script, Find,
            FlagNames, null, TestContext.Current.CancellationToken)).Choices);
        Assert.Equal(2, choice.Lines.Count);
        Assert.False(choice.ReplyComplete);
        Assert.Null(choice.NextMenuOffset);
    }

    [Fact]
    public void AllTruncatedPrefixesStayWithinTheObjectAndCancellationPropagates()
    {
        var bytes = Script();
        var token = TestContext.Current.CancellationToken;
        for (int end = 0; end < bytes.Length; end++)
        {
            var menus = RedguardTalkScript.Read("PORT", "GUIDE", bytes.AsSpan(0, end), Find, FlagNames, null, token);
            Assert.All(menus.SelectMany(menu => menu.Choices), choice => Assert.False(choice.ReplyComplete));
        }
        Assert.Throws<OperationCanceledException>(() =>
            RedguardTalkScript.Read("PORT", "GUIDE", bytes, Find, FlagNames, null, new CancellationToken(true)));
    }
}

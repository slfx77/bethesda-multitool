using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     BMT's menu reading of a Simkin script (<see cref="ShadowkeyMenuReader" />): pages, variants, items, effects and
///     the rules of its remarks, over scripts parsed and cut by the script records' own build
///     (<see cref="ShadowkeyScriptRecords" /> with a list), so each carries its bodies. Every fixture is a hand-written
///     literal with invented names and ids (no retail script, nor its shape, is here); every expected value is counted by
///     hand from it. Lines count CR LF, LF and a lone CR each as one line end.
/// </summary>
public sealed class ShadowkeyMenuReaderTests
{
    /// <summary>The Talk fixture: two methods, nested if and else blocks, items and an assignment (28 lines, LF).</summary>
    private static readonly string[] TalkLines =
    [
        "{",
        " Talk[ (p)",
        " {",
        "  if(Level.saved_Gate = 2)",
        "  {",
        "   AddStaticItem(40);",
        "   AddMenuItem(41, \"Leave\");",
        "  }",
        "  else",
        "  {",
        "   if(GetPlayer().QuestSolved(9))",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(42);",
        "    AddMenuItem(45, \"Quit\");",
        "   }",
        "   else",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(43);",
        "    AddMenuItem(44, \"Leave\");",
        "    GetPlayer().SetQuestSolved(9);",
        "    n = 1;",
        "   }",
        "  }",
        " } ]",
        " Leave[ () { Quit(); } ]",
        "}"
    ];

    private static readonly int[] TalkVariantLines = [5, 12, 18];

    private static readonly string[] TalkVariantHeads =
    [
        "If Level.saved_Gate = 2 at 4",
        "Else of Level.saved_Gate = 2 at 9; If GetPlayer().QuestSolved(9) at 11",
        "Else of Level.saved_Gate = 2 at 9; Else of GetPlayer().QuestSolved(9) at 17"
    ];

    /// <summary>The block ids of each Talk variant's heads (the cut numbers blocks by their opening braces: 1 If, 2 Else, 3 If, 4 Else).</summary>
    private static readonly string[] TalkHeadBlocks = ["1", "2,3", "2,4"];

    private static readonly bool[] NotCleared = [false, false];

    private static readonly bool[] ClearedTwice = [true, true];

    private static readonly bool[] ClearedItemsThenEffect = [true, true, false];

    private static readonly string[] TalkMembers = ["Talk", "Leave"];

    private static readonly string[] BodyWithin = ["If a", "While b", ""];

    private static readonly string[] TheThreeEntries = ["zero", "one", "two"];

    private static readonly string[] TargetsWritten = ["A", "a", "B", "F", "Quit", "x"];

    private static readonly int[] ItemOrdinals = [0, 2, 3];

    private static readonly string[] InitThenOnDisplay = ["OnDisplay", "init"];

    private static readonly string[] OnDisplayFirst = ["X", "onDisplay"];

    private static readonly string[] FileOrder = ["B", "A"];

    private static readonly string[] OwnerEffects = ["GetPlayer().saved_X = 1;", "Level.Y = 2;"];

    private static readonly string[] PastTheTable = ["string 9 is past the table's 3 entries"];

    private static readonly string[] UnstructuredLines =
        ["O (line 1), unstructured: a head whose ) is not followed by { at line 1"];

    private static readonly string[] MemberBound = ["1 more member not read (the 1024-member bound)"];

    private static readonly string[] VariantBound = ["M: 1 more variant not read (the 256-variant bound)"];

    private static readonly string[] ItemBound = ["M, variant 1: 1 more entry not read (the 1024-entry bound)"];

    private static readonly string[] OutsideBound = ["M, outside its variants: 1 more entry not read (the 1024-entry bound)"];

    private static readonly string[] LaterMember =
        ["a later member 'M' (line 3) is not read; the first declaration is at line 2"];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    /// <summary>
    ///     Talk has three variants whose lines are their <c>{</c> lines 5, 12 and 18; variant 2's heads are the else of
    ///     the outer if (keyword line 9) and the inner if (line 11); variant 1's items are not cleared, 2's and 3's are;
    ///     variant 3 holds two items, one effect and one other statement; Leave adds no item and has one effect. Catches:
    ///     the nested if made a variant of its own; the keyword's line printed for a variant; the else paired by depth.
    /// </summary>
    [Fact]
    public void TheTalkVariants()
    {
        var menu = Read(string.Join("\n", TalkLines) + "\n", TheThreeEntries);

        Assert.Equal(TalkMembers, menu.Members.Select(static m => m.Name));
        Assert.Null(menu.Entry);
        var talk = menu.Members[0];
        Assert.Equal(2, talk.Line);
        Assert.Equal(TalkVariantLines, talk.Variants.Select(static v => v.Line));
        Assert.Equal(TalkVariantHeads, talk.Variants.Select(static v => string.Join("; ", v.Heads.Select(Describe))));
        Assert.Equal(TalkHeadBlocks, talk.Variants.Select(static v => string.Join(",", v.Heads.Select(static h =>
            h.BlockId.ToString(CultureInfo.InvariantCulture)))));
        Assert.Equal(NotCleared, talk.Variants[0].Entries.Select(static e => e.Cleared));
        Assert.Equal(ClearedTwice, talk.Variants[1].Entries.Select(static e => e.Cleared));
        var third = talk.Variants[2];
        Assert.Equal(ClearedItemsThenEffect, third.Entries.Select(static e => e.Cleared));
        Assert.Equal(ShadowkeyMenuEntryKind.Effect, third.Entries[2].Kind);
        Assert.Equal("GetPlayer().SetQuestSolved(9);", third.Entries[2].Source);
        Assert.Equal(1, third.OtherStatements);
        Assert.Equal(0, talk.Variants[1].OtherStatements);
        Assert.Empty(talk.Outside);

        var leave = menu.Members[1];
        Assert.Equal(27, leave.Line);
        Assert.Empty(leave.Variants);
        var quit = Assert.Single(leave.Outside);
        Assert.Equal(ShadowkeyMenuEntryKind.Effect, quit.Kind);
        Assert.Equal("Quit();", quit.Source);
        Assert.Empty(quit.Within);
    }

    /// <summary>
    ///     A body that directly holds an item is the page's only variant (block 0, its line the first entry's): the items
    ///     in an if and a while below it are its entries with those heads in Within; the ClearMenu before the first item is
    ///     neither an entry nor counted, and clears all three. Catches: each nested block made a variant.
    /// </summary>
    [Fact]
    public void TheBodyIsTheOnlyVariantWhenItHoldsAnItem()
    {
        var menu = Read(
            "{ M[ () { ClearMenu(); if(a) { AddStaticItem(1); } while(b) { AddMenuItem(2, \"M\"); } AddStaticItem(3); } ] }",
            TheThreeEntries);

        var variant = Assert.Single(menu.Members[0].Variants);
        Assert.Equal(0, variant.BlockId);
        Assert.Equal(1, variant.Line);
        Assert.Empty(variant.Heads);
        Assert.Equal(BodyWithin,
            variant.Entries.Select(static e => string.Join("; ", e.Within.Select(static h => h.Kind + " " + h.Head))));
        Assert.All(variant.Entries, static e => Assert.True(e.Cleared));
        Assert.Equal(0, variant.OtherStatements);
    }

    /// <summary>
    ///     An effect, a ClearMenu, an item and an effect in that order: the entries are effect, item, effect, by statement
    ///     ordinal (0, 2, 3), and the ClearMenu before the first item is neither an entry nor another statement. Catches:
    ///     items and effects in separate lists (the order lost); the ClearMenu counted.
    /// </summary>
    [Fact]
    public void ItemsAndEffectsKeepOneOrder()
    {
        var menu = Read(
            "{ X[ () { GetPlayer().SetQuestAssigned(2,true); ClearMenu(); AddStaticItem(1); GetPlayer().StatModXP(5); } ] }",
            TheThreeEntries);

        var variant = Assert.Single(menu.Members[0].Variants);
        Assert.Equal(ItemOrdinals, variant.Entries.Select(static e => e.Ordinal));
        Assert.Equal(ShadowkeyMenuEntryKind.Effect, variant.Entries[0].Kind);
        Assert.Equal(ShadowkeyMenuEntryKind.StaticItem, variant.Entries[1].Kind);
        Assert.Equal(ShadowkeyMenuEntryKind.Effect, variant.Entries[2].Kind);
        Assert.Equal(0, variant.OtherStatements);
    }

    /// <summary>
    ///     A ClearMenu after the variant's first item is an effect, and the item before it is not cleared. Catches: every
    ///     ClearMenu dropped as the fact "no ClearMenu before" is about.
    /// </summary>
    [Fact]
    public void ALateClearMenuIsAnEffect()
    {
        var menu = Read("{ X[ () { AddStaticItem(1); ClearMenu(); } ] }", TheThreeEntries);

        var variant = Assert.Single(menu.Members[0].Variants);
        Assert.Equal(2, variant.Entries.Count);
        Assert.False(variant.Entries[0].Cleared);
        Assert.Equal(ShadowkeyMenuEntryKind.Effect, variant.Entries[1].Kind);
        Assert.Equal("ClearMenu();", variant.Entries[1].Source);
    }

    /// <summary>
    ///     With a three-entry table: an integer is a string id with its entry; a string a literal; a name assigned a
    ///     literal on the path a bare name with that literal; a ParseActionText argument an expression naming id 2; id 9
    ///     a string id with no text and a note that it is past the table. Catches: a ParseActionText text taken as the
    ///     item's own text; a past-the-table id silently empty; ids read 1-based.
    /// </summary>
    [Fact]
    public void TextsByKind()
    {
        var menu = Read(
            "{ M[ () { AddStaticItem(1); AddStaticItem(\"-----\"); t = \"Give\"; AddMenuItem(t, \"M\"); AddStaticItem(ParseActionText(2)); AddStaticItem(9); } ] }",
            TheThreeEntries);

        var texts = Assert.Single(menu.Members[0].Variants).Entries.Select(static e => e.Text!).ToList();
        Assert.Equal(5, texts.Count);
        Assert.Equal(ShadowkeyMenuTextKind.StringId, texts[0].Kind);
        Assert.Equal(1, texts[0].Id);
        Assert.Equal("one", texts[0].Value);
        Assert.Equal(ShadowkeyMenuTextKind.Literal, texts[1].Kind);
        Assert.Equal("-----", texts[1].Value);
        Assert.Equal(ShadowkeyMenuTextKind.BareName, texts[2].Kind);
        Assert.Equal("t", texts[2].Name);
        Assert.Equal("Give", texts[2].Value);
        Assert.Null(texts[2].Id);
        Assert.Equal(ShadowkeyMenuTextKind.Expression, texts[3].Kind);
        Assert.Equal("ParseActionText(2)", texts[3].Source);
        Assert.Equal(2, Assert.Single(texts[3].NamedIds));
        Assert.Equal(ShadowkeyMenuTextKind.StringId, texts[4].Kind);
        Assert.Equal(9, texts[4].Id);
        Assert.Null(texts[4].Value);
        Assert.Equal(PastTheTable, menu.Notes);
    }

    /// <summary>
    ///     The last assignment before the item decides, a call assigned to the name included: off the item's path (in an
    ///     if the item is not in) the text is an expression; inside a while that assigns the name again it is an
    ///     expression; <c>t = 5</c> before the item is a bare name with id 5; after <c>t = "x"; t = Next();</c> the text is
    ///     an expression, and inside a while that assigns <c>t = Next();</c> again too. Catches: the earlier on-path
    ///     assignment taken; a loop's first value taken; an integer literal read as a string; an assigned call not counted
    ///     as an assignment (the item would print "x", or the loop's first "a").
    /// </summary>
    [Fact]
    public void ABareNameTakesOnlyTheLastAssignmentOnItsPath()
    {
        var offPath = FirstText(Read("{ M[ () { t = \"y\"; if(a){ t = \"x\"; } AddStaticItem(t); } ] }", TheThreeEntries));
        var inLoop = FirstText(Read("{ M[ () { t = \"a\"; while(x){ AddStaticItem(t); t = \"b\"; } } ] }", TheThreeEntries));
        var number = FirstText(Read("{ M[ () { t = 5; AddStaticItem(t); } ] }", TheThreeEntries));
        var assignedCall = FirstText(Read("{ M[ () { t = \"x\"; t = Next(); AddStaticItem(t); } ] }", TheThreeEntries));
        var loopCall = FirstText(Read(
            "{ M[ () { t = \"a\"; while(c){ AddStaticItem(t); t = Next(); } } ] }", TheThreeEntries));

        Assert.Equal(ShadowkeyMenuTextKind.Expression, assignedCall.Kind);
        Assert.Null(assignedCall.Value);
        Assert.Equal(ShadowkeyMenuTextKind.Expression, loopCall.Kind);
        Assert.Null(loopCall.Value);
        Assert.Equal(ShadowkeyMenuTextKind.Expression, offPath.Kind);
        Assert.Equal("t", offPath.Source);
        Assert.Equal(ShadowkeyMenuTextKind.Expression, inLoop.Kind);
        Assert.Equal(ShadowkeyMenuTextKind.BareName, number.Kind);
        Assert.Equal(5, number.Id);
        Assert.Equal("t", number.Name);
    }

    /// <summary>Distinguish exact script members, skipped declarations, native names and dynamic targets.</summary>
    [Fact]
    public void TargetsByKind()
    {
        var menu = Read(
            "{ A[ () { AddMenuItem(1, \"A\"); AddMenuItem(1, \"a\"); AddMenuItem(1, \"B\"); AddMenuItem(1, \"F\"); AddMenuItem(1, \"Quit\"); AddMenuItem(1, x); } ] B[ (s) ; ] F[ 1 ] }",
            TheThreeEntries);

        var targets = Assert.Single(menu.Members[0].Variants).Entries.Select(static e => e.Target!).ToList();
        Assert.Equal(TargetsWritten, targets.Select(static t => t.Written));
        Assert.Equal(ShadowkeyMenuTargetKind.Member, targets[0].Kind);
        Assert.Equal("A", targets[0].MemberName);
        Assert.Equal(1, targets[0].MemberLine);
        Assert.Equal(ShadowkeyMenuTargetKind.NoMember, targets[1].Kind);
        Assert.Null(targets[1].MemberName);
        Assert.Equal(ShadowkeyMenuTargetKind.SkippedMember, targets[2].Kind);
        Assert.Equal(ShadowkeySimkinMemberKind.MethodWithoutBody, targets[2].SkippedKind);
        Assert.Equal(ShadowkeyMenuTargetKind.SkippedMember, targets[3].Kind);
        Assert.Equal(ShadowkeySimkinMemberKind.Field, targets[3].SkippedKind);
        Assert.Equal(ShadowkeyMenuTargetKind.NativeMenuMethod, targets[4].Kind);
        Assert.Null(targets[4].MemberName);
        Assert.Equal(ShadowkeyMenuTargetKind.NotLiteral, targets[5].Kind);
    }

    /// <summary>
    ///     Two members M on lines 2 and 3: a target M is the first (line 2), and the notes name the later one with both
    ///     lines. Catches: the later member matched; the note missing or with the reader's own line.
    /// </summary>
    [Fact]
    public void ALaterMemberOfTheNameIsNoTarget()
    {
        var menu = Read("{\n M[ () { AddMenuItem(1, \"M\"); } ]\n M[ () { } ]\n}", TheThreeEntries);

        var target = Assert.Single(Assert.Single(menu.Members).Variants).Entries[0].Target!;
        Assert.Equal(ShadowkeyMenuTargetKind.Member, target.Kind);
        Assert.Equal(2, target.MemberLine);
        Assert.Equal(LaterMember, menu.Notes);
    }

    /// <summary>
    ///     In a page, <c>o = GetOpener();</c> and <c>b = GetPlayer().IsGhost();</c> are other statements and
    ///     <c>m = OpenMenu("x");</c> an effect. Catches: every owner-chain call printed as an effect, assigned or not.
    /// </summary>
    [Fact]
    public void AnAssignedOwnerCallIsNoEffect()
    {
        var menu = Read(
            "{ P[ () { AddStaticItem(1); o = GetOpener(); b = GetPlayer().IsGhost(); m = OpenMenu(\"x\"); } ] }",
            TheThreeEntries);

        var variant = Assert.Single(menu.Members[0].Variants);
        var effect = Assert.Single(variant.Entries, static e => e.Kind == ShadowkeyMenuEntryKind.Effect);
        Assert.Equal("m = OpenMenu(\"x\");", effect.Source);
        Assert.Equal(2, variant.OtherStatements);
    }

    /// <summary>
    ///     Assignments to two bare names are other statements; assignments to a player and a level field are effects.
    ///     Catches: a bare name read as a flag of the game (an effect).
    /// </summary>
    [Fact]
    public void ABareNameIsNeverAnEffect()
    {
        var menu = Read(
            "{ ghost Init[ () { AddStaticItem(1); text = \"a\"; ghost = 1; GetPlayer().saved_X = 1; Level.Y = 2; } ] }",
            TheThreeEntries);

        var variant = Assert.Single(menu.Members[0].Variants);
        Assert.Equal(OwnerEffects,
            variant.Entries.Where(static e => e.Kind == ShadowkeyMenuEntryKind.Effect).Select(static e => e.Source));
        Assert.Equal(2, variant.OtherStatements);
    }

    /// <summary>
    ///     <c>self.Go();</c> with Go a kept method is an effect; <c>self.Other();</c> with no such method is another
    ///     statement. Catches: <c>self.</c> calls ignored, or all taken.
    /// </summary>
    [Fact]
    public void SelfCallsOfOwnMembersAreEffects()
    {
        var menu = Read("{ P[ () { AddStaticItem(1); self.Go(); self.Other(); } ] Go[ () { } ] }", TheThreeEntries);

        var variant = menu.Members[0].Variants[0];
        var effect = Assert.Single(variant.Entries, static e => e.Kind == ShadowkeyMenuEntryKind.Effect);
        Assert.Equal("self.Go();", effect.Source);
        Assert.Equal(1, variant.OtherStatements);
    }

    /// <summary>
    ///     An item after an if block that returns names the return's line (4); the item before the if names none.
    ///     Catches: no "after the return" at all; one on every item.
    /// </summary>
    [Fact]
    public void AnItemAfterAReturnBlockSaysSo()
    {
        var menu = Read("{\n P[ () {\n  AddStaticItem(1);\n  if(a){ x(); return; }\n  AddStaticItem(2);\n } ]\n}",
            TheThreeEntries);

        var items = menu.Members[0].Variants[0].Entries.Where(static e => e.Kind != ShadowkeyMenuEntryKind.Effect)
            .ToList();
        Assert.Equal(2, items.Count);
        Assert.Null(items[0].AfterReturnLine);
        Assert.Equal(4, items[1].AfterReturnLine);
    }

    /// <summary>
    ///     An item in the else of the very if whose block returns names no return; the item after the else names it
    ///     (line 3). Catches: the source-order rule applied to the else as well.
    /// </summary>
    [Fact]
    public void TheElseOfTheReturningIfIsNotAfterTheReturn()
    {
        var menu = Read("{\n P[ () {\n  if(a){ return; } else { AddStaticItem(1); }\n  AddStaticItem(2);\n } ]\n}",
            TheThreeEntries);

        var items = menu.Members[0].Variants[0].Entries.Where(static e => e.Kind != ShadowkeyMenuEntryKind.Effect)
            .ToList();
        Assert.Equal(2, items.Count);
        Assert.Null(items[0].AfterReturnLine);
        Assert.Equal(3, items[1].AfterReturnLine);
    }

    /// <summary>
    ///     A return held deeper in an outer if's then-branch: the item in that outer if's else names no return; the item
    ///     after the whole if and else names it (line 3). Catches: the exception applied to the if that directly holds the
    ///     return only (the else item would say "after the return at line 3"); the exception applied to every later item
    ///     (the control would lose its suffix).
    /// </summary>
    [Fact]
    public void TheElseOfAnOuterIfAroundTheReturnIsNotAfterTheReturn()
    {
        var menu = Read(
            "{\n P[ () {\n  if(a){ if(b){ return; } } else { AddStaticItem(1); }\n  AddStaticItem(2);\n } ]\n}",
            TheThreeEntries);

        var items = menu.Members[0].Variants[0].Entries.Where(static e => e.Kind != ShadowkeyMenuEntryKind.Effect)
            .ToList();
        Assert.Equal(2, items.Count);
        Assert.Null(items[0].AfterReturnLine);
        Assert.Equal(3, items[1].AfterReturnLine);
    }

    /// <summary>
    ///     257 sibling if blocks each holding an item: 256 variants are read and the notes say one more was not. Catches:
    ///     a silent cut; no cut.
    /// </summary>
    [Fact]
    public void TheVariantBoundIsStated()
    {
        var text = "{ M[ () { " + string.Concat(Enumerable.Repeat("if(a){ AddStaticItem(1); } ", 257)) + "} ] }";

        var menu = Read(text, TheThreeEntries);

        Assert.Equal(256, menu.Members[0].Variants.Count);
        Assert.Equal(VariantBound, menu.Notes);
    }

    /// <summary>
    ///     1,025 items in one body: 1,024 entries are read and the notes say one more was not; 1,025 effects in a member
    ///     that adds no item: 1,024 are read, the note names the place outside the variants. Catches: a silent cut; an
    ///     entry built past the bound and kept; the two places' sentences swapped.
    /// </summary>
    [Fact]
    public void TheEntryBoundsAreStated()
    {
        var items = Read("{ M[ () { " + string.Concat(Enumerable.Repeat("AddStaticItem(1); ", 1025)) + "} ] }",
            TheThreeEntries);
        var effects = Read("{ M[ () { " + string.Concat(Enumerable.Repeat("Quit(); ", 1025)) + "} ] }",
            TheThreeEntries);

        Assert.Equal(1024, Assert.Single(items.Members[0].Variants).Entries.Count);
        Assert.Equal(ItemBound, items.Notes);
        Assert.Equal(1024, effects.Members[0].Outside.Count);
        Assert.Empty(effects.Members[0].Variants);
        Assert.Equal(OutsideBound, effects.Notes);
    }

    /// <summary>
    ///     An item under <c>while(i != 0)</c> carries the loop head, printed <c>repeated while (i != 0)</c> as a suffix and
    ///     as a header part. Catches: a loop printed as an if or an "only when".
    /// </summary>
    [Fact]
    public void ALoopIsNotACondition()
    {
        var menu = Read("{ P[ () { AddStaticItem(0); while(i != 0) { AddStaticItem(1); } } ] }", TheThreeEntries);

        var head = Assert.Single(menu.Members[0].Variants[0].Entries[1].Within);
        Assert.Equal(ShadowkeySimkinBlockKind.While, head.Kind);
        Assert.Equal("i != 0", head.Head);
        Assert.Equal("repeated while (i != 0)", ShadowkeyMenuRecords.SuffixPart(head));
        Assert.Equal("repeated while (i != 0)", ShadowkeyMenuRecords.HeaderPart(head));
    }

    /// <summary>Entry selection uses the first exact Init or OnDisplay child.</summary>
    [Fact]
    public void TheEntryIsInitElseOnDisplay()
    {
        var initFirst = Read("{ OnDisplay[ () { } ] init[ () { } ] }", TheThreeEntries);
        var onDisplayFirst = Read("{ X[ () { } ] onDisplay[ () { } ] }", TheThreeEntries);
        var neither = Read("{ B[ () { } ] A[ () { } ] }", TheThreeEntries);

        Assert.Equal(InitThenOnDisplay, initFirst.Members.Select(static m => m.Name));
        Assert.Equal("OnDisplay", initFirst.Entry);
        Assert.Equal(OnDisplayFirst, onDisplayFirst.Members.Select(static m => m.Name));
        Assert.Null(onDisplayFirst.Entry);
        Assert.Equal(FileOrder, neither.Members.Select(static m => m.Name));
        Assert.Null(neither.Entry);
    }

    /// <summary>
    ///     An unstructured method is one line, its name with the reason, and nothing of it is read. Catches: a partial
    ///     page; the method dropped.
    /// </summary>
    [Fact]
    public void AnUnstructuredMemberIsNamedNotRead()
    {
        var menu = Read("{ O[ () { if(a) x(); } ] }", TheThreeEntries);

        var member = Assert.Single(menu.Members);
        Assert.Equal("a head whose ) is not followed by { at line 1", member.Unstructured);
        Assert.Empty(member.Variants);
        Assert.Empty(member.Outside);
        Assert.Equal(UnstructuredLines, ShadowkeyMenuRecords.LinesOf(menu, TheThreeEntries));
    }

    /// <summary>
    ///     1,025 methods each with one item: 1,024 are read and the notes say one more member was not read. Catches: a
    ///     silent cut; no cut.
    /// </summary>
    [Fact]
    public void TheBoundsAreStated()
    {
        var builder = new StringBuilder("{ ");
        for (var i = 0; i <= ShadowkeyMenuReader.MaximumMembers; i++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"M{i}[ () {{ AddStaticItem(1); }} ] ");
        }

        builder.Append('}');
        var menu = Read(builder.ToString(), TheThreeEntries);

        Assert.Equal(1024, menu.Members.Count);
        Assert.Equal("M1023", menu.Members[^1].Name);
        Assert.Equal(MemberBound, menu.Notes);
    }

    [Fact]
    public void TheFirstExactChildOwnsTheChoiceAndEntry()
    {
        var menu = Read("""
            { Init[ 1 ] Init[ () { } ] OnDisplay[ () {
                AddMenuItem(1,"Pick"); AddMenuItem(1,"pick"); AddMenuItem(1,"Silent");
                AddMenuItem(1,"qUiT",GetPlayer()); AddMenuItem(1,"UpdateMenu"); AddMenuItem(1,"GetOpener");
            } ]
            Pick[ 0 ] Pick[ () { } ] pick[ () { } ] Silent[ () ; ] Silent[ () { } ]
            qUiT[ () { } ] UpdateMenu[ () { } ] }
            """, TheThreeEntries);
        Assert.Equal("OnDisplay", menu.Entry);
        var entries = Assert.Single(menu.Members[0].Variants).Entries;
        var targets = entries.Select(entry => entry.Target!).ToArray();
        Assert.Equal(ShadowkeySimkinMemberKind.Field, targets[0].SkippedKind);
        Assert.Equal(5, targets[0].MemberLine);
        Assert.Equal(ShadowkeyMenuTargetKind.Member, targets[1].Kind);
        Assert.Equal(ShadowkeySimkinMemberKind.MethodWithoutBody, targets[2].SkippedKind);
        Assert.Equal("qUiT", targets[3].Written);
        Assert.Equal("Quit", targets[3].Native?.Name);
        Assert.Null(targets[3].MemberLine);
        Assert.Equal(ShadowkeyMenuTargetKind.Member, targets[4].Kind);
        Assert.Equal("GetOpener", targets[5].Native?.Name);
    }

    [Fact]
    public void RegisteredNamesCarryTheirReceiverAndFirstOrdinaryAlternative()
    {
        const string source = """
            { Page[ () { AddMenuItem(1,"CreateMenu"); AddMenuItem(1,"OpenMenu"); AddMenuItem(1,"SetPrevMenu"); } ]
              CreateMenu[ () { } ] }
            """;
        foreach (var receiver in Enum.GetValues<ShadowkeyMenuReceiver>())
        {
            var menu = Read(source, TheThreeEntries, receiver);
            var targets = Assert.Single(menu.Members[0].Variants).Entries.Select(entry => entry.Target!).ToArray();
            Assert.Equal(receiver, targets[1].Receiver);
            Assert.Equal(ShadowkeyMenuTargetKind.NativeMenuMethod, targets[1].Kind);
            Assert.Equal(new ShadowkeyMenuRegistration("OpenMenu", 110, 4, 2), targets[1].Native);
            Assert.Equal(receiver == ShadowkeyMenuReceiver.Ordinary ? ShadowkeyMenuTargetKind.Member :
                ShadowkeyMenuTargetKind.RegisteredScreenMethod, targets[0].Kind);
            Assert.Equal(receiver == ShadowkeyMenuReceiver.RegisteredScreen ? null : (int?)2, targets[0].MemberLine);
            Assert.Equal(receiver == ShadowkeyMenuReceiver.Ordinary ? ShadowkeyMenuTargetKind.NoMember :
                ShadowkeyMenuTargetKind.RegisteredScreenMethod, targets[2].Kind);
        }

        Assert.Equal(new ShadowkeyMenuRegistration("Quit", 50, 22, 4), ShadowkeyMenuNativeMethods.Find("QUIT"));
        Assert.Equal(new ShadowkeyMenuRegistration("ClearMenu", 105, 8, 0), ShadowkeyMenuNativeMethods.Find("ClearMenu"));
        Assert.Equal("GetOpener", ShadowkeyMenuNativeMethods.FindOrdinary("getopener"));
        Assert.Equal("ParseActionText", ShadowkeyMenuNativeMethods.FindRegisteredOnly("parseactiontext"));
        Assert.Null(ShadowkeyMenuNativeMethods.FindOrdinary("CreateMenu"));
        Assert.Null(ShadowkeyMenuNativeMethods.FindRegisteredOnly("OpenMenu"));
        Assert.Null(ShadowkeyMenuNativeMethods.Find("Qu\u0131t"));
        Assert.Null(ShadowkeyMenuNativeMethods.Find("UpdateMenu"));
    }

    /// <summary>The one parsed script of a one-file install, cut by the script records' build, read as a menu.</summary>
    private static ShadowkeyMenuScript Read(string text, string[] english,
        ShadowkeyMenuReceiver receiver = ShadowkeyMenuReceiver.Unknown)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem("test", ("m.s", Encoding.Latin1.GetBytes(text)));
        var scripts = ShadowkeyScriptInventory.List(install, "", token);
        var parsed = new List<ShadowkeyParsedScript>();
        _ = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, token);
        return ShadowkeyMenuReader.Read(Assert.Single(parsed), english, token, receiver);
    }

    /// <summary>The text of the first item of the first member's first variant.</summary>
    private static ShadowkeyMenuText FirstText(ShadowkeyMenuScript menu)
    {
        return menu.Members[0].Variants[0].Entries.First(static e => e.Kind != ShadowkeyMenuEntryKind.Effect).Text!;
    }

    private static string Describe(ShadowkeyMenuHead head)
    {
        return head.Kind == ShadowkeySimkinBlockKind.Else
            ? string.Create(CultureInfo.InvariantCulture, $"Else of {head.IfHead} at {head.Line}")
            : string.Create(CultureInfo.InvariantCulture, $"{head.Kind} {head.Head} at {head.Line}");
    }
}

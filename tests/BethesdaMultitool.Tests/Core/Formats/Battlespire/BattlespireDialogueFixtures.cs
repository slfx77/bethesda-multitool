using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A Battlespire install of one talker for the Dialogue view's tests (BS-TALK-VIEW-2), written as TXT.BSA's
///     spreadsheet exports are: the reader tests' table (BattlespireTalkReaderTests.Table) with its title line in the
///     retail shape, a tab after the title (76 of 76 retail title lines), and the conversation tests' talkcheck file
///     (two talkcheck lines, First to Fourth +, a GotoRandom table); one level L1.BS6 whose FLAD 579 ("scamp") names
///     sk1 and whose OBJD 450 sets cogpage. By the conversation tests' walk: starts SK1A31 (a bare-word talkcheck line,
///     never true), SK1A21, SK1A11, SK1A41 (a status message), SK1A99 (no line holds it), SK1A12 and SK1A21 (the random
///     rows, 40 and 60 in 100); steps SK1A31 (its drawing never ends), SK1A21 (one reply, its line break losing SK1A2B),
///     SK1A11 and SK1A12 (the shared replies SK1A1A to SK1A1C).
/// </summary>
internal static class BattlespireDialogueFixtures
{
    /// <summary>The table: line 1 the title "Scamp Oathkin" and a tab, then the reader tests' lines 2 to 11.</summary>
    public const string Table =
        "\t\tScamp Oathkin\t\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSK1A11\tDrop it!\tSK1A1A\tTRUE\t\t\tFine.\tEND\tDROPREADYWEAPON\t\t\t\r\n" +
        "\tSK1A12\tDrop it now!\tSK1A1B\t&Mad\t\t\tNo.\tSK1A21\tCommand SK_4\t&Mad AND &Rude\t&Extra\t\r\n" +
        "\t\t\tSK1A1C\tPCFemale\t\t\tMaybe.\t01-50: SK1A21 51-00: SK1A31\tTeleport_0 AND Summon VM_2\t\t\t\r\n" +
        "\tSK1A21\tWhat?\tSK1A2A\tTRUE\t\t\tVerse one\r\n" +
        "verse two\tEND\tKill AND WraithMeltSFX\t\t\t\r\n" +
        "\t\t\tSK1A2B\tTRUE\t\t\tLost.\tEND\t\t\t\r\n" +
        "\r\n" +
        "\tSK1A31\tHang here.\tSK1A3A\tTRUE\t\t\tOops.\tEND\t\t\t\r\n" +
        "\tSK1A41\t[[It hisses.]]\t\t\t\t\t\t\t\t\t\t\r\n";

    /// <summary>The talkcheck file of BattlespireTalkConversationTests, line for line (16 lines).</summary>
    public const string Check =
        "\tRandom Talk Tables\t\t\r\n\t\t\t\r\n\ttalkcheck\t\t\r\n" +
        "Scamp\tSKNoTalk\tSK1A31\tlocal\r\n\t&Mad AND NOT &Calm\tSK1A21\t\r\n\t\t\t\r\n" +
        "\ttalktable\t\t\r\n\tFirst\tSK1A11\tglobal\r\n\tSecond\tSK1A41\t\r\n\tThird\tSK1A99\t\r\n" +
        "\tFourth +\tGotoRandom\t\r\n\t\t\t\r\n\tRandom\tMale PC\t\r\n\t\tTalkGroup\tNotes\r\n" +
        "\t01-40\tSK1A12\t\r\n\t41-00\tSK1A21\t\r\n";

    /// <summary>The catalog of the words.</summary>
    public static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     TXT.BSA's entries: SK1B.TXT (both sexes; BTXT 0x21000000) and SK1T.TXT (0x21000001); with
    ///     <paramref name="bySex" />, SK1M.TXT and SK1F.TXT (the same lines) in SK1B's place.
    /// </summary>
    public static List<(string Name, byte[] Bytes)> Texts(bool bySex = false)
    {
        var check = BattlespireTalkText.Bytes(Check);
        var texts = new List<(string Name, byte[] Bytes)>();
        if (bySex)
        {
            texts.Add(("SK1M.TXT", check));
            texts.Add(("SK1F.TXT", check));
        }
        else
        {
            texts.Add(("SK1B.TXT", check));
        }

        texts.Add(("SK1T.TXT", BattlespireTalkText.Bytes(Table)));
        return texts;
    }

    /// <summary>L1.BS6: OBJD 450 sets cogpage (STRU 0x77); FLAD 579, sprite "scamp", talks as sk1 (STRU 0x6C).</summary>
    public static Bs6File Level()
    {
        var level = new Bs6TestLevelBuilder();
        level.AddMesh("block");
        level.AddObjectWithStruct(450, 0, (0, 0, 0), (0, 0, 0), BattlespireTalkInstall.FlagKind, "&cogpage\0"u8.ToArray())
            .AddFlatWithStruct(579, "scamp", (1, 2, 3), BattlespireTalkInstall.TalkerKind, "sk1\0"u8.ToArray());
        return Bs6File.Parse(level.Build(), "L1.BS6");
    }

    /// <summary>The view of the install.</summary>
    public static BattlespireDialogueView View(bool bySex = false)
    {
        return BattlespireDialogueView.Build(Texts(bySex), [Level()], Strings, TestContext.Current.CancellationToken);
    }

    /// <summary>The only talker's quest node.</summary>
    public static QuestDialogueNode Node(BattlespireDialogueView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Assert.Single(view.Tree.QuestTrees.Values);
    }

    /// <summary>A listed step of the only talker by its code.</summary>
    public static TopicDialogueNode Step(BattlespireDialogueView view, string code)
    {
        return Node(view).Topics.Single(topic => topic.Topic!.EditorId == code);
    }

    /// <summary>A reply topic by its Replycode.</summary>
    public static TopicDialogueNode Reply(BattlespireDialogueView view, string code)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.ExtraTopics.Single(topic => topic.Topic!.EditorId == code);
    }
}

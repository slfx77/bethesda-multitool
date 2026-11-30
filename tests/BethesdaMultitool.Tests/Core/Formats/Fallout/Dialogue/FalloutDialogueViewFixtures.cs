using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     A Fallout 2 install of four scripts, built from bytes (F12-SCRIPT-READ's assembler), for the Dialogue view's
///     tests. TEST (listed, "a tester"): talk_p_proc starts the dialogue, says "Who are you?" and offers three options,
///     "Goodbye." (under local 4 is 0) and "Again." to Zulu and "Sixth." to Alpha, then floats "Floating." over the
///     player; Zulu says "Hello." and offers "Floating." to itself; Alpha holds nothing (a Choice step); Orphan says a
///     line nothing reaches. TWIN (listed, "another tester") and STRAY (not in SCRIPTS.LST) say "Hello." (list 1,
///     message 102) from start. QUIET (listed) says a line nothing reaches and has no conversation. On request a fifth,
///     MUTE (listed last), starts the dialogue and floats a line, with no reply, message or option instruction.
/// </summary>
internal static class FalloutDialogueViewFixtures
{
    /// <summary>The message file of list 1 (TEST's line).</summary>
    public const string Messages =
        "{101}{}{Who are you?}{102}{}{Hello.}{103}{}{Goodbye.}{104}{}{Again.}{105}{}{Floating.}{106}{}{Sixth.}";

    /// <summary>The catalog of the words.</summary>
    public static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>start_gdialog(1, self_obj, 4, -1, -1): five values, then the call.</summary>
    public static FalloutScriptBody StartDialogue(this FalloutScriptBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return body.Int(1).Word(0x80BC).Int(4).Int(-1).Int(-1).Word(0x80DE);
    }

    /// <summary>TEST's script.</summary>
    public static byte[] TestScript()
    {
        return new FalloutScriptAssembler()
            .Procedure("talk_p_proc", body => body.Begin().StartDialogue()
                .Reply(101)
                .Target("skip").Int(4).Word(0x80C1).Int(0).Word(0x8033).Word(0x802F)
                .Option(4, 103, 2)
                .Label("skip")
                .Option(-3, 106, 3)
                .Option(4, 104, 2)
                .FloatMessage(b => b.Word(0x80BF))
                .Return())
            .Procedure("Zulu", body => body.Begin().Reply(102).Option(4, 105, 2).Return())
            .Procedure("Alpha", body => body.Begin().Return())
            .Procedure("Orphan", body => body.Begin().Reply(103).Return())
            .Build();
    }

    /// <summary>
    ///     MUTE's script: talk_p_proc starts the dialogue and floats "Floating." over the player; it holds no
    ///     gsay_reply, gsay_message, gsay_option or giq_option.
    /// </summary>
    public static byte[] MuteScript()
    {
        return new FalloutScriptAssembler()
            .Procedure("talk_p_proc", body => body.Begin().StartDialogue().FloatMessage(b => b.Word(0x80BF)).Return())
            .Build();
    }

    /// <summary>
    ///     The install: SCRIPTS.LST, list 1's message file and the four scripts; with <paramref name="withMute" />,
    ///     MUTE too, listed after the others so no other script's list number moves. STRAY's file stem is
    ///     <paramref name="strayStem" /> (another stem moves it in the install's script order).
    /// </summary>
    public static MemoryGameFileSystem Files(bool withMute = false, string strayStem = "STRAY")
    {
        var hello = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Return())
            .Build();
        var quiet = new FalloutScriptAssembler()
            .Procedure("Helper", body => body.Begin().Reply(103).Return())
            .Build();
        var list = "Test.int ; a tester # local_vars=0\r\n" +
                   "Quiet.int ; a quiet one # local_vars=0\r\n" +
                   "Twin.int ; another tester # local_vars=0\r\n";
        List<(string Path, byte[] Bytes)> files =
        [
            (@"SCRIPTS\SCRIPTS.LST", Encoding.Latin1.GetBytes(withMute
                ? list + "Mute.int ; a mute one # local_vars=0\r\n"
                : list)),
            (@"SCRIPTS\TEST.INT", TestScript()),
            (@"SCRIPTS\QUIET.INT", quiet),
            (@"SCRIPTS\TWIN.INT", hello),
            (@"SCRIPTS\" + strayStem + ".INT", hello),
            (@"TEXT\ENGLISH\DIALOG\Test.MSG", Encoding.Latin1.GetBytes(Messages))
        ];
        if (withMute)
        {
            files.Add((@"SCRIPTS\MUTE.INT", MuteScript()));
        }

        return new MemoryGameFileSystem("memory", [.. files]);
    }

    /// <summary>
    ///     The view of the install (with MUTE when <paramref name="withMute" />), with no carriers unless
    ///     <paramref name="carriersOf" /> gives them.
    /// </summary>
    public static FalloutDialogueView View(
        Func<IReadOnlyList<int>, IReadOnlyList<FalloutCarrier>>? carriersOf = null, bool withMute = false)
    {
        using var files = Files(withMute);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        return FalloutDialogueView.Build(install, FalloutConversationContext.Of(install, null, Strings), carriersOf,
            TestContext.Current.CancellationToken);
    }

    /// <summary>A script of the view by its stem.</summary>
    public static FalloutDialogueScript Script(FalloutDialogueView view, string stem)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Scripts.Single(script => script.Conversation.Stem == stem);
    }

    /// <summary>A script's picker topics, as its quest node lists them.</summary>
    public static List<TopicDialogueNode> PickerSteps(FalloutDialogueView view, string stem)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Tree.QuestTrees[Script(view, stem).QuestFormId].Topics;
    }

    /// <summary>A step of a script (a picker step or a Choice step) by its procedure's name.</summary>
    public static TopicDialogueNode Step(FalloutDialogueView view, string stem, string procedure)
    {
        ArgumentNullException.ThrowIfNull(view);
        var quest = Script(view, stem).QuestFormId;
        return view.Tree.QuestTrees[quest].Topics.Concat(view.ExtraTopics).Single(topic =>
            topic.Topic!.QuestFormId == quest
            && topic.Topic.Fallout!.Kind is FalloutTopicKind.Start or FalloutTopicKind.Node or FalloutTopicKind.Choice
            && topic.Topic.EditorId == procedure);
    }

    /// <summary>An option topic of a script by its text.</summary>
    public static TopicDialogueNode Option(FalloutDialogueView view, string stem, string text)
    {
        ArgumentNullException.ThrowIfNull(view);
        var quest = Script(view, stem).QuestFormId;
        return view.ExtraTopics.Single(topic =>
            topic.Topic!.QuestFormId == quest && topic.Topic.Fallout!.Kind == FalloutTopicKind.Option
            && topic.TopicName == text);
    }
}

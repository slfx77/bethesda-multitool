using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using BethesdaMultitool.Tests.Core.Worlds.Tactics;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     A Fallout Tactics install for the speech view's tests (TAC-SPEECH), in one in-memory layer: every mission byte
///     written by the independent world writer (<see cref="TacticsMissionWorldBuilder" />) and the BCL's zlib writer,
///     every speech file written here.
/// </summary>
/// <remarks>
///     <para>
///         <c>locale/game/generic_mission.txt</c> defines <c>T_Guard_A01</c> ("Generic wins."). The mission's speech
///         file <c>locale/missions/test/Test Speech.txt</c> defines <c>T_Guard_A00</c>, <c>T_Guard_A01</c> again
///         (refused: generic's is first), <c>T_Guard_A02</c> (quoted, with a <c>\n</c> escape), <c>T_Boss_A00_W</c>
///         twice (the second refused), <c>MISSION_01_BRIEF</c>, then <c>MISSION_00_OLD_BRIEF</c> (first in key order),
///         <c>MISSION_01_DEBRIEF_A01</c>, <c>title_T_Win</c> and <c>T_Win</c>. Voice files beside it:
///         <c>T_BOSS_A00_W.MP3</c> (another case), <c>T_Boss_A00_Wclean.mp3</c>, <c>Test Speech_BRIEF.mp3</c>,
///         <c>T_Win.mp3</c> and <c>T_Guard_A00.mp3</c> (beside a Floating row, never played).
///     </para>
///     <para>
///         <see cref="Mission" /> places three actors in slots 2 to 4: <c>Boss</c> (Click Speech <c>Boss_A00_W</c>),
///         <c>Guard</c> (Random Speech <c>Guard_A00_F</c>) and one with no Tag Name whose Click Speech is the editor's
///         <c>None</c>. Its speech list: <c>Guard_A00_F</c> (Floating; rows T_Guard_A00/E1, None, T_Missing/E3,
///         T_Guard_A01, an empty key, T_Guard_A02/E6; default E_Default), <c>Boss_A00_W</c> (Windowed; T_Boss_A00_W and
///         five None; default Boss_A00_W) and <c>Empty_F</c> (Floating; six None). Its triggers: 1 <c>Boss answers</c>
///         (Speech Occured Boss_A00_W; Set Click Speech of Guard to Guard_A00_F and a Set Variable), 2 <c>Force
///         boss</c> (Always; Force Speech of Boss with Boss_A00_W, blocking stored), 3 <c>Win</c> (Speech Occured E1;
///         Display World Text T_Win, Add text to Debrief text list MISSION_01_DEBRIEF_A01 at position 1, Display
///         Debrief window and text). <see cref="Quiet" /> is the builder's default world: no speech.
///     </para>
///     <para>
///         <see cref="OddFiles" /> is a second install (TAC-SPEECH fix pass), apart so the first one's counts stay:
///         <c>odd.mis</c>, its speech file defining <c>S_A</c>, <c>S_Empty</c> (an empty line) and <c>S_Talk</c>, no
///         voice file. Two actors in slots 2 and 3: <c>Idler</c> (Random Speech <c>Talk_W</c>) and <c>Talker</c>
///         (Click Speech <c>Talk_W</c>). Its speech list: <c>Shift_F</c> (Floating; S_Missing/E1, S_A with no event,
///         S_Empty, three None; default E_Default), <c>Talk_W</c> (Windowed; S_Talk and five None; default
///         Talk_Done) and <c>Odd_X</c> (version 1, so no default event; mode byte 2; S_Talk and five None). One
///         trigger, 1 <c>Answer</c> (Speech Occured E1 and a Variable Check; Set Random Speech of Setter to Talk_W,
///         Force Speech of Talker with Talk_W, blocking stored).
///     </para>
/// </remarks>
internal static class TacticsSpeechFixtures
{
    public const string Mission = "campaigns/missions/core/test.mis";
    public const string Quiet = "campaigns/missions/core/quiet.mis";
    public const string SpeechFile = "locale/missions/test/Test Speech.txt";
    public const string OddMission = "campaigns/missions/core/odd.mis";
    public const string OddSpeechFile = "locale/missions/odd/Odd Speech.txt";

    public const string Generic = "// generic lines, loaded first\r\nT_Guard_A01 = {Generic wins.}\r\n";

    public const string Speech =
        "// The test mission's speech\r\n" +
        "T_Guard_A00 = {Halt!}\r\n" +
        "T_Guard_A01 = {The mission's copy, refused.}\r\n" +
        "T_Guard_A02 \"Stop right\\nthere.\"\r\n" +
        "T_Boss_A00_W = {Welcome to the bunker.}\r\n" +
        "T_Boss_A00_W = {A second definition, refused.}\r\n" +
        "MISSION_01_BRIEF = {Your orders.}\r\n" +
        "MISSION_00_OLD_BRIEF = {An older briefing.}\r\n" +
        "MISSION_01_DEBRIEF_A01 = {Well done.}\r\n" +
        "title_T_Win = {Victory}\r\n" +
        "T_Win = {You won.}\r\n";

    public const string OddSpeech = "S_A = {Shifted.}\r\nS_Empty = {}\r\nS_Talk = {Talk to me.}\r\n";

    /// <summary>The catalog of the words.</summary>
    public static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>A voice file's bytes: only its presence is read.</summary>
    private static readonly byte[] Mp3 = [1];

    private static readonly (string Key, string Event)[] GuardRows =
    [
        ("T_Guard_A00", "E1"), ("None", ""), ("T_Missing", "E3"), ("T_Guard_A01", ""), ("", ""), ("T_Guard_A02", "E6")
    ];

    private static readonly (string Key, string Event)[] BossRows =
        [("T_Boss_A00_W", ""), ("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", "")];

    private static readonly (string Key, string Event)[] EmptyRows =
        [("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", "")];

    private static readonly (string Key, string Event)[] ShiftRows =
        [("S_Missing", "E1"), ("S_A", ""), ("S_Empty", ""), ("None", ""), ("None", ""), ("None", "")];

    private static readonly (string Key, string Event)[] TalkRows =
        [("S_Talk", ""), ("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", "")];

    /// <summary>The install's one layer.</summary>
    public static MemoryGameFileSystem Files()
    {
        var world = TacticsMissionWorldBuilder.Build(new TacticsMissionWorldBuilder.Options
        {
            SpeechFile = SpeechFile,
            Entities =
            [
                ("Actor", 10f, 32f, 5f, "CORE_boss"),
                ("Actor", 12f, 32f, 5f, "CORE_guard"),
                ("Actor", 14f, 32f, 5f, "CORE_guard")
            ],
            EntityProperties =
            [
                [("Tag Name", "Boss"), ("Click Speech", "Boss_A00_W")],
                [("Tag Name", "Guard"), ("Random Speech", "Guard_A00_F")],
                [("Click Speech", "None")]
            ],
            SpeechNodes =
            [
                new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 0, "Guard_A00_F", GuardRows, "E_Default"),
                new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 1, "Boss_A00_W", BossRows, "Boss_A00_W"),
                new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 0, "Empty_F", EmptyRows, string.Empty)
            ],
            Triggers =
            [
                new TacticsMissionWorldBuilder.TriggerEntry("Boss answers", 0x3F80_0000, 0, 0, 0,
                [
                    ("Set Click Speech", TacticsSyntheticBytes.TextBag(("Set Click Speech for Unit", "Guard"),
                        ("to", "Guard_A00_F"))),
                    ("Set Variable", TacticsSyntheticBytes.TextBag(("Variable", "CVAR_X"), ("Value", "TRUE")))
                ],
                [("Speech Occured", TacticsSyntheticBytes.TextBag(("Speech Event was", "Boss_A00_W")))]),
                new TacticsMissionWorldBuilder.TriggerEntry("Force boss", 0x3F80_0000, 0, 0, 0,
                    [("Force Speech", ForceBag("Boss", "Boss_A00_W"))],
                    [("Always", TacticsSyntheticBytes.TextBag())]),
                new TacticsMissionWorldBuilder.TriggerEntry("Win", 0x3F80_0000, 0, 0, 0,
                [
                    ("Display World Text", TacticsSyntheticBytes.TextBag(("Text Label", "T_Win"))),
                    ("Add text to Debrief text list", DebriefBag("MISSION_01_DEBRIEF_A01", 1)),
                    ("Display Debrief window and text", TacticsSyntheticBytes.TextBag())
                ],
                [("Speech Occured", TacticsSyntheticBytes.TextBag(("Speech Event was", "E1")))])
            ]
        });
        return new MemoryGameFileSystem("test",
            (Mission, TacticsWorldTestData.Mission("68", world)),
            (Quiet, TacticsWorldTestData.Mission("68", TacticsMissionWorldBuilder.Build())),
            ("locale/game/generic_mission.txt", Encoding.ASCII.GetBytes(Generic)),
            (SpeechFile, Encoding.ASCII.GetBytes(Speech)),
            ("locale/missions/test/T_BOSS_A00_W.MP3", Mp3),
            ("locale/missions/test/T_Boss_A00_Wclean.mp3", Mp3),
            ("locale/missions/test/Test Speech_BRIEF.mp3", Mp3),
            ("locale/missions/test/T_Win.mp3", Mp3),
            ("locale/missions/test/T_Guard_A00.mp3", Mp3));
    }

    /// <summary>The second install's one layer (the remarks' second paragraph).</summary>
    public static MemoryGameFileSystem OddFiles()
    {
        var world = TacticsMissionWorldBuilder.Build(new TacticsMissionWorldBuilder.Options
        {
            SpeechFile = OddSpeechFile,
            Entities =
            [
                ("Actor", 10f, 32f, 5f, "CORE_idler"),
                ("Actor", 12f, 32f, 5f, "CORE_talker")
            ],
            EntityProperties =
            [
                [("Tag Name", "Idler"), ("Random Speech", "Talk_W")],
                [("Tag Name", "Talker"), ("Click Speech", "Talk_W")]
            ],
            SpeechNodes =
            [
                new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 0, "Shift_F", ShiftRows, "E_Default"),
                new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 1, "Talk_W", TalkRows, "Talk_Done"),
                new TacticsMissionWorldBuilder.SpeechNodeEntry("1", 2, "Odd_X", TalkRows, "never written")
            ],
            Triggers =
            [
                new TacticsMissionWorldBuilder.TriggerEntry("Answer", 0x3F80_0000, 0, 0, 0,
                [
                    ("Set Random Speech", TacticsSyntheticBytes.TextBag(("Set Random Speech for Unit", "Setter"),
                        ("to", "Talk_W"))),
                    ("Force Speech", ForceBag("Talker", "Talk_W"))
                ],
                [
                    ("Speech Occured", TacticsSyntheticBytes.TextBag(("Speech Event was", "E1"))),
                    ("Variable Check", TacticsSyntheticBytes.TextBag(("Variable", "CVAR_X"), ("Value", "TRUE")))
                ])
            ]
        });
        return new MemoryGameFileSystem("odd",
            (OddMission, TacticsWorldTestData.Mission("68", world)),
            (OddSpeechFile, Encoding.ASCII.GetBytes(OddSpeech)));
    }

    /// <summary>The install's speech.</summary>
    public static TacticsSpeechInstall Install()
    {
        using var files = Files();
        return TacticsSpeechInstall.Read(files, TestContext.Current.CancellationToken);
    }

    /// <summary>The view of the install.</summary>
    public static TacticsDialogueView View()
    {
        return TacticsDialogueView.Build(Install(), Strings, TestContext.Current.CancellationToken);
    }

    /// <summary>The view of the second install (<see cref="OddFiles" />).</summary>
    public static TacticsDialogueView OddView()
    {
        using var files = OddFiles();
        return TacticsDialogueView.Build(TacticsSpeechInstall.Read(files, TestContext.Current.CancellationToken),
            Strings, TestContext.Current.CancellationToken);
    }

    /// <summary>A listed topic of the only mission by its title.</summary>
    public static TopicDialogueNode Topic(TacticsDialogueView view, string title)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Assert.Single(view.Tree.QuestTrees.Values).Topics.Single(topic =>
            (topic.Topic?.Classic is TacticsTopicDetail { Play: { } play } ? play.Node.Name : topic.TopicName) == title);
    }

    /// <summary>
    ///     A Force Speech bag: blocking stored set, then the unit and the node (the retail property order).
    /// </summary>
    private static byte[] ForceBag(string unit, string node)
    {
        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(3),
            TacticsSyntheticBytes.Ascii("blocking"),
            TacticsSyntheticBytes.U32(1),
            TacticsSyntheticBytes.U32(1),
            [1],
            Text("Unit", 19, unit),
            Text("will use speech node", 9, node));
    }

    /// <summary>The debrief bag: a text Keyname, then an integer Position (code 3, four bytes).</summary>
    private static byte[] DebriefBag(string key, int position)
    {
        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(2),
            Text("Keyname", 4, key),
            TacticsSyntheticBytes.Ascii("Position"),
            TacticsSyntheticBytes.U32(3),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.I32(position));
    }

    /// <summary>
    ///     A text property of type <paramref name="type" />: name, type, size, then u32 length and ASCII.
    /// </summary>
    private static byte[] Text(string name, uint type, string value)
    {
        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Ascii(name),
            TacticsSyntheticBytes.U32(type),
            TacticsSyntheticBytes.U32((uint)(4 + value.Length)),
            TacticsSyntheticBytes.Ascii(value));
    }
}

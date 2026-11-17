using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile conversation records (<c>OMCV</c>) of
///     <see cref="OblivionMobileRecordSource" /> on the three J2ME builds (2006-7-14, China 2007-9-20, China 2007-9-10),
///     each from its JAR. The builds are fixed files, so every count is exact.
///     <para>
///         Sources of the pinned values, each named beside its assertion: the main session's independent decoder of the
///         same bytes, <c>TestOutput/mobile-20261111/OM-DIALOGUE/measure/measure-out-3.txt</c> (M1 to M18, cited "M1
///         line 133"); and the listings that the committed speaker notes produced for the English build,
///         <c>TestOutput/mobile-20261111/OM-DIALOGUE-WALK/look-034/scripts/*.txt</c> (the offsets, labels, lang ids and
///         texts of the worked examples). Where a pin is the conversation reader's own wording of a measured fact, the
///         comment says which. A value that only this test's first run can give is marked FIRST-RUN and its test prints
///         it in the failure message.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileConversationRecordRetailTests
{
    private const string English = "2006-7-14";
    private const string China0920 = "2007-9-20";
    private const string China0910 = "2007-9-10";

    private const string CensusEnglish =
        "Repeatable not known: 5 (l01_1r_Conversation04, l04_4r_Conversation05, l04_4r_Conversation06," +
        " l04_4r_Conversation07, l06_a_Conversation05)\n" +
        "Repeatable once each time it is armed: armed on the walks of 2 starts (depends on play): 2 " +
        "(l02_2_Conversation13, l02_2_Conversation29)\n" +
        "Repeatable once each time it is armed: start label 10 can run again (depends on play): 1 " +
        "(l02_2_Conversation36)\n" +
        "Repeatable once each time it is armed: start label 13 can run again (depends on play): 1 " +
        "(l02_2_Conversation19)\n" +
        "Repeatable once each time it is armed: start label 19 can run again (depends on play): 1 " +
        "(l02_2_Conversation21)\n" +
        "Repeatable once each time it is armed: start label 21 can run again (depends on play): 1 " +
        "(l02_2_Conversation23)\n" +
        "Repeatable once each time it is armed: start label 33 can run again (depends on play): 1 " +
        "(l02_2_Conversation34)\n" +
        "Repeatable once each time the script is loaded: 16\n" +
        "Repeatable once per load of the script: 23\n" +
        "Repeatable yes: 22\n" +
        "Repeatable yes, on 2 of 6 cells: 1 (l01_1_Conversation25)\n" +
        "Repeatable yes, on 4 of 8 cells: 1 (l06_6a_Conversation16)\n" +
        "most Starts lines: 4 (l02_2_Conversation17)\n" +
        "longest Starts: 1664 characters (l02_2_Conversation17)\n" +
        "longest Lines: 2192 characters (l02_2_1_Conversation01)\n" +
        "largest Lines total of one script: 4448 characters (l02_2.scr)";

    private const string CensusChina0920 =
        "Repeatable not known: 5 (l01_1r_Conversation04, l04_4r_Conversation05, l04_4r_Conversation06," +
        " l04_4r_Conversation07, l06_a_Conversation05)\n" +
        "Repeatable once each time it is armed: armed on the walks of 2 starts (depends on play): 2 " +
        "(l02_2_Conversation13, l02_2_Conversation29)\n" +
        "Repeatable once each time it is armed: start label 10 can run again (depends on play): 1 " +
        "(l02_2_Conversation36)\n" +
        "Repeatable once each time it is armed: start label 13 can run again (depends on play): 1 " +
        "(l02_2_Conversation19)\n" +
        "Repeatable once each time it is armed: start label 19 can run again (depends on play): 1 " +
        "(l02_2_Conversation21)\n" +
        "Repeatable once each time it is armed: start label 21 can run again (depends on play): 1 " +
        "(l02_2_Conversation23)\n" +
        "Repeatable once each time it is armed: start label 33 can run again (depends on play): 1 " +
        "(l02_2_Conversation34)\n" +
        "Repeatable once each time the script is loaded: 16\n" +
        "Repeatable once per load of the script: 23\n" +
        "Repeatable yes: 22\n" +
        "Repeatable yes, on 2 of 6 cells: 1 (l01_1_Conversation25)\n" +
        "Repeatable yes, on 4 of 8 cells: 1 (l06_6a_Conversation16)\n" +
        "most Starts lines: 4 (l02_2_Conversation17)\n" +
        "longest Starts: 1664 characters (l02_2_Conversation17)\n" +
        "longest Lines: 1559 characters (l02_2_1_Conversation01)\n" +
        "largest Lines total of one script: 3460 characters (l02_2.scr)";

    private const string CensusChina0910 =
        "Repeatable not known: 5 (l01_1r_Conversation03, l04_4r_Conversation04, l04_4r_Conversation05," +
        " l04_4r_Conversation06, l06_a_Conversation04)\n" +
        "Repeatable once each time it is armed: armed on the walks of 2 starts (depends on play): 2 " +
        "(l02_2_Conversation13, l02_2_Conversation29)\n" +
        "Repeatable once each time it is armed: start label 10 can run again (depends on play): 1 " +
        "(l02_2_Conversation36)\n" +
        "Repeatable once each time it is armed: start label 13 can run again (depends on play): 1 " +
        "(l02_2_Conversation19)\n" +
        "Repeatable once each time it is armed: start label 19 can run again (depends on play): 1 " +
        "(l02_2_Conversation21)\n" +
        "Repeatable once each time it is armed: start label 21 can run again (depends on play): 1 " +
        "(l02_2_Conversation23)\n" +
        "Repeatable once each time it is armed: start label 33 can run again (depends on play): 1 " +
        "(l02_2_Conversation34)\n" +
        "Repeatable once each time the script is loaded: 17\n" +
        "Repeatable once per load of the script: 25\n" +
        "Repeatable yes: 22\n" +
        "Repeatable yes, on 2 of 6 cells: 1 (l01_1_Conversation25)\n" +
        "Repeatable yes, on 4 of 8 cells: 1 (l06_6a_Conversation15)\n" +
        "most Starts lines: 4 (l02_2_Conversation17)\n" +
        "longest Starts: 1665 characters (l02_2_Conversation17)\n" +
        "longest Lines: 1562 characters (l02_2_1_Conversation01)\n" +
        "largest Lines total of one script: 3464 characters (l02_2.scr)";

    private const string LevelStartLine =
        "level start: the loader CALLs label 1; always, once each time the script is loaded";

    private const string EventBetweenLines =
        "another start of this script can run whole between two of these lines (depends on play)";

    private const string EnglishAudit =
        """Read (docs/formats/reference/travels-mobile.md, Oblivion mobile: conversations): no jump or condition exists, so these lines come in this order whenever the start runs; SAY and SAYAT wait for FIRE, MSG does not; the speaker rules of SAY and SAYAT. Inferred: that one start's lines are one exchange; a speaker taken from level start or from another start (play decides which runs first); the join ": " between a name and its text.""";

    /// <summary>What the AuditConfidence field of a China build adds to the 2006-7-14 sentence.</summary>
    private const string ChinaAudit =
        " In 2007-9-20 and 2007-9-10 the dialog layout and its colon rule were read; the box draw, its close key, CAMFOLLOW, CAMCENTER and the text page were not, and are taken as 2006-7-14's (docs/formats/reference/travels-mobile.md, Oblivion mobile: conversations).";

    /// <summary>The words a Lines entry carries for a slot that another start fills.</summary>
    private const string PlacedWords = ", empty at level start: placed by start label ";

    /// <summary>
    ///     Worked example 2's Starts line. TRIGRECT at 1796 (label 21) arms label 25 on cells (6,8)..(7,10), on the walk
    ///     of start label 21 (the action label of TRIGRECT at 824, cells (12,15)..(14,15)); label 25's own walk clears
    ///     (6,9)..(7,10) at 1983 (look-034/scripts/l01_1.txt lines 103, 317-323, 366-380; M8 line 510: still set (6,8),
    ///     (7,8)); start 21's own walk never writes its own cells, so it can run again (M13 line 619: "armed-by
    ///     21(repeatable)"). The wording is the conversation reader's.
    /// </summary>
    private const string WesleyStarts =
        "the action key on cells (6,8)..(7,10): action label of TRIGRECT at 1796 (label 21), set on the walk of start "
        + "label 21 (the action key on cells (12,15)..(14,15)); each time the player presses the action key while on "
        + "these cells; repeatable on 2 of 6 cells, (6,8), (7,8): its walk clears the others (TRIGRECTCLR at 1983); "
        + "armed again each time start label 21 (the action key on cells (12,15)..(14,15)) runs (depends on play)";

    /// <summary>
    ///     Worked example 4's Starts line: ONE line for TRIGRECT at 685 (label 5), executed on the walks of starts 1 and 36
    ///     (M18 line 781); label 13's walk clears its three cells at 866 (look-034/scripts/l02_2.txt line 135). Start 36
    ///     (the death label ONDEATH at 800 sets on slot 1, l02_2.txt line 115) can run again because its only arming start,
    ///     10, is armed on the walks of starts 1 and 36 (M18 line 779): label 10 is the action label of TRIGRECT at 661
    ///     only and its own walk rewrites its three cells at 820 (l02_2.txt lines 110-121), and label 36 CALLs label 1 and
    ///     returns (lines 394-400), so by the reader's fixed point start 10 enters the set in the first pass (two arming
    ///     starts) and start 36 after it in the same pass (OblivionMobileConversationArmings.cs lines 241-257). The words
    ///     are Inferred from those lines, not measured as a text.
    /// </summary>
    private const string ExampleFourStarts =
        "entering cells (22,19)..(24,19): enter label of TRIGRECT at 685 (label 5), set on the level start's walk and on "
        + "the walk of start label 36 (the death of slot 1); each time the player steps onto these cells from a cell with "
        + "another enter label; once per load of the script: its walk clears all 3 cells (TRIGRECTCLR at 866); armed "
        + "again each time start label 36 (the death of slot 1) runs (depends on play)";

    /// <summary>
    ///     Worked example 4's Repeatable: M18 line 800 measures "once each time it is armed: armed on the walks of 2
    ///     starts"; the reader's words add "(depends on play)".
    /// </summary>
    private const string ExampleFourRepeatable =
        "once each time it is armed: armed on the walks of 2 starts (depends on play)";

    /// <summary>The keys of a conversation record without defects, in their order.</summary>
    private static readonly string[] ConversationKeys =
    [
        "Script", "StartLabel", "Starts", "Repeatable", "DialogLines", "Prompts", "Pages", "Speakers", "Lines", "Labels",
        "End", "BetweenLines", "AuditConfidence"
    ];

    /// <summary>
    ///     M1 of measure-out-3.txt, 2006-7-14, lines 135 to 209 (2007-9-20, lines 212 to 286, is the same list line for
    ///     line): one record per start whose walk reaches a dialog line, as "EditorID dialog-lines prompts pages".
    /// </summary>
    private static readonly string[] EnglishCensus =
    [
        "end_15_Conversation01 6 0 1", "l01_1_Conversation01 7 1 1", "l01_1_Conversation25 5 0 0",
        "l01_1_Conversation13 9 0 0", "l01_1b_Conversation01 4 1 0", "l01_1c_Conversation01 5 2 0",
        "l01_1r_Conversation04 1 0 0", "l01_1r_Conversation05 1 0 0", "l02_2_Conversation13 7 0 0",
        "l02_2_Conversation14 1 0 0", "l02_2_Conversation29 2 0 0", "l02_2_Conversation36 1 1 0",
        "l02_2_Conversation17 1 0 0", "l02_2_Conversation19 3 1 0", "l02_2_Conversation21 2 1 0",
        "l02_2_Conversation35 1 0 0", "l02_2_Conversation23 2 1 0", "l02_2_Conversation34 1 1 0",
        "l02_2_1_Conversation01 20 0 0", "l03_3_Conversation01 8 1 0", "l04_4_Conversation13 2 0 0",
        "l04_4_Conversation08 1 0 0", "l04_4b_Conversation09 2 0 0", "l04_4r_Conversation01 3 2 0",
        "l04_4r_Conversation05 1 0 0", "l04_4r_Conversation06 1 0 0", "l04_4r_Conversation07 1 0 0",
        "l05_5_Conversation08 2 0 0", "l05_5_Conversation14 1 1 0", "l06_6_Conversation21 2 0 0",
        "l06_6_Conversation18 1 0 0", "l06_6_Conversation09 1 0 0", "l06_6_Conversation10 1 0 0",
        "l06_6_Conversation07 1 0 0", "l06_6_Conversation11 1 0 0", "l06_6_Conversation12 1 0 0",
        "l06_6_Conversation08 1 0 0", "l06_6_Conversation13 1 0 0", "l06_6_Conversation23 4 0 0",
        "l06_6_ba_Conversation01 1 1 0", "l06_6_ba_Conversation06 1 0 0", "l06_6_cr_Conversation01 5 0 0",
        "l06_6_cr_Conversation08 2 0 0", "l06_6a_Conversation16 3 0 0", "l06_6a_Conversation10 1 0 0",
        "l06_6a_Conversation11 1 0 0", "l06_6a_Conversation08 1 0 0", "l06_6a_Conversation09 1 0 0",
        "l06_6b_Conversation09 1 0 0", "l06_6b_Conversation10 1 0 0", "l06_6b_Conversation07 1 0 0",
        "l06_6b_Conversation08 1 0 0", "l06_6b_Conversation16 2 1 0", "l06_a_Conversation05 1 0 0",
        "l06_a_Conversation06 3 0 0", "l06_b_Conversation06 2 0 0", "l07_7_Conversation07 1 0 0",
        "l07_7_cr_Conversation01 10 0 0", "l08_8_Conversation18 1 0 0", "l08_8_Conversation15 1 1 0",
        "l08_8_cr_Conversation01 9 0 0", "l09_9_Conversation01 3 1 0", "l09_9_Conversation16 1 0 0",
        "l09_9_Conversation15 4 1 0", "l09_9_Conversation22 1 0 0", "l09_9_Conversation19 3 1 0",
        "l09_9_Conversation20 3 1 0", "l09_9_Conversation10 1 1 0", "l09_9_cr_Conversation01 2 0 0",
        "l10_10_Conversation09 1 0 0", "l10_10_cr_Conversation01 6 0 0", "l11_11_Conversation07 1 0 0",
        "l11_11_cr_Conversation01 1 0 0", "l11_11_cr_Conversation09 3 0 0", "l12_12_Conversation01 4 1 0"
    ];

    /// <summary>M1 of measure-out-3.txt, 2007-9-10, lines 289 to 366, in the same form.</summary>
    private static readonly string[] China0910Census =
    [
        "end_15_Conversation01 6 0 1", "end_16_Conversation01 3 0 0", "end_16_Conversation16 4 0 1",
        "l01_1_Conversation01 7 1 1", "l01_1_Conversation25 5 0 0", "l01_1_Conversation13 9 0 0",
        "l01_1b_Conversation01 4 1 0", "l01_1c_Conversation01 5 2 0", "l01_1r_Conversation03 1 0 0",
        "l01_1r_Conversation04 1 0 0", "l02_2_Conversation13 7 0 0", "l02_2_Conversation14 1 0 0",
        "l02_2_Conversation29 2 0 0", "l02_2_Conversation36 1 1 0", "l02_2_Conversation17 1 0 0",
        "l02_2_Conversation19 3 1 0", "l02_2_Conversation21 2 1 0", "l02_2_Conversation35 1 0 0",
        "l02_2_Conversation23 2 1 0", "l02_2_Conversation34 1 1 0", "l02_2_1_Conversation01 20 0 0",
        "l03_3_Conversation01 8 1 0", "l04_4_Conversation13 2 0 0", "l04_4_Conversation08 1 0 0",
        "l04_4b_Conversation08 2 0 0", "l04_4r_Conversation01 3 2 0", "l04_4r_Conversation04 1 0 0",
        "l04_4r_Conversation05 1 0 0", "l04_4r_Conversation06 1 0 0", "l05_5_Conversation08 2 0 0",
        "l05_5_Conversation14 1 1 0", "l06_6_Conversation21 2 0 0", "l06_6_Conversation18 1 0 0",
        "l06_6_Conversation09 1 0 0", "l06_6_Conversation10 1 0 0", "l06_6_Conversation07 1 0 0",
        "l06_6_Conversation11 1 0 0", "l06_6_Conversation12 1 0 0", "l06_6_Conversation08 1 0 0",
        "l06_6_Conversation13 1 0 0", "l06_6_Conversation23 4 0 0", "l06_6_ba_Conversation01 1 1 0",
        "l06_6_ba_Conversation05 1 0 0", "l06_6_cr_Conversation01 5 0 0", "l06_6_cr_Conversation07 2 0 0",
        "l06_6a_Conversation15 3 0 0", "l06_6a_Conversation09 1 0 0", "l06_6a_Conversation10 1 0 0",
        "l06_6a_Conversation07 1 0 0", "l06_6a_Conversation08 1 0 0", "l06_6b_Conversation08 1 0 0",
        "l06_6b_Conversation09 1 0 0", "l06_6b_Conversation06 1 0 0", "l06_6b_Conversation07 1 0 0",
        "l06_6b_Conversation15 2 1 0", "l06_a_Conversation04 1 0 0", "l06_a_Conversation05 3 0 0",
        "l06_b_Conversation05 2 0 0", "l07_7_Conversation07 1 0 0", "l07_7_cr_Conversation01 10 0 0",
        "l08_8_Conversation18 1 0 0", "l08_8_Conversation15 1 1 0", "l08_8_cr_Conversation01 9 0 0",
        "l09_9_Conversation01 3 1 0", "l09_9_Conversation16 1 0 0", "l09_9_Conversation15 4 1 0",
        "l09_9_Conversation22 1 0 0", "l09_9_Conversation19 3 1 0", "l09_9_Conversation20 3 1 0",
        "l09_9_Conversation10 1 1 0", "l09_9_cr_Conversation01 2 0 0", "l10_10_Conversation09 1 0 0",
        "l10_10_cr_Conversation01 6 0 0", "l11_11_Conversation07 1 0 0", "l11_11_cr_Conversation01 1 0 0",
        "l11_11_cr_Conversation08 3 0 0", "l12_12_Conversation01 4 1 0", "l12_12_Conversation06 2 0 0"
    ];

    /// <summary>
    ///     Worked example 1's Lines (look-034/scripts/l07_7_cr.txt lines 59-68: ten SAYAT of label 4; Martin SPAWNed in
    ///     slot 1 at 439, Jauffre in slot 2 at 452, line 52 and 54; the player's name "Champion" is M11 line 591).
    /// </summary>
    private const string ExampleOneLines =
        """1. Martin: "Oh, you're back! Did you find anything?"  [SAYAT at 471, label 4, lang 235; slot 1 (SPAWN at 439)]"""
        + "\n" + """2. Champion: "Yes, I found the assassins.  They were trying to open a Greater Gate in Bruma."  [SAYAT at 476, label 4, lang 236; the player]"""
        + "\n" + """3. Martin: "Do you think they will still attempt to assassinate me?"  [SAYAT at 481, label 4, lang 237; slot 1 (SPAWN at 439)]"""
        + "\n" + """4. Champion: "I severely doubt it."  [SAYAT at 486, label 4, lang 238; the player]"""
        + "\n" + """5. Jauffre: "Well, good. While you were gone, Martin translated a part of the Mysterium Xerxes. It seems the tome is a gateway to Gaiar Alata, Mankar Camoran's Paradise."  [SAYAT at 491, label 4, lang 239; slot 2 (SPAWN at 452)]"""
        + "\n" + """6. Champion: "Paradise?"  [SAYAT at 496, label 4, lang 240; the player]"""
        + "\n" + """7. Jauffre: "The 'Promised Land' for his followers. It is most likely that we'll find him - and the Amulet of Kings - there."  [SAYAT at 501, label 4, lang 241; slot 2 (SPAWN at 452)]"""
        + "\n" + """8. Champion: "Then how do we open the gate?"  [SAYAT at 506, label 4, lang 242; the player]"""
        + "\n" + """9. Martin: "The first reagent needed to open a gate is the Azura's Star."  [SAYAT at 511, label 4, lang 243; slot 1 (SPAWN at 439)]"""
        + "\n" + """10. Champion: "I have heard rumors on where to find one.  I will return soon."  [SAYAT at 516, label 4, lang 244; the player]""";

    /// <summary>Worked example 2's Lines (look-034/scripts/l01_1.txt lines 370-375).</summary>
    private const string ExampleTwoLines =
        """1. Wesley: "Wesley: You there! I don't know what you're doing down here, but maybe you can help me!"  [SAY at 1988, label 25, lang 309; the text before its first colon]"""
        + "\n" + """2. Champion: "Maybe I can.  For the right price."  [SAYAT at 1991, label 25, lang 310; the player]"""
        + "\n" + """3. Wesley: "Wesley: Of course, of course."  [SAY at 1996, label 25, lang 311; the text before its first colon]"""
        + "\n" + """4. Wesley: "Wesley: There are some goblins getting ready to attack the town, but I'm not strong enough to overcome them.  Would you oblige, Champion?"  [SAY at 2002, label 25, lang 312; the text before its first colon]"""
        + "\n" + """5. Champion: "Maybe.  I have much to do right now."  [SAYAT at 2005, label 25, lang 452; the player]""";

    /// <summary>
    ///     Worked example 3's Lines (look-034/scripts/l05_5.txt lines 134, 201, 205: slot 16 SPAWNed as Mankar Camoran at
    ///     1009 on the level start's walk, before its STATE0 at 344, line 41).
    /// </summary>
    private const string ExampleThreeLines =
        """1. Mankar Camoran: "The Dragon Throne is empty, and we hold the Amulet of Kings!  Praise be to your brothers and sisters who preceded you to Paradise in service to Lord Dagon!"  [SAYAT at 1252, label 11, lang 217; slot 16 as placed at level start (SPAWN at 1009)]"""
        + "\n" + """2. Mankar Camoran: "An intruder! He must be destroyed! Protect the book!"  [SAYAT at 1269, label 11, lang 218; slot 16 as placed at level start (SPAWN at 1009)]""";

    /// <summary>The prompt and the line of <c>l05_5_Conversation14</c> (look-034/scripts/l05_5.txt lines 217, 228).</summary>
    private const string ExampleThreeBookLines =
        """1. (prompt) "Book Acquired"  [MSG at 1310, label 14, lang 564; 5 s, red, bottom line, centered]"""
        + "\n" + """2. Champion: "Hmm... This must be the tome that Jauffre spoke of. If I can't bring back the Amulet, maybe this will aid Jauffre."  [SAYAT at 1353, label 14, lang 219; the player]""";

    /// <summary>
    ///     Worked example 4's Lines (look-034/scripts/l02_2.txt lines 141-147 and 162; slot 1 is empty at the end of the
    ///     level start's walk and start label 10, the action label of TRIGRECT at 661 on cells (23,13)..(25,13), SPAWNs
    ///     Martin there at 779, lines 81 and 111; M17 lines 695-698).
    /// </summary>
    private const string ExampleFourLines =
        """1. Champion: "Martin!"  [SAYAT at 891, label 13, lang 329; the player]"""
        + "\n" + """2. Martin: "Quick! You must help me close this gate!"  [SAYAT at 896, label 13, lang 77; slot 1, empty at level start: placed by start label 10 (the action key on cells (23,13)..(25,13)), SPAWN at 779 (depends on play)]"""
        + "\n" + """3. Champion: "The Emperor has been murdered! You must come with me to Weynon Priory!"  [SAYAT at 901, label 13, lang 78; the player]"""
        + "\n" + """4. Martin: "I will come with you if you aid me in closing this gate into Kvatch. The town, and its people are my friends."  [SAYAT at 906, label 13, lang 79; slot 1, empty at level start: placed by start label 10 (the action key on cells (23,13)..(25,13)), SPAWN at 779 (depends on play)]"""
        + "\n" + """5. Champion: "Very well. Come with me, Martin."  [SAYAT at 911, label 13, lang 80; the player]"""
        + "\n" + """6. Martin: "I've managed to deactivate this stone, and I believe the gate is fading. There must be more like it near."  [SAYAT at 921, label 13, lang 81; slot 1, empty at level start: placed by start label 10 (the action key on cells (23,13)..(25,13)), SPAWN at 779 (depends on play)]"""
        + "\n" + """7. Martin: "They're going to try to keep us from shutting down the gate. We must be on the right track. Quick, let us find the other stones!"  [SAYAT at 964, label 15, lang 82; slot 1, empty at level start: placed by start label 10 (the action key on cells (23,13)..(25,13)), SPAWN at 779 (depends on play)]""";

    /// <summary>The ellipsis a FULL name ends with when it is cut: U+2026.</summary>
    private static readonly string Ellipsis = new((char)0x2026, 1);

    /// <summary>The China builds' lang 414, the player's name, by its code points U+52C7 U+8005 (M11 lines 593, 595).</summary>
    private static readonly char[] ChinaPlayerChars = [(char)0x52C7, (char)0x8005];

    /// <summary>The China builds' player name.</summary>
    private static readonly string ChinaPlayer = new(ChinaPlayerChars);

    /// <summary>The name 2007-9-10 draws in place of Akatosh, by its code points U+963F U+5361 U+6258 U+4EC0 U+795E.</summary>
    private static readonly char[] AkatoshChars = [(char)0x963F, (char)0x5361, (char)0x6258, (char)0x4EC0, (char)0x795E];

    /// <summary>The 2007-9-10 name in place of Akatosh.</summary>
    private static readonly string Akatosh0910 = new(AkatoshChars);

    /// <summary>
    ///     Every start whose walk reaches a dialog line is one record and nothing else is: the M1 list with its dialog,
    ///     prompt and page counts per record (M1 lines 135-209, 212-286, 289-366), their dialog lines summing to 199, 199
    ///     and 208 (M1 lines 133, 210, 287); FormIDs in 0x4EC00000..0x4EFFFFFF, each the hash of its script and start
    ///     label, all distinct (M6 lines 496-498: 75, 75 and 78 distinct hashes; a check, not a falsifier); every OMSC's
    ///     Conversations field names exactly its records. Wrong implementations caught: a record for a start whose walk
    ///     reaches only prompts or pages (l12_12's ENDING start in 2006-7-14, M1 line 209); a record per label holding a
    ///     dialog line rather than per start (labels reached by CALL, such as l02_2's label 15, would add records); a
    ///     prompt counted as a dialog line; a FormID without the family bits.
    /// </summary>
    [Theory]
    [InlineData(English, 199)]
    [InlineData(China0920, 199)]
    [InlineData(China0910, 208)]
    public void EachBuild_OneRecordPerStartWithDialog(string build, int dialogLines)
    {
        var records = Populate(build);
        var conversations = Conversations(records);

        var expected = (build == China0910 ? China0910Census : EnglishCensus).Order(StringComparer.Ordinal);
        Assert.Equal(expected, conversations.Select(CensusLine).Order(StringComparer.Ordinal));
        Assert.Equal(dialogLines, conversations.Sum(static record => Field<int>(record, "DialogLines")));
        Assert.All(conversations, static record =>
        {
            Assert.InRange(record.FormId, 0x4EC00000u, 0x4EFFFFFFu);
            Assert.Equal(OblivionMobileRecordSource.ConversationFormId(Field<string>(record, "Script"),
                (byte)Field<int>(record, "StartLabel")), record.FormId);
        });
        Assert.Equal(conversations.Count, conversations.Select(static record => record.FormId).Distinct().Count());

        var named = OfType(records, OblivionMobileRecordSource.ScriptRecordType)
            .Select(static record => Field<string>(record, "Conversations"))
            .Where(static text => text != "(none)")
            .SelectMany(static text => text.Split(", "))
            .Order(StringComparer.Ordinal);
        Assert.Equal(conversations.Select(static record => record.EditorId!).Order(StringComparer.Ordinal), named);
    }

    /// <summary>
    ///     Worked example 1, l07_7_cr's level start (look-034/scripts/l07_7_cr.txt lines 7-80; M1 line 192): ten SAYAT
    ///     of label 4 in play order with their speakers, no STATE0 marker (the script sets no other start), the LOADSCR end
    ///     of label 5. Wrong implementations caught: labels listed in file order rather than first-entry order ("1, 2, 3,
    ///     4, 5, 6"); a speaker taken from the slot's number; a marker printed for a script with no other start; a FULL
    ///     name other than the first line as shown.
    /// </summary>
    [Fact]
    public void English_L07_7_cr_IsWorkedExample1()
    {
        var record = Conversation(Populate(English), "l07_7_cr_Conversation01");

        Assert.Equal(ConversationKeys, record.Fields.Keys);
        Assert.Equal("Martin: Oh, you're back! Did you find anything?", record.FullName);
        Assert.Equal("l07_7_cr.scr", Field<string>(record, "Script"));
        Assert.Equal(1, Field<int>(record, "StartLabel"));
        Assert.Equal(LevelStartLine, Field<string>(record, "Starts"));
        Assert.Equal("once each time the script is loaded", Field<string>(record, "Repeatable"));
        Assert.Equal(10, Field<int>(record, "DialogLines"));
        Assert.Equal(0, Field<int>(record, "Prompts"));
        Assert.Equal(0, Field<int>(record, "Pages"));
        Assert.Equal("Martin; Champion; Jauffre", Field<string>(record, "Speakers"));
        Assert.Equal(ExampleOneLines, Field<string>(record, "Lines"));
        Assert.Equal("1, 2, 6, 3, 4, 5", Field<string>(record, "Labels"));
        Assert.Equal("loads l07_7.scr (LOADSCR at 546, label 5); the dialog box and every slot are emptied",
            Field<string>(record, "End"));
        Assert.Equal("nothing: this script sets no other start", Field<string>(record, "BetweenLines"));
        Assert.Equal(EnglishAudit, Field<string>(record, "AuditConfidence"));
    }

    /// <summary>
    ///     Worked example 2, l01_1's Wesley exchange (look-034/scripts/l01_1.txt lines 317-380; M1 line 137): the SAY
    ///     lines keep their "Wesley: " prefix and take their speaker from it; the start is partly repeatable (M8 line 510,
    ///     M18 line 799: "yes, on 2 of 6 cells") and armed again by its repeatable arming start (M13 line 619). Wrong
    ///     implementations caught: the colon prefix stripped from the text; "once per load" for a start whose own walk
    ///     leaves two cells armed; the re-arming words left off; the arming start's short words taken from the armed
    ///     start; an identity that writes a two-digit label otherwise than in decimal.
    /// </summary>
    [Fact]
    public void English_L01_1_Wesley_IsWorkedExample2()
    {
        var record = Conversation(Populate(English), "l01_1_Conversation25");

        Assert.Equal(ConversationKeys, record.Fields.Keys);
        Assert.Equal("Wesley: You there! I don't know what you're doing down here" + Ellipsis, record.FullName);
        Assert.Equal("l01_1.scr", Field<string>(record, "Script"));
        Assert.Equal(25, Field<int>(record, "StartLabel"));
        Assert.Equal(0x4EC00000u | ClassicNameHash.Of("l01_1.scr|25", 22), record.FormId);
        Assert.Equal(WesleyStarts, Field<string>(record, "Starts"));
        Assert.Equal("yes, on 2 of 6 cells", Field<string>(record, "Repeatable"));
        Assert.Equal(5, Field<int>(record, "DialogLines"));
        Assert.Equal("Wesley; Champion", Field<string>(record, "Speakers"));
        Assert.Equal(ExampleTwoLines, Field<string>(record, "Lines"));
        Assert.Equal("25", Field<string>(record, "Labels"));
        Assert.Equal("returns: RET at 2029 (label 25)", Field<string>(record, "End"));
        Assert.Equal(EventBetweenLines, Field<string>(record, "BetweenLines"));
    }

    /// <summary>
    ///     Worked example 3, l05_5's Mankar Camoran lines and the book start (look-034/scripts/l05_5.txt lines 81-82,
    ///     134, 173-233; M1 lines 162-163; M8 line 513, "once"): an enter start armed on the level start's walk only, its
    ///     own walk clearing its three cells, its speaker the slot as the level start left it; and start 14, a prompt
    ///     before the player's line, its walk ending at LOADSCR. Wrong implementations caught: the seed taken empty (the
    ///     lines would be faults); "yes" for a start its own walk clears; the prompt dropped or put after the line; the
    ///     re-arming words on a start that loads another script.
    /// </summary>
    [Fact]
    public void English_L05_5_Mankar_IsWorkedExample3()
    {
        var records = Populate(English);
        var mankar = Conversation(records, "l05_5_Conversation08");

        Assert.Equal(ConversationKeys, mankar.Fields.Keys);
        Assert.Equal("Mankar Camoran: The Dragon Throne is empty, and we hold the" + Ellipsis, mankar.FullName);
        Assert.Equal(
            "entering cells (9,14)..(9,16): enter label of TRIGRECT at 704 (label 4), set on the level start's walk; each "
            + "time the player steps onto these cells from a cell with another enter label; once per load of the script: "
            + "its walk clears all 3 cells (TRIGRECTCLR at 1238)",
            Field<string>(mankar, "Starts"));
        Assert.Equal("once per load of the script", Field<string>(mankar, "Repeatable"));
        Assert.Equal(2, Field<int>(mankar, "DialogLines"));
        Assert.Equal("Mankar Camoran", Field<string>(mankar, "Speakers"));
        Assert.Equal(ExampleThreeLines, Field<string>(mankar, "Lines"));
        Assert.Equal("8, 11, 7", Field<string>(mankar, "Labels"));
        Assert.Equal("returns: RET at 1173 (label 8)", Field<string>(mankar, "End"));
        Assert.Equal(EventBetweenLines, Field<string>(mankar, "BetweenLines"));

        var book = Conversation(records, "l05_5_Conversation14");
        Assert.Equal(
            "the action key on cells (14,19)..(16,21): action label of TRIGRECT at 1288 (label 12), set on the walk of "
            + "start label 12 (the death of slot 20); each time the player presses the action key while on these cells; "
            + "once per load of the script: its walk loads l06_6_cr.scr",
            Field<string>(book, "Starts"));
        Assert.Equal("once per load of the script", Field<string>(book, "Repeatable"));
        Assert.Equal(1, Field<int>(book, "Prompts"));
        Assert.Equal(ExampleThreeBookLines, Field<string>(book, "Lines"));
        Assert.Equal("14, 9", Field<string>(book, "Labels"));
        Assert.Equal("loads l06_6_cr.scr (LOADSCR at 1365, label 14); the dialog box and every slot are emptied",
            Field<string>(book, "End"));
    }

    /// <summary>
    ///     Worked example 4, l02_2's start label 13 (look-034/scripts/l02_2.txt lines 76-153, 158-176, 394-400; M1 line
    ///     143; M17 lines 695-698; M18 lines 779, 781, 800): Martin speaks for a slot the level start leaves empty and start
    ///     10 fills; the one arming instruction runs on two walks and is one line; the start can run once each time it is
    ///     armed. Wrong implementations caught: the Empty speaker (a defect) for Martin's lines; two Starts lines for one
    ///     instruction; "once per load of the script" for a start armed on the walks of two starts.
    /// </summary>
    [Fact]
    public void English_L02_2_Start13_IsWorkedExample4()
    {
        var record = Conversation(Populate(English), "l02_2_Conversation13");

        Assert.Equal(ConversationKeys, record.Fields.Keys);
        Assert.Equal("Champion: Martin!", record.FullName);
        Assert.Equal(ExampleFourStarts, Field<string>(record, "Starts"));
        Assert.Equal(ExampleFourRepeatable, Field<string>(record, "Repeatable"));
        Assert.Equal(7, Field<int>(record, "DialogLines"));
        Assert.Equal("Champion; Martin", Field<string>(record, "Speakers"));
        Assert.Equal(ExampleFourLines, Field<string>(record, "Lines"));
        Assert.Equal("13, 15", Field<string>(record, "Labels"));
        Assert.Equal("returns: RET at 937 (label 13)", Field<string>(record, "End"));
        Assert.Equal(EventBetweenLines, Field<string>(record, "BetweenLines"));
    }

    /// <summary>
    ///     2007-9-20 runs the English scripts (byte-identical; the class summary of
    ///     <c>OblivionMobileChinaRecordSourceRetailTests</c>), so its Wesley start has the English Starts and Repeatable
    ///     (M1 line 214; M8 line 517). Wrong implementation caught: a per-build difference in the arming words.
    /// </summary>
    [Fact]
    public void China0920_Wesley_KeepsTheEnglishStructure()
    {
        var record = Conversation(Populate(China0920), "l01_1_Conversation25");

        Assert.Equal(WesleyStarts, Field<string>(record, "Starts"));
        Assert.Equal("yes, on 2 of 6 cells", Field<string>(record, "Repeatable"));
        Assert.Equal("returns: RET at 2029 (label 25)", Field<string>(record, "End"));
    }

    /// <summary>
    ///     The repeat values the measurement gives (M18 lines 799-808, 855-864 and 911-920): l01_1's
    ///     start 25 "yes, on 2 of 6 cells"; l06_6a's partly cleared start (16, 15 in 2007-9-10; M8 lines 511, 525) "yes,
    ///     on 4 of 8 cells"; l02_2's start 13 armed on two walks; and l06_b's GENLEVEL start (6, 5 in 2007-9-10), whose walk
    ///     ends at LOADSCR: "once per load of the script", its GENLEVEL line saying the script it loads (the reader's order
    ///     of test puts the LOADSCR end before "not known"; measure-out-3.txt counts it "not known" under the older order,
    ///     lines 801-802). l06_b is Read: look-034/scripts/l06_b.txt lines 34 and 41-42 (PLEASEWAIT, then UNLOCKSTATE at
    ///     424 and STATE0 at 425: the STATE0 counts), line 70 (GENLEVEL at 717 names label 6 as its enter label), lines
    ///     87-93 (label 6 ends at LOADSCR "/l07_7_cr.scr" at 797); 2007-9-10:
    ///     OM-LISTING/look/export-cn0910-001/l06_b.txt lines 33, 39-40, 43, 60-66 (label 5, LOADSCR at 505). Wrong
    ///     implementations caught: the cells of all arming lines not summed; "not known" for a generated start that loads
    ///     another script.
    /// </summary>
    [Theory]
    [InlineData(English, "l06_6a_Conversation16", "l06_b_Conversation06")]
    [InlineData(China0920, "l06_6a_Conversation16", "l06_b_Conversation06")]
    [InlineData(China0910, "l06_6a_Conversation15", "l06_b_Conversation05")]
    public void EveryBuild_MeasuredRepeatValues(string build, string partial, string generated)
    {
        var records = Populate(build);

        Assert.Equal("yes, on 2 of 6 cells", Field<string>(Conversation(records, "l01_1_Conversation25"), "Repeatable"));
        Assert.Equal("yes, on 4 of 8 cells", Field<string>(Conversation(records, partial), "Repeatable"));
        Assert.Equal(ExampleFourRepeatable, Field<string>(Conversation(records, "l02_2_Conversation13"), "Repeatable"));

        var genLevel = Conversation(records, generated);
        Assert.Equal("once per load of the script", Field<string>(genLevel, "Repeatable"));
        Assert.Contains(Field<string>(genLevel, "Starts").Split('\n'), static line =>
            line.StartsWith("entering a random level's marked cell: GENLEVEL enter label at ", StringComparison.Ordinal)
            && line.Contains("; once per load of the script: its walk loads ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The 18 dialog lines of each build that speak for a slot empty at level start, each filled by exactly one other
    ///     start (M17 lines 693-752): l02_2's starts 13, 19, 21 and 23 (4, 3, 2 and 2 lines, Martin by start 10), l06_a's
    ///     start 6 (5 in 2007-9-10; 2 lines, Rufus by start 9, 8 in 2007-9-10) and l09_9's starts 19 and 20 (2 and 3
    ///     lines, Spirit by start 15). Wrong implementations caught: the Empty speaker for those lines; the placing start
    ///     taken from the line's own start; a placed speaker on a line another start does not fill.
    /// </summary>
    [Theory]
    [InlineData(English, "l06_a_Conversation06", 9)]
    [InlineData(China0920, "l06_a_Conversation06", 9)]
    [InlineData(China0910, "l06_a_Conversation05", 8)]
    public void EveryBuild_PlacedElsewhereLines(string build, string rufus, int rufusPlacer)
    {
        var expected = new Dictionary<string, (int Lines, int Placer)>(StringComparer.Ordinal)
        {
            ["l02_2_Conversation13"] = (4, 10),
            ["l02_2_Conversation19"] = (3, 10),
            ["l02_2_Conversation21"] = (2, 10),
            ["l02_2_Conversation23"] = (2, 10),
            [rufus] = (2, rufusPlacer),
            ["l09_9_Conversation19"] = (2, 15),
            ["l09_9_Conversation20"] = (3, 15)
        };

        var placed = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var record in Conversations(Populate(build)))
        {
            var lines = Field<string>(record, "Lines").Split('\n')
                .Where(static line => line.Contains(PlacedWords, StringComparison.Ordinal)).ToList();
            if (lines.Count > 0)
            {
                placed[record.EditorId!] = lines;
            }
        }

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), placed.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(18, placed.Values.Sum(static lines => lines.Count));
        foreach (var (editorId, (count, placer)) in expected)
        {
            Assert.Equal(count, placed[editorId].Count);
            var words = PlacedWords + placer.ToString(CultureInfo.InvariantCulture) + " (";
            Assert.All(placed[editorId], line => Assert.Contains(words, line, StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     No record carries a Defects field (M17 lines 693, 713, 733: no empty slot without a filling start; M7 lines
    ///     499-507: no CALL to a missing label, none skipped, no walk without RET; M5 lines 493-495: no dialog line before
    ///     STATE0; M3: no slot past 24; no DESPAWN names a slot past 24: the listings hold 5 DESPAWN lines in 2006-7-14
    ///     and 9 in 2007-9-10, every slot 1 to 17); only l06_6_ba's OMSC
    ///     names unreached dialog lines (M2 lines 367-375); only l01_1's OMSC carries conversation defects, one line, the
    ///     ONDEATH on slot 5 on the walk of start 12, which makes no record (M7 lines 501, 504, 507; M1 lists no l01_1 12),
    ///     naming start 10 as the start that fills slot 5 (look-034/scripts/l01_1.txt line 193 in 2006-7-14;
    ///     OM-LISTING/look/export-cn0910-001/l01_1.txt lines 192-193 in 2007-9-10; 2007-9-20 runs the 2006-7-14 scripts).
    ///     The script record of l01_1 also holds its script pickup list (OblivionMobileBlockRecordRetailTests, the
    ///     kind-9 lists), so its conversation fields stand after that field. Wrong implementations caught: a walk's
    ///     defect dropped with the record it does not make; a Defects field written empty on every record; the unreached
    ///     lines put on the wrong script; the conversation fields written before the pickup list or apart from each
    ///     other.
    /// </summary>
    [Theory]
    [InlineData(English, "label 8: SAYAT at 514, SAYAT at 519", 1304)]
    [InlineData(China0920, "label 8: SAYAT at 514, SAYAT at 519", 1304)]
    [InlineData(China0910, "label 7: SAYAT at 222, SAYAT at 227", 1332)]
    public void EveryBuild_DefectCensus(string build, string unreached, int onDeathAt)
    {
        var records = Populate(build);

        Assert.DoesNotContain(Conversations(records), static record => record.Fields.ContainsKey("Defects"));

        var scripts = OfType(records, OblivionMobileRecordSource.ScriptRecordType);
        var withUnreached = Assert.Single(scripts, static record => record.Fields.ContainsKey("UnreachedDialogLines"));
        Assert.Equal("l06_6_ba", withUnreached.EditorId);
        Assert.Equal(unreached, Field<string>(withUnreached, "UnreachedDialogLines"));

        var withDefects = Assert.Single(scripts, static record => record.Fields.ContainsKey("ConversationDefects"));
        Assert.Equal("l01_1", withDefects.EditorId);
        var defect = Field<string>(withDefects, "ConversationDefects");
        Assert.DoesNotContain("\n", defect, StringComparison.Ordinal);
        Assert.StartsWith("start label 12 (", defect, StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"ONDEATH at {onDeathAt} (label 12) on slot 5, which holds no actor as this walk fills the slots: the game faults there"),
            defect, StringComparison.Ordinal);
        Assert.Contains("; start label 10 (", defect, StringComparison.Ordinal);
        Assert.EndsWith(") fills it (depends on play)", defect, StringComparison.Ordinal);

        var keys = withDefects.Fields.Keys.ToList();
        Assert.True(keys.IndexOf("ScriptPickupList") >= 0
                    && keys.IndexOf("ScriptPickupList") < keys.IndexOf("Conversations"),
            "l01_1: Conversations is not after ScriptPickupList.");
        Assert.Equal("ConversationDefects", keys[keys.IndexOf("Conversations") + 1]);
    }

    /// <summary>
    ///     The China notes on the records. No record holds a prompt whose text a China build replaces: every MSG M10 lists
    ///     (lines 547-590) runs on the walk of a start M1 gives no record. M10 counts the eight texts both China builds
    ///     replace; for "BUY" and "SELL", which 2007-9-10 alone replaces, no MSG of the 2007-9-10 listing export
    ///     (TestOutput/mobile-20261111/OM-LISTING/look/export-cn0910-001) holds either text. 2007-9-10's one Akatosh line (M10 line 580:
    ///     end_16, start 16, SAYAT at 809, slot 2 as placed at level start) is in <c>end_16_Conversation16</c> with the
    ///     replacing name; the other two builds have none. Wrong implementations caught: the Akatosh note in 2007-9-20 or
    ///     2006-7-14; the stored name replaced in the shown name (the line must still read "Akatosh: ").
    /// </summary>
    [Theory]
    [InlineData(English, 0)]
    [InlineData(China0920, 0)]
    [InlineData(China0910, 1)]
    public void EveryBuild_ChinaNotesOnTheRecords(string build, int akatoshLines)
    {
        var conversations = Conversations(Populate(build));
        var lines = conversations.SelectMany(static record => Field<string>(record, "Lines").Split('\n')).ToList();

        Assert.DoesNotContain(lines, static line =>
            line.Contains("replaces this text in the game by a fixed Chinese text", StringComparison.Ordinal));
        var akatosh = lines.Where(static line => line.Contains("; 2007-9-10 shows ", StringComparison.Ordinal)).ToList();
        Assert.Equal(akatoshLines, akatosh.Count);
        foreach (var line in akatosh)
        {
            Assert.Contains(line, Field<string>(Conversation(conversations, "end_16_Conversation16"), "Lines").Split('\n'));
            Assert.Contains(". Akatosh: ", line, StringComparison.Ordinal);
            Assert.Contains("[SAYAT at 809, ", line, StringComparison.Ordinal);
            Assert.Contains("; 2007-9-10 shows " + Akatosh0910 + " in place of Akatosh (Inferred)", line,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The player's name on the records comes from the new-game script, lang 414 (M11 lines 591-596): "Champion" in
    ///     2006-7-14, U+52C7 U+8005 in both China builds; l07_7_cr's level start shows it among its speakers, and its
    ///     AuditConfidence is the build's (OblivionMobileConversations.cs, the English and China sentences). Wrong
    ///     implementations caught: the player left unnamed ("(the player)") or named by another script's SPAWN; the
    ///     English sentence on a China install.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData(China0920)]
    [InlineData(China0910)]
    public void EveryBuild_PlayerName(string build)
    {
        var record = Conversation(Populate(build), "l07_7_cr_Conversation01");

        Assert.Contains(build == English ? "Champion" : ChinaPlayer, Field<string>(record, "Speakers").Split("; "));
        Assert.Equal(build == English ? EnglishAudit : EnglishAudit + ChinaAudit,
            Field<string>(record, "AuditConfidence"));
    }

    /// <summary>
    ///     Measured (this test's own first run): the census no measurement file gives (the measured repeat table, M18 lines 801-808, counts every trigger
    ///     start, records or not, under an older order of test): the number of records per Repeatable value (the records
    ///     named for a value at most 8 records hold), the most Starts lines of one record, the longest Starts and Lines
    ///     texts in characters (M15's request), each with the record that holds it, and the largest sum of one script's
    ///     Lines texts (against the record source's budget, MaximumScriptLinesCharacters). Its expected values were
    ///     printed by this test's first run on the three builds and are pinned from that output. The most Starts lines must
    ///     stay within the 32 lines the field prints before its count line.
    /// </summary>
    [Theory]
    [InlineData(English, CensusEnglish)]
    [InlineData(China0920, CensusChina0920)]
    [InlineData(China0910, CensusChina0910)]
    public void EveryBuild_RepeatAndStartsCensus(string build, string expected)
    {
        var conversations = Conversations(Populate(build));

        var lines = new List<string>();
        foreach (var group in conversations
                     .GroupBy(static record => Field<string>(record, "Repeatable"))
                     .OrderBy(static byValue => byValue.Key, StringComparer.Ordinal))
        {
            var members = group.Select(static record => record.EditorId!).Order(StringComparer.Ordinal).ToList();
            var line = string.Create(CultureInfo.InvariantCulture, $"Repeatable {group.Key}: {members.Count}");
            lines.Add(members.Count <= 8 ? line + " (" + string.Join(", ", members) + ")" : line);
        }

        var mostStarts = conversations
            .OrderByDescending(static record => Field<string>(record, "Starts").Split('\n').Length)
            .ThenBy(static record => record.EditorId, StringComparer.Ordinal)
            .First();
        var startsCount = Field<string>(mostStarts, "Starts").Split('\n').Length;
        Assert.InRange(startsCount, 1, 32);
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"most Starts lines: {startsCount} ({mostStarts.EditorId})"));
        lines.Add(Longest(conversations, "Starts"));
        lines.Add(Longest(conversations, "Lines"));
        var largestScript = conversations
            .GroupBy(static record => Field<string>(record, "Script"))
            .Select(static group => (Script: group.Key,
                Characters: group.Sum(static record => Field<string>(record, "Lines").Length)))
            .OrderByDescending(static total => total.Characters)
            .ThenBy(static total => total.Script, StringComparer.Ordinal)
            .First();
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"largest Lines total of one script: {largestScript.Characters} characters ({largestScript.Script})"));
        var table = string.Join("\n", lines);

        Assert.True(string.Equals(expected, table, StringComparison.Ordinal),
            "The census of " + build + " differs from its pin; it is now\n" + table);
    }

    private static RecordCollection Populate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = build == English
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(build);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {build} JAR"));

        var records = new RecordCollection();
        using var install = new ArchiveFileSystem(jar);
        OblivionMobileRecordSource.Populate(install, records);
        return records;
    }

    private static List<GenericEsmRecord> OfType(RecordCollection records, string recordType)
    {
        return [.. records.GenericRecords.Where(record => record.RecordType == recordType)];
    }

    private static List<GenericEsmRecord> Conversations(RecordCollection records)
    {
        return OfType(records, OblivionMobileRecordSource.ConversationRecordType);
    }

    private static GenericEsmRecord Conversation(RecordCollection records, string editorId)
    {
        return Conversation(Conversations(records), editorId);
    }

    private static GenericEsmRecord Conversation(List<GenericEsmRecord> conversations, string editorId)
    {
        return Assert.Single(conversations, record => record.EditorId == editorId);
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    /// <summary>"EditorID dialog-lines prompts pages", the form of the census arrays.</summary>
    private static string CensusLine(GenericEsmRecord record)
    {
        var dialog = Field<int>(record, "DialogLines");
        var prompts = Field<int>(record, "Prompts");
        var pages = Field<int>(record, "Pages");
        return string.Create(CultureInfo.InvariantCulture, $"{record.EditorId} {dialog} {prompts} {pages}");
    }

    /// <summary>"longest KEY: N characters (EditorID)": the first record in EditorID order among the longest.</summary>
    private static string Longest(List<GenericEsmRecord> conversations, string key)
    {
        var longest = conversations
            .OrderByDescending(record => Field<string>(record, key).Length)
            .ThenBy(static record => record.EditorId, StringComparer.Ordinal)
            .First();
        var length = Field<string>(longest, key).Length;
        return string.Create(CultureInfo.InvariantCulture, $"longest {key}: {length} characters ({longest.EditorId})");
    }
}

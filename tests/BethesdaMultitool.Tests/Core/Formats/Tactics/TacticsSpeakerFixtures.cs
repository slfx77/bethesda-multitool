using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Worlds.Tactics;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     A Fallout Tactics install for the speaker box's tests (TAC-SPEAKER-PICTURE), in one in-memory layer, apart from
///     <see cref="TacticsSpeechFixtures" /> so its counts stay: the mission written by the independent world writer
///     (<see cref="TacticsMissionWorldBuilder" />), every bag by <see cref="TacticsSyntheticBytes.TextBag" />, and the
///     pictures by this class's own ZAR writer (<see cref="Zar" />, the layout of TacticsZarImage's remarks written
///     byte by byte, never the reader).
/// </summary>
/// <remarks>
///     <para>
///         <c>campaigns/missions/core/faces.mis</c>, its speech file <c>locale/missions/faces/Faces Speech.txt</c>
///         defining one line for each of <c>F_Greet_A</c>, <c>F_Greet_B</c>, <c>F_Dyson</c>, <c>F_Term</c>,
///         <c>F_Wander</c>, <c>F_Elder</c>, <c>F_Pair</c>, <c>F_Twins</c>, <c>F_Kerr</c>, <c>F_Lost</c>,
///         <c>F_Orphan</c>, <c>F_Png</c>, <c>F_Bad</c>, and the briefing <c>MISSION_09_BRIEF</c>.
///     </para>
///     <para>
///         Eleven actors in slots 2 to 12 (Display Name; properties): <c>CORE_QMOctavius</c> (Tag Octavius, Click
///         Speech Greet_W); <c>CORE_dyson</c> (Tag Dyson, Click Speech Dyson_W); <c>mis25_terminal</c> (Tag Term, Click
///         Speech Term_W); <c>CORE_bosElder</c> (Tag Wander, Random Speech Elder_F); <c>CORE_bosScribe</c> (Tag
///         Wander); <c>CORE_a</c> and <c>CORE_b</c> (Tag Twin); <c>CORE_Mis23_merchantKerr</c> and
///         <c>CORE_mis23_merchantKerr</c> (Tag Kerr); <c>CORE_png</c> (Tag Png, Click Speech Png_W);
///         <c>CORE_bad</c> (Tag Bad, Click Speech Bad_W).
///     </para>
///     <para>
///         Thirteen nodes (version 3): <c>Greet_W</c> Windowed (F_Greet_A, F_Greet_B, F_Unset, which no file
///         defines, and three None); <c>Dyson_W</c>, <c>Term_W</c>, <c>Twins_W</c>, <c>Kerr_W</c>, <c>Lost_W</c>,
///         <c>Orphan_W</c>, <c>Png_W</c>, <c>Bad_W</c>, <c>Pair_W</c> Windowed (their one key and five None);
///         <c>Wander_F</c> and <c>Elder_F</c> Floating (F_Wander, F_Elder); <c>Quiet_W</c> Windowed with six None (no
///         row names a key). One trigger, <c>Faces</c> (Always): Set Random Speech of Wander to Wander_F, Force Speech
///         of Twin with Twins_W, of Kerr with Kerr_W, of Nobody (no unit's Tag Name) with Lost_W and of Wander with
///         Pair_W (said by the Elder, whose picture the layer holds, and the Scribe, whose picture it does not).
///         Orphan_W is reached by nothing.
///     </para>
///     <para>
///         Pictures under <c>gui/char/</c>: <c>CORE_QMOctavius.zar</c> 2 x 2 (palette 1 gray 255, 2 gray 128, 3 red;
///         row 0 opaque [1, 3], row 1 index 2 at alpha 0x80 then one transparent pixel), <c>CORE_Dyson.zar</c> 1 x 1
///         gray 64 (the key is <c>CORE_dyson</c>), <c>CORE_Mis23_MerchantKerr.zar</c> 1 x 1 gray 192,
///         <c>CORE_bosElder.zar</c>, <c>CORE_a.zar</c> and <c>CORE_b.zar</c> 1 x 1, <c>CORE_png.png</c> (a PNG
///         signature and eight bytes) and <c>CORE_bad.zar</c> 2 x 1 whose block stops short. Voices beside the speech
///         file: <c>F_Greet_A.mp3</c>, <c>F_TERM.MP3</c> (another case) and <c>F_Dyson.mp3</c>, each an MPEG frame
///         sync and a few bytes; no other row has one.
///     </para>
/// </remarks>
internal static class TacticsSpeakerFixtures
{
    public const string Mission = "campaigns/missions/core/faces.mis";
    public const string SpeechFile = "locale/missions/faces/Faces Speech.txt";
    public const string Folder = "locale/missions/faces/";

    public const string Speech =
        "// The faces mission's speech\r\n" +
        "F_Greet_A = {At ease.}\r\n" +
        "F_Greet_B = {Back again?}\r\n" +
        "F_Dyson = {Science waits for no one.}\r\n" +
        "F_Term = {ACCESS DENIED}\r\n" +
        "F_Wander = {Ad Victoriam.}\r\n" +
        "F_Elder = {Stay vigilant.}\r\n" +
        "F_Pair = {Walk with us.}\r\n" +
        "F_Twins = {We agree.}\r\n" +
        "F_Kerr = {Buy something.}\r\n" +
        "F_Lost = {Is anyone there?}\r\n" +
        "F_Orphan = {Nobody says this.}\r\n" +
        "F_Png = {A picture of another kind.}\r\n" +
        "F_Bad = {A broken picture.}\r\n" +
        "MISSION_09_BRIEF = {Your orders.}\r\n";

    /// <summary>The 2 x 2 Octavius picture at scale 3 (144 bytes), SHA-256, by d01's float32 emulation.</summary>
    public const string OctaviusLargeSha256 = "0b78327c6061c669be5a62367340efb5638559f63ca70f3915258076ca749f58";

    /// <summary>The catalog of the words.</summary>
    public static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>F_Greet_A.mp3: an MPEG frame sync and three bytes.</summary>
    public static readonly byte[] GreetVoice = [0xFF, 0xFB, 0x90, 0x44, 1, 2, 3];

    /// <summary>F_TERM.MP3.</summary>
    public static readonly byte[] TermVoice = [0xFF, 0xFB, 0x90, 0x44, 9];

    /// <summary>F_Dyson.mp3.</summary>
    public static readonly byte[] DysonVoice = [0xFF, 0xFB, 0x90, 0x44, 5];

    /// <summary>
    ///     The 2 x 2 Octavius picture as the speech window shows it (scale 1), top-down premultiplied B, G, R, A: gray
    ///     255 tinted (108, 249, 63); red (108, 0, 0); gray 128 tinted (54, 125, 32) at alpha 128, premultiplied
    ///     (27, 62, 16); transparent zeros. Worked from the read's rules (d01), never from the code under test.
    /// </summary>
    public static readonly byte[] OctaviusShown = [63, 249, 108, 255, 0, 0, 108, 255, 16, 62, 27, 128, 0, 0, 0, 0];

    /// <summary>Row 0 of the 2 x 2 Octavius picture at scale 3: the first pixel three times, then the second.</summary>
    public static readonly byte[] OctaviusLargeRowZero =
        [63, 249, 108, 255, 63, 249, 108, 255, 63, 249, 108, 255, 0, 0, 108, 255, 0, 0, 108, 255, 0, 0, 108, 255];

    /// <summary>Row 3 at scale 3: the translucent pixel three times, then transparent zeros.</summary>
    public static readonly byte[] OctaviusLargeRowThree =
        [16, 62, 27, 128, 16, 62, 27, 128, 16, 62, 27, 128, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>Octavius's block: row 0 opaque [1, 3]; row 1 the pair (2, 0x80), then one transparent.</summary>
    private static readonly byte[] OctaviusBlock = [0x09, 1, 3, 0x06, 2, 0x80, 0x04];

    /// <summary>One opaque pixel of index 1.</summary>
    private static readonly byte[] OnePixelBlock = [0x05, 1];

    /// <summary>An opaque run of two that holds one index: the block stops short.</summary>
    private static readonly byte[] ShortBlock = [0x09, 1];

    /// <summary>A PNG signature and eight bytes: no ZAR.</summary>
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4];

    private static readonly (string Key, string Event)[] GreetRows =
        [("F_Greet_A", ""), ("F_Greet_B", ""), ("F_Unset", ""), ("None", ""), ("None", ""), ("None", "")];

    private static readonly (string Key, string Event)[] QuietRows =
        [("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", "")];

    /// <summary>The install's one layer (the remarks).</summary>
    public static MemoryGameFileSystem Files()
    {
        var world = TacticsMissionWorldBuilder.Build(new TacticsMissionWorldBuilder.Options
        {
            SpeechFile = SpeechFile,
            Entities =
            [
                ("Actor", 10f, 32f, 5f, "CORE_QMOctavius"),
                ("Actor", 11f, 32f, 5f, "CORE_dyson"),
                ("Actor", 12f, 32f, 5f, "mis25_terminal"),
                ("Actor", 13f, 32f, 5f, "CORE_bosElder"),
                ("Actor", 14f, 32f, 5f, "CORE_bosScribe"),
                ("Actor", 15f, 32f, 5f, "CORE_a"),
                ("Actor", 16f, 32f, 5f, "CORE_b"),
                ("Actor", 17f, 32f, 5f, "CORE_Mis23_merchantKerr"),
                ("Actor", 18f, 32f, 5f, "CORE_mis23_merchantKerr"),
                ("Actor", 19f, 32f, 5f, "CORE_png"),
                ("Actor", 20f, 32f, 5f, "CORE_bad")
            ],
            EntityProperties =
            [
                [("Tag Name", "Octavius"), ("Click Speech", "Greet_W")],
                [("Tag Name", "Dyson"), ("Click Speech", "Dyson_W")],
                [("Tag Name", "Term"), ("Click Speech", "Term_W")],
                [("Tag Name", "Wander"), ("Random Speech", "Elder_F")],
                [("Tag Name", "Wander")],
                [("Tag Name", "Twin")],
                [("Tag Name", "Twin")],
                [("Tag Name", "Kerr")],
                [("Tag Name", "Kerr")],
                [("Tag Name", "Png"), ("Click Speech", "Png_W")],
                [("Tag Name", "Bad"), ("Click Speech", "Bad_W")]
            ],
            SpeechNodes =
            [
                Node(1, "Greet_W", GreetRows),
                Node(1, "Dyson_W", One("F_Dyson")),
                Node(1, "Term_W", One("F_Term")),
                Node(1, "Twins_W", One("F_Twins")),
                Node(1, "Kerr_W", One("F_Kerr")),
                Node(1, "Lost_W", One("F_Lost")),
                Node(1, "Orphan_W", One("F_Orphan")),
                Node(1, "Png_W", One("F_Png")),
                Node(1, "Bad_W", One("F_Bad")),
                Node(1, "Pair_W", One("F_Pair")),
                Node(0, "Wander_F", One("F_Wander")),
                Node(0, "Elder_F", One("F_Elder")),
                Node(1, "Quiet_W", QuietRows)
            ],
            Triggers =
            [
                new TacticsMissionWorldBuilder.TriggerEntry("Faces", 0x3F80_0000, 0, 0, 0,
                [
                    ("Set Random Speech", TacticsSyntheticBytes.TextBag(("Set Random Speech for Unit", "Wander"),
                        ("to", "Wander_F"))),
                    ("Force Speech", Force("Twin", "Twins_W")),
                    ("Force Speech", Force("Kerr", "Kerr_W")),
                    ("Force Speech", Force("Nobody", "Lost_W")),
                    ("Force Speech", Force("Wander", "Pair_W"))
                ],
                [("Always", TacticsSyntheticBytes.TextBag())])
            ]
        });
        return new MemoryGameFileSystem("faces",
            (Mission, TacticsWorldTestData.Mission("68", world)),
            (SpeechFile, Encoding.ASCII.GetBytes(Speech)),
            ("gui/char/CORE_QMOctavius.zar", Octavius()),
            ("gui/char/CORE_Dyson.zar", Zar(1, 1, OnePixelBlock, Gray(1, 64))),
            ("gui/char/CORE_Mis23_MerchantKerr.zar", Zar(1, 1, OnePixelBlock, Gray(1, 192))),
            ("gui/char/CORE_bosElder.zar", Zar(1, 1, OnePixelBlock, Gray(1, 200))),
            ("gui/char/CORE_a.zar", Zar(1, 1, OnePixelBlock, Gray(1, 10))),
            ("gui/char/CORE_b.zar", Zar(1, 1, OnePixelBlock, Gray(1, 20))),
            ("gui/char/CORE_png.png", PngBytes),
            ("gui/char/CORE_bad.zar", Zar(2, 1, ShortBlock, Gray(1, 64))),
            (Folder + "F_Greet_A.mp3", GreetVoice),
            (Folder + "F_TERM.MP3", TermVoice),
            (Folder + "F_Dyson.mp3", DysonVoice));
    }

    /// <summary>The install's speech, read from a layer of its own (closed after).</summary>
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

    /// <summary>A node of the only mission as it plays.</summary>
    public static TacticsSpeechPlay Play(TacticsSpeechInstall install, string node)
    {
        ArgumentNullException.ThrowIfNull(install);
        return Assert.Single(install.Missions).Nodes.Single(play => play.Node.Name == node);
    }

    /// <summary>A listed topic of the only mission by its title (a node's name, or "Briefing").</summary>
    public static TopicDialogueNode Topic(TacticsDialogueView view, string title)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Assert.Single(view.Tree.QuestTrees.Values).Topics.Single(topic =>
            (topic.Topic?.Classic is TacticsTopicDetail { Play: { } play } ? play.Node.Name : topic.TopicName) == title);
    }

    /// <summary>The row of a node's topic whose key is <paramref name="key" />.</summary>
    public static InfoDialogueNode Row(TopicDialogueNode topic, string key)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return topic.InfoChain.Single(row => row.Info.Classic is TacticsLineDetail detail && detail.Row?.Key == key);
    }

    /// <summary>CORE_QMOctavius.zar: 2 x 2, palette 1 gray 255, 2 gray 128, 3 red (the remarks).</summary>
    public static byte[] Octavius()
    {
        return Zar(2, 2, OctaviusBlock, Gray(1, 255), Gray(2, 128), (3, 255, 0, 0));
    }

    /// <summary>
    ///     A v4 ZAR record with a 256-entry palette, written byte by byte: the tag, i32 width and height, the palette
    ///     flag 1, u32 256 and 256 entries of B, G, R and 0x55 (black but <paramref name="colors" />), the shadow index
    ///     0, then u32 length and <paramref name="block" />.
    /// </summary>
    public static byte[] Zar(int width, int height, byte[] block,
        params (int Index, byte Red, byte Green, byte Blue)[] colors)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(colors);
        var palette = new byte[256 * 4];
        for (var i = 0; i < 256; i++)
        {
            palette[i * 4 + 3] = 0x55;
        }

        foreach (var (index, red, green, blue) in colors)
        {
            palette[index * 4] = blue;
            palette[index * 4 + 1] = green;
            palette[index * 4 + 2] = red;
        }

        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("zar", "4"),
            TacticsSyntheticBytes.I32(width),
            TacticsSyntheticBytes.I32(height),
            [1],
            TacticsSyntheticBytes.U32(256),
            palette,
            [0],
            TacticsSyntheticBytes.U32((uint)block.Length),
            block);
    }

    /// <summary>A gray palette entry.</summary>
    public static (int Index, byte Red, byte Green, byte Blue) Gray(int index, byte value)
    {
        return (index, value, value, value);
    }

    private static TacticsMissionWorldBuilder.SpeechNodeEntry Node(byte mode, string name,
        (string Key, string Event)[] rows)
    {
        return new TacticsMissionWorldBuilder.SpeechNodeEntry("3", mode, name, rows, name);
    }

    /// <summary>A node's rows: one key, then five of the editor's None.</summary>
    private static (string Key, string Event)[] One(string key)
    {
        return [(key, ""), ("None", ""), ("None", ""), ("None", ""), ("None", ""), ("None", "")];
    }

    /// <summary>A Force Speech bag: the unit selector and the node, as text properties.</summary>
    private static byte[] Force(string unit, string node)
    {
        return TacticsSyntheticBytes.TextBag(("Unit", unit), ("will use speech node", node));
    }
}

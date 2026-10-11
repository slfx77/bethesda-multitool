namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One FILN test of GAME.EXE's BS6 loader that turns a FLAD into a marker: the name it compares, how many characters
///     it compares, and where the test and its effect are.
/// </summary>
/// <param name="Name">The name the loader compares against (in GAME.EXE's data, for example <c>restart</c> at 0xD58F3).</param>
/// <param name="Length">
///     How many characters <c>sub_870A9</c> compares: 6 for <c>restart</c>, so any FILN that opens with <c>restar</c>
///     matches.
/// </param>
/// <param name="Evidence">The compare's call, the type store and what else the match does.</param>
internal sealed record Bs6FlatMarkerRule(string Name, int Length, string Evidence);

/// <summary>A FLAD GAME.EXE turns into a marker (object type 0x22) and never draws.</summary>
/// <param name="Flat">The FLAD as the level stores it.</param>
/// <param name="Rule">The test it matched; <see cref="Bs6FlatMarkerRule.Name" /> is the marker's kind.</param>
internal sealed record Bs6FlatMarker(Bs6Flat Flat, Bs6FlatMarkerRule Rule)
{
    /// <summary>The marker's kind: the name of the test it matched (for example <c>restart</c>).</summary>
    public string Kind => Rule.Name;
}

/// <summary>
///     What GAME.EXE V1.5 does with a BS6 <c>FLAD</c>: which ones it draws as flats, which become markers it never
///     draws, and how big it draws the rest. The one rule both flat readers follow, the legacy
///     <see cref="Bs6SceneAssembler.AssembleFlats" /> (<c>classic level export</c>, the GUI level pane) and the cut-2
///     scene's <c>Bs6SceneSprites</c>. Read from the code and emulated on the retail bytes 2026-10-07, then verified
///     independently (TestOutput/battlespire-flat-size-re-20261007/REPORT.md and
///     TestOutput/battlespire-flat-size-re-20261007-verify/REPORT.md).
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The loader creates every FLAD as object type 0x21 (0x2535F) and then tests its FILN against
///         nine names (0x256A0..0x2596F, in <see cref="MarkerRules" /> order) with <c>sub_870A9</c>, a length-bounded
///         compare that folds ASCII A-Z to lower case on both sides (0x870B8..0x870DD) and stops early when both strings
///         end together. A match stores type 0x22, which the submit dispatcher skips (types 0x22..0x29: 0x3D780 to
///         0x3D79F to the epilogue 0x3DDAE), so the record is a MARKER, never drawn. Retail: 2,182 of the 2,272 FLADs over
///         the 45 levels (monster1 1,115, stuff 362, restart 260, bstart 144, rstart 144, user 84, start 63, monster2 9,
///         trigger 1); the other 90, 18 FILNs (the 15 character sprites' 28 flats and the 62 fires flmw00, flam00 and
///         flmw01), are submitted as flats. Both readers keep a marker as a native row with its kind and position and
///         draw nothing, the owner's 2026-10-06 ruling for the Daggerfall RDB models FALL.EXE never loads; a viewer can
///         show the kind as a map marker.
///     </para>
///     <para>
///         <b>Size.</b> For a drawn flat the setup <c>sub_8B6F0</c> reads <c>fild word [record +0x16]</c> at 0x8B747, the
///         record being a verbatim copy of the image's 26-byte BHDR (the chunk walker <c>sub_741C8</c> copies each BHDR at
///         0x7436F, and the LAST one in the file is bound), and <c>sub_89C60</c> scales it by the 1/256 double at 0xD9734
///         (0x89DCA): one texel spans <c>BHDR +22 / 256</c> world units on both axes, so the quad is <c>W x s</c> by
///         <c>H x s</c>, centered on POSI (RE-28). A FLAT adds 0 to the scale (0x3DBBE), so SCAL never enters (an object of
///         type 9 adds 0.5, pushed at 0x3DB7A; no flat is type 9). Retail: 256 on the three fire sprites, 66 to 125 on the
///         15 character sprites. See <see cref="BsiImage.DrawScale" />.
///     </para>
///     <para>
///         <b>Image.</b> GAME.EXE keys a FILN by its first six characters (<c>sub_75154</c>) and loads the FIRST BSI.BSA
///         entry matching <c>key*.BSI</c>; for every drawn retail FILN that is the entry of its own name, so both readers
///         ask for <c>FILN.BSI</c>. The one key two FILNs share (<c>monster1</c> and <c>monster2</c> both load
///         MONSTER2.BSI) belongs to markers, which are never drawn.
///     </para>
///     <para>
///         <b>Game state.</b> BMT shows the default state. Five FILN tests ahead of the markers change a drawn flat in
///         other states and are recorded, not applied (<see cref="StateNoteOf" />): with [0x16FFCE] set, jaciel, faydra
///         and deyanira load CHILDJAC, CHILDFAY and CHILDDEY.BSI (draw scales unchanged, 94, 87 and 92; sizes 76 x 216,
///         106 x 236 and 78 x 224), and vatasha loads VATCHILD.BSI (125, 44 x 254) when [0xDA43A] is also 7 or 8; in those
///         two [0xDA43A] states josian is hidden unless bit 3 of byte [[0x16BF90] +0x226] is set, and vatasha is hidden
///         when it is.
///     </para>
/// </remarks>
internal static class Bs6FlatRules
{
    /// <summary>The BHDR +22 value that draws one texel one world unit across: the 256 of <c>value / 256</c>.</summary>
    public const int DrawScaleUnit = 256;

    /// <summary>The object type GAME.EXE gives every FLAD (0x2535F) and still holds on the ones it draws.</summary>
    public const int FlatObjectType = 0x21;

    /// <summary>The object type a marker FILN turns a FLAD into, which the submit dispatcher never draws.</summary>
    public const int MarkerObjectType = 0x22;

    /// <summary>The nine marker tests, in the order the loader makes them (the first match wins).</summary>
    public static IReadOnlyList<Bs6FlatMarkerRule> MarkerRules { get; } =
    [
        new("start", 5,
            "sub_870A9(FILN, \"start\", 5) at 0x256AF; type 0x22 at 0x256BB; the first one is kept at [0x3C338C] " +
            "unless a STRU record of kind 0x65 holding 0 or 666 names another FLAD (sub_2475b, 0x248FF..0x24911)"),
        new("rstart", 6, "sub_870A9(FILN, \"rstart\", 6) at 0x256F6; type 0x22 at 0x25702; listed at 0x407904"),
        new("bstart", 6, "sub_870A9(FILN, \"bstart\", 6) at 0x25744; type 0x22 at 0x25750; listed at 0x407924"),
        new("restart", 6, "sub_870A9(FILN, \"restart\", 6) at 0x25792; type 0x22 at 0x2579E; listed at 0x405304"),
        new("trigger", 7, "sub_870A9(FILN, \"trigger\", 7) at 0x257E0; type 0x22 at 0x257EC"),
        new("stuff", 5, "sub_870A9(FILN, \"stuff\", 5) at 0x2580C; type 0x22 at 0x25818; listed at 0x11EF6C"),
        new("monster1", 8,
            "sub_870A9(FILN, \"monster1\", 8) at 0x25850; type 0x22 at 0x2585C; listed at 0x120F6C, and a type 0x6F " +
            "copy of the record listed at 0x405304"),
        new("monster2", 8,
            "sub_870A9(FILN, \"monster2\", 8) at 0x258D8; type 0x22 at 0x258E4; listed at 0x120F6C, and a type 0x6F " +
            "copy of the record listed at 0x405304"),
        new("user", 4, "sub_870A9(FILN, \"user\", 4) at 0x2595D; type 0x22 at 0x25969")
    ];

    /// <summary>The note a native row carries for a marker: why it is kept and not drawn.</summary>
    public const string MarkerReason =
        "GAME.EXE's BS6 loader makes this FLAD object type 0x22 (a marker), which its submit dispatcher skips " +
        "(0x3D780 -> 0x3D79F -> 0x3DDAE): kept as a native row with its kind and position, never drawn";

    /// <summary>
    ///     The marker test a FILN matches (see the type remarks), or null for a FLAD GAME.EXE draws as a flat.
    /// </summary>
    /// <param name="fileName">The FILN as the level stores it.</param>
    /// <returns>The first matching rule, or null.</returns>
    public static Bs6FlatMarkerRule? MarkerRuleOf(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        foreach (var rule in MarkerRules)
        {
            if (NamesMatch(fileName, rule.Name, rule.Length))
            {
                return rule;
            }
        }

        return null;
    }

    /// <summary>
    ///     What a non-default game state does to a drawn flat with this FILN (see the type remarks), or null when it does
    ///     nothing. BMT draws the default state and records this.
    /// </summary>
    /// <param name="fileName">The FILN as the level stores it.</param>
    /// <returns>The note, or null.</returns>
    public static string? StateNoteOf(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (NamesMatch(fileName, "josian", 6))
        {
            return "hidden when [0xDA43A] is 7 or 8 and bit 3 of byte [[0x16BF90] +0x226] is clear " +
                   "(sub_870A9 at 0x25562); drawn in the default state";
        }

        if (NamesMatch(fileName, "vatasha", 6))
        {
            return "when [0xDA43A] is 7 or 8 (sub_870A9 at 0x255AA): VATCHILD.BSI if [0x16FFCE] != 0 (0x255DC; draw " +
                   "scale 125, 44 x 254), hidden if bit 3 of byte [[0x16BF90] +0x226] is set; the default state draws " +
                   "the FILN's own sprite";
        }

        if (NamesMatch(fileName, "faydra", 6))
        {
            return "CHILDFAY.BSI when [0x16FFCE] != 0 (sub_870A9 at 0x2560A, 0x25628; draw scale 87, 106 x 236); the " +
                   "default state draws the FILN's own sprite";
        }

        if (NamesMatch(fileName, "jaciel", 6))
        {
            return "CHILDJAC.BSI when [0x16FFCE] != 0 (sub_870A9 at 0x25641, 0x2565F; draw scale 94, 76 x 216); the " +
                   "default state draws the FILN's own sprite";
        }

        return NamesMatch(fileName, "deyanira", 8)
            ? "CHILDDEY.BSI when [0x16FFCE] != 0 (sub_870A9 at 0x25678, 0x25696; draw scale 92, 78 x 224); the " +
              "default state draws the FILN's own sprite"
            : null;
    }

    /// <summary>
    ///     GAME.EXE's <c>sub_870A9</c> on a FILN: at most <paramref name="length" /> characters compared with ASCII A-Z
    ///     folded to lower case on both sides, a match as soon as both strings end together. A FILN shorter than the
    ///     compared length does not match (its end meets a character of <paramref name="name" />).
    /// </summary>
    /// <param name="fileName">The FILN.</param>
    /// <param name="name">The loader's name.</param>
    /// <param name="length">The compared length.</param>
    /// <returns>True when the loader's compare returns 0.</returns>
    public static bool NamesMatch(string fileName, string name, int length)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(name);
        for (var i = 0; i < length; i++)
        {
            var left = i < fileName.Length ? AsciiLower(fileName[i]) : '\0';
            var right = i < name.Length ? AsciiLower(name[i]) : '\0';
            if (left != right)
            {
                return false;
            }

            if (left == '\0')
            {
                return true;
            }
        }

        return true;
    }

    /// <summary>
    ///     The image of a BSI entry GAME.EXE binds: the LAST, whose BHDR the chunk walker copies last (verified with a
    ///     two-BHDR file). Every retail flat sprite holds exactly one image, so it is also image 0 there.
    /// </summary>
    /// <param name="imageCount">The entry's image count (at least 1).</param>
    /// <returns>The bound image's index.</returns>
    public static int BoundImage(int imageCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageCount);
        return imageCount - 1;
    }

    /// <summary>The world units one texel spans at a BHDR +22 value: <c>value / 256</c>.</summary>
    /// <param name="drawScale">The BHDR +22 value (<see cref="BsiImage.DrawScale" />).</param>
    /// <returns>World units per texel.</returns>
    public static float WorldUnitsPerTexel(int drawScale)
    {
        return drawScale / (float)DrawScaleUnit;
    }

    private static char AsciiLower(char c)
    {
        return c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
    }
}

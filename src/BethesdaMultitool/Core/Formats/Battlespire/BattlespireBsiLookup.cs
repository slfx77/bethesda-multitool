namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     How GAME.EXE finds the <c>BSI.BSA</c> entry a mesh plane's texture stem names: a DOS findfirst of the pattern
///     <c>STEM*.BSI</c> over the archive's directory, which takes the FIRST entry in file order the pattern matches. Read,
///     emulated and independently verified on 2026-10-09 (TestOutput/game-exe-mesh-textures-re-20261009 and its -verify
///     sibling; addresses in GAME.EXE's flat image):
///     <list type="number">
///         <item>
///             <c>sub_73FC8</c> decodes the key into its stem (<see cref="BattlespireTextureName.Decode" />) and appends
///             <c>*.BSI</c> (0x740A3, the string at 0xD7C3C), so a plane naming <c>strut0</c> asks for <c>strut0*.BSI</c>.
///         </item>
///         <item>
///             The findfirst hook <c>[0xF4E54]</c> is <c>sub_1F184</c> (installed at 0x1F1EA by <c>sub_1F1C8</c>, which
///             opens bsi.bsa); its <c>sub_2E199</c> upper-cases the pattern (<c>sub_8982A</c>) and walks the 18-byte
///             directory records IN FILE ORDER, returning the first one <c>sub_2E30C</c> accepts.
///         </item>
///         <item>
///             <c>sub_2E30C</c> upper-cases the record's name and matches without backtracking: a literal must equal the
///             next name character, <c>?</c> skips one without looking at it, <c>*</c> skips to the first occurrence of the
///             pattern's next character and consumes it (a final <c>*</c> takes the rest), and the end of the pattern is a
///             match whatever the name still holds (0x2E327 to 0x2E3D5).
///         </item>
///     </list>
///     <para>
///         So a stem resolves to the first entry whose upper-cased name starts with the stem and whose first <c>.</c>
///         after it is followed by <c>BSI</c>. <c>STEM.BSI</c> is neither required nor preferred: an earlier, longer name
///         shadows it. ⚑ Emulated over all 701 retail name keys with the retail directory, this rule agrees with the game
///         on 701, the exact <c>STEM.BSI</c> rule on 694, the last match on 689 and a case-sensitive match on 8. 693 keys
///         resolve (686 exact, 7 by a longer name) to 691 entries: <c>strut0</c> STRUT01, <c>presto</c> PRESTO2,
///         <c>keyhol</c> KEYHOLE3 and <c>wwheel</c> WWHEEL2, which hold no exact entry, and <c>gold</c> GOLD00,
///         <c>kepent</c> KEPENT2 and <c>post</c> POST00, whose exact entry comes later in the directory. The 8 hand keys of
///         EPUNCH.3D (hand00, 01, 02, 03, 05, 07, 08 and 09) match nothing, since HAND.BSI is shorter than the stem, and
///         GAME.EXE draws them as the solid fill word <see cref="BattlespireTextureName.UnresolvedFillWord" />.
///     </para>
///     <para>
///         Every BMT path that turns a stem into an entry decides here: <see cref="BattlespireTextureResolver" /> (the
///         legacy exports and the viewer panes) over the archive's own directory list, and the model and scene documents,
///         which ask their companion source for the pattern itself (<c>XnGineModelTextures</c>), answered by
///         <c>ClassicModelCompanions</c> over the same directory order.
///     </para>
/// </summary>
internal static class BattlespireBsiLookup
{
    /// <summary>What <c>sub_73FC8</c> appends to the stem (0x740A3).</summary>
    public const string PatternSuffix = "*.BSI";

    /// <summary>The extension of an entry's exact name, <c>STEM.BSI</c>.</summary>
    public const string ImageExtension = ".BSI";

    /// <summary>
    ///     The pattern every BSI entry matches: asked of a companion source to learn whether it serves BSI.BSA's directory at
    ///     all, so that a stem's unanswered pattern can mean "no entry matches" rather than "no directory".
    /// </summary>
    public const string AnyImagePattern = PatternSuffix;

    /// <summary>The findfirst pattern GAME.EXE builds for a stem: the stem upper-cased, then <c>*.BSI</c>.</summary>
    /// <param name="stem">A decoded stem (<see cref="BattlespireTextureName.Decode" />).</param>
    public static string PatternFor(string stem)
    {
        ArgumentException.ThrowIfNullOrEmpty(stem);

        // A stem is drawn from the base-40 alphabet, so upper-casing it changes only a to z, as sub_8982A does.
        return stem.ToUpperInvariant() + PatternSuffix;
    }

    /// <summary>The stem's exact entry name, <c>STEM.BSI</c>, which the first-match rule neither requires nor prefers.</summary>
    /// <param name="stem">A decoded stem.</param>
    public static string ExactNameFor(string stem)
    {
        ArgumentException.ThrowIfNullOrEmpty(stem);
        return stem.ToUpperInvariant() + ImageExtension;
    }

    /// <summary>Whether a name holds a wildcard, which makes it a findfirst pattern rather than a file name.</summary>
    /// <param name="name">A requested companion name.</param>
    public static bool IsPattern(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.AsSpan().IndexOfAny('*', '?') >= 0;
    }

    /// <summary>
    ///     Whether <c>sub_2E30C</c> accepts a directory name for a pattern (see the type remarks). Both are compared
    ///     upper-cased (ASCII a to z only, as <c>sub_8982A</c> folds them), and the name reads as NUL past its end, as the
    ///     NUL-padded 12-byte name field does.
    /// </summary>
    /// <param name="pattern">The findfirst pattern.</param>
    /// <param name="name">A directory entry's name.</param>
    public static bool Matches(string pattern, string name)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(name);
        var p = 0;
        var n = 0;
        while (p < pattern.Length)
        {
            var c = Upper(pattern[p++]);
            if (c == '?')
            {
                // 0x2E35D: the name advances without a look at what it skips.
                n++;
                continue;
            }

            if (c != '*')
            {
                // 0x2E3B7: a literal must equal the next name character.
                if (At(name, n) != c)
                {
                    return false;
                }

                n++;
                continue;
            }

            if (p == pattern.Length)
            {
                // 0x2E379: a final star takes the rest of the name.
                return true;
            }

            // 0x2E382..0x2E3B5: skip to the FIRST occurrence of the pattern's next character and consume it; never back up.
            var next = Upper(pattern[p++]);
            while (At(name, n) != '\0' && At(name, n) != next)
            {
                n++;
            }

            if (At(name, n) == '\0')
            {
                return false;
            }

            n++;
        }

        // 0x2E3D5: the end of the pattern is a match, whatever the name still holds.
        return true;
    }

    /// <summary>
    ///     <c>sub_2E199</c>'s walk: the index of the first directory name, in file order, that the pattern matches, or -1.
    /// </summary>
    /// <param name="directoryNames">The archive's entry names in file order.</param>
    /// <param name="pattern">The findfirst pattern.</param>
    public static int FindFirst(IReadOnlyList<string> directoryNames, string pattern)
    {
        ArgumentNullException.ThrowIfNull(directoryNames);
        ArgumentNullException.ThrowIfNull(pattern);
        for (var index = 0; index < directoryNames.Count; index++)
        {
            if (Matches(pattern, directoryNames[index]))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Which rule a found entry satisfies: <see cref="BattlespireBsiMatch.Exact" /> when it is <c>STEM.BSI</c> itself
    ///     (without regard to case), else <see cref="BattlespireBsiMatch.Prefix" />.
    /// </summary>
    /// <param name="stem">The decoded stem.</param>
    /// <param name="entryName">The entry the pattern matched first.</param>
    public static BattlespireBsiMatch Classify(string stem, string entryName)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        return string.Equals(entryName, ExactNameFor(stem), StringComparison.OrdinalIgnoreCase)
            ? BattlespireBsiMatch.Exact
            : BattlespireBsiMatch.Prefix;
    }

    /// <summary>ASCII upper case, the folding <c>sub_8982A</c> applies (a to z only).</summary>
    private static char Upper(char value)
    {
        return value is >= 'a' and <= 'z' ? (char)(value - ('a' - 'A')) : value;
    }

    /// <summary>The upper-cased name character at an index, or NUL past the end (the field's padding).</summary>
    private static char At(string name, int index)
    {
        return index < name.Length ? Upper(name[index]) : '\0';
    }
}

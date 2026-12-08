namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     Which palette lights an Arena image that carries none of its own: the Arena counterpart of
///     Daggerfall's <c>DaggerfallImgFile.GetPaletteFileName</c>.
///     <para>
///         Arena has no per-image palette field. The game keeps ONE palette loaded per screen and
///         every image drawn on that screen indexes it, so an image without an embedded palette
///         (header flag 0x0100) is lit by whatever its screen loaded. The world, the HUD and
///         the in-game portraits use <c>PAL.COL</c>; three other screens load something else, and
///         their art renders as noise through <c>PAL.COL</c>. Each route below was measured on the
///         retail install on 2026-10-07, and <c>ArenaSpritePaletteRetailTests</c> re-measures it:
///     </para>
///     <list type="bullet">
///         <item>
///             <b>Character sheet and character creation</b> load <c>CHARSHT.COL</c> (the unpacked
///             A.EXE names <c>charsht.col</c> at the head of the string block that also names
///             <c>page2.img</c>, <c>charstat.img</c>, <c>bonus.img</c>, <c>updown.img</c>,
///             <c>msshirt.img</c>, <c>mpants.img</c>, <c>equip.img</c>, <c>0equip.cif</c>,
///             <c>mliz?.img</c>, <c>equipb.img</c> and <c>spellbk.img</c>; the sixteen
///             <c>CHARBK*/CHRBKF*</c> backgrounds embed the same palette to within 3/255).
///             The paper-doll heads are the <c>FACES1n</c>/<c>FACESF1n</c> sets; the
///             <c>FACES0n</c>/<c>FACESF0n</c> sets are the SAME faces laid out for the in-game
///             portrait and stay on <c>PAL.COL</c>. Adjacent-pixel smoothness separates the two
///             halves exactly: <c>CHARSHT.COL</c> is the smoother palette on 16 of 16 <c>*1n</c>
///             sets and <c>PAL.COL</c> on 16 of 16 <c>*0n</c> sets.
///         </item>
///         <item>
///             <b>The spellmaker</b> draws its effect-parameter dialogs <c>FORM&lt;n&gt;.IMG</c> /
///             <c>FORM&lt;n&gt;A.IMG</c> (A.EXE <c>form%d.img</c>, <c>form%da.img</c>, in the
///             string block of <c>spellmkr.img</c>, <c>buyspell.img</c> and <c>charspel.img</c>)
///             over <c>SPELLMKR.IMG</c>, whose embedded palette is byte-identical to
///             <c>BUYSPELL.IMG</c>'s and <c>LOGBOOK.IMG</c>'s on all 19 indices the forms use.
///             Those four screens put 36-37% of their non-zero pixels on that index set; the
///             character-sheet background CHARBK00.IMG puts 2.0% there and the 456 wall
///             textures together 2.5%.
///         </item>
///         <item>
///             <b>The opening scroll</b>: <c>SCROLL01.IMG</c>, <c>SCROLL02.IMG</c> and the story
///             pages <c>INTRO01-09.IMG</c> share the scroll border with the loose, patched
///             <c>SCROLL03.IMG</c> (98.5-99.1% of the pixels in a 12-pixel border band hold the
///             same index), and that file embeds the scroll palette. <c>SCROLL.FLC</c> carries
///             the same palette (within 3/255) and <c>HISTORY.IMG</c> embeds it byte for byte,
///             so <c>HISTORY.IMG</c> is the fallback for a source whose <c>SCROLL03.IMG</c> is
///             the unpatched archive copy, which has no palette.
///         </item>
///         <item>
///             <c>INTRO1-7.IMG</c> are seven byte-identical placeholder pages ("This file jhf...")
///             that A.EXE never names. They share 81% of the border band with
///             <c>PARCH.IMG</c> and 60% of all pixels, so they take its embedded palette.
///         </item>
///     </list>
///     <para>
///         ⚠ A route names a FILE, not a format: a <c>.COL</c> is read as a palette file, an
///         <c>.IMG</c> as the source of its embedded palette. A candidate <c>.IMG</c> without one
///         (the archive copy of <c>SCROLL03.IMG</c>) is skipped, never an error.
///     </para>
/// </summary>
internal static class ArenaPaletteRouting
{
    /// <summary>The palette of the game world, the HUD and every image not routed elsewhere.</summary>
    public const string DefaultPaletteFileName = "PAL.COL";

    /// <summary>The character sheet and character creation palette.</summary>
    public const string CharacterSheetPaletteFileName = "CHARSHT.COL";

    /// <summary>The spellmaker screen, whose embedded palette the FORM dialogs index.</summary>
    public const string SpellmakerPaletteImage = "SPELLMKR.IMG";

    /// <summary>The patched opening-scroll page that embeds the scroll palette.</summary>
    public const string ScrollPaletteImage = "SCROLL03.IMG";

    /// <summary>A screen embedding the byte-identical scroll palette, present in every GLOBAL.BSA.</summary>
    public const string ScrollPaletteFallbackImage = "HISTORY.IMG";

    /// <summary>The parchment screen whose embedded palette lights the INTRO1-7 placeholders.</summary>
    public const string ParchmentPaletteImage = "PARCH.IMG";

    /// <summary>
    ///     Province order used by STAFDUNG.CIF frames 0..7. IMPERIAL is a ninth map, not a ninth
    ///     staff frame. The four small map icons use equal colours in all nine palettes.
    ///     Evidence: ACD 26F7:0176..0330 and the independent 2026-10-16 palette census.
    /// </summary>
    public static IReadOnlyList<string> ProvincePaletteImages { get; } = Array.AsReadOnly(new[]
    {
        "HIGHROCK.IMG", "HAMERFEL.IMG", "SKYRIM.IMG", "MOROWIND.IMG", "SUMERSET.IMG",
        "VALNWOOD.IMG", "ELSWEYR.IMG", "BLAKMRSH.IMG", "IMPERIAL.IMG"
    });

    /// <summary>
    ///     Bounded screen-palette choices for a selected preview. DAYTIME/DREARY are deliberately
    ///     absent: their windows update particular DAC entries, not the whole screen palette.
    ///     Choosing a source does not assert that the game drew this sprite on that screen.
    /// </summary>
    public static IReadOnlyList<string> ScreenPaletteSources { get; } = Array.AsReadOnly(new[]
    {
        DefaultPaletteFileName, CharacterSheetPaletteFileName,
        "HIGHROCK.IMG", "HAMERFEL.IMG", "SKYRIM.IMG", "MOROWIND.IMG", "SUMERSET.IMG",
        "VALNWOOD.IMG", "ELSWEYR.IMG", "BLAKMRSH.IMG", "IMPERIAL.IMG",
        "TAMRIEL.MNU", "AUTOMAP.IMG", "LOGBOOK.IMG", SpellmakerPaletteImage,
        "BUYSPELL.IMG", "CHARSPEL.IMG", "HOUSE.IMG", "MENU.IMG", "STARTGAM.MNU",
        ScrollPaletteImage, ScrollPaletteFallbackImage, ParchmentPaletteImage
    });

    /// <summary>One preferred palette per staff-map frame; unknown extra frames use the ordinary fallback.</summary>
    public static string? GetFramePaletteSource(string fileName, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        return Path.GetFileName(fileName.Replace('\\', '/')).Equals("STAFDUNG.CIF", StringComparison.OrdinalIgnoreCase)
               && frameIndex < 8 ? ProvincePaletteImages[frameIndex] : null;
    }

    /// <summary>
    ///     Paper-doll and sheet art drawn while <c>CHARSHT.COL</c> is loaded: the clothing
    ///     overlays, the Argonian helmet and head overlays, the equipment CIFs and the sheet's own
    ///     panels and buttons, each rendered through both palettes and judged by eye. All but one
    ///     belong to the A.EXE string block that opens with <c>charsht.col</c> and runs to
    ///     <c>noexit.img</c> and <c>sheet.xmi</c> (named directly, or as the family a templated
    ///     name such as <c>mliz?.img</c> or <c>msshirt.img</c> stands for). <c>BKFACESF.IMG</c>
    ///     is named nowhere in A.EXE and is routed on its rendering alone: a skin-toned figure
    ///     through <c>CHARSHT.COL</c> (27% skin-tone pixels) and noise through <c>PAL.COL</c> (1%).
    /// </summary>
    private static readonly HashSet<string> CharacterSheetImages = new(StringComparer.OrdinalIgnoreCase)
    {
        "0ARGHELM.IMG", "1ARGHELM.IMG",
        "MLIZ0.IMG", "MLIZ1.IMG", "MLIZ2.IMG", "FLIZ0.IMG", "FLIZ1.IMG", "FLIZ2.IMG",
        "MSSHIRT.IMG", "MRSHIRT.IMG", "FSSHIRT.IMG", "FRSHIRT.IMG", "MPANTS.IMG", "FPANTS.IMG",
        "0EQUIP.CIF", "1EQUIP.CIF",
        "CHARSTAT.IMG", "EQUIP.IMG", "EQUIPB.IMG", "NEWEQUIP.IMG", "PAGE2.IMG", "SPELLBK.IMG",
        "BONUS.IMG", "UPDOWN.IMG", "NOEXIT.IMG", "BKFACESF.IMG"
    };

    /// <summary>The seven byte-identical INTRO1-7 placeholder pages.</summary>
    private static readonly HashSet<string> PlaceholderIntroPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "INTRO1.IMG", "INTRO2.IMG", "INTRO3.IMG", "INTRO4.IMG", "INTRO5.IMG", "INTRO6.IMG", "INTRO7.IMG"
    };

    /// <summary>The opening-scroll text pages and story pages drawn on the scroll palette.</summary>
    private static readonly HashSet<string> ScrollPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "SCROLL01.IMG", "SCROLL02.IMG",
        "INTRO01.IMG", "INTRO02.IMG", "INTRO03.IMG", "INTRO04.IMG", "INTRO05.IMG",
        "INTRO06.IMG", "INTRO07.IMG", "INTRO08.IMG", "INTRO09.IMG"
    };

    /// <summary>
    ///     The palette sources to try, in order, for an Arena image that has no embedded palette;
    ///     empty when the image is lit by <see cref="DefaultPaletteFileName" /> (the caller appends
    ///     that default itself). Any path prefix on <paramref name="fileName" /> is ignored, and the
    ///     comparison is case-insensitive.
    /// </summary>
    public static IReadOnlyList<string> GetPaletteCandidates(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var name = Path.GetFileName(fileName.Replace('\\', '/'));

        if (IsProvinceMap(name))
        {
            return ProvincePaletteImages;
        }

        if (name.Equals("MAPBLINK.CIF", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("MAPOUT.CIF", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("OUTPROV.CIF", StringComparison.OrdinalIgnoreCase))
        {
            return ["TAMRIEL.MNU"];
        }

        if (name.Equals("POINTER.IMG", StringComparison.OrdinalIgnoreCase))
        {
            return ["AUTOMAP.IMG"];
        }

        if (CharacterSheetImages.Contains(name) || IsCharacterSheetFaceSet(name))
        {
            return [CharacterSheetPaletteFileName];
        }

        if (IsSpellmakerForm(name))
        {
            return [SpellmakerPaletteImage];
        }

        if (ScrollPages.Contains(name))
        {
            return [ScrollPaletteImage, ScrollPaletteFallbackImage];
        }

        if (PlaceholderIntroPages.Contains(name))
        {
            return [ParchmentPaletteImage];
        }

        return [];
    }

    /// <summary>
    ///     The palettes the game draws an image with when it draws it more than one way: a province map (CITY, TOWN,
    ///     VILLAGE or DUNGEON.IMG) once per province. Empty for every other image, which the game draws with one
    ///     palette (its route, or <see cref="DefaultPaletteFileName" />; a staff map's frames each take theirs). All
    ///     applicable palettes writes these and nothing else (the owner's choice of December 7, "Only the palettes the
    ///     game uses for that kind of picture").
    /// </summary>
    public static IReadOnlyList<string> GetGamePaletteSet(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return IsProvinceMap(Path.GetFileName(fileName.Replace('\\', '/'))) ? ProvincePaletteImages : [];
    }

    /// <summary>The four province maps, drawn with the palette of the province shown.</summary>
    private static bool IsProvinceMap(string name) =>
        name.Equals("CITY.IMG", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("TOWN.IMG", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("VILLAGE.IMG", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("DUNGEON.IMG", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     <c>FACES1n.CIF</c> or <c>FACESF1n.CIF</c> with n in 0..7: the character-sheet head sets.
    ///     The <c>FACES0n</c>/<c>FACESF0n</c> in-game portrait sets deliberately do not match.
    /// </summary>
    private static bool IsCharacterSheetFaceSet(string name)
    {
        if (!name.EndsWith(".CIF", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var stem = name[..^4];
        string digits;
        if (stem.StartsWith("FACESF", StringComparison.OrdinalIgnoreCase))
        {
            digits = stem[6..];
        }
        else if (stem.StartsWith("FACES", StringComparison.OrdinalIgnoreCase))
        {
            digits = stem[5..];
        }
        else
        {
            return false;
        }

        return digits.Length == 2 && digits[0] == '1' && digits[1] is >= '0' and <= '7';
    }

    /// <summary><c>FORM&lt;digits&gt;.IMG</c> or <c>FORM&lt;digits&gt;A.IMG</c>: A.EXE's <c>form%d.img</c> / <c>form%da.img</c>.</summary>
    private static bool IsSpellmakerForm(string name)
    {
        if (!name.StartsWith("FORM", StringComparison.OrdinalIgnoreCase) ||
            !name.EndsWith(".IMG", StringComparison.OrdinalIgnoreCase) ||
            name.Length <= 8)
        {
            return false;
        }

        var middle = name[4..^4];
        if (middle.EndsWith('A') || middle.EndsWith('a'))
        {
            middle = middle[..^1];
        }

        return middle.Length > 0 && middle.All(char.IsAsciiDigit);
    }
}

using System.Globalization;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>The device a Daggerfall song is written for, as FALL.EXE's song tables name it.</summary>
internal enum DaggerfallSongDeviceClass
{
    /// <summary>Named in none of FALL.EXE's song tables (21.HMI, TEST.HMI, any other file): rendered on General MIDI.</summary>
    Unclassified,

    /// <summary>A General MIDI song: FALL.EXE plays it through a General MIDI driver (A000, A001, A008).</summary>
    GeneralMidi,

    /// <summary>An FM song: FALL.EXE plays it through an FM driver (A002 OPL2, A009 OPL3), as Steam's setup does.</summary>
    Fm
}

/// <summary>How a song's device class is established.</summary>
internal enum DaggerfallSongEvidence
{
    /// <summary>No table names it.</summary>
    None,

    /// <summary>From table A, whose halves FALL.EXE's music groups read by device (read).</summary>
    Read,

    /// <summary>Only from table B or a code pair, whose selecting code was not read (inferred).</summary>
    Inferred
}

/// <summary>Where a song sits in FALL.EXE: a table slot or one side of a code pair, with its address in both builds.</summary>
/// <param name="Place">"table A slot 32", "table B slot 3", "code pair (General MIDI side)".</param>
/// <param name="Address107">The address in FALL.EXE 1.07 (the Steam build).</param>
/// <param name="AddressCd10">The address in the 1.0 CD build.</param>
internal readonly record struct DaggerfallSongSite(string Place, uint Address107, uint AddressCd10)
{
    /// <summary>The site as a receipt states it: "table A slot 32 (FALL.EXE 1.07 0x18772C, 1.0 CD 0x1775F0)".</summary>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{Place} (FALL.EXE 1.07 0x{Address107:X}, 1.0 CD 0x{AddressCd10:X})");
    }
}

/// <summary>A song's device class, how it is established, where FALL.EXE names it and its counterparts.</summary>
/// <param name="Song">The song's file name, upper case.</param>
/// <param name="Class">The device class.</param>
/// <param name="Evidence">How the class is established.</param>
/// <param name="Sites">Every place FALL.EXE names the song.</param>
/// <param name="Counterparts">The songs of the other class FALL.EXE plays in its place on the other device.</param>
internal sealed record DaggerfallSongDevice(
    string Song,
    DaggerfallSongDeviceClass Class,
    DaggerfallSongEvidence Evidence,
    IReadOnlyList<DaggerfallSongSite> Sites,
    IReadOnlyList<string> Counterparts);

/// <summary>
///     Which device each Daggerfall song is written for (TestOutput/quiet-music-investigation-20261020/DESIGN.md
///     section 3, S2; FINDINGS section 4.1), carried as interoperability facts about a shipped binary, with their
///     addresses, as <c>DaggerfallRmbBlockName</c> carries its prefix table. FALL.EXE names its songs in three places,
///     identically in the 1.07 (Steam) and the 1.0 CD builds (TestOutput/music-s2-gm-renderer-20261021,
///     receipts/out/song_tables_*.txt; the Bucket-B test reads both builds):
///     <list type="bullet">
///         <item>
///             <b>Table A</b> (1.07 0x1876AC, 1.0 CD 0x177570), 122 pointers: slots 0 to 60 are the General MIDI
///             half and 61 to 121 the FM half, slot i's FM song standing for slot i's; FALL.EXE's music groups point at
///             the FM half only for driver types A002 and A009 (read: TestOutput/daggerfall-music-dosbox-capture-20261016,
///             plan.txt:152-156; measured in capture E, where FMOVER_S played for OVERSNOW). 100 songs.
///         </item>
///         <item>
///             <b>Table B</b> (1.07 0x1878AC, 1.0 CD 0x177770), 20 pointers: D1 to D10, then D1FM to D10FM.
///         </item>
///         <item>
///             <b>Code pairs</b>: eight places in the code (1.07 0x7803F to 0x78217) that load a General MIDI name and,
///             9 bytes later, an FM name.
///         </item>
///     </list>
///     Table B and the code pairs are read as the same General MIDI and FM halves; the code that selects between them
///     was not read, so the 30 songs they alone name are inferred (<see cref="DaggerfallSongEvidence.Inferred" />).
///     71 songs are General MIDI (55 read, 16 inferred), 59 FM (45 read, 14 inferred), and 21.HMI and TEST.HMI are
///     named nowhere; no song is in both halves. 10.HMI has two FM counterparts (11FM, 21FM) and FM_SQR_2 stands for
///     six General MIDI songs.
/// </summary>
internal static class DaggerfallSongDevices
{
    /// <summary>Table A's address in FALL.EXE 1.07.</summary>
    public const uint TableA107 = 0x1876AC;

    /// <summary>Table A's address in the 1.0 CD build.</summary>
    public const uint TableACd10 = 0x177570;

    /// <summary>Table B's address in FALL.EXE 1.07.</summary>
    public const uint TableB107 = 0x1878AC;

    /// <summary>Table B's address in the 1.0 CD build.</summary>
    public const uint TableBCd10 = 0x177770;

    /// <summary>Table A's first FM slot.</summary>
    public const int TableAFmStart = 61;

    /// <summary>Table B's first FM slot.</summary>
    public const int TableBFmStart = 10;

    private const string GeneralMidiSide = "General MIDI side";
    private const string FmSide = "FM side";

    /// <summary>Table A's 122 songs, by slot (FALL.EXE 1.07 0x1876AC; the 1.0 CD's 0x177570 holds the same).</summary>
    public static IReadOnlyList<string> TableA { get; } =
    [
        "DUNGEON.HMI", "DUNGEON5.HMI", "DUNGEON6.HMI", "DUNGEON7.HMI", "DUNGEON8.HMI", "DUNGEON9.HMI", "GDNGN10.HMI",
        "GDNGN11.HMI", "GDUNGN4.HMI", "GDUNGN9.HMI", "04.HMI", "05.HMI", "07.HMI", "15.HMI", "28.HMI",
        "GDAY___D.HMI", "SWIMMING.HMI", "GSUNNY2.HMI", "SUNNYDAY.HMI", "02.HMI", "03.HMI", "22.HMI", "29.HMI",
        "12.HMI", "13.HMI", "GPALAC.HMI", "OVERCAST.HMI", "OVERLONG.HMI", "RAINING.HMI", "08.HMI", "20.HMI",
        "GSNOW__B.HMI", "OVERSNOW.HMI", "SNOWING.HMI", "GSNEAK2.HMI", "SNEAKING.HMI", "SNEAKNG2.HMI", "16.HMI",
        "09.HMI", "25.HMI", "30.HMI", "GGOOD.HMI", "GBAD.HMI", "GGOOD.HMI", "GNEUT.HMI", "GBAD.HMI", "GGOOD.HMI",
        "GBAD.HMI", "GNEUT.HMI", "SQUARE_2.HMI", "TAVERN.HMI", "FOLK1.HMI", "FOLK2.HMI", "FOLK3.HMI", "10.HMI",
        "11.HMI", "GCURSE.HMI", "GEERIE.HMI", "GRUINS.HMI", "18.HMI", "10.HMI", "FM_DNGN1.HMI", "FM_DNGN1.HMI",
        "FM_DNGN2.HMI", "FM_DNGN3.HMI", "FM_DNGN4.HMI", "FM_DNGN5.HMI", "FDNGN10.HMI", "FDNGN11.HMI", "FDUNGN4.HMI",
        "FDUNGN9.HMI", "04FM.HMI", "05FM.HMI", "07FM.HMI", "15FM.HMI", "15FM.HMI", "FDAY___D.HMI", "FM_SWIM2.HMI",
        "FM_SUNNY.HMI", "FM_SUNNY.HMI", "02FM.HMI", "03FM.HMI", "22FM.HMI", "29FM.HMI", "12FM.HMI", "13FM.HMI",
        "FPALAC.HMI", "FMOVER_C.HMI", "FMOVER_C.HMI", "FM_RAIN.HMI", "08FM.HMI", "20FM.HMI", "FSNOW__B.HMI",
        "FMOVER_S.HMI", "FMOVER_S.HMI", "FSNEAK2.HMI", "FMSNEAK2.HMI", "FSNEAK2.HMI", "16FM.HMI", "09FM.HMI",
        "25FM.HMI", "30FM.HMI", "FGOOD.HMI", "FBAD.HMI", "FGOOD.HMI", "FNEUT.HMI", "FBAD.HMI", "FGOOD.HMI",
        "FBAD.HMI", "FNEUT.HMI", "FM_SQR_2.HMI", "FM_SQR_2.HMI", "FM_SQR_2.HMI", "FM_SQR_2.HMI", "FM_SQR_2.HMI",
        "11FM.HMI", "11FM.HMI", "FCURSE.HMI", "FEERIE.HMI", "FRUINS.HMI", "18FM.HMI", "21FM.HMI"
    ];

    /// <summary>Table B's 20 songs, by slot (FALL.EXE 1.07 0x1878AC; the 1.0 CD's 0x177770 holds the same).</summary>
    public static IReadOnlyList<string> TableB { get; } =
    [
        "D1.HMI", "D2.HMI", "D3.HMI", "D4.HMI", "D5.HMI", "D6.HMI", "D7.HMI", "D8.HMI", "D9.HMI", "D10.HMI",
        "D1FM.HMI", "D2FM.HMI", "D3FM.HMI", "D4FM.HMI", "D5FM.HMI", "D6FM.HMI", "D7FM.HMI", "D8FM.HMI", "D9FM.HMI",
        "D10FM.HMI"
    ];

    /// <summary>
    ///     The eight code pairs, in address order: where the General MIDI name and the FM name 9 bytes later are loaded,
    ///     in 1.07 and in the 1.0 CD build.
    /// </summary>
    public static IReadOnlyList<DaggerfallSongCodePair> CodePairs { get; } =
    [
        new(0x7803F, 0x761A7, "GSHOP.HMI", "FM_SQR_2.HMI"),
        new(0x78081, 0x761E9, "GMAGE_3.HMI", "FM_NITE3.HMI"),
        new(0x780A4, 0x7620C, "MAGIC_2.HMI", "FM_NITE3.HMI"),
        new(0x780C7, 0x7622F, "23.HMI", "23FM.HMI"),
        new(0x780F6, 0x7625E, "17.HMI", "17FM.HMI"),
        new(0x7816F, 0x762D7, "17.HMI", "17FM.HMI"),
        new(0x781EB, 0x76353, "06.HMI", "06FM.HMI"),
        new(0x7820E, 0x76376, "23.HMI", "23FM.HMI")
    ];

    /// <summary>Every song FALL.EXE names, with its class: 130 songs.</summary>
    public static IReadOnlyDictionary<string, DaggerfallSongDevice> Songs { get; } = Build();

    /// <summary>
    ///     The device class of a song by its file name (any case; a path's folders are ignored): a song FALL.EXE names, or
    ///     an <see cref="DaggerfallSongDeviceClass.Unclassified" /> entry with no site for any other name.
    /// </summary>
    /// <param name="fileName">The song's file name, such as OVERSNOW.HMI.</param>
    /// <returns>The song's device.</returns>
    public static DaggerfallSongDevice Classify(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var name = Path.GetFileName(fileName.Replace('\\', '/')).ToUpperInvariant();
        return Songs.TryGetValue(name, out var song)
            ? song
            : new DaggerfallSongDevice(name, DaggerfallSongDeviceClass.Unclassified, DaggerfallSongEvidence.None, [],
                []);
    }

    private static Dictionary<string, DaggerfallSongDevice> Build()
    {
        var sites = new Dictionary<string, List<(DaggerfallSongSite Site, bool Fm, bool Read)>>(StringComparer.Ordinal);
        var counterparts = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        void Add(string song, DaggerfallSongSite site, bool fm, bool read)
        {
            if (!sites.TryGetValue(song, out var list))
            {
                list = [];
                sites.Add(song, list);
            }

            list.Add((site, fm, read));
        }

        void Pair(string generalMidi, string fm)
        {
            Counterpart(generalMidi, fm);
            Counterpart(fm, generalMidi);
        }

        void Counterpart(string song, string other)
        {
            if (!counterparts.TryGetValue(song, out var set))
            {
                set = new SortedSet<string>(StringComparer.Ordinal);
                counterparts.Add(song, set);
            }

            set.Add(other);
        }

        for (var slot = 0; slot < TableA.Count; slot++)
        {
            Add(TableA[slot], new DaggerfallSongSite(Slot("A", slot), (uint)(TableA107 + (4 * slot)),
                (uint)(TableACd10 + (4 * slot))), slot >= TableAFmStart, true);
        }

        for (var slot = 0; slot < TableAFmStart; slot++)
        {
            Pair(TableA[slot], TableA[slot + TableAFmStart]);
        }

        for (var slot = 0; slot < TableB.Count; slot++)
        {
            Add(TableB[slot], new DaggerfallSongSite(Slot("B", slot), (uint)(TableB107 + (4 * slot)),
                (uint)(TableBCd10 + (4 * slot))), slot >= TableBFmStart, false);
        }

        for (var slot = 0; slot < TableBFmStart; slot++)
        {
            Pair(TableB[slot], TableB[slot + TableBFmStart]);
        }

        foreach (var pair in CodePairs)
        {
            Add(pair.GeneralMidi, new DaggerfallSongSite("code pair (" + GeneralMidiSide + ")", pair.Address107,
                pair.AddressCd10), false, false);
            Add(pair.Fm, new DaggerfallSongSite("code pair (" + FmSide + ")", pair.Address107 + 9,
                pair.AddressCd10 + 9), true, false);
            Pair(pair.GeneralMidi, pair.Fm);
        }

        var songs = new Dictionary<string, DaggerfallSongDevice>(StringComparer.Ordinal);
        foreach (var (song, list) in sites)
        {
            var fm = list.Exists(static s => s.Fm);
            if (fm && list.Exists(static s => !s.Fm))
            {
                throw new InvalidOperationException(song + " sits in both halves of FALL.EXE's song tables.");
            }

            var evidence = list.Exists(static s => s.Read) ? DaggerfallSongEvidence.Read : DaggerfallSongEvidence.Inferred;
            songs.Add(song, new DaggerfallSongDevice(song,
                fm ? DaggerfallSongDeviceClass.Fm : DaggerfallSongDeviceClass.GeneralMidi, evidence,
                [.. list.Select(static s => s.Site)], [.. counterparts[song]]));
        }

        return songs;
    }

    private static string Slot(string table, int slot)
    {
        return string.Create(CultureInfo.InvariantCulture, $"table {table} slot {slot}");
    }
}

/// <summary>A place in FALL.EXE's code that loads a General MIDI song's name and, 9 bytes later, its FM counterpart's.</summary>
/// <param name="Address107">The General MIDI name's address in FALL.EXE 1.07.</param>
/// <param name="AddressCd10">Its address in the 1.0 CD build.</param>
/// <param name="GeneralMidi">The General MIDI song.</param>
/// <param name="Fm">The FM song.</param>
internal readonly record struct DaggerfallSongCodePair(uint Address107, uint AddressCd10, string GeneralMidi, string Fm);

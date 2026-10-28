using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Every input ACD.EXE's exterior background reads for one <see cref="ArenaSkyState" />, decoded
///     (docs/formats/arena-acd-exe-exterior-sky-20261026.md section 2), so <see cref="ArenaSkyRenderer" /> does no I/O:
///     PAL.COL and the strip as stored, the dither table, water frame 0, NORMAL.LGT when a light row applies, in clear
///     weather SUN.IMG, STAR1 to STAR8.IMG and MOON01.DFA's frame of the date, and the loader's volcano, horizon images and
///     clouds with their images (<see cref="ArenaSkyLoader" />; none in fog by day, whose hook returns before them).
/// </summary>
/// <remarks>
///     <para>
///         Files come through the caller's reader, which answers as the game opens them (loose first, then GLOBAL.BSA;
///         <see cref="ArenaWorldSky" /> passes <see cref="ArenaLevelLibrary.ReadFile" />). A COL goes through
///         <see cref="Palette.LoadArenaCol" />, whose header check (776 bytes, 0xB123) is BMT's: 0000:7530 skips the 8-byte
///         header unread (review R-26; every retail file passes). IMGs go through <see cref="ArenaImgDecoder.Decode" />
///         (DITHER.IMG and DITHER2.IMG as its headerless 8 x 100 entries) and must be headered otherwise (a 4,096-byte file
///         would read as a raw wall; none ships); DFAs through <see cref="ArenaDfaDecoder.Decode" />, equal to the game's
///         0000:5656 on every frame of the retail and synthetic MOON01, MOON02 and VOLCANO2 (design D5, review check R2).
///         VOLCANO3.IMG's flags are the u16 at +8 of its header, which 292B:0278..028E hands 0000:5828 as stored (design
///         D7, review R-6).
///     </para>
///     <para>
///         <see cref="Read" /> refuses with <see cref="FileNotFoundException" /> a file the install does not hold and with
///         <see cref="InvalidDataException" /> one that does not decode as the game reads it.
///     </para>
/// </remarks>
internal sealed class ArenaSkyAssets
{
    /// <summary>The state the files were read for.</summary>
    public required ArenaSkyState State { get; init; }

    /// <summary>PAL.COL as stored (the DAC after the weather roll, but entries 1 to 8 and 0x71).</summary>
    public required Palette PalCol { get; init; }

    /// <summary>The strip's name: DAYTIME.COL in clear weather, DREARY.COL otherwise.</summary>
    public required string StripName { get; init; }

    /// <summary>The strip as stored.</summary>
    public required Palette Strip { get; init; }

    /// <summary>The dither table's name: DITHER.IMG before noon, DITHER2.IMG from noon.</summary>
    public required string DitherName { get; init; }

    /// <summary>The dither table, 8 x 100 palette indices, row major.</summary>
    public required byte[] Dither { get; init; }

    /// <summary>WATERANI.RCI's frame 0 as stored: 320 x 100 palette indices.</summary>
    public required byte[] WaterFrame { get; init; }

    /// <summary>NORMAL.LGT, read only when the state has a light row.</summary>
    public ArenaLightTable? NormalLight { get; init; }

    /// <summary>SUN.IMG, in clear weather.</summary>
    public IndexedBitmap? Sun { get; init; }

    /// <summary>STAR1.IMG to STAR8.IMG, in clear weather; empty otherwise.</summary>
    public ReadOnlyCollection<IndexedBitmap> Stars { get; init; } = ReadOnlyCollection<IndexedBitmap>.Empty;

    /// <summary>MOON01.DFA's frame CCA8 &amp; 31, in clear weather.</summary>
    public IndexedBitmap? Moon1 { get; init; }

    /// <summary>The volcano with its image (VOLCANO2.DFA's frame 0 or VOLCANO3.IMG), or null.</summary>
    public ArenaSkyPlacedImage? Volcano { get; init; }

    /// <summary>VOLCANO3.IMG's header flags (0x800 draws index 0 transparent); 0 for VOLCANO2.DFA or no volcano.</summary>
    public ushort VolcanoFlags { get; init; }

    /// <summary>The horizon images in list order.</summary>
    public ReadOnlyCollection<ArenaSkyPlacedImage> Horizon { get; init; } = ReadOnlyCollection<ArenaSkyPlacedImage>.Empty;

    /// <summary>The clouds in list order.</summary>
    public ReadOnlyCollection<ArenaSkyPlacedImage> Clouds { get; init; } = ReadOnlyCollection<ArenaSkyPlacedImage>.Empty;

    /// <summary>Reads and decodes every file the state needs (see the type remarks).</summary>
    /// <param name="state">The state.</param>
    /// <param name="tables">The executable's sky tables.</param>
    /// <param name="readFile">A file's bytes by name as the game opens it, or null when the install holds none.</param>
    /// <returns>The assets.</returns>
    /// <exception cref="FileNotFoundException">A file is missing.</exception>
    /// <exception cref="InvalidDataException">A file does not decode as the game reads it.</exception>
    public static ArenaSkyAssets Read(ArenaSkyState state, ArenaSkyTables tables, Func<string, byte[]?> readFile)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(readFile);
        var palCol = Col(readFile, ArenaLevelLibrary.PaletteName);
        var stripName = ArenaSkyRules.StripName(state.Weather);
        var strip = Col(readFile, stripName);
        var ditherName = ArenaSkyRules.DitherName(state.Ccfe);
        var dither = ArenaImgDecoder.Decode(Require(readFile, ditherName), ditherName).Image.Indices;
        if (dither.Length != ArenaSkyRules.DitherWidth * ArenaSkyRules.DitherRows)
        {
            throw new InvalidDataException(ditherName + " is not the 8 x 100 table 0000:DF2F reads.");
        }

        var water = Require(readFile, ArenaSkyRules.WaterFileName);
        if (water.Length < ArenaSkyRules.WaterFrameLength)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{ArenaSkyRules.WaterFileName} is {water.Length:N0} bytes; 0000:DEA8 copies 320 x 100 frames from it."));
        }

        var light = ArenaSkyRules.LightRow(state.Ccfe, tables) is null
            ? null
            : ArenaLightTable.Parse(Require(readFile, ArenaSkyRules.NormalLightFileName));
        IndexedBitmap? sun = null;
        IndexedBitmap? moon = null;
        var stars = ReadOnlyCollection<IndexedBitmap>.Empty;
        if (state.IsClear)
        {
            sun = Headered(readFile, ArenaSkyRules.SunFileName);
            stars = Array.AsReadOnly(Enumerable.Range(1, ArenaSkyStars.Images)
                .Select(number => Headered(readFile, string.Create(CultureInfo.InvariantCulture, $"STAR{number}.IMG")))
                .ToArray());
            var frames = ArenaDfaDecoder.Decode(Require(readFile, ArenaSkyRules.Moon1FileName));
            if (frames.Count <= state.Date)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{ArenaSkyRules.Moon1FileName} holds {frames.Count} frames; 0000:E470 draws frame CCA8 & 31 " +
                    $"({state.Date})."));
            }

            moon = frames[state.Date];
        }

        ArenaSkyPlacedImage? volcano = null;
        ushort flags = 0;
        var horizon = ReadOnlyCollection<ArenaSkyPlacedImage>.Empty;
        var clouds = ReadOnlyCollection<ArenaSkyPlacedImage>.Empty;
        if (!state.IsFogBand)
        {
            var placed = ArenaSkyLoader.Load(new ArenaSkyTrig(tables), state.Seed, state.Climate, state.Province,
                state.LocalX, state.LocalY, state.Weather, state.Date, name => readFile(name)?.Length);
            if (placed.Volcano is { } placedVolcano)
            {
                var bytes = Require(readFile, placedVolcano.FileName);
                if (string.Equals(placedVolcano.FileName, ArenaSkyRules.Volcano2FileName, StringComparison.Ordinal))
                {
                    volcano = new ArenaSkyPlacedImage(placedVolcano, ArenaDfaDecoder.Decode(bytes)[0]);
                }
                else
                {
                    volcano = new ArenaSkyPlacedImage(placedVolcano, Headered(placedVolcano.FileName, bytes));
                    flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8));
                }
            }

            horizon = Images(readFile, placed.Horizon);
            clouds = Images(readFile, placed.Clouds);
        }

        return new ArenaSkyAssets
        {
            State = state,
            PalCol = palCol,
            StripName = stripName,
            Strip = strip,
            DitherName = ditherName,
            Dither = dither,
            WaterFrame = water.AsSpan(0, ArenaSkyRules.WaterFrameLength).ToArray(),
            NormalLight = light,
            Sun = sun,
            Stars = stars,
            Moon1 = moon,
            Volcano = volcano,
            VolcanoFlags = flags,
            Horizon = horizon,
            Clouds = clouds
        };
    }

    /// <summary>Decodes every accepted image occurrence in loader order, retaining its original placement.</summary>
    /// <param name="readFile">The install's original-file reader.</param>
    /// <param name="placed">The accepted horizon or cloud list.</param>
    /// <returns>A read-only list of placements and decoded indexed images.</returns>
    private static ReadOnlyCollection<ArenaSkyPlacedImage> Images(Func<string, byte[]?> readFile,
        IReadOnlyList<ArenaSkyObject> placed)
    {
        return Array.AsReadOnly(placed.Select(item => new ArenaSkyPlacedImage(item, Headered(readFile, item.FileName)))
            .ToArray());
    }

    /// <summary>Reads an original file or refuses it as missing; no placeholder pixels are substituted.</summary>
    /// <param name="readFile">The install's original-file reader.</param>
    /// <param name="name">The required source filename.</param>
    /// <returns>The bytes supplied by the reader.</returns>
    /// <exception cref="FileNotFoundException">The reader reports that the file is absent.</exception>
    private static byte[] Require(Func<string, byte[]?> readFile, string name)
    {
        return readFile(name) ?? throw new FileNotFoundException("The install holds no " + name + ".", name);
    }

    /// <summary>Decodes a required Arena COL palette, keeping its filename in a malformed-palette refusal.</summary>
    /// <param name="readFile">The install's original-file reader.</param>
    /// <param name="name">The palette's source filename.</param>
    /// <returns>The decoded palette with its stored component values.</returns>
    /// <exception cref="InvalidDataException">The file is not a valid Arena COL palette.</exception>
    private static Palette Col(Func<string, byte[]?> readFile, string name)
    {
        try
        {
            return Palette.LoadArenaCol(Require(readFile, name));
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException(name + " does not read as a COL palette: " + error.Message, error);
        }
    }

    /// <summary>Reads a required sprite file and delegates its original header and pixel validation.</summary>
    /// <param name="readFile">The install's original-file reader.</param>
    /// <param name="name">The sprite's source filename.</param>
    /// <returns>The decoded headered image.</returns>
    private static IndexedBitmap Headered(Func<string, byte[]?> readFile, string name)
    {
        return Headered(name, Require(readFile, name));
    }

    /// <summary>A sky image that carries the 12-byte header the game's blits read.</summary>
    private static IndexedBitmap Headered(string name, byte[] bytes)
    {
        if (ArenaImgDecoder.ReadLayout(bytes, name).Form != ArenaImgForm.Headered)
        {
            throw new InvalidDataException(name + " is not a headered IMG; ACD.EXE's sky blits read its 12-byte header.");
        }

        return ArenaImgDecoder.Decode(bytes, name).Image;
    }
}

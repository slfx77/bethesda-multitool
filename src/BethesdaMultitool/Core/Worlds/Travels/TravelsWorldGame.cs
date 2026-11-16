using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the Stormhold and Dawnstar world adapter knows of each of the two games. They are one MIDlet engine with
///     one table layout and the very same <c>geomin.dat</c> (222 bytes, byte-identical), and differ here only in where
///     the tables live, whether the data names the maps, the dungeon record's signature and domain, and the rules the
///     engine generates a dungeon by (<see cref="Generator" />: the seed, the special cell's value, the carve guard).
/// </summary>
internal sealed class TravelsWorldGame
{
    private TravelsWorldGame(BethesdaGame game, string title, string? lumpName, TravelsMapNameSource mapNameSource,
        byte firstDomain, string dungeonRecordType, TravelsGeneratorProfile generator)
    {
        Game = game;
        Title = title;
        LumpName = lumpName;
        MapNameSource = mapNameSource;
        FirstDomain = firstDomain;
        DungeonRecordType = dungeonRecordType;
        Generator = generator;
    }

    /// <summary>
    ///     Stormhold (2003): every table loose in the JAR, the maps named by <c>dungnamesin.dat</c>, <c>SGEO</c>
    ///     records, a dungeon generated from java.util.Random seeded with its id times 5,000 (<c>i.class</c>, read with
    ///     <c>javap</c>).
    /// </summary>
    public static TravelsWorldGame Stormhold { get; } = new(BethesdaGame.Stormhold, "Stormhold", null,
        StormholdRecordSource.MapNameSource, StormholdRecordSource.FirstDomain, StormholdRecordSource.DungeonRecordType,
        TravelsGeneratorProfile.Stormhold);

    /// <summary>
    ///     Dawnstar (2004): the tables in <c>datfiles.lmp</c>, no map names in any data file (the game's 37 names are
    ///     the string list a class initializer stores, <c>i.class</c>, read from the class file as data), <c>DGEO</c>
    ///     records, a dungeon generated from java.util.Random seeded with its id times 8,000 (<c>c.class</c>).
    /// </summary>
    public static TravelsWorldGame Dawnstar { get; } = new(BethesdaGame.Dawnstar, "Dawnstar",
        DawnstarRecordSource.TableLumpName, DawnstarRecordSource.MapNameSource, DawnstarRecordSource.FirstDomain,
        DawnstarRecordSource.DungeonRecordType, TravelsGeneratorProfile.Dawnstar);

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The game's short title, for messages.</summary>
    public string Title { get; }

    /// <summary>The lump holding the tables (<c>datfiles.lmp</c>), or null when they are loose.</summary>
    public string? LumpName { get; }

    /// <summary>Where the game's map names are when it ships no <c>dungnamesin.dat</c>.</summary>
    public TravelsMapNameSource MapNameSource { get; }

    /// <summary>The game's first record domain, which holds its dungeon records.</summary>
    public byte FirstDomain { get; }

    /// <summary>The signature of the game's dungeon records (<c>SGEO</c> or <c>DGEO</c>).</summary>
    public string DungeonRecordType { get; }

    /// <summary>The rules the engine generates this game's dungeon interiors by.</summary>
    public TravelsGeneratorProfile Generator { get; }

    /// <summary>
    ///     The number the engine multiplies a dungeon's id by to seed the generator that builds its interior
    ///     (<see cref="Generator" />).
    /// </summary>
    public int SeedPerMapId => Generator.SeedPerMapId;

    /// <summary>The descriptor of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsWorldGame For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => Stormhold,
            BethesdaGame.Dawnstar => Dawnstar,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>The FormID of a map's dungeon record, as the game's record source builds it.</summary>
    /// <param name="mapId">The 1-based map id.</param>
    /// <returns>The FormID.</returns>
    public uint DungeonFormId(int mapId)
    {
        return TravelsRecordSynthesizer.DungeonFormId(FirstDomain, mapId);
    }
}

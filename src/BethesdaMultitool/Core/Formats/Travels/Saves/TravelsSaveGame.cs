using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     A Stormhold or Dawnstar saved game: one MIDP record store of exactly 111 records, BIG-endian throughout (Java
///     <c>DataOutputStream</c>), written once and never updated in place. Clean room: the layout comes from the
///     written specification of the games' save and load paths, never from their code.
///     <list type="table">
///         <item><term>1</term><description>the character (<see cref="TravelsSaveCharacter" />)</description></item>
///         <item><term>2 to 37</term><description>the monster table of map id = record id: a 4-byte count, then 28 bytes each</description></item>
///         <item><term>38 to 73</term><description>the chest table of map id = record id - 36: a count, then 8 bytes each</description></item>
///         <item><term>74 to 110</term><description>the bag list of map id = record id - 73 (map 1 is the camp): a count, then 7 bytes each</description></item>
///         <item><term>111</term><description>the last record: 57 bytes in Stormhold (<see cref="TravelsSaveCamp" />), 38 in Dawnstar</description></item>
///     </list>
///     The game checks nothing besides "every read succeeded": a record shorter than its fields fails the load, and
///     nothing in the load checks a record's end (so, by inference, trailing bytes are ignored). This reader fails the
///     same way and reports trailing bytes rather than hiding them.
/// </summary>
internal sealed record TravelsSaveGame(
    BethesdaGame Game,
    J2meRecordStoreInfo Store,
    TravelsSaveCharacter Character,
    ImmutableArray<TravelsSaveMap> Maps,
    TravelsSaveCamp Camp,
    ImmutableArray<(int Record, int Bytes)> Trailing)
{
    /// <summary>Records in a save store.</summary>
    public const int RecordCount = 111;

    /// <summary>The last record's length as Dawnstar writes it.</summary>
    public const int DawnstarLastRecordLength = 38;

    private const int MonsterBytes = 28;
    private const int ChestBytes = 8;
    private const int BagBytes = 7;
    private const int FirstMonsterRecord = 2;
    private const int FirstChestRecord = 38;
    private const int FirstBagRecord = 74;
    private const int LastRecord = 111;
    private const int FirstDungeonMap = 2;
    private const int LastMap = 37;

    /// <summary>
    ///     Whether a store has the shape of a save: exactly records 1 to 111. Anything else under the save name is a
    ///     save cut short (a crash or power loss while writing), which the game's next load fails on.
    /// </summary>
    public static bool HasSaveShape(J2meRecordStoreInfo store) =>
        store.Ids.Length == RecordCount && store.Ids[0] == 1 && store.Ids[^1] == RecordCount;

    /// <summary>
    ///     Decodes a save store. The game is told by the last record: 57 bytes or more Stormhold, 38 to 56 Dawnstar.
    /// </summary>
    /// <exception cref="InvalidDataException">The store is cut short, or a record ends before its fields.</exception>
    /// <exception cref="NotSupportedException">A Dawnstar save (its record 1 tail and record 111 are read separately).</exception>
    public static TravelsSaveGame Parse(J2meRecordStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var info = store.Info;
        if (!HasSaveShape(info))
        {
            throw new InvalidDataException(
                $"Store '{info.Name}' holds records {Describe(info.Ids)}, not 1 to {RecordCount}: a save cut short " +
                "while it was written. The game would fail to load it.");
        }

        // Each game reads its own last record and nothing checks what follows it. Only Dawnstar writes 38 bytes, so a
        // record of Stormhold's 57 bytes or more is Stormhold's (its extra bytes reported), and 38 to 56 is Dawnstar's.
        var last = store.Records[LastRecord];
        var game = last.Length switch
        {
            >= TravelsSaveCamp.StormholdLength => BethesdaGame.Stormhold,
            >= DawnstarLastRecordLength => BethesdaGame.Dawnstar,
            _ => throw new InvalidDataException(
                $"Store '{info.Name}': record {LastRecord} is {last.Length} bytes, shorter than either game writes " +
                $"(Dawnstar {DawnstarLastRecordLength}, Stormhold {TravelsSaveCamp.StormholdLength}). The game would " +
                "fail to load it.")
        };
        if (game == BethesdaGame.Dawnstar)
        {
            throw new NotSupportedException($"Store '{info.Name}' is a Dawnstar save, which this reader does not read yet.");
        }

        var trailing = ImmutableArray.CreateBuilder<(int Record, int Bytes)>();
        var characterReader = new TravelsDataReader(store.Records[1], RecordName(info, 1));
        var character = TravelsSaveCharacter.ReadStormhold(ref characterReader);
        NoteTrailing(trailing, 1, characterReader.Remaining);

        var maps = ImmutableArray.CreateBuilder<TravelsSaveMap>(LastMap);
        for (var map = 1; map <= LastMap; map++)
        {
            var monsters = map >= FirstDungeonMap
                ? ReadTable(store, info, FirstMonsterRecord + map - FirstDungeonMap, MonsterBytes, ReadMonster, trailing)
                : [];
            var chests = map >= FirstDungeonMap
                ? ReadTable(store, info, FirstChestRecord + map - FirstDungeonMap, ChestBytes, ReadChest, trailing)
                : [];
            var bags = ReadTable(store, info, FirstBagRecord + map - 1, BagBytes, ReadBag, trailing);
            maps.Add(new TravelsSaveMap(map, monsters, chests, bags));
        }

        var campReader = new TravelsDataReader(last, RecordName(info, LastRecord));
        var camp = TravelsSaveCamp.ReadStormhold(ref campReader, LastRecord);
        NoteTrailing(trailing, LastRecord, campReader.Remaining);
        return new TravelsSaveGame(game, info, character, maps.MoveToImmutable(), camp, trailing.ToImmutable());
    }

    private delegate T EntryReader<out T>(ReadOnlySpan<byte> entry);

    private static ImmutableArray<T> ReadTable<T>(J2meRecordStore store, J2meRecordStoreInfo info, int record,
        int entryBytes, EntryReader<T> read, ImmutableArray<(int Record, int Bytes)>.Builder trailing)
    {
        var reader = new TravelsDataReader(store.Records[record], RecordName(info, record));
        var count = reader.ReadInt32();
        if (count < 0 || (long)count * entryBytes > reader.Remaining)
        {
            throw new InvalidDataException(
                $"{RecordName(info, record)}: {count} entries of {entryBytes} bytes do not fit its " +
                $"{reader.Remaining} bytes after the count.");
        }

        var entries = ImmutableArray.CreateBuilder<T>(count);
        for (var i = 0; i < count; i++)
        {
            entries.Add(read(reader.ReadBytes(entryBytes)));
        }

        NoteTrailing(trailing, record, reader.Remaining);
        return entries.MoveToImmutable();
    }

    private static TravelsSaveMonster ReadMonster(ReadOnlySpan<byte> entry)
    {
        var reader = new TravelsDataReader(entry, "monster");
        var serial = reader.ReadInt16();
        var type = reader.ReadInt8();
        var hitPoints = reader.ReadInt8();
        var x = reader.ReadInt8();
        var y = reader.ReadInt8();
        var flag = reader.ReadUInt8();
        var map = reader.ReadInt8();
        var byte8 = reader.ReadUInt8();
        var state = reader.ReadInt8();
        var time = reader.ReadInt64();
        ImmutableArray<byte> open = [flag, byte8, .. reader.ReadBytes(10)];
        return new TravelsSaveMonster(serial, type, hitPoints, x, y, map, state, time, open);
    }

    private static TravelsSaveChest ReadChest(ReadOnlySpan<byte> entry)
    {
        var reader = new TravelsDataReader(entry, "chest");
        var x = reader.ReadInt8();
        var y = reader.ReadInt8();
        var state = reader.ReadInt8();
        var tierLevel = reader.ReadUInt8();
        return new TravelsSaveChest(x, y, state, tierLevel >> 6, tierLevel & 0x3F, reader.ReadUInt8(),
            reader.ReadInt16(), reader.ReadUInt8());
    }

    private static TravelsSaveBag ReadBag(ReadOnlySpan<byte> entry)
    {
        var reader = new TravelsDataReader(entry, "bag");
        return new TravelsSaveBag(reader.ReadInt8(), reader.ReadInt8(), reader.ReadUInt8(), reader.ReadInt16(),
            reader.ReadUInt8(), reader.ReadUInt8());
    }

    private static void NoteTrailing(ImmutableArray<(int Record, int Bytes)>.Builder trailing, int record, int bytes)
    {
        if (bytes > 0)
        {
            trailing.Add((record, bytes));
        }
    }

    private static string RecordName(J2meRecordStoreInfo info, int record) =>
        $"store '{info.Name}' record {record.ToString(CultureInfo.InvariantCulture)}";

    private static string Describe(ImmutableArray<int> ids) => ids.Length switch
    {
        0 => "none",
        _ => $"{ids.Length} ids from {ids[0]} to {ids[^1]}"
    };
}

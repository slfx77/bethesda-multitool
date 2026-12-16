using System.IO.Compression;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>A counter the game's statistics page shows.</summary>
/// <param name="Name">The name as the save writes it.</param>
/// <param name="Category">The number of the page the game lists it on.</param>
/// <param name="Value">The counter.</param>
internal sealed record PluginSaveStatistic(string Name, byte Category, int Value);

/// <summary>A block of game-wide data: its type number and its bytes.</summary>
internal sealed record PluginSaveBlock(uint Type, byte[] Data);

/// <summary>
///     What a Skyrim or Fallout 4 save holds behind its plugin lists: the records it changed, the counters, the
///     variables and the player's place.
///     <para>
///         Layout: a table of 25 uint32 (the offsets of the record ID array, of a table that ends the file, of the
///         global blocks one and two, of the changed records and of the global blocks three; the counts of the three
///         groups of blocks and of the changed records; fifteen zeros), then the parts it names. A global block is a
///         uint32 type, a uint32 length and its bytes. Skyrim writes one block more in the third group than its count
///         says.
///     </para>
///     <para>
///         Measured December 15, 2026 on 203 saves (15 original Skyrim, 131 in Special Edition's folder, 57 Fallout
///         4): in every one the parts follow one another without a gap and the last one ends with the file.
///     </para>
/// </summary>
internal sealed class PluginSaveContents
{
    /// <summary>The player's NPC_ record, in both games.</summary>
    public const uint PlayerRecord = 0x07;

    /// <summary>The player's placed reference, in both games.</summary>
    public const uint PlayerReference = 0x14;

    private const uint StatisticsBlock = 0;
    private const uint PlaceBlock = 1;
    private const uint VariablesBlock = 3;
    private const uint MadeItemsBlock = 4;
    private const uint FavoritesBlock = 109;
    private const int MaxFormBytes = 64 * 1024 * 1024;

    private readonly byte[] _body;

    private PluginSaveContents(PluginSaveFile file, byte[] body)
    {
        (File, _body) = (file, body);
        var table = new PluginSaveReader(body, file.ContentsStart);
        var offsets = table.List(6, reader => reader.UInt32());
        var counts = table.List(4, reader => reader.UInt32());

        var ids = At(offsets[0]);
        FormIds = [.. ids.LongList(reader => reader.UInt32())];
        VisitedWorldspaces = ids.LongList(reader => reader.UInt32());
        Blocks =
        [
            .. ReadBlocks(At(offsets[2]), counts[0]), .. ReadBlocks(At(offsets[3]), counts[1]),
            .. ReadBlocks(At(offsets[5]), counts[2] + (IsSkyrim ? 1u : 0u))
        ];
        Forms = At(offsets[4]).List(counts[3], PluginSaveForm.Read);
        Statistics = Block(StatisticsBlock)?.LongList(reader =>
            new PluginSaveStatistic(reader.Text(), reader.Byte(), reader.Int32())) ?? [];
        Variables = Block(VariablesBlock)?.List(reader =>
            new GlobalVariable(reader.Record(), reader.Single())) ?? [];
        MadeItems = IsSkyrim && Block(MadeItemsBlock) is { } made ? PluginMadeItem.ReadAll(made) : [];
        Favorites = IsSkyrim && Block(FavoritesBlock) is { } favorites ? ReadFavorites(favorites) : [];
        PlayerPlace = Block(PlaceBlock) is { } place ? ReadPlace(place) : null;
    }

    public PluginSaveFile File { get; }

    /// <summary>The record IDs that <see cref="SaveRefId" /> values point at.</summary>
    public uint[] FormIds { get; }

    public IReadOnlyList<uint> VisitedWorldspaces { get; }

    /// <summary>The global blocks in file order, those this reader does not read included.</summary>
    public IReadOnlyList<PluginSaveBlock> Blocks { get; }

    /// <summary>The changed and created records in file order.</summary>
    public IReadOnlyList<PluginSaveForm> Forms { get; }

    public IReadOnlyList<PluginSaveStatistic> Statistics { get; }

    /// <summary>The global variables the save states.</summary>
    public IReadOnlyList<GlobalVariable> Variables { get; }

    /// <summary>The potions, poisons and enchantments made in play; Skyrim only.</summary>
    public IReadOnlyList<PluginMadeItem> MadeItems { get; }

    /// <summary>The favorite spells, powers and shouts, each with its slot from 0 or -1 for none; Skyrim only.</summary>
    public IReadOnlyList<(SaveRefId Record, int Slot)> Favorites { get; }

    public PlayerLocation? PlayerPlace { get; }

    private bool IsSkyrim => File.Game == BethesdaGame.Skyrim;

    /// <summary>Reads what follows the plugin lists, or gives null when the save's body could not be read.</summary>
    /// <exception cref="InvalidDataException">A count or an offset runs past the end.</exception>
    public static PluginSaveContents? Read(PluginSaveFile file) =>
        file.Body is { } body ? new PluginSaveContents(file, body) : null;

    /// <summary>The record's ID in the save's own load order; 0 for none.</summary>
    public uint Resolve(SaveRefId record) => record.ResolveFormId(FormIds);

    /// <summary>The plugin a record comes from and its ID inside it; null for a record the game created.</summary>
    public (string Plugin, uint LocalId)? Origin(uint formId)
    {
        var index = (int)(formId >> 24);
        return index switch
        {
            0xFF => null,
            0xFE when (int)((formId >> 12) & 0xFFF) is var light && light < File.LightPlugins.Count =>
                (File.LightPlugins[light], formId & 0xFFF),
            _ when index < File.Plugins.Count => (File.Plugins[index], formId & 0xFFFFFF),
            _ => null
        };
    }

    /// <summary>The changed record with this ID, or null when the save leaves it as the plugins have it.</summary>
    public PluginSaveForm? Find(byte type, uint formId)
    {
        foreach (var form in Forms)
        {
            if (form.Type == type && Resolve(form.Id) == formId)
            {
                return form;
            }
        }

        return null;
    }

    /// <summary>The stored data of a changed record, decompressed.</summary>
    public byte[] Data(PluginSaveForm form)
    {
        if (!form.IsCompressed)
        {
            return _body.AsSpan(form.Start, form.StoredLength).ToArray();
        }

        if (form.Length is < 0 or > MaxFormBytes)
        {
            throw new InvalidDataException($"Changed record {form.Id} declares {form.Length} bytes.");
        }

        var data = new byte[form.Length];
        using var input = new MemoryStream(_body, form.Start, form.StoredLength, writable: false);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        zlib.ReadExactly(data);
        return data;
    }

    /// <summary>What the save changed about a person's record.</summary>
    public PluginSavedPerson ReadPerson(PluginSaveForm form) =>
        PluginSavedPerson.Read(new PluginSaveReader(Data(form)), form.Flags, File.Game);

    /// <summary>What the save changed about a placed reference: its place, its extras and what it carries.</summary>
    public PluginSavedReference ReadReference(PluginSaveForm form) =>
        PluginSavedReference.Read(new PluginSaveReader(Data(form)), form, Resolve(form.Id) >> 24 == 0xFF, File.Game);

    /// <summary>What the save states about a quest: its stages, objectives, aliases and runs.</summary>
    public PluginSavedQuest ReadQuest(PluginSaveForm form) =>
        PluginSavedQuest.Read(new PluginSaveReader(Data(form)), form.Flags);

    /// <summary>The player as a person: name, race, face and body; null when the save does not change them.</summary>
    public PluginSavedPerson? ReadPlayer() =>
        Find(PluginSaveForm.Person, PlayerRecord) is { } form ? ReadPerson(form) : null;

    /// <summary>The player in the world: place and inventory.</summary>
    public PluginSavedReference? ReadPlayerReference() =>
        Find(PluginSaveForm.Actor, PlayerReference) is { } form ? ReadReference(form) : null;

    /// <summary>The player's actor values, skills and perks; null when the save does not change the reference.</summary>
    public PluginPlayerValues? ReadPlayerValues() =>
        Find(PluginSaveForm.Actor, PlayerReference) is { } form
            ? PluginPlayerValues.Read(Data(form), IsSkyrim, File.Header.Experience, File.Header.NextLevelExperience)
            : null;

    private PluginSaveReader At(uint offset)
    {
        var position = (long)offset - File.BodyShift;
        return position >= File.ContentsStart && position <= _body.Length
            ? new PluginSaveReader(_body, (int)position)
            : throw new InvalidDataException($"The save '{File.SourcePath}' points at byte {offset}, outside its body.");
    }

    private PluginSaveReader? Block(uint type) =>
        Blocks.FirstOrDefault(block => block.Type == type) is { } found ? new PluginSaveReader(found.Data) : null;

    private static List<PluginSaveBlock> ReadBlocks(PluginSaveReader reader, uint count) =>
        reader.List(count, item => new PluginSaveBlock(item.UInt32(), item.Take(item.UInt32()).ToArray()));

    /// <summary>The favorites, then what each slot holds, which need not be a favorite any more.</summary>
    private static List<(SaveRefId Record, int Slot)> ReadFavorites(PluginSaveReader reader)
    {
        var favorites = reader.List(item => item.Record());
        var slots = reader.List(item => item.Record());
        return
        [
            .. favorites.Union(slots.Where(record => !record.IsNull))
                .Select(record => (record, slots.IndexOf(record)))
        ];
    }

    private static PlayerLocation ReadPlace(PluginSaveReader reader)
    {
        // The next free ID for a created record stands first.
        reader.UInt32();
        return new PlayerLocation
        {
            WorldspaceRefId = reader.Record(),
            CoordX = reader.Int32(),
            CoordY = reader.Int32(),
            CellRefId = reader.Record(),
            PosX = reader.Single(),
            PosY = reader.Single(),
            PosZ = reader.Single()
        };
    }
}

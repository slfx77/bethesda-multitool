using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     What the journal entry records (<c>OPJE</c>) and the item records' <c>Description</c> of one Oblivion PSP pack
///     need: the journal load, the read string database, the build label, the item and icon tables with their EditorIDs,
///     the entries' EditorIDs, and BMT's joins, each built once by dictionary (docs/formats/reference/oblivion-psp.md,
///     "Oblivion PSP: items, rules and icons", the journal bullet). Every loop is bounded by a table's count or the
///     journal's entries.
/// </summary>
internal sealed class OblivionPspJournalLinks
{
    private readonly Dictionary<uint, List<int>> _itemsByNameHash = new();
    private readonly Dictionary<string, List<int>> _iconsByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _entriesByName = new(StringComparer.Ordinal);

    /// <summary>Holds the pack's journal and builds the joins.</summary>
    /// <param name="load">The journal load.</param>
    /// <param name="strings">The read string database, or null.</param>
    /// <param name="stringEditorIds">The OPST EditorID of each key of that database.</param>
    /// <param name="label">The build the pack's directory names, or null.</param>
    /// <param name="items">The item table's records, or null when the pack has none that reads.</param>
    /// <param name="itemEditorIds">The OPIT EditorIDs, array order.</param>
    /// <param name="icons">The icon table's records, or null when the pack has none that reads.</param>
    /// <param name="iconEditorIds">The OPIC EditorIDs, array order.</param>
    /// <param name="entryEditorIds">The OPJE EditorIDs, stored order.</param>
    public OblivionPspJournalLinks(OblivionPspJournalLoad load, OblivionPspStringDatabase? strings,
        IReadOnlyDictionary<uint, string> stringEditorIds, string? label, IReadOnlyList<OblivionPspItem>? items,
        IReadOnlyList<string> itemEditorIds, IReadOnlyList<OblivionPspIcon>? icons, IReadOnlyList<string> iconEditorIds,
        IReadOnlyList<string> entryEditorIds)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(stringEditorIds);
        ArgumentNullException.ThrowIfNull(itemEditorIds);
        ArgumentNullException.ThrowIfNull(iconEditorIds);
        ArgumentNullException.ThrowIfNull(entryEditorIds);
        Load = load;
        Strings = strings;
        StringEditorIds = stringEditorIds;
        Label = label;
        Items = items;
        ItemEditorIds = itemEditorIds;
        Icons = icons;
        IconEditorIds = iconEditorIds;
        EntryEditorIds = entryEditorIds;

        var itemList = items ?? [];
        for (var position = 0; position < itemList.Count; position++)
        {
            Add(_itemsByNameHash, itemList[position].Name.StoredHash, position);
        }

        var iconList = icons ?? [];
        for (var position = 0; position < iconList.Count; position++)
        {
            Add(_iconsByName, iconList[position].Name.Name, position);
        }

        var entries = load.Journal?.Entries ?? [];
        for (var position = 0; position < entries.Count; position++)
        {
            Add(_entriesByName, entries[position].ItemName, position);
        }
    }

    /// <summary>The journal load.</summary>
    public OblivionPspJournalLoad Load { get; }

    /// <summary>The read journal, or null.</summary>
    public OblivionPspJournal? Journal => Load.Journal;

    /// <summary>The read string database, or null.</summary>
    public OblivionPspStringDatabase? Strings { get; }

    /// <summary>The OPST EditorID of each key of the read database.</summary>
    public IReadOnlyDictionary<uint, string> StringEditorIds { get; }

    /// <summary>The build label, or null.</summary>
    public string? Label { get; }

    /// <summary>The item table's records, or null.</summary>
    public IReadOnlyList<OblivionPspItem>? Items { get; }

    /// <summary>The OPIT EditorIDs, array order.</summary>
    public IReadOnlyList<string> ItemEditorIds { get; }

    /// <summary>The icon table's records, or null.</summary>
    public IReadOnlyList<OblivionPspIcon>? Icons { get; }

    /// <summary>The OPIC EditorIDs, array order.</summary>
    public IReadOnlyList<string> IconEditorIds { get; }

    /// <summary>The OPJE EditorIDs, stored order.</summary>
    public IReadOnlyList<string> EntryEditorIds { get; }

    /// <summary>The pack member's table index; -1 when the load holds none.</summary>
    public int MemberIndex => Load.Members.Count > 0 ? Load.Members[0].Index : -1;

    /// <summary>The entries whose name fold equals an item's stored name hash, stored order; empty when none.</summary>
    /// <param name="storedNameHash">The item's stored name hash.</param>
    /// <returns>The entries' places.</returns>
    public IReadOnlyList<int> EntriesNaming(uint storedNameHash)
    {
        return Journal?.IndexesWithNameFold(storedNameHash) ?? Array.Empty<int>();
    }

    /// <summary>The items whose stored name hash equals an entry's name fold, array order, record 0 included.</summary>
    /// <param name="nameFold">The entry's name fold.</param>
    /// <returns>The items' array indexes; empty when none.</returns>
    public IReadOnlyList<int> ItemsWithNameHash(uint nameFold)
    {
        return Get(_itemsByNameHash, nameFold);
    }

    /// <summary>The icon records whose stored name equals <paramref name="name" /> (ordinal), array order, record 0 included.</summary>
    /// <param name="name">An ICONTEX value.</param>
    /// <returns>The records' array indexes; empty when none.</returns>
    public IReadOnlyList<int> IconsNamed(string name)
    {
        return Get(_iconsByName, name);
    }

    /// <summary>The entries that hold this ITEMNAME (ordinal), stored order.</summary>
    /// <param name="itemName">An ITEMNAME value.</param>
    /// <returns>The entries' places; empty when none.</returns>
    public IReadOnlyList<int> EntriesNamed(string itemName)
    {
        return Get(_entriesByName, itemName);
    }

    private static void Add<TKey>(Dictionary<TKey, List<int>> map, TKey key, int position)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        list.Add(position);
    }

    private static IReadOnlyList<int> Get<TKey>(Dictionary<TKey, List<int>> map, TKey key)
        where TKey : notnull
    {
        return map.TryGetValue(key, out var list) ? list.AsReadOnly() : Array.Empty<int>();
    }
}

using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Where a QBN record's display name comes from, in the order <see cref="DaggerfallQbnNames" /> tries them.
/// </summary>
internal enum DaggerfallQbnNameSource
{
    /// <summary>The QBN's own symbol table (retail: 142 entries in 7 files, each naming its record).</summary>
    SymbolTable,

    /// <summary>
    ///     The first macro of the quest's own QRC, in table order, whose name hashes to the record's hash. Tried on all
    ///     six named sections, so a state takes the name of a clock that shares its hash.
    /// </summary>
    QrcMacro,

    /// <summary>
    ///     What the install's data names the record AS (<see cref="DaggerfallQuestReferenceIndex" />): a permanent
    ///     place's MAPS.BSA location, an individual NPC's (kind -8) FACTION.TXT name, and a faction NPC's (kind -1)
    ///     faction. It is not the record's source name, so the display quotes it after '=' where a source name follows
    ///     ':'. A faction NPC is a person of the faction, not the faction; it takes the faction's name all the same, by
    ///     the owner's ruling of 2026-11-23 ("show the faction as the person's name"), and its row still says which
    ///     ("faction 40 = The Mages Guild" beside "individual 393 = Lord Kilbar").
    /// </summary>
    GameData,

    /// <summary>No source: the section letter and the index (I0, P3, L1, C0, F2, S7).</summary>
    Synthetic
}

/// <summary>The display name of one named QBN record.</summary>
/// <param name="Section">The record's section (one of <see cref="DaggerfallQbnSections.Named" />).</param>
/// <param name="Index">The record's index in its section.</param>
/// <param name="Source">Where its name comes from.</param>
/// <param name="Name">The name, or null for <see cref="DaggerfallQbnNameSource.Synthetic" />.</param>
internal readonly record struct DaggerfallQbnRecordName(
    DaggerfallQbnSection Section,
    int Index,
    DaggerfallQbnNameSource Source,
    string? Name)
{
    /// <summary>The synthetic label: the section letter and the index.</summary>
    public string Label => DaggerfallQbnSections.Label(Section) + Index.ToString(CultureInfo.InvariantCulture);

    /// <summary>How the listing shows the record: <c>L0:castfort</c>, <c>L1="Daggerfall"</c> or <c>L2</c>.</summary>
    public string Display => Source switch
    {
        DaggerfallQbnNameSource.SymbolTable or DaggerfallQbnNameSource.QrcMacro => Label + ":" + Name,
        DaggerfallQbnNameSource.GameData => Label + "=\"" + Name + "\"",
        _ => Label
    };
}

/// <summary>
///     The display names of a quest program's named records (items, NPCs, places, clocks, foes, states), each from the
///     first source that has one: the QBN's symbol table, then a QRC macro of the quest's own text whose name hashes to
///     the record, then what the install's data names it (<see cref="DaggerfallQbnNameSource.GameData" />, only when
///     the references of a <see cref="DaggerfallQuestReferenceIndex" /> are given), else the synthetic label.
/// </summary>
/// <remarks>
///     The compiler kept only a 32-bit hash of each source name (<see cref="DaggerfallQbnSymbolHash" />), and
///     <c>h = (h &lt;&lt; 1) + byte</c> collides trivially, so a record nothing above names keeps its synthetic label:
///     no name is ever recovered from the hash.
/// </remarks>
internal sealed class DaggerfallQbnNames
{
    private readonly Dictionary<(DaggerfallQbnSection, int), DaggerfallQbnRecordName> _byRecord;

    private DaggerfallQbnNames(List<DaggerfallQbnRecordName> records)
    {
        Records = records;
        _byRecord = records.ToDictionary(record => (record.Section, record.Index));
    }

    /// <summary>
    ///     Every named record, by section in <see cref="DaggerfallQbnSections.Named" /> order, then by index.
    /// </summary>
    public IReadOnlyList<DaggerfallQbnRecordName> Records { get; }

    /// <summary>
    ///     The names of a quest's program (none when it has no decoded program). <paramref name="references" /> are the
    ///     program's references from <see cref="DaggerfallQuestReferenceIndex.Resolve" />; only a
    ///     <see cref="DaggerfallQuestReferenceStatus.Named" /> place, individual or faction with one target names its
    ///     record. A faction type (kind -2) and every other NPC kind keep their value unnamed and never name the
    ///     record.
    /// </summary>
    public static DaggerfallQbnNames Resolve(DaggerfallQuestFile quest,
        IReadOnlyList<DaggerfallQuestReference>? references = null)
    {
        ArgumentNullException.ThrowIfNull(quest);

        var records = new List<DaggerfallQbnRecordName>();
        if (quest.Program is not { } program)
        {
            return new DaggerfallQbnNames(records);
        }

        var names = new Dictionary<(DaggerfallQbnSection, int), (DaggerfallQbnNameSource Source, string Name)>();
        foreach (var symbol in program.Symbols)
        {
            if (DaggerfallQbnSections.IsDefined(symbol.SectionByte) &&
                program.Record((DaggerfallQbnSection)symbol.SectionByte, symbol.RecordIndex) is { } record)
            {
                names.TryAdd((record.Section, record.Index), (DaggerfallQbnNameSource.SymbolTable, symbol.Name));
            }
        }

        var macroNames = new Dictionary<uint, string>();
        foreach (var (_, macro) in quest.Macros())
        {
            macroNames.TryAdd(macro.Hash, macro.Name);
        }

        foreach (var section in DaggerfallQbnSections.Named)
        {
            foreach (var record in program.NamedRecords(section))
            {
                if (macroNames.TryGetValue(record.Hash, out var name))
                {
                    names.TryAdd((section, record.Index), (DaggerfallQbnNameSource.QrcMacro, name));
                }
            }
        }

        foreach (var reference in references ?? [])
        {
            if (NamesItsRecord(reference))
            {
                names.TryAdd((reference.Section, reference.RecordIndex),
                    (DaggerfallQbnNameSource.GameData, reference.Targets[0].Name));
            }
        }

        foreach (var section in DaggerfallQbnSections.Named)
        {
            foreach (var record in program.NamedRecords(section))
            {
                records.Add(names.TryGetValue((section, record.Index), out var found)
                    ? new DaggerfallQbnRecordName(section, record.Index, found.Source, found.Name)
                    : new DaggerfallQbnRecordName(section, record.Index, DaggerfallQbnNameSource.Synthetic, null));
            }
        }

        return new DaggerfallQbnNames(records);
    }

    /// <summary>A record's name, or its synthetic label when the program has no such record.</summary>
    public DaggerfallQbnRecordName Of(DaggerfallQbnSection section, int index)
    {
        return _byRecord.TryGetValue((section, index), out var name)
            ? name
            : new DaggerfallQbnRecordName(section, index, DaggerfallQbnNameSource.Synthetic, null);
    }

    /// <summary>How many records take their name from <paramref name="source" />.</summary>
    public int Count(DaggerfallQbnNameSource source)
    {
        return Records.Count(record => record.Source == source);
    }

    private static bool NamesItsRecord(DaggerfallQuestReference reference)
    {
        return reference.Status == DaggerfallQuestReferenceStatus.Named &&
               (reference.Kind is DaggerfallQuestReferenceKind.Place or DaggerfallQuestReferenceKind.Individual
                   or DaggerfallQuestReferenceKind.Faction) &&
               reference.Targets.Count == 1;
    }
}

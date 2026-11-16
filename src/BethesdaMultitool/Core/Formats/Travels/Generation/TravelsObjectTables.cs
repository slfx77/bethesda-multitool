using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The three data tables Stormhold's and Dawnstar's object step reads (<c>itemsin.dat</c>,
///     <c>droppeditemsin.dat</c>, <c>monstersin.dat</c>), parsed by the tree's readers, or why they do not read.
/// </summary>
/// <remarks>
///     <para>
///         <b>All three or none.</b> Both games load the three tables before any dungeon exists (items, then dropped
///         items, then monsters; read with <c>javap</c> as a behavior oracle and written down in TRAVELS-3D
///         S3-objects-dawnstar 1.2 and S3-objects-stormhold 1.2; clean room: nothing is transliterated), and a table
///         that is missing or does not read stops the game's load. So the object step runs only when all three read;
///         otherwise every dungeon gets no monsters or chests and says why. The walls and floor plans do not depend on
///         them.
///     </para>
///     <para>
///         <b>Where the bytes come from.</b> As every table of the install: the copy the mount serves first, then the
///         member of the game's table lump (Dawnstar's <c>datfiles.lmp</c>), through
///         <see cref="TravelsRecordSynthesizer.ReadObjectTableBytes" />, which opens the lump once. The lump and each
///         table are refused separately, in the games' load order, so the reason names the file that fails.
///     </para>
///     <para>
///         <b>Stricter than the games.</b> <see cref="TravelsItemTable" /> refuses an item type outside the type list
///         and a slot outside -1 to 6, which the games would accept; all 210 retail rows pass, so this is stated and not
///         changed. The three parsers also refuse bytes after a table's end and a string that is not strict UTF-8,
///         where the games read modified UTF-8 and nothing after the declared structure (Inferred); every retail table
///         tiles exactly and every retail string decodes strictly (<see cref="TravelsDataReader" /> remarks).
///     </para>
/// </remarks>
internal sealed class TravelsObjectTables
{
    private TravelsObjectTables(TravelsItemTable? items, TravelsDropTable? drops, TravelsMonsterTable? monsters,
        string? refusal)
    {
        Items = items;
        Drops = drops;
        Monsters = monsters;
        Refusal = refusal;
    }

    /// <summary>The parsed <c>itemsin.dat</c>, or null with a refusal.</summary>
    public TravelsItemTable? Items { get; }

    /// <summary>The parsed <c>droppeditemsin.dat</c>, or null with a refusal.</summary>
    public TravelsDropTable? Drops { get; }

    /// <summary>The parsed <c>monstersin.dat</c>, or null with a refusal.</summary>
    public TravelsMonsterTable? Monsters { get; }

    /// <summary>Why the tables do not read, or null.</summary>
    public string? Refusal { get; }

    /// <summary>Whether all three tables read.</summary>
    [MemberNotNullWhen(true, nameof(Items), nameof(Drops), nameof(Monsters))]
    public bool IsRead => Items is not null && Drops is not null && Monsters is not null;

    /// <summary>Three parsed tables.</summary>
    /// <param name="items">The item table.</param>
    /// <param name="drops">The dropped-item table.</param>
    /// <param name="monsters">The monster table.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="ArgumentNullException">A table is null.</exception>
    public static TravelsObjectTables From(TravelsItemTable items, TravelsDropTable drops, TravelsMonsterTable monsters)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(drops);
        ArgumentNullException.ThrowIfNull(monsters);
        return new TravelsObjectTables(items, drops, monsters, null);
    }

    /// <summary>Tables that do not read.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentException">The reason is null, empty or white space.</exception>
    public static TravelsObjectTables Refused(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new TravelsObjectTables(null, null, null, reason);
    }

    /// <summary>
    ///     Reads the three tables of a mounted install: the lump opened once, then items, dropped items and monsters in
    ///     the games' load order; the first that is missing or does not read is the refusal.
    /// </summary>
    /// <param name="install">The mounted install: the JAR, or the directory it was unpacked into.</param>
    /// <param name="lumpName">The table lump (Dawnstar's <c>datfiles.lmp</c>), or null when the tables are loose.</param>
    /// <returns>The tables, or a refusal naming the lump or the table.</returns>
    /// <exception cref="ArgumentNullException">The install is null.</exception>
    public static TravelsObjectTables Read(IGameFileSystem install, string? lumpName)
    {
        ArgumentNullException.ThrowIfNull(install);
        var culture = CultureInfo.InvariantCulture;
        (ReadOnlyMemory<byte>? Items, ReadOnlyMemory<byte>? Drops, ReadOnlyMemory<byte>? Monsters) bytes;
        try
        {
            bytes = TravelsRecordSynthesizer.ReadObjectTableBytes(install, lumpName);
        }
        catch (InvalidDataException error)
        {
            return Refused(string.Create(culture, $"{lumpName} does not read: {error.Message}"));
        }

        // The games' load order: itemsin.dat and droppeditemsin.dat by the item loader, then monstersin.dat.
        if (bytes.Items is not { } itemBytes)
        {
            return Refused(Missing(TravelsRecordSynthesizer.ItemFile, lumpName));
        }

        TravelsItemTable items;
        try
        {
            items = TravelsItemTable.Parse(itemBytes.Span, TravelsRecordSynthesizer.ItemFile);
        }
        catch (InvalidDataException error)
        {
            return Refused(string.Create(culture,
                $"{TravelsRecordSynthesizer.ItemFile} does not read: {error.Message}"));
        }

        if (bytes.Drops is not { } dropBytes)
        {
            return Refused(Missing(TravelsRecordSynthesizer.DropFile, lumpName));
        }

        TravelsDropTable drops;
        try
        {
            drops = TravelsDropTable.Parse(dropBytes.Span, TravelsRecordSynthesizer.DropFile);
        }
        catch (InvalidDataException error)
        {
            return Refused(string.Create(culture,
                $"{TravelsRecordSynthesizer.DropFile} does not read: {error.Message}"));
        }

        if (bytes.Monsters is not { } monsterBytes)
        {
            return Refused(Missing(TravelsRecordSynthesizer.MonsterFile, lumpName));
        }

        TravelsMonsterTable monsters;
        try
        {
            monsters = TravelsMonsterTable.Parse(monsterBytes.Span, TravelsRecordSynthesizer.MonsterFile);
        }
        catch (InvalidDataException error)
        {
            return Refused(string.Create(culture,
                $"{TravelsRecordSynthesizer.MonsterFile} does not read: {error.Message}"));
        }

        return From(items, drops, monsters);
    }

    /// <summary>The reason for a table the install does not hold.</summary>
    private static string Missing(string name, string? lumpName)
    {
        var culture = CultureInfo.InvariantCulture;
        return lumpName is null
            ? string.Create(culture, $"the install holds no {name}")
            : string.Create(culture, $"the install holds no {name}") +
              string.Create(culture, $" (neither loose nor in {lumpName})");
    }
}

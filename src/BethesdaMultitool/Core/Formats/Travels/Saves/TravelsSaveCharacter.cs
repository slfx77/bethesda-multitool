using System.Collections.Immutable;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     Record 1 of a Travels save: the character. Stormhold writes 340 + L bytes, L being the byte length of the name's
///     Java UTF form; every offset after the name moves with L. The arrays carry no counts: their bounds are the
///     game's constants (10 stats, 8 attribute pairs, 14 skills of 3 values, 24 inventory slots, 7 equipment slots,
///     25 spells).
/// </summary>
/// <param name="Name">The name the player typed.</param>
/// <param name="ClassIndex">The class, 0-based in <c>charin.dat</c>'s class list.</param>
/// <param name="Race">
///     The race, 0-based in <c>charin.dat</c>'s race list: the class's default race at class application, shown
///     before the class in the game's character summary.
/// </param>
/// <param name="Stats">The ten stats in <c>charin.dat</c>'s label order (level, experience, health and its maximum, ...).</param>
/// <param name="Attributes">Eight (value, increases) pairs, in <c>charin.dat</c>'s attribute order.</param>
/// <param name="MagickaMultiplier">Class table column 10.</param>
/// <param name="Skills">Fourteen skills of three values each (rank, progress, a third value whose meaning is Open).</param>
/// <param name="InventoryCount">The stored inventory count; all 24 slots are stored whatever it is.</param>
/// <param name="InventoryItems">
///     The item number per slot (1-based, <c>itemsin.dat</c> row + 1): negative while the item is equipped, 0 for an
///     empty slot. Slots at or past the count can keep a stale copy.
/// </param>
/// <param name="InventoryValues">
///     Per slot, the item serial times 65,536 plus the item's per-instance value byte (a bonus on weapons and armor,
///     the spell number on a scroll).
/// </param>
/// <param name="Equipment">The item number in each of the seven equipment slots (slot 0 is the weapon), 0 when empty.</param>
/// <param name="SpellMask">The known-spell bit mask: bit i is spell i + 1.</param>
/// <param name="ReadiedSpell">The readied spell's number, 0 for none.</param>
/// <param name="GiftPoints">The gift points that give the advancement level.</param>
/// <param name="WardenVisitsAnnounced">The Warden visits already announced.</param>
/// <param name="Ailments">The ailment bits: bit n - 1 is ailment n.</param>
/// <param name="AilmentTimes">The time left on the three timed ailments, in <see cref="TimedAilments" /> order.</param>
/// <param name="Place">Where the character stands.</param>
/// <param name="Remembered">The place a return sends the character back to (map 0 = none).</param>
/// <param name="SpellBytes">One byte per spell, its meaning Open.</param>
/// <param name="TargetSerial">The serial of the targeted monster.</param>
/// <param name="Open">Every other stored value, by its offset after the name.</param>
internal sealed record TravelsSaveCharacter(
    string Name,
    short ClassIndex,
    short Race,
    ImmutableArray<short> Stats,
    ImmutableArray<short> Attributes,
    short MagickaMultiplier,
    ImmutableArray<short> Skills,
    sbyte InventoryCount,
    ImmutableArray<sbyte> InventoryItems,
    ImmutableArray<int> InventoryValues,
    ImmutableArray<sbyte> Equipment,
    int SpellMask,
    sbyte ReadiedSpell,
    short GiftPoints,
    short WardenVisitsAnnounced,
    byte Ailments,
    ImmutableArray<short> AilmentTimes,
    TravelsSavePlace Place,
    TravelsSavePlace Remembered,
    ImmutableArray<sbyte> SpellBytes,
    short TargetSerial,
    ImmutableArray<TravelsSaveOpenValue> Open)
{
    public DawnstarSaveProgress? Dawnstar { get; init; }

    /// <summary>Stats in record 1.</summary>
    public const int StatCount = 10;

    /// <summary>Attributes in record 1, each a (value, increases) pair.</summary>
    public const int AttributeCount = 8;

    /// <summary>Skills in record 1, each three values.</summary>
    public const int SkillCount = 14;

    /// <summary>Values stored per skill.</summary>
    public const int ValuesPerSkill = 3;

    /// <summary>Inventory slots in record 1.</summary>
    public const int InventorySlots = 24;

    /// <summary>Equipment slots in record 1.</summary>
    public const int EquipmentSlots = 7;

    /// <summary>Spells with a byte in record 1.</summary>
    public const int SpellCount = 25;

    /// <summary>
    ///     The ailments whose time left the record keeps, by ailment number (1-based): 4, 5 and 7 (Vampirism, Mana Burn
    ///     and Terrified in Stormhold). Each counts down and clears its bit below 0.
    /// </summary>
    public static ImmutableArray<int> TimedAilments { get; } = [4, 5, 7];

    /// <summary>Stormhold's record 1 length past the name's UTF form (with its 2-byte length).</summary>
    public const int StormholdFixedBytes = 340;

    /// <summary>Reads record 1. Trailing bytes are left to the caller, as the game ignores them.</summary>
    /// <exception cref="InvalidDataException">The record ends before its last field.</exception>
    public static TravelsSaveCharacter Read(ref TravelsDataReader reader, BethesdaGame game)
    {
        const int record = 1;
        var open = ImmutableArray.CreateBuilder<TravelsSaveOpenValue>();
        var name = reader.ReadModifiedUtf();
        var afterName = reader.Position;
        var classIndex = reader.ReadInt16();
        var race = reader.ReadInt16();
        var stats = ReadShorts(ref reader, StatCount);
        var eligibilityOffset = reader.Position - afterName;
        var eligible = reader.ReadUInt8();
        var gold = reader.ReadInt32();
        if (game == BethesdaGame.Stormhold)
        {
            open.Add(new TravelsSaveOpenValue(record, eligibilityOffset, unchecked((sbyte)eligible)));
            open.Add(new TravelsSaveOpenValue(record, eligibilityOffset + 1, gold));
        }
        var attributes = ReadShorts(ref reader, 2 * AttributeCount);
        var magickaMultiplier = reader.ReadInt16();
        open.Add(new TravelsSaveOpenValue(record, reader.Position - afterName, reader.ReadInt16())); // class column 11
        open.Add(new TravelsSaveOpenValue(record, reader.Position - afterName, reader.ReadInt16())); // class column 12
        var skills = ReadShorts(ref reader, SkillCount * ValuesPerSkill);
        var inventoryCount = reader.ReadInt8();
        var items = ReadSignedBytes(ref reader, InventorySlots);
        var values = ImmutableArray.CreateBuilder<int>(InventorySlots);
        for (var slot = 0; slot < InventorySlots; slot++)
        {
            values.Add(reader.ReadInt32());
        }

        var equipment = ReadSignedBytes(ref reader, EquipmentSlots);
        var spellMask = reader.ReadInt32();
        var readiedSpell = reader.ReadInt8();
        var giftPoints = reader.ReadInt16();
        var rumorOffset = reader.Position - afterName;
        var rumorStage = reader.ReadInt16();
        short announced = 0;
        if (game == BethesdaGame.Stormhold)
        {
            open.Add(new TravelsSaveOpenValue(record, rumorOffset, rumorStage));
            announced = reader.ReadInt16();
        }
        var ailments = reader.ReadUInt8();
        var ailmentTimes = ReadShorts(ref reader, TimedAilments.Length);
        open.Add(new TravelsSaveOpenValue(record, reader.Position - afterName, reader.ReadInt8()));
        var place = ReadPlace(ref reader);
        var remembered = ReadPlace(ref reader);
        var spellBytes = ReadSignedBytes(ref reader, SpellCount);
        var target = reader.ReadInt16();
        DawnstarSaveProgress? dawnstar = null;
        if (game == BethesdaGame.Dawnstar)
        {
            dawnstar = new(eligible, gold, rumorStage, reader.ReadInt16(), reader.ReadUInt8() != 0,
                reader.ReadUInt8() != 0, reader.ReadUInt8() != 0, reader.ReadUInt8(),
                [.. reader.ReadBytes(12)]);
        }
        else
        {
            open.Add(new TravelsSaveOpenValue(record, reader.Position - afterName, reader.ReadInt16()));
            for (var flag = 0; flag < 3; flag++)
            {
                open.Add(new TravelsSaveOpenValue(record, reader.Position - afterName, reader.ReadInt8()));
            }
        }

        return new TravelsSaveCharacter(name, classIndex, race, stats, attributes, magickaMultiplier, skills,
            inventoryCount, items, values.MoveToImmutable(), equipment, spellMask, readiedSpell, giftPoints, announced,
            ailments, ailmentTimes, place, remembered, spellBytes, target, open.ToImmutable()) { Dawnstar = dawnstar };
    }

    private static TravelsSavePlace ReadPlace(ref TravelsDataReader reader) =>
        new(reader.ReadInt8(), reader.ReadInt8(), reader.ReadInt8(), reader.ReadInt8());

    internal static ImmutableArray<short> ReadShorts(ref TravelsDataReader reader, int count)
    {
        var values = ImmutableArray.CreateBuilder<short>(count);
        for (var i = 0; i < count; i++)
        {
            values.Add(reader.ReadInt16());
        }

        return values.MoveToImmutable();
    }

    private static ImmutableArray<sbyte> ReadSignedBytes(ref TravelsDataReader reader, int count)
    {
        var values = ImmutableArray.CreateBuilder<sbyte>(count);
        for (var i = 0; i < count; i++)
        {
            values.Add(reader.ReadInt8());
        }

        return values.MoveToImmutable();
    }
}

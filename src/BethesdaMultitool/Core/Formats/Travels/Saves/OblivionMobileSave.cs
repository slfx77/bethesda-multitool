using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     An Oblivion mobile saved game (The Elder Scrolls Travels: Oblivion, J2ME): record 1 of the MIDP record store
///     <c>ESO</c>, BIG-endian throughout (Java <c>DataOutputStream</c>). One slot: the game adds record 1 to an empty
///     store and overwrites it after that, and it never reads another record. Every build (English 2006-7-14 and
///     2006-9-8, China 2007-9-10, 2007-9-20 and 2007-12-4) writes the same layout; only the sense of the sound byte
///     differs (<see cref="OblivionMobileSaveBuild" />). Clean room: the layout comes from the written specification of
///     the game's save and load paths, never from its code.
///     <list type="table">
///         <item><term>0</term><description>three key bindings (Quick Health, Quick Magicka, Toggle Attack), signed bytes</description></item>
///         <item><term>3</term><description>the sound setting</description></item>
///         <item><term>4</term><description>1 when a game follows; any other value ends the record</description></item>
///         <item><term>5</term><description>the level script's path: a signed length byte, then that many bytes</description></item>
///         <item><term>6 + n</term><description>the player (<see cref="OblivionMobileSavePlayer" />), then a signed item count and two bytes per item</description></item>
///     </list>
///     A record is 5 bytes without a game, else 36 + n + m + 2k (n and m the two path lengths, k the item count). A
///     length byte of 128 or more is negative when the game reads it and fails the load; this reader fails the same
///     way. An item count of 128 or more is negative too, but the game then loads an empty inventory, so the stored
///     entries are kept and marked as not loaded. Bytes after the record's last field are reported, not hidden.
/// </summary>
/// <param name="Store">The store as its container lists it.</param>
/// <param name="QuickHealthKey">The key bound to Quick Health: a key code, or a game action code when negative.</param>
/// <param name="QuickMagickaKey">The key bound to Quick Magicka.</param>
/// <param name="ToggleAttackKey">The key bound to Toggle Attack.</param>
/// <param name="Sound">The sound byte as stored; its meaning depends on the build.</param>
/// <param name="GamePresent">The game byte as stored: only 1 means a game follows.</param>
/// <param name="Game">The saved game, or null when the record holds only the settings.</param>
/// <param name="TrailingBytes">Bytes after the record's last field.</param>
/// <param name="OtherRecordIds">Records the store lists besides record 1, which the game never reads.</param>
internal sealed record OblivionMobileSave(
    J2meRecordStoreInfo Store,
    sbyte QuickHealthKey,
    sbyte QuickMagickaKey,
    sbyte ToggleAttackKey,
    byte Sound,
    byte GamePresent,
    OblivionMobileSaveGame? Game,
    int TrailingBytes,
    ImmutableArray<int> OtherRecordIds)
{
    /// <summary>The store the game saves to, in every build.</summary>
    public const string StoreName = "ESO";

    /// <summary>The one record the game reads and writes.</summary>
    public const int RecordId = 1;

    /// <summary>The key bindings, the sound byte and the game byte.</summary>
    public const int HeaderLength = 5;

    /// <summary>The game byte's value when a game follows.</summary>
    public const byte GameFollows = 1;

    /// <summary>The name the English builds give the player on load; the save stores no name.</summary>
    public const string EnglishPlayerName = "Champion";

    /// <summary>The name the China builds give the player on load (U+52C7 U+8005).</summary>
    public const string ChinaPlayerName = "勇者";

    /// <summary>An item count from this value up is negative when the game reads it: the game loads no items.</summary>
    public const int FirstUnloadedItemCount = 128;

    /// <summary>The FreeJ2ME-Plus suite names (the first field of <c>MIDlet-1</c>) of the English builds.</summary>
    public static ImmutableArray<string> EnglishSuites { get; } = ["Elder Scrolls"];

    /// <summary>The FreeJ2ME-Plus suite names of the China builds: 2007-9-10 and 2007-9-20, then 2007-12-4.</summary>
    public static ImmutableArray<string> ChinaSuites { get; } = ["上古卷轴IV湮灭", "SGJZIVYM"];

    /// <summary>The build a store's suite name (its FreeJ2ME-Plus owner or suite folder) names.</summary>
    public static OblivionMobileSaveBuild BuildOfSuite(string? suite) => suite switch
    {
        { } name when EnglishSuites.Contains(name, StringComparer.Ordinal) => OblivionMobileSaveBuild.English,
        { } name when ChinaSuites.Contains(name, StringComparer.Ordinal) => OblivionMobileSaveBuild.China,
        _ => OblivionMobileSaveBuild.Unknown
    };

    /// <summary>Whether the sound byte means sound on in <paramref name="build" />, or null for an unknown build.</summary>
    public bool? SoundOn(OblivionMobileSaveBuild build) => build switch
    {
        OblivionMobileSaveBuild.English => Sound == 1,
        OblivionMobileSaveBuild.China => Sound == 0,
        _ => null
    };

    /// <summary>Decodes a save store.</summary>
    /// <exception cref="InvalidDataException">
    ///     The store has no record 1, or the record ends before its fields or holds a negative length: a record the game
    ///     would fail to load.
    /// </exception>
    public static OblivionMobileSave Parse(J2meRecordStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var info = store.Info;
        if (!store.Records.TryGetValue(RecordId, out var record))
        {
            throw new InvalidDataException(
                $"Store '{info.Name}' has no record {RecordId}, the only record the game reads. The game would show no " +
                "saved game.");
        }

        var name = $"store '{info.Name}' record {RecordId}";
        var reader = new TravelsDataReader(record, name);
        var quickHealth = reader.ReadInt8();
        var quickMagicka = reader.ReadInt8();
        var toggleAttack = reader.ReadInt8();
        var sound = reader.ReadUInt8();
        var gamePresent = reader.ReadUInt8();
        OblivionMobileSaveGame? game = null;
        if (gamePresent == GameFollows)
        {
            var script = ReadPath(ref reader, name, "the level script's path");
            var player = OblivionMobileSavePlayer.Read(ref reader, name);
            game = ReadItems(ref reader, name, script, player);
        }

        var others = info.Ids.Where(id => id != RecordId).ToImmutableArray();
        return new OblivionMobileSave(info, quickHealth, quickMagicka, toggleAttack, sound, gamePresent, game,
            reader.Remaining, others);
    }

    /// <summary>
    ///     A path as the game reads it: a signed length byte, then that many bytes in the handset's charset. Every path
    ///     the game writes is ASCII, so ASCII shows as itself and any other byte as <c>\xNN</c> rather than a guessed
    ///     character; the field offsets that follow are the loader's either way, since it too takes that many bytes.
    /// </summary>
    internal static string ReadPath(ref TravelsDataReader reader, string name, string what)
    {
        var length = reader.ReadInt8();
        if (length < 0)
        {
            throw new InvalidDataException(
                $"'{name}': the length byte of {what} reads {length.ToString(CultureInfo.InvariantCulture)} (stored " +
                $"{((byte)length).ToString(CultureInfo.InvariantCulture)}), negative as the game reads it: the game " +
                "would fail to load this save.");
        }

        var bytes = reader.ReadBytes(length);
        var text = new StringBuilder(bytes.Length);
        foreach (var value in bytes)
        {
            if (value is >= 0x20 and <= 0x7E)
            {
                text.Append((char)value);
            }
            else
            {
                text.Append(CultureInfo.InvariantCulture, $"\\x{value:X2}");
            }
        }

        return text.ToString();
    }

    private static OblivionMobileSaveGame ReadItems(
        ref TravelsDataReader reader, string name, string script, OblivionMobileSavePlayer player)
    {
        var count = reader.ReadUInt8();
        var loaded = count < FirstUnloadedItemCount;

        // A count the game reads as negative loads no items, so the game reads nothing more and a short record still
        // loads: the entries that are there are kept, whole pairs only.
        var stored = loaded ? count : Math.Min(count, reader.Remaining / OblivionMobileSaveItem.Length);
        if (loaded && stored * OblivionMobileSaveItem.Length > reader.Remaining)
        {
            throw new InvalidDataException(
                $"'{name}': {count.ToString(CultureInfo.InvariantCulture)} items of " +
                $"{OblivionMobileSaveItem.Length.ToString(CultureInfo.InvariantCulture)} bytes do not fit the " +
                $"{reader.Remaining.ToString(CultureInfo.InvariantCulture)} bytes after the count: the game would " +
                "fail to load this save.");
        }

        var items = ImmutableArray.CreateBuilder<OblivionMobileSaveItem>(stored);
        for (var i = 0; i < stored; i++)
        {
            items.Add(new OblivionMobileSaveItem(reader.ReadUInt8(), reader.ReadUInt8()));
        }

        return new OblivionMobileSaveGame(script, player, count, items.MoveToImmutable());
    }
}

/// <summary>Which builds' rules a save is read by: only the sound byte's sense differs.</summary>
internal enum OblivionMobileSaveBuild
{
    /// <summary>Not known: neither the install nor the store's suite names the build.</summary>
    Unknown,

    /// <summary>2006-7-14 and 2006-9-8: sound byte 1 is on. These builds offer no sound setting and write 0.</summary>
    English,

    /// <summary>2007-9-10, 2007-9-20 and 2007-12-4: sound byte 0 is on (written inverted).</summary>
    China
}

/// <summary>The part of a save that follows a game byte of 1.</summary>
/// <param name="ScriptPath">The script current when the game saved, replayed from its first label on load.</param>
/// <param name="Player">The player's actor record.</param>
/// <param name="StoredItemCount">The item count byte as stored.</param>
/// <param name="Items">The inventory entries the record holds, in inventory order.</param>
internal sealed record OblivionMobileSaveGame(
    string ScriptPath,
    OblivionMobileSavePlayer Player,
    byte StoredItemCount,
    ImmutableArray<OblivionMobileSaveItem> Items)
{
    /// <summary>Whether the game loads the items: a count of 128 or more is negative as it reads it, and loads none.</summary>
    public bool ItemsLoaded => StoredItemCount < OblivionMobileSave.FirstUnloadedItemCount;
}

/// <summary>
///     The player's actor record, each field as the loader rebuilds it. The level and the equipped weapon are stored as
///     two bytes of which the loader keeps the low one as a signed byte; experience is an unsigned 24-bit number and gold
///     an unsigned 16-bit one; the rest are signed. Not stored: the name, Personality, health and magicka, the position,
///     the quick potions and the spells.
/// </summary>
/// <param name="SlotPlusOne">The actor slot plus one: 1 for the player.</param>
/// <param name="ClassRow">The class row, 1 to 8.</param>
/// <param name="Experience">Total experience.</param>
/// <param name="LevelWord">The level's two stored bytes.</param>
/// <param name="Strength">Strength as stored; the stats screen shows three times it.</param>
/// <param name="Intelligence">Intelligence as stored.</param>
/// <param name="Agility">Agility as stored.</param>
/// <param name="MovementSpeed">Walking speed in world units per second; not the stats screen's Speed.</param>
/// <param name="Endurance">Endurance as stored.</param>
/// <param name="Willpower">Willpower as stored.</param>
/// <param name="WeaponWord">The equipped weapon row's two stored bytes.</param>
/// <param name="DetectionRange">The distance at which the actor notices a target.</param>
/// <param name="AttackRange">The reach of an attack.</param>
/// <param name="Team">The team, compared between actors to decide who is hostile.</param>
/// <param name="Gold">Gold carried.</param>
/// <param name="SpriteSet">The sprite set's path.</param>
internal sealed record OblivionMobileSavePlayer(
    sbyte SlotPlusOne,
    sbyte ClassRow,
    int Experience,
    ushort LevelWord,
    short Strength,
    short Intelligence,
    short Agility,
    short MovementSpeed,
    short Endurance,
    short Willpower,
    ushort WeaponWord,
    short DetectionRange,
    short AttackRange,
    sbyte Team,
    ushort Gold,
    string SpriteSet)
{
    /// <summary>The level as the loader keeps it: the low stored byte, signed.</summary>
    public sbyte Level => (sbyte)(LevelWord & 0xFF);

    /// <summary>The equipped weapon row as the loader keeps it; 0 is none.</summary>
    public sbyte WeaponRow => (sbyte)(WeaponWord & 0xFF);

    /// <summary>Whether a two-byte field's high byte is the sign fill the game writes for its low byte.</summary>
    public static bool HasSignFill(ushort word) => (word >> 8) == ((word & 0x80) != 0 ? 0xFF : 0x00);

    internal static OblivionMobileSavePlayer Read(ref TravelsDataReader reader, string name)
    {
        var slot = reader.ReadInt8();
        var classRow = reader.ReadInt8();
        var experience = (reader.ReadUInt8() << 16) | (reader.ReadUInt8() << 8) | reader.ReadUInt8();
        var level = reader.ReadUInt16();
        var strength = reader.ReadInt16();
        var intelligence = reader.ReadInt16();
        var agility = reader.ReadInt16();
        var speed = reader.ReadInt16();
        var endurance = reader.ReadInt16();
        var willpower = reader.ReadInt16();
        var weapon = reader.ReadUInt16();
        var detection = reader.ReadInt16();
        var attack = reader.ReadInt16();
        var team = reader.ReadInt8();
        var gold = reader.ReadUInt16();
        var spriteSet = OblivionMobileSave.ReadPath(ref reader, name, "the sprite set's path");
        return new OblivionMobileSavePlayer(slot, classRow, experience, level, strength, intelligence, agility, speed,
            endurance, willpower, weapon, detection, attack, team, gold, spriteSet);
    }
}

/// <summary>One inventory entry: a flags-and-category byte and a row.</summary>
/// <param name="High">Bit 7 set when equipped; bits 0 to 6 the category (0 weapon, 1 armor, 2 potion).</param>
/// <param name="Row">The row in that category's table.</param>
internal readonly record struct OblivionMobileSaveItem(byte High, byte Row)
{
    /// <summary>Bytes per entry.</summary>
    public const int Length = 2;

    /// <summary>Whether the entry is equipped (forced on when the game loads it).</summary>
    public bool Equipped => (High & 0x80) != 0;

    /// <summary>The category: 0 weapon, 1 armor, 2 potion.</summary>
    public int Category => High & 0x7F;
}

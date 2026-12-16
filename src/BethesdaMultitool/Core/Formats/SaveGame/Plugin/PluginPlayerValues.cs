using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     The player's actor values, skills and perks, which a Skyrim or Fallout 4 save keeps in the player's placed
///     reference.
///     <para>
///         They stand behind parts this reader does not read (the active effects and what the player was doing), so
///         each is found by a mark of its own. Actor values: four groups of a uint32 3 and three floats, the changes
///         of health, magicka or action points, stamina, and voice points or rads; then a list of values with their
///         bases and a list of values with their three changes. Skills: the two experience numbers of the save's
///         header, a uint32 18 and the skills. Perks: a list of perks with their ranks, directly followed by a
///         shorter list of the same perks.
///     </para>
///     <para>
///         Measured December 16, 2026 on 218 saves (15 original Skyrim, 146 in Special Edition's folder, 57 Fallout
///         4): the first and the last mark occur exactly once in every save, every ID in the list of perks is a PERK
///         record, and in 160 Skyrim saves it is also the list that an unbroken read from the skills on reaches. One
///         Skyrim save at level 1 holds no skills.
///     </para>
/// </summary>
internal sealed class PluginPlayerValues
{
    private const int GroupCount = 4;
    private const int GroupBytes = 16;
    private const int SkillCount = 18;
    private const int PerkBytes = 4;
    private const int RecordBytes = 3;
    private const byte HighestRank = 99;

    /// <summary>Health, magicka or action points, stamina, voice points or rads: the same numbers in both.</summary>
    private static readonly uint[] GroupValues = [24, 25, 26, 37];

    private readonly byte[] _data;
    private readonly bool _isSkyrim;

    private PluginPlayerValues(byte[] data, bool isSkyrim, float experience, float nextLevelExperience)
    {
        (_data, _isSkyrim) = (data, isSkyrim);
        var start = FindGroups();
        var reader = new PluginSaveReader(data, Math.Max(start, 0));
        ActorValues = start < 0 ? [] : ReadActorValues(reader);
        Skills = isSkyrim ? ReadSkills(experience, nextLevelExperience) : [];
        Perks = start < 0 ? [] : FindPerks(reader.Position);
    }

    /// <summary>The values the save states, the four with a group of their own first.</summary>
    public IReadOnlyList<PluginActorValue> ActorValues { get; }

    /// <summary>The 18 skills; Skyrim only.</summary>
    public IReadOnlyList<PluginSkill> Skills { get; }

    /// <summary>The perks, those the game gives without a choice included.</summary>
    public IReadOnlyList<PluginSavedPerk> Perks { get; }

    /// <summary>Reads the decompressed data of the player's reference.</summary>
    /// <param name="data">The changed record's data.</param>
    /// <param name="isSkyrim">Skyrim, not Fallout 4.</param>
    /// <param name="experience">The experience the save's header states.</param>
    /// <param name="nextLevelExperience">The experience the next level takes, from the same header.</param>
    public static PluginPlayerValues Read(byte[] data, bool isSkyrim, float experience, float nextLevelExperience) =>
        new(data, isSkyrim, experience, nextLevelExperience);

    private int FindGroups()
    {
        for (var start = 0; start + GroupCount * GroupBytes < _data.Length; start++)
        {
            if (UInt32(start) == 3 && UInt32(start + GroupBytes) == 3 && UInt32(start + 2 * GroupBytes) == 3 &&
                UInt32(start + 3 * GroupBytes) == 3)
            {
                return start;
            }
        }

        return -1;
    }

    private List<PluginActorValue> ReadActorValues(PluginSaveReader reader)
    {
        var changes = new Dictionary<Key, Vector3>();
        foreach (var number in GroupValues)
        {
            reader.UInt32();
            changes[new Key(number, _isSkyrim ? null : Engine(number))] = reader.Vector();
        }

        var bases = new Dictionary<Key, float>();
        foreach (var (value, stored) in reader.List(item => (ReadKey(item), item.Single())))
        {
            bases[value] = stored;
        }

        foreach (var (value, change) in reader.List(item => (ReadKey(item), item.Vector())))
        {
            changes[value] = change;
        }

        return
        [
            .. changes.Keys.Union(bases.Keys).Select(value => new PluginActorValue(
                value.Number is { } number ? PluginActorValueNames.Find(_isSkyrim, number) : null, value.Record,
                bases.TryGetValue(value, out var found) ? found : null, changes.GetValueOrDefault(value)))
        ];
    }

    /// <summary>Skyrim names a value by its number, stored negative above 127; Fallout 4 by its record.</summary>
    private Key ReadKey(PluginSaveReader reader)
    {
        if (_isSkyrim)
        {
            return new Key((byte)reader.Int32(), null);
        }

        var record = reader.Record();
        return new Key(record.Type == SaveRefIdType.Default && record.Value >= PluginActorValueNames.FirstRecord
            ? record.Value - PluginActorValueNames.FirstRecord
            : null, record);
    }

    private static SaveRefId Engine(uint number) =>
        new(((uint)SaveRefIdType.Default << 22) | (PluginActorValueNames.FirstRecord + number));

    private List<PluginSkill> ReadSkills(float experience, float nextLevelExperience)
    {
        Span<byte> mark = stackalloc byte[3 * sizeof(uint)];
        BinaryPrimitives.WriteSingleLittleEndian(mark, experience);
        BinaryPrimitives.WriteSingleLittleEndian(mark[sizeof(float)..], nextLevelExperience);
        BinaryPrimitives.WriteUInt32LittleEndian(mark[(2 * sizeof(float))..], SkillCount);
        var start = _data.AsSpan().IndexOf(mark);
        return start < 0
            ? []
            : new PluginSaveReader(_data, start + mark.Length).List(SkillCount, item =>
                new PluginSkill(item.Single(), item.Single(), item.Single(), item.UInt32()));
    }

    /// <summary>The longest list of perks behind <paramref name="from" /> that a second list repeats in part.</summary>
    private List<PluginSavedPerk> FindPerks(int from)
    {
        List<PluginSavedPerk> perks = [];
        for (var start = from; start + sizeof(uint) < _data.Length; start++)
        {
            if (ReadPerks(new PluginSaveReader(_data, start)) is { } found && found.Count > perks.Count)
            {
                perks = found;
            }
        }

        return [.. perks.Where(perk => !perk.Record.IsNull)];
    }

    /// <summary>The perks at the reader's place, or null when the two lists do not stand there.</summary>
    private static List<PluginSavedPerk>? ReadPerks(PluginSaveReader reader)
    {
        var count = reader.Count();
        if (count < 2 || (long)count * PerkBytes + sizeof(uint) > reader.Left)
        {
            return null;
        }

        var perks = new List<PluginSavedPerk>();
        for (var index = 0; index < count; index++)
        {
            var perk = new PluginSavedPerk(reader.Record(), reader.Byte());
            if (perk.Rank is 0 or > HighestRank)
            {
                return null;
            }

            perks.Add(perk);
        }

        var repeated = reader.Count();
        if (repeated < 2 || repeated > count || (long)repeated * RecordBytes > reader.Left)
        {
            return null;
        }

        var records = perks.Select(perk => perk.Record).ToHashSet();
        return reader.List(repeated, item => item.Record()).TrueForAll(records.Remove) ? perks : null;
    }

    private uint UInt32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at));

    /// <summary>What names a value: its number when it is the game's own, and in Fallout 4 its record.</summary>
    private readonly record struct Key(uint? Number, SaveRefId? Record);
}

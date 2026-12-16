namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>An entry of the player's journal: the quest, its stage, and which of the quest's texts, counted from 0.</summary>
internal readonly record struct OblivionJournalEntry(uint Quest, byte Stage, byte Entry);

/// <summary>A class the player made: two attributes, the specialization, seven major skills, and its words.</summary>
/// <param name="Attributes">The favored attributes by their actor value.</param>
/// <param name="Specialization">0 combat, 1 magic, 2 stealth.</param>
/// <param name="Skills">The major skills by their actor value.</param>
internal sealed record OblivionCustomClass(uint[] Attributes, uint Specialization, uint[] Skills, string Name,
    string Description);

/// <summary>
///     The player's reference (record 14): changes of all 72 actor values, what every actor has, then the player's own
///     values and lists. The order is that of the game's own writer (<c>PlayerCharacter::SaveGame</c>).
/// </summary>
internal sealed class OblivionSavedPlayer
{
    public const uint Reference = 0x14;

    /// <summary>The player's base record, which holds the attributes and skills without any change.</summary>
    public const uint Base = 7;

    public const int StatisticCount = 34;

    private const int FaceValueCount = 130;
    private const uint CustomClassRecord = 0x00022843;
    private const uint AnimationFlag = 1 << 25;
    private const byte LastMinorWithoutExpansionBounty = 0x7D;
    private const byte LastMinorWithoutLevelProgress = 0x7E;

    private OblivionSavedPlayer(OblivionSaveReader reader, uint flags, byte minorVersion)
    {
        var place = OblivionPlace.Read(reader, flags);
        (Magic, Script, Damage) = (Values(), Values(), Values());

        // The game keeps the damage of these three apart and never uses the table's own.
        foreach (var value in (int[])[OblivionActorValues.Health, OblivionActorValues.Magicka, OblivionActorValues.Fatigue])
        {
            Damage[value] = reader.Single();
        }

        Actor = OblivionSavedReference.ReadPlayer(reader, flags, place);
        if ((flags & AnimationFlag) != 0)
        {
            reader.SkipShortBlock();
        }

        reader.Take(69);
        SkillAdvances = reader.UInt32();
        reader.Take(12);
        (Fame, Infamy) = (reader.UInt32(), reader.UInt32());
        reader.Take(4);
        PlayedTime = TimeSpan.FromMilliseconds(reader.UInt32());
        reader.Take(1);
        Statistics = [.. reader.List(StatisticCount, item => item.Int32())];
        reader.Take(18);
        reader.Take(sizeof(float) * reader.Byte());
        reader.Take(2 + 4 + 4 + 1 + 4 + 4);
        reader.Id();
        Birthsign = reader.Id();
        reader.Take(13 * sizeof(uint));
        reader.Ids();
        reader.Id();
        reader.ShortList(item => (item.Id(), item.Byte()));
        reader.Ids();
        Effects = OblivionActiveEffect.ReadList(reader);
        SkillUse = reader.Singles(OblivionActorValues.SkillCount);
        AttributeUses = reader.LongList(item => item.Take(OblivionActorValues.AttributeCount).ToArray());
        reader.Take(3 + sizeof(uint) * OblivionActorValues.SkillCount + 9);
        Topics = reader.Ids();
        Journal = reader.ShortList(item => new OblivionJournalEntry(item.Id(), item.Byte(), item.Byte()));
        KnownEffects = reader.LongList(item => System.Text.Encoding.ASCII.GetString(item.Take(4)));
        Face = reader.Singles(FaceValueCount);
        (Race, Hair, Eyes) = (reader.Id(), reader.Id(), reader.Id());
        (HairLength, HairColor, IsFemale) = (reader.Single(), reader.UInt32(), reader.Byte() != 0);
        Name = reader.ByteText();
        Class = reader.Id();
        if (Class == CustomClassRecord)
        {
            CustomClass = ReadClass(reader);
        }

        reader.Id();
        if (minorVersion > LastMinorWithoutExpansionBounty)
        {
            reader.Take(5);
        }

        if (minorVersion > LastMinorWithoutLevelProgress)
        {
            LevelProgress = reader.Single();
        }

        IsWhole = reader.Left == 0;

        float[] Values() => reader.Singles(OblivionActorValues.Count);
    }

    /// <summary>Where the player stands, what the player carries, and the extra data.</summary>
    public OblivionSavedReference Actor { get; }

    /// <summary>What spells and worn items add to each actor value.</summary>
    public float[] Magic { get; }

    /// <summary>What scripts add to each actor value.</summary>
    public float[] Script { get; }

    /// <summary>What damage takes from each actor value, as a number below 0.</summary>
    public float[] Damage { get; }

    /// <summary>How many skill points the player has gained.</summary>
    public uint SkillAdvances { get; }

    public uint Fame { get; }

    public uint Infamy { get; }

    public TimeSpan PlayedTime { get; }

    /// <summary>The numbers of the statistics page, in the order of <see cref="OblivionActorValues.Statistics" />.</summary>
    public int[] Statistics { get; }

    public uint Birthsign { get; }

    public List<OblivionActiveEffect> Effects { get; }

    /// <summary>The use of each skill since it last rose.</summary>
    public float[] SkillUse { get; }

    /// <summary>For each level to come, the next one first, how many skill points count for each attribute.</summary>
    public List<byte[]> AttributeUses { get; }

    /// <summary>The topics the player can ask about.</summary>
    public List<uint> Topics { get; }

    public List<OblivionJournalEntry> Journal { get; }

    /// <summary>The magic effects the player knows, by their four-letter codes.</summary>
    public List<string> KnownEffects { get; }

    /// <summary>The FaceGen values: 50 and 30 for the shape, then 50 for the skin.</summary>
    public float[] Face { get; }

    public uint Race { get; }

    public uint Hair { get; }

    public uint Eyes { get; }

    public float HairLength { get; }

    /// <summary>Red in the lowest byte.</summary>
    public uint HairColor { get; }

    public bool IsFemale { get; }

    public string Name { get; }

    public uint Class { get; }

    /// <summary>The class's values when the player made it.</summary>
    public OblivionCustomClass? CustomClass { get; }

    /// <summary>Oblivion Remastered: the progress toward the next level.</summary>
    public float? LevelProgress { get; }

    /// <summary>Whether the reading ended at the record's last byte.</summary>
    public bool IsWhole { get; }

    public static OblivionSavedPlayer Read(OblivionSaveReader reader, uint flags, byte minorVersion) =>
        new(reader, flags, minorVersion);

    private static OblivionCustomClass ReadClass(OblivionSaveReader reader)
    {
        var attributes = Numbers(2);
        var specialization = reader.UInt32();
        var skills = Numbers(7);
        reader.Take(3 * sizeof(uint));
        return new OblivionCustomClass(attributes, specialization, skills, reader.ByteText(), reader.ByteText());

        uint[] Numbers(int count) => [.. reader.List(count, item => item.UInt32())];
    }
}

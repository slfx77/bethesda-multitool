namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>What a save changes about the record of a person (NPC_) or creature (CREA), in the order it is stored.</summary>
internal sealed record OblivionSavedActorBase
{
    private const uint FormFlagsFlag = 1 << 0;
    private const uint HealthFlag = 1 << 2;
    private const uint AttributesFlag = 1 << 3;
    private const uint GeneralFlag = 1 << 4;
    private const uint SpellsFlag = 1 << 5;
    private const uint FactionsFlag = 1 << 6;
    private const uint NameFlag = 1 << 7;
    private const uint AiFlag = 1 << 8;
    private const uint SkillsFlag = 1 << 9;
    private const uint CombatStyleFlag = 1 << 10;
    private const uint ValuesFlag = 1 << 28;
    private const int AttributeCount = 8;
    private const int SkillCount = 21;

    /// <summary>The eight attributes without what a spell or an item adds, from Strength to Luck.</summary>
    public byte[]? Attributes { get; private init; }

    /// <summary>The record's general values: flags, magicka, fatigue, gold, level and the two level limits.</summary>
    public (uint Flags, ushort Magicka, ushort Fatigue, ushort Gold, short Level)? General { get; private init; }

    public List<(uint Faction, sbyte Rank)>? Factions { get; private init; }

    public List<uint>? Spells { get; private init; }

    public uint? Health { get; private init; }

    public string? Name { get; private init; }

    /// <summary>The 21 skills without what a spell or an item adds, from Armorer to Speechcraft.</summary>
    public byte[]? Skills { get; private init; }

    public static OblivionSavedActorBase Read(OblivionSaveReader reader, uint flags, bool isPerson)
    {
        if (Has(FormFlagsFlag))
        {
            reader.UInt32();
        }

        var attributes = Has(AttributesFlag) ? reader.Take(AttributeCount).ToArray() : null;
        (uint, ushort, ushort, ushort, short)? general = null;
        if (Has(GeneralFlag))
        {
            general = (reader.UInt32(), reader.UInt16(), reader.UInt16(), reader.UInt16(), reader.Int16());
            reader.Take(2 * sizeof(ushort));
        }

        var factions = Has(FactionsFlag) ? reader.ShortList(item => (item.Id(), (sbyte)item.Byte())) : null;
        var spells = Has(SpellsFlag) ? reader.Ids() : null;
        if (Has(AiFlag))
        {
            reader.Take(4);
        }

        uint? health = Has(HealthFlag) ? reader.UInt32() : null;
        if (Has(ValuesFlag))
        {
            reader.Modifiers();
        }

        var name = Has(NameFlag) ? reader.ByteText() : null;
        var skills = isPerson && Has(SkillsFlag) ? reader.Take(SkillCount).ToArray() : null;
        if (isPerson && Has(CombatStyleFlag))
        {
            reader.Id();
        }

        return new OblivionSavedActorBase
        {
            Attributes = attributes,
            General = general,
            Factions = factions,
            Spells = spells,
            Health = health,
            Name = name,
            Skills = skills
        };

        bool Has(uint flag) => (flags & flag) != 0;
    }
}

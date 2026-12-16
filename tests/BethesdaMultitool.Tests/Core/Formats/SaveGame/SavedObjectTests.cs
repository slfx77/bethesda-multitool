using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Checks placed objects, projectiles, extra data, cells and base records of New Vegas saves. Every record is made
///     up; its layout follows the game's own writer, so a record that is not read to its last byte is read wrongly.
/// </summary>
public class SavedObjectTests
{
    private const byte Object = 0;
    private const byte Character = 1;
    private const byte Creature = 2;
    private const byte Missile = 3;
    private const byte Grenade = 4;
    private const byte Flame = 6;
    private const byte Cell = 7;
    private const byte Quest = 9;
    private const byte Misc = 22;
    private const byte Faction = 34;
    private const byte NavMesh = 36;

    private const byte NoProcess = 0xFF;
    private const byte LowProcess = 3;
    private const byte Worn = 0x16;

    private const uint FormFlags = 0x00000001;
    private const uint Moved = 0x00000002;
    private const uint CellChanged = 0x00000008;
    private const uint EncounterZone = 0x20000000;
    private const uint Detached = 0x40000000;
    private const uint GameOnly = 0x80000000;

    private const string Mobile = "bbbbbbbbnnbbrr";

    private static readonly float[] Vector = [1, 2, 3];

    [Theory]
    [InlineData(Missile, NoProcess, 16, "n")]
    [InlineData(Grenade, NoProcess, 16, "")]
    [InlineData(Grenade, LowProcess, 16, "")]
    [InlineData(Grenade, NoProcess, 48, "")]
    [InlineData(Flame, NoProcess, 48, "ff")]
    public void AProjectileIsReadToItsLastByte(byte type, byte process, int rotation, string end)
    {
        var record = new SaveRecord().Put(process).Put(0x400).List([[(byte)0x74, Id(0xE1A0E)]]).Zeros(Mobile);
        if (process == LowProcess)
        {
            record.Zeros("nnnr").Zeros("bnrnnnbhffrrrrr").List();
        }

        record.Put(0x58104, 1f, 10000f, 1f, 48.5f, 0f, 1f, 0f, 0f, Id(0x4F12), Id(0x14), Id(0), Vector, 0f, (byte)1, 0f);
        record.Put(new Counted(0, rotation)).Put(Vector, 1f, 0f, 0f, 0.75f, -1);
        record.Put((byte)1, Id(0x4330), 1).List([[new Counted(1), Worn]]); // the item it becomes
        record.List([[Vector, Vector, 1, 2, (byte)1, (ushort)3, (ushort)4, Id(0x14)]]).Put((byte)1).Zeros(end);

        var decoded = Decode(type, FormFlags | EncounterZone, record);

        Assert.Equal(48.5f, Value("PROJECTILE_AGE"));
        Assert.Equal(Id(0x14), Value("PROJECTILE_SHOOTER"));
        Assert.Equal(0.75f, Value("PROJECTILE_WEAPON_CONDITION"));
        Assert.Equal(new SaveCarriedItem(Id(0x4330), 1, true, null), Value("PROJECTILE_ITEM"));
        Assert.Single(Field(decoded, "PROJECTILE_IMPACTS").Children!);

        object? Value(string name) => Field(decoded, name).Value;
    }

    [Fact]
    public void AnObjectMadeDuringPlayStatesItsPlaceOnceEvenInAnotherCell()
    {
        byte[] place = [.. SaveRecord.Bytes(Id(0x1234)), .. new byte[24], 0, .. SaveRecord.Bytes(Id(0x4330))];
        var record = new SaveRecord().Put(place, new byte[] { 0x7C }, 0x400);

        var decoded = Decode(Object, FormFlags | Moved | CellChanged, record, new InitialData { DataType = 5 });

        Assert.Equal(["REFR_MOVE", "FORM_FLAGS"], decoded.Fields.Select(field => field.Name));
        Assert.Contains("BaseForm=0x004330", decoded.Fields[0].DisplayValue, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtraDataWithListsIsReadSoTheNextExtraIsFound()
    {
        var fields = new SaveRecord().Put(60f).Zeros("bbbbb").Put(2.5f, 240f).Zeros("nrrrr");
        var record = new SaveRecord().Put(new Counted(9));
        record.Put((byte)0x1A, Id(0)); // no trespass package
        record.Put((byte)0x2B, Vector, Vector, (byte)1, Id(0x9001)); // a door's other side
        record.Put((byte)0x2E, Id(0x9002), Id(0x9003), 0); // from a leveled list, unchanged
        record.Put((byte)0x33, Id(0x9004)).List([[Id(0x15169), (byte)0, new Counted(34),
            new Counted(fields.Data.Length), fields.Data]]);
        record.Put((byte)0x45).List([[12.5f], [13f]]); // hits by friends
        record.Put((byte)0x70, (byte)14).Zeros("nfnr"); // how far a guard package is
        record.Put((byte)0x8B, Vector, Id(0x9005), 2).List([[Vector, Id(0x9005), Vector, Id(0x9006), (byte)1]]);
        record.Put((byte)0x17); // the game writes nothing behind other types
        record.Put(Worn);

        var extras = Field(Decode(Object, GameOnly, record), "EXTRA_DATA").Children!;

        Assert.Equal(
            ["TrespassPackage", "Teleport", "LeveledCreature", "MagicTarget", "FriendHits", "PackageData",
                "FollowerSwimBreadcrumbs", "Extra0x17", "Worn"], extras.Select(extra => extra.DisplayValue));
        Assert.Equal(Id(0x9001), extras[1].Children!.Single(part => part.Name == "Door").Value);
        var effect = Assert.Single(extras[3].Children!.Single(part => part.Name == "Effects").Children!);
        Assert.Equal(new SavedActiveEffect(Id(0x15169), 0, 2.5f, 240, 60), effect.Value);
        Assert.Equal(["12.5000", "13.0000"], extras[4].Children![0].Children!.Select(hit => hit.DisplayValue));
    }

    [Theory]
    [InlineData(Character, "NPC_CLASS")]
    [InlineData(Creature, "CREATURE_SKILLS")]
    public void AnActorFromALeveledListHasChangedPartsOfItsOwnRecord(byte type, string part)
    {
        // Spells (bit 4), then the class of an NPC_ (bit 10) or the three skills of a CREA (bit 9).
        var changed = type == Character ? 0x410 : 0x210;
        var record = new SaveRecord().Put(NoProcess, new Counted(2), (byte)0x2E, Id(0x9002), Id(0x9003), changed)
            .List([[Id(0x15DA)]]).List();
        _ = type == Character ? record.Put(Id(0x9007)) : record.Put((byte)40, (byte)10, (byte)25);
        record.Put((byte)0x5E).List(); // changed factions
        record.Zeros(Mobile).Zeros("nbbbbnbnbbbbbbnnnbbbnnbbnbnbnnnrrr").Zeros("hhbnbnbbvvnbbbbbnnn").Zeros("vrrrnhbbr")
            .Zeros("b").Zeros(type == Character ? "bb" : "");

        var decoded = Decode(type, GameOnly, record);

        var extras = Field(decoded, "ACTOR_EXTRA_DATA").Children!;
        Assert.Equal(["LeveledCreature", "FactionChanges: 0 entries"], extras.Select(extra => extra.DisplayValue));
        Assert.Equal(["OriginalBase", "Template", "ChangedParts", "ACTOR_BASE_SPELLLIST", part],
            extras[0].Children!.Select(child => child.Name));
    }

    [Fact]
    public void AScriptVariableHoldsANumberOrARecord()
    {
        var script = new SaveRecord().List([[1, 2.5], [unchecked((int)0x80000002), Id(0x104C0C)], [7, -1.0]])
            .Zeros("bb").List([[10, 1]]); // the objective behind it
        var decoded = Decode(Quest, 0x60000000, script);

        var variables = Field(decoded, "QUEST_SCRIPT").Children!;
        Assert.Equal(["Var[1]", "Var[2]", "Var[7]"], variables.Select(variable => variable.Name));
        Assert.Equal([2.5, Id(0x104C0C), -1.0], variables.Select(variable => variable.Value));
        Assert.Equal(["2.5", "0x104C0C", "-1"], variables.Select(variable => variable.DisplayValue));
        Assert.Single(Field(decoded, "QUEST_OBJECTIVES").Children!);
    }

    [Fact]
    public void AFactionsRelationsComeBeforeItsFlags()
    {
        var record = new SaveRecord().Put(0x40).List([[Id(0x9008), 0, 2]]).Put(0x101, 3, 4);

        var decoded = Decode(Faction, GameOnly | 7, record);

        Assert.Equal(["FORM_FLAGS", "FACTION_REACTIONS", "FACTION_FLAGS", "FACTION_CRIME_COUNTS"],
            decoded.Fields.Select(field => field.Name));
        Assert.Equal(0x101u, Field(decoded, "FACTION_FLAGS").Value);
        Assert.Equal("Murders=3, Assaults=4", Field(decoded, "FACTION_CRIME_COUNTS").DisplayValue);
    }

    [Theory]
    [InlineData(Misc)]
    [InlineData(NavMesh)]
    public void AnyRecordCanStateItsFormFlags(byte type)
    {
        var decoded = Decode(type, FormFlags, new SaveRecord().Put(0x40000));

        Assert.Equal(0x40000u, Field(decoded, "FORM_FLAGS").Value);
    }

    [Fact]
    public void TheExploredPartOfAnInteriorComesBeforeItsName()
    {
        byte[] corner = [0x3F, 0, 0x3F, 0, .. new byte[28]];
        var record = new SaveRecord().Put(77, (byte)3); // detach time, flags
        record.List([[(byte)0, (byte)0, corner, Pipe], [(byte)0xFF, (byte)1, new byte[32], Pipe]]).Put("Vault 98");

        var decoded = Decode(Cell, Detached | GameOnly | 6, record);

        Assert.Equal(["CELL_DETACHTIME", "CELL_FLAGS", "CELL_SEENDATA", "CELL_FULLNAME"],
            decoded.Fields.Select(field => field.Name));
        var sections = Field(decoded, "CELL_SEENDATA").Children!;
        Assert.Equal(["Section (0, 0)", "Section (-1, 1)"], sections.Select(section => section.Name));
        Assert.Equal(["12 of 256 squares seen", "0 of 256 squares seen"],
            sections.Select(section => section.DisplayValue));
    }

    [Theory]
    [InlineData(0xE0000000, 8)]
    [InlineData(0xD0000000, 10)]
    [InlineData(GameOnly, 0)]
    public void TheExploredPartOfAnExteriorIsOneBlock(uint flags, int place)
    {
        var record = new SaveRecord();
        if (place > 0)
        {
            record.Put(new Counted(0, place));
        }

        byte[] seen = [0xFF, .. new byte[31]];
        var decoded = Decode(Cell, flags, record.Put(seen, Pipe));

        var block = Field(decoded, "CELL_SEENDATA");
        Assert.Equal("8 of 256 squares seen", block.DisplayValue);
        Assert.Equal(seen, Assert.IsType<byte[]>(block.Value));
    }

    private static readonly byte[] Pipe = [0x7C];

    private static SaveRefId Id(uint record) => new(record == 0 ? 0 : 0x400000 | record);

    private static DecodedField Field(DecodedFormData decoded, string name) =>
        decoded.Fields.Single(field => field.Name == name);

    /// <summary>Decodes a record and checks that nothing of it is left.</summary>
    private static DecodedFormData Decode(byte type, uint flags, SaveRecord record, InitialData? initial = null)
    {
        var decoded = ChangedFormDecoder.Decode(
            new ChangedForm
            {
                RefId = Id(0x9000),
                ChangeType = type,
                ChangeFlags = flags,
                Data = record.Data,
                Initial = initial
            }, []);
        Assert.NotNull(decoded);
        Assert.Empty(decoded.Warnings);
        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        Assert.Equal(0, decoded.UndecodedBytes);
        return decoded;
    }
}

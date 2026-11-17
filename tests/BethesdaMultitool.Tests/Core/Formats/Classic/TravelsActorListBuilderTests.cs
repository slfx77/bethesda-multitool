using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Projecting Travels monster records into the classic actor list.
///     <para>
///         The claim worth testing: the stats are every monstersin.dat column in FILE order under the record's field
///         names, and exactly the four columns no code of either game reads (0, 1, 12 and 13) are marked. The names
///         and that set are copied from TestOutput/mobile-20261111/TRV-ACTORS/spec/COLUMNS.md (its Q1 table), not
///         taken from the code under test.
///     </para>
/// </summary>
public sealed class TravelsActorListBuilderTests
{
    private const string Signature = "SMON";

    /// <summary>monstersin.dat's 17 field names in column order.</summary>
    private static readonly string[] ColumnFields =
    [
        "Id", "Family", "SkillAdvantageCap", "AttackChance", "AttackRank", "Damage", "DefenseChance", "DefenseRank",
        "Armor", "MagicResistChance", "MagicRank", "Affliction", "Column12", "Column13", "HitPoints", "DropChance",
        "LootRolls"
    ];

    /// <summary>The fixture's stats as text: column c holds c (column 0 the id, 1); ailment 4 shows its name.</summary>
    private static readonly string[] ColumnValues =
        ["1", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "4 (Troll Thirst)", "12", "13", "14", "15", "16"];

    /// <summary>The columns no code of either game reads.</summary>
    private static readonly string[] NotReadFields = ["Id", "Family", "Column12", "Column13"];

    /// <summary>The two fixture monsters, in source order.</summary>
    private static readonly string[] FixtureNames = ["Skelos", "Gryphon"];

    /// <summary>
    ///     A monster record as the synthesizer writes it: one field per column, column c valued c (column 0 the id),
    ///     except the ailment, 4, with its name beside it. The fields are added in REVERSE column order, so a projection
    ///     that follows the record's own field order lists them backwards; <paramref name="packedStats" /> adds the
    ///     packed field the records carried before.
    /// </summary>
    private static GenericEsmRecord Monster(
        uint id, string name, string? packedStats = null, string signature = Signature)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (packedStats is not null)
        {
            fields["Stats"] = packedStats;
        }

        fields["AfflictionName"] = "Troll Thirst";
        for (var column = ColumnFields.Length - 1; column >= 0; column--)
        {
            fields[ColumnFields[column]] = column switch
            {
                0 => (int)id,
                11 => 4,
                _ => column
            };
        }

        return new GenericEsmRecord
        {
            FormId = 0x52000000 | id,
            RecordType = signature,
            EditorId = "MONSTER_" + name,
            FullName = name,
            Fields = fields
        };
    }

    [Fact]
    public void MonsterRecordsBecomeActorsInSourceOrder()
    {
        var list = TravelsActorListBuilder.Build(
            [Monster(1, "Skelos"), Monster(2, "Gryphon")], Signature, "Stormhold");

        Assert.Equal("Stormhold", list.GameName);
        Assert.Equal(FixtureNames, list.Actors.Select(a => a.Name));
        Assert.Equal("MONSTER_Skelos", list.Actors[0].EditorId);
        Assert.Equal(0x52000001u, list.Actors[0].FormId);
        Assert.Equal("Monster", list.Actors[0].Kind);
    }

    /// <summary>
    ///     Every column in file order under its field name, the ailment with its name beside its number. Near misses:
    ///     the old order (the named columns first); the record's own field order (reversed in the fixture); the ailment
    ///     without its name ("4").
    /// </summary>
    [Fact]
    public void StatsFollowTheFilesColumnOrder()
    {
        var actor = Assert.Single(
            TravelsActorListBuilder.Build([Monster(1, "Skelos")], Signature, "Stormhold").Actors);

        Assert.Equal(ColumnFields, actor.Stats.Select(s => s.Name));
        Assert.Equal(ColumnValues, actor.Stats.Select(s => s.Value));
    }

    /// <summary>
    ///     Exactly the four columns no code of either game reads are marked. Near misses: every column marked read;
    ///     Family marked read; Id and Family marked read as the old named fields were.
    /// </summary>
    [Fact]
    public void ColumnsTheGameNeverReadsAreMarked()
    {
        var actor = Assert.Single(
            TravelsActorListBuilder.Build([Monster(1, "Skelos")], Signature, "Stormhold").Actors);

        Assert.Equal(NotReadFields, actor.Stats.Where(s => !s.IsNamed).Select(s => s.Name));
    }

    [Fact]
    public void ValuesAreFormattedInvariantly()
    {
        var actor = Assert.Single(
            TravelsActorListBuilder.Build([Monster(3, "Rat")], Signature, "Stormhold").Actors);

        Assert.Equal("14", actor.Stats.Single(s => s.Name == "HitPoints").Value);
        Assert.Equal("3", actor.Stats.Single(s => s.Name == "Id").Value);
    }

    [Fact]
    public void RecordsOfOtherSignaturesAreIgnored()
    {
        var list = TravelsActorListBuilder.Build(
            [Monster(1, "Kept"), Monster(2, "Dropped", signature: "SITM")], Signature, "Stormhold");

        Assert.Equal("Kept", Assert.Single(list.Actors).Name);
    }

    /// <summary>
    ///     The packed field the records carried before is no column: a record that still holds it lists the 17 columns
    ///     and nothing else. The old projection added "Stat 0" to "Stat 2" for it.
    /// </summary>
    [Fact]
    public void ThePackedStatsFieldIsNotListed()
    {
        var actor = Assert.Single(
            TravelsActorListBuilder.Build([Monster(1, "Skelos", "7, 8, 9")], Signature, "Stormhold").Actors);

        Assert.Equal(ColumnFields, actor.Stats.Select(s => s.Name));
    }

    /// <summary>An ailment of 0 has no name in the record: the stat shows the number alone, marked read.</summary>
    [Fact]
    public void AnAilmentWithoutANameShowsItsNumber()
    {
        var record = new GenericEsmRecord
        {
            FormId = 2,
            RecordType = Signature,
            EditorId = "MONSTER_Calm",
            FullName = "Calm",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Affliction"] = 0 }
        };

        var actor = Assert.Single(TravelsActorListBuilder.Build([record], Signature, "Stormhold").Actors);

        var stat = Assert.Single(actor.Stats);
        Assert.Equal("Affliction", stat.Name);
        Assert.Equal("0", stat.Value);
        Assert.True(stat.IsNamed);
    }

    /// <summary>A record missing a named field omits that column rather than inventing a zero.</summary>
    [Fact]
    public void AMissingNamedFieldIsOmittedNotZeroed()
    {
        var record = new GenericEsmRecord
        {
            FormId = 1,
            RecordType = Signature,
            EditorId = "MONSTER_Partial",
            FullName = "Partial",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = 1 }
        };

        var actor = Assert.Single(TravelsActorListBuilder.Build([record], Signature, "Stormhold").Actors);

        Assert.Equal("Id", Assert.Single(actor.Stats).Name);
        Assert.DoesNotContain(actor.Stats, s => s.Name == "HitPoints");
    }

    [Fact]
    public void Build_RejectsNullOrBlankInputs()
    {
        Assert.Throws<ArgumentNullException>(() => TravelsActorListBuilder.Build(null!, Signature, "Stormhold"));
        Assert.Throws<ArgumentException>(() => TravelsActorListBuilder.Build([], " ", "Stormhold"));
        Assert.Throws<ArgumentException>(() => TravelsActorListBuilder.Build([], Signature, " "));
    }
}
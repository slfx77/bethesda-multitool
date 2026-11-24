using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Two Daggerfall creatures share a name, and their rows are told apart by the editor id. The game ships creature
///     34 (TEXTURE.289) and creature 40 (TEXTURE.295) as byte-identical archives whose headers both read "Faery
///     Dragon", and MONSTER.BSA keeps a configuration for each (ENEMY034.CFG "Dragonling", ENEMY040.CFG "dragonling",
///     28 of their 74 bytes different): two records, not one listed twice (look 89 of November 24 showed "Faery
///     Dragon" twice). A name no other creature has stays as it is.
/// </summary>
public sealed class DaggerfallCreatureActorNamesTests
{
    private static readonly string[] ExpectedNames =
    [
        "Lich King",
        "Faery Dragon (CREATURE_34)",
        "Fire atronach",
        "Faery Dragon (CREATURE_40)"
    ];

    private static GenericEsmRecord Creature(int id, string name)
    {
        var archive = "TEXTURE." + (255 + id).ToString("D3", CultureInfo.InvariantCulture);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.CreatureDomain, (uint)id),
            RecordType = DaggerfallRecordSource.CreatureRecordType,
            EditorId = "CREATURE_" + id.ToString("D2", CultureInfo.InvariantCulture),
            FullName = name,
            Fields = new Dictionary<string, object?>
            {
                ["CreatureId"] = id,
                ["SpriteArchive"] = archive,
                ["RecordCount"] = 15
            }
        };
    }

    [Fact]
    public void CreaturesSharingANameAreToldApartByTheirEditorIds()
    {
        GenericEsmRecord[] records =
        [
            Creature(33, "Lich King"),
            Creature(34, "Faery Dragon"),
            Creature(35, "Fire atronach"),
            Creature(40, "Faery Dragon")
        ];

        var list = DaggerfallCreatureActors.Build(records);

        Assert.Equal(ExpectedNames, list.Actors.Select(actor => actor.Name));
        Assert.Equal(list.Actors.Count, list.Actors.Select(actor => actor.Name).Distinct().Count());
        var second = list.Actors[3];
        Assert.Equal("CREATURE_40", second.EditorId);
        Assert.Equal("TEXTURE.295", second.Picture?.Key);
    }

    /// <summary>Names that differ only in case are one name to a reader, so they are told apart too.</summary>
    [Fact]
    public void NamesDifferingOnlyInCaseAreToldApart()
    {
        GenericEsmRecord[] records = [Creature(34, "Dragonling"), Creature(40, "dragonling")];

        var names = DaggerfallCreatureActors.Build(records).Actors.Select(actor => actor.Name).ToArray();

        Assert.Equal("Dragonling (CREATURE_34)", names[0]);
        Assert.Equal("dragonling (CREATURE_40)", names[1]);
    }

    /// <summary>The installed game lists 42 creatures under 42 different names, the two dragons among them.</summary>
    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void TheInstalledGamesCreaturesHaveFortyTwoDifferentNames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));

        var records = DaggerfallCreatureActors.ReadRecords(data, TestContext.Current.CancellationToken);
        var list = ClassicActorLists.For(BethesdaGame.Daggerfall, records);
        Assert.NotNull(list);
        var names = list.Actors.Select(actor => actor.Name).ToList();

        Assert.Equal(42, names.Count);
        Assert.Equal(42, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains("Faery Dragon (CREATURE_34)", names);
        Assert.Contains("Faery Dragon (CREATURE_40)", names);
        Assert.Contains("Lich King", names);
    }
}

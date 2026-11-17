using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The Actors list and scenes of a Morrowind record collection (<see cref="MorrowindActorSource" />) on the
///     composer's synthetic records (<see cref="MorrowindActorFixtures" />) and a loose folder of 4.0.0.2 files.
/// </summary>
public sealed class MorrowindActorSourceTests
{
    private const string HeadModel = @"meshes\b\B_N_Dark Elf_M_Head_01.NIF";
    private const string SkeletonPath = @"meshes\base_anim.nif";

    /// <summary>
    ///     Two definitions of "fargoth" (the master's and a later plugin's 0x01000003) give one row, the later one; the
    ///     row carries the man's sex and the Dark Elf race's FormID; a creature row carries its model and the type name
    ///     "Creature" (CREA type 0). Near misses: both definitions listed; the creature sent through the NPC row.
    /// </summary>
    [Fact]
    public void ListsTheWinningDefinitionsWithSexRaceAndCreatureType()
    {
        var fixtures = MorrowindActorFixtures.Standard();
        fixtures.Npc("fargoth", MorrowindActorFixtures.DarkElf, false, MorrowindActorFixtures.DarkElfMaleHead,
            MorrowindActorFixtures.DarkElfMaleHair);
        fixtures.NpcAt(0x01000003, "fargoth", MorrowindActorFixtures.DarkElf, false,
            MorrowindActorFixtures.DarkElfMaleHead, MorrowindActorFixtures.DarkElfMaleOtherHair, null);
        var crab = fixtures.Creature("mudcrab", @"r\Mudcrab.NIF");
        var records = fixtures.Build();
        var race = records.GenericRecords.First(record => record.RecordType == "RACE" &&
                                                          record.EditorId == MorrowindActorFixtures.DarkElf);

        var source = new MorrowindActorSource(records);
        var list = source.GetActorList(namedOnly: false);

        Assert.Equal(1, source.NpcCount);
        Assert.Equal(1, source.CreatureCount);
        var npc = Assert.Single(list, row => !row.IsCreature);
        Assert.Equal(0x01000003u, npc.FormId);
        Assert.False(npc.IsFemale);
        Assert.Equal(race.FormId, npc.RaceFormId);
        var creature = Assert.Single(list, row => row.IsCreature);
        Assert.Equal(crab, creature.FormId);
        Assert.Equal(@"meshes\r\Mudcrab.NIF", creature.ModelPath);
        Assert.Equal("Creature", creature.CreatureTypeName);
    }

    /// <summary>
    ///     A built actor is a Morrowind NPC appearance scene labeled "id (name)": the head draws (its node and model
    ///     exist), the parts whose models are missing are skipped, not refused. Its plan notes stay for the view (the
    ///     sword: not drawn at rest). Near misses: the raw-NIF purpose (the tile code would take it for a model); the
    ///     game left Unknown; a missing hair model refusing the actor.
    /// </summary>
    [Fact]
    public void BuildSceneIsAMorrowindNpcAppearance()
    {
        var fixtures = MorrowindActorFixtures.Standard();
        var npc = fixtures.Npc("dunmer", MorrowindActorFixtures.DarkElf, false, MorrowindActorFixtures.DarkElfMaleHead,
            MorrowindActorFixtures.DarkElfMaleHair, null, "sword");
        var source = new MorrowindActorSource(fixtures.Build());
        using var folder = new MorrowindMeshFolder();
        folder.Write(SkeletonPath, MorrowindNif4002Fixture.Skeleton());
        folder.Write(HeadModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var scene = source.BuildScene(npc, creature: false, archives, [], TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Morrowind, scene.Game);
        Assert.Equal(BethesdaViewerScenePurpose.NpcAppearance, scene.Purpose);
        Assert.Equal("dunmer (dunmer)", scene.SourceLabel);
        Assert.Single(scene.MeshParts);
        Assert.Null(source.LastRefusal(npc));
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.WeaponNotDrawnAtRest, "sword"),
            source.LastNotes(npc));
    }

    /// <summary>
    ///     A missing skeleton refuses with its path, kept for the view; a row of the other kind is refused as not
    ///     found. Near misses: a refusal drawn another way (a scene); the refusal not kept.
    /// </summary>
    [Fact]
    public void RefusalsAreKeptForTheView()
    {
        var fixtures = MorrowindActorFixtures.Standard();
        var npc = fixtures.Npc("dunmer", MorrowindActorFixtures.DarkElf, false, MorrowindActorFixtures.DarkElfMaleHead,
            MorrowindActorFixtures.DarkElfMaleHair);
        var source = new MorrowindActorSource(fixtures.Build());
        using var folder = new MorrowindMeshFolder();
        using var archives = folder.Open();

        var missing = source.BuildScene(npc, creature: false, archives, [], TestContext.Current.CancellationToken);
        var refusal = source.LastRefusal(npc);
        var otherKind = source.BuildScene(npc, creature: true, archives, [], TestContext.Current.CancellationToken);

        Assert.Null(missing);
        Assert.Equal(new MorrowindActorRefusalReport(MorrowindActorRefusal.SkeletonNotFound, SkeletonPath), refusal);
        Assert.Null(otherKind);
        Assert.Equal(MorrowindActorRefusal.ActorNotFound, source.LastRefusal(npc)?.Kind);
    }

    /// <summary>
    ///     Fix B2 and B10: a build's skipped parts are kept for the view (here the hair and every skin part, whose
    ///     models are missing) and the line shows them last as "missing parts"; an item's display name replaces its id
    ///     ("torch_infinite_time" stored with the name "Torch"), and a text that names no item stays as it is. Near
    ///     misses: skips not kept; the record id shown.
    /// </summary>
    [Fact]
    public void SkipsAreKeptAndItemsShowTheirNames()
    {
        var fixtures = MorrowindActorFixtures.Standard();
        var npc = fixtures.Npc("dunmer", MorrowindActorFixtures.DarkElf, false, MorrowindActorFixtures.DarkElfMaleHead,
            MorrowindActorFixtures.DarkElfMaleHair);
        var records = fixtures.Build();
        records.GenericRecords.Add(new GenericEsmRecord
        {
            FormId = 0x00FF0001,
            RecordType = "LIGH",
            EditorId = "torch_infinite_time",
            FullName = "Torch",
            Tes3 = Tes3RecordData.Empty
        });
        var source = new MorrowindActorSource(records);
        using var folder = new MorrowindMeshFolder();
        folder.Write(SkeletonPath, MorrowindNif4002Fixture.Skeleton());
        folder.Write(HeadModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        Assert.NotNull(source.BuildScene(npc, creature: false, archives, [], TestContext.Current.CancellationToken));

        Assert.Contains(source.LastSkips(npc), skip => skip.Kind == MorrowindSceneSkipKind.PartModelMissing);
        Assert.Equal(MorrowindNotDrawnKind.MissingParts, source.LastNotDrawn(npc)[^1].Kind);
        Assert.Equal("Torch", source.ItemName("torch_infinite_time"));
        Assert.Equal("Left Forearm", source.ItemName("Left Forearm"));
    }

    /// <summary>
    ///     A collection that is not TES3 is refused: Morrowind's actors are never read from another layout.
    /// </summary>
    [Fact]
    public void ANonTes3CollectionIsRefused()
    {
        var records = new BethesdaMultitool.Core.Formats.Esm.Models.RecordCollection();

        Assert.Throws<ArgumentException>(() => new MorrowindActorSource(records));
        Assert.Throws<ArgumentException>(() =>
        {
            using var service = NpcBrowserService.TryCreateMorrowind(records, "x.esm", BsaDiscoveryResult.Empty);
        });
    }
}

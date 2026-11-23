using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the Daggerfall 1.0 CD as an install: the staged build's <c>DAGGER</c>
///     (or Steam's <c>DF\DFCD\DAGGER</c>, the same press), whose ARENA2 holds ARCH3D.BSA and DAGGER.SND only inside
///     PACKED.DAT. Detection, the records, a whole dungeon, Explore's mount and the scene companions all read the two
///     files out of the container in memory.
/// </summary>
/// <remarks>
///     Where each figure comes from: DTXT 1,398 and DQST 233 and 29,188 records before the creatures, the board's
///     2026-09-07 measurement of the CD with Steam's two files substituted (<c>docs/backlog/game-daggerfall.md</c>,
///     its 1.0 CD section); DCRT 42, the creature records <c>DaggerfallCreatureActors</c> adds since November 2026,
///     one for each creature texture archive in ARENA2 (<c>DaggerfallCreatureActorsTests</c>), so the total is
///     29,230 = 29,188 + 42 (arithmetic); DMSH 10,251 (<c>DaggerfallArch3dRetailTests</c>), DSND 459 and DMUS 131
///     (<c>DaggerfallAudioRetailTests</c>), Steam's, which the CD shares because its packed files are md5-identical to
///     Steam's loose ones (<c>DaggerfallPackedRetailTests</c>) and its MIDI.BSA byte-identical (the board);
///     Privateer's Hold's 365 placements, the board's "365/365" (Steam's own test pins only more than 300); record
///     451's 81,394 bytes, the size <c>AssetTreeBuilder.MaximumSniffEntryBytes</c> records for Steam's record 451. The
///     near miss of the record census is detection without the packed read: DMSH 0, DSND 0, total 18,520 = 29,230 -
///     10,251 - 459 (arithmetic).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallCdInstallRetailTests
{
    private static string RequireCdArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        return arena2;
    }

    private static string RequireCdRoot()
    {
        return Directory.GetParent(RequireCdArena2())!.FullName;
    }

    /// <summary>
    ///     The CD is detected as Daggerfall and yields the records of Steam's archives: 10,251 meshes and 459 sounds
    ///     read out of PACKED.DAT, 42 creatures, 29,230 records in all, every FormId distinct.
    /// </summary>
    [Fact]
    public async Task Cd_IsDetected_AndYieldsTheRecordsOfSteamsArchives()
    {
        var root = RequireCdRoot();
        Assert.Equal(BethesdaGame.Daggerfall, ClassicGameLocator.DetectFromDirectory(root)?.Game);

        var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        var records = result.Records.GenericRecords;

        Assert.Equal(BethesdaGame.Daggerfall, result.Records.Game);
        Assert.Equal(1_398, records.Count(r => r.RecordType == DaggerfallRecordSource.TextRecordType));
        Assert.Equal(233, records.Count(r => r.RecordType == DaggerfallRecordSource.QuestRecordType));
        Assert.Equal(10_251, records.Count(r => r.RecordType == DaggerfallRecordSource.MeshRecordType));
        Assert.Equal(459, records.Count(r => r.RecordType == DaggerfallRecordSource.SoundRecordType));
        Assert.Equal(131, records.Count(r => r.RecordType == DaggerfallRecordSource.MusicRecordType));
        Assert.Equal(42, records.Count(r => r.RecordType == DaggerfallRecordSource.CreatureRecordType));
        Assert.Equal(29_230, records.Count);
        Assert.Equal(records.Count, records.Select(r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     Privateer's Hold assembles from the CD's own blocks with the mesh library read out of PACKED.DAT: its five
    ///     blocks, none missing, and all 365 placements.
    /// </summary>
    [Fact]
    public void Cd_PrivateersHold_AssemblesAll365Placements()
    {
        var arena2 = RequireCdArena2();
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
        var location = maps.Regions
            .SelectMany(r => r.Locations)
            .First(l => l.Dungeon is not null && l.Name.Contains("Privateer", StringComparison.OrdinalIgnoreCase));
        var blocks = DaggerfallBlocksFile.Open(Path.Combine(arena2, DaggerfallBlocksFile.FileName));
        var meshes = DaggerfallMeshLibrary.Open(arena2);

        var assembly = DaggerfallDungeonSceneAssembler.Assemble(
            location.Name,
            location.Dungeon!.Blocks,
            name =>
            {
                var index = blocks.IndexOf(name);
                return index < 0 ? null : blocks.ParseRdb(index);
            },
            meshes.Resolve);

        Assert.Equal(5, assembly.BlocksPlaced);
        Assert.Empty(assembly.MissingBlockNames);
        Assert.Equal(365, assembly.Placed);
        Assert.Equal(assembly.Placed, assembly.Instances.Count);
    }

    /// <summary>
    ///     Explore's own path opens the CD as Daggerfall, and its mount lists ARCH3D's record 451 at Steam's size, from
    ///     the packed layer (its source names PACKED.DAT and the entry).
    /// </summary>
    [Fact]
    public void Cd_ExploreMount_ListsArch3DRecordsAsSteamDoes()
    {
        var root = RequireCdRoot();

        using var session = AssetBrowseSession.TryOpenGameRoot(root);

        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);
        var record = session.FileSystem.TryStat("451");
        Assert.NotNull(record);
        Assert.Equal(81_394L, record.Size);
        Assert.EndsWith("|ARENA2/ARCH3D.BSA", record.Source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The scene companions over the CD's ARENA2 serve ARCH3D's record 451 out of PACKED.DAT, with the container
    ///     facts of the whole archive: id 451 among 10,251 records.
    /// </summary>
    [Fact]
    public async Task Cd_SceneCompanions_ServeArch3D()
    {
        var arena2 = RequireCdArena2();
        var token = TestContext.Current.CancellationToken;
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));

        var item = Assert.Single(await companions.ResolveAsync(owner, "451", token));

        Assert.Equal(81_394L, item.Length);
        var facts = ClassicContainerFacts.TryQuery(companions, item.Reference);
        Assert.NotNull(facts);
        Assert.Equal(451u, facts.EntryId);
        Assert.Equal(10_251, facts.EntryCount);
    }
}

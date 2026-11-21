using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     DF95-RDB-MODELS on the two staged 1995 Daggerfall demos and the retail ARCH3D.BSA (opt-in, RUN_BUCKET_B=1).
///     What the synthetic tests cannot pin: that every model a real 1995 block places resolves through the demo's own
///     Arena-form ARCH3D.BSA, by the counts measured independently of BMT on 2026-11-20 (the package's
///     <c>tools/measure_rdb_ids.py</c>: N0000001.RDB places 176 models of 61 distinct ids in the October demo, all in
///     lists FALL.EXE loads, and 210 of 91 in the November demo, one of them in a list it never loads), and that the
///     retail archive holds no record the new stem rule could answer (10,251 number records, none Arena-form, none
///     named in the 1995 shape), so the retail resolution cannot change. Near miss, today's behavior: the same
///     <c>scene info</c> resolved none of the 61 and 91 ids.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDemoArch3DSceneRetailTests
{
    /// <summary>
    ///     <c>scene info</c> on a demo's loose N0000001.RDB completes, and the block read by the RDB scene reader
    ///     through the companions that route opens (<see cref="BethesdaSceneWorkflow.OpenCompanions" />) resolves
    ///     every distinct id its models name, each to a
    ///     record whose five-digit stem is the id, with no unresolved-mesh diagnostic; the placements the mesh rows
    ///     count are the measured ones (kept, and in the default-off editor layer set for a list FALL.EXE never
    ///     loads).
    /// </summary>
    /// <param name="arena2">The demo's ARENA2 folder under Sample.</param>
    /// <param name="ids">The distinct ids the block's models name.</param>
    /// <param name="placed">The models placed by default.</param>
    /// <param name="editor">The models in lists FALL.EXE never loads.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)\ARENA2", 61, 176, 0)]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game\ARENA2", 91, 209, 1)]
    public async Task SceneInfo_OnADemoBlock_ResolvesEveryIdItsModelsName(string arena2, int ids, int placed,
        int editor)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(arena2);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(arena2));
        var block = Path.Combine(folder!, "N0000001.RDB");
        Assert.SkipWhen(!File.Exists(block), RealAssetPaths.SkipMessage(block));

        var token = TestContext.Current.CancellationToken;
        var info = await BethesdaSceneWorkflow.InfoAsync(block, null, null, null,
            new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)), token);
        Assert.Equal(ModelInfoStatus.Completed, info.Status);
        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, info.Document!.Format);

        var full = Path.GetFullPath(block);
        await using var companions = BethesdaSceneWorkflow.OpenCompanions(full, null, ClassicModelInstall.Detect(full));
        var document = DaggerfallSceneTestSupport.ReadBlock(await File.ReadAllBytesAsync(full, token),
            resolver: companions.ResolveAsync, cancellationToken: token).Document;
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.MeshUnresolved);
        using var meshes = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.MeshesKind).PayloadJson);
        var rows = meshes.RootElement.GetProperty("meshes").EnumerateArray().ToList();
        Assert.Equal(ids, rows.Count);
        foreach (var row in rows)
        {
            var requested = row.GetProperty("requested").GetString()!;
            Assert.True(row.GetProperty("resolved").GetBoolean(), requested + ": " + row.GetProperty("reason"));
            var stored = Path.GetFileName(row.GetProperty("companion").GetString()!);
            Assert.Equal(uint.Parse(requested, CultureInfo.InvariantCulture),
                DaggerfallArch3DFile.ObjectIdOf(stored));
        }

        Assert.Equal(placed, rows.Sum(static row => row.GetProperty("placements").GetInt32()));
        Assert.Equal(editor, rows.Sum(static row => row.GetProperty("editorPlacements").GetInt32()));
    }

    /// <summary>
    ///     The retail ARCH3D.BSA (the Steam install) lists 10,251 records, every one an XnGine number record and none
    ///     named in the 1995 shape, so the companions' Arena-form answer, which takes only Arena-form records, can
    ///     never answer a retail id.
    /// </summary>
    [Fact]
    public void RetailArch3D_HoldsNoRecordTheArenaFormRuleCouldAnswer()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(arena2!, DaggerfallArch3DFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(path));

        using var archive = ArchiveReader.Open(path);
        var entries = archive.ListFiles();

        Assert.Equal(10_251, entries.Count);
        Assert.All(entries, static entry => Assert.IsType<XnGineBsaEntry>(entry.Record));
        Assert.DoesNotContain(entries, static entry => DaggerfallArch3DFile.ObjectIdOf(entry.Name) is not null);
    }
}

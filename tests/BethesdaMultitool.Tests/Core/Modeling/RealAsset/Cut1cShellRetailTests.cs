using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B for cut-1c slice 8 (plan section 8, slice 8): the retail inputs the shell now reaches, through the
///     workflow the <c>mesh</c> commands call. <c>mesh info ISLAND.ROB -e GR_COMP.3D</c> reads a ROB segment with the
///     install's classic companions; <c>mesh convert 3D.BS6 -e BARSTEP1.3D</c> converts a Battlespire LZSS entry to GLB;
///     and every record of ARCH3D.BSA's 10 repeated ids (24 records) has its own D6 name, so
///     <c>mesh convert ARCH3D.BSA --all</c> plans without an output collision.
/// </summary>
/// <remarks>
///     Measured 2026-10-03 (receipts <c>TestOutput/cut1c-slice8-20261003/receipts/measure_slice8_*.json</c>): GR_COMP is
///     segment 0 of ISLAND.ROB (579 segments), 17 points, keys 7681 and 7682 (TEXTURE.060 records 1 and 2, both in 3dart);
///     BARSTEP1.3D is entry 437 of 3D.BS6 (2,115 entries, all LZSS), stored 569 bytes, 1,540 decoded, three BSI keys;
///     ARCH3D.BSA repeats 162, 5090 (six records: indices 5007, 8903, 9787, 9824, 9826, 10238), 63506, 64400 to 64405
///     and 99800; the retail level files DMKA.BS6, DMOG.BS6 and DMZR.BS6 open with <c>GNRL</c> and are not XnGine BSAs.
///     A container that is not on this machine skips; one that is present but answers differently fails.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut1cShellRetailTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-cut1c-shell-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>
    ///     <c>mesh info ISLAND.ROB -e GR_COMP.3D</c>: the ROB opens as an archive, the segment is Redguard by its container,
    ///     and the install's classic companions resolve both TEXTURE.060 records. Control: with a data root that holds no
    ///     companion the same read resolves no texture, so the images came from the companions the shell chose.
    /// </summary>
    [Fact]
    public async Task MeshInfo_IslandRobGrComp_ReadsTheSegmentWithTheInstallsCompanions()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var rob = Path.Combine(root!, "3dart", "ISLAND.ROB");
        Assert.SkipWhen(!File.Exists(rob), RealAssetPaths.SkipMessage("Redguard 3dart\\ISLAND.ROB"));

        Assert.True(BethesdaModelWorkflow.IsArchive(rob));
        var result = await BethesdaModelWorkflow.InfoAsync(rob, "GR_COMP.3D", null, null, memory: AmpleMemory(),
            cancellationToken: token);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        var document = result.Document!;
        Assert.Equal(XnGineModelFormatMetadata.FormatId, document.Format);
        Assert.Equal(ClassicModelUnits.RedguardMetersPerUnit, document.Units!.MetersPerUnit);
        Assert.StartsWith("Redguard per container: Redguard ROB ISLAND.ROB, segment GR_COMP at index 0 of 579",
            document.Units.Evidence, StringComparison.Ordinal);
        Assert.Equal(2, document.Textures.Count);

        var empty = Directory.CreateDirectory(Path.Combine(_directory, "empty")).FullName;
        var bare = await BethesdaModelWorkflow.InfoAsync(rob, "GR_COMP.3D", null, null, [empty], AmpleMemory(), token);
        Assert.Equal(ModelInfoStatus.Completed, bare.Status);
        Assert.Empty(bare.Document!.Textures);
    }

    /// <summary>
    ///     <c>mesh convert 3D.BS6 -e BARSTEP1.3D</c>: the <c>.BS6</c> opens as an XnGine BSA, the entry is Battlespire by its
    ///     LZSS census, its BSI images resolve through the install, and the GLB is written under the archive's stem.
    ///     Control: a retail level <c>.BS6</c> is no archive, so <c>--entry</c> is refused and the file is no model.
    /// </summary>
    [Fact]
    public async Task MeshConvert_3dBs6Barstep1_ConvertsTheEntry_AndALevelBs6FallsBack()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        var bs6 = Path.Combine(gameData!, "3D.BS6");
        Assert.SkipWhen(!File.Exists(bs6), RealAssetPaths.SkipMessage("Battlespire GAMEDATA\\3D.BS6"));

        Assert.True(BethesdaModelWorkflow.IsArchive(bs6));
        var info = await BethesdaModelWorkflow.InfoAsync(bs6, "BARSTEP1.3D", null, null, memory: AmpleMemory(),
            cancellationToken: token);
        Assert.Equal(ModelInfoStatus.Completed, info.Status);
        Assert.Equal(ClassicModelUnits.BattlespireMetersPerUnit, info.Document!.Units!.MetersPerUnit);
        Assert.StartsWith("Battlespire per container: named XnGine BSA 3D.BS6 with 2115 of 2115 LZSS entries, " +
                          "BARSTEP1.3D at index 437", info.Document.Units.Evidence, StringComparison.Ordinal);
        Assert.NotEmpty(info.Document.Textures);

        var output = Path.Combine(_directory, "out");
        var result = await BethesdaModelWorkflow.ConvertAsync(bs6, "BARSTEP1.3D", output,
            new ModelConvertOptions("glb"), null, null, null, AmpleMemory(), token);
        var item = Assert.Single(result.Items);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        var glb = Assert.IsType<string>(item.Item.OutputPath);
        Assert.Equal("BARSTEP1.3D.glb", Path.GetFileName(glb));
        Assert.Equal("3D", Path.GetFileName(Path.GetDirectoryName(glb)));
        Assert.Equal("glTF"u8.ToArray(), (await File.ReadAllBytesAsync(glb, token))[..4]);

        var level = Path.Combine(gameData!, "DMKA.BS6");
        Assert.SkipWhen(!File.Exists(level), RealAssetPaths.SkipMessage("Battlespire GAMEDATA\\DMKA.BS6"));
        Assert.False(BethesdaModelWorkflow.IsArchive(level));
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => BethesdaModelWorkflow.InfoAsync(level,
            "BARSTEP1.3D", null, null, memory: AmpleMemory(), cancellationToken: token));
        Assert.Contains("--entry applies to archive inputs only", refused.Message, StringComparison.Ordinal);
        var loose = await BethesdaModelWorkflow.InfoAsync(level, null, null, null, memory: AmpleMemory(),
            cancellationToken: token);
        Assert.Equal(ModelInfoStatus.NotAModel, loose.Status);
    }

    /// <summary>
    ///     Plan decision D6 on retail ARCH3D.BSA: 10,251 entries with distinct paths; each of the 24 records of the 10
    ///     repeated ids is reached by its D6 name at its own directory index with its own stored bytes, and the bare id
    ///     names the first record (the one <see cref="DaggerfallArch3DFile.IndexOf" /> takes). A
    ///     <c>mesh convert ARCH3D.BSA --all</c> plan has no output collision. Control: the same 10,251 items planned under
    ///     the directory's own names collide exactly 14 times (24 records less the 10 first ones).
    /// </summary>
    [Fact]
    public async Task Arch3d_EveryRecordOfTheRepeatedIdsIsAddressable_AndConvertAllPlansWithoutACollision()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(arena2!, DaggerfallArch3DFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Daggerfall ARENA2\\ARCH3D.BSA"));
        var directory = XnGineBsaParser.Parse(path);
        await using var source = BethesdaModelWorkflow.OpenArchive(path);

        var listed = new List<AssetEntry>();
        await foreach (var entry in source.EnumerateAsync(cancellationToken: token))
        {
            listed.Add(entry);
        }

        Assert.Equal(10_251, listed.Count);
        Assert.Equal(listed.Count, listed.Select(static e => e.Reference.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var groups = directory.Entries.Select(static (entry, index) => (entry.Name, Index: index))
            .GroupBy(static record => record.Name, StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .ToList();
        Assert.Equal(10, groups.Count);
        Assert.Equal(24, groups.Sum(static group => group.Count()));
        await using (var archive = File.OpenRead(path))
        {
            foreach (var group in groups)
            {
                var occurrence = 0;
                foreach (var (name, index) in group)
                {
                    var listedName = XnGineBsaBackend.DuplicateName(name, occurrence++);
                    var reference = new AssetReference(source.Id, listedName);
                    var facts = ClassicContainerFacts.TryQuery(source, reference);
                    Assert.NotNull(facts);
                    Assert.Equal(index, facts.EntryIndex);
                    Assert.Equal(name, facts.EntryName);
                    var stored = new byte[directory.Entries[index].Size];
                    archive.Position = directory.Entries[index].Offset;
                    archive.ReadExactly(stored);
                    await using var read = await source.OpenReadAsync(reference, token);
                    using var copy = new MemoryStream();
                    await read.CopyToAsync(copy, token);
                    Assert.Equal(SHA256.HashData(stored), SHA256.HashData(copy.ToArray()));
                }
            }
        }

        var arch3d = DaggerfallArch3DFile.Open(path);
        var bare = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, "5090"));
        Assert.NotNull(bare);
        Assert.Equal(5007, bare.EntryIndex);
        Assert.Equal(arch3d.IndexOf(5090), bare.EntryIndex);

        var output = Path.Combine(_directory, "arch3d");
        var planner = new ModelOutputPlanner(BethesdaModelWorkflow.CreateReaders(),
            new ModelWriterRegistry([new ModelGlbWriter()]));
        var request = await ModelInputExpansion.CreateRequestAsync(
            ModelInputExpansion.ContainerAsync(source, path, cancellationToken: token), output,
            new ModelConvertOptions("glb"), cancellationToken: token);
        var plan = await planner.PlanAsync(request, token);
        Assert.Equal(10_251, plan.Items.Count);
        Assert.DoesNotContain(plan.Errors, static issue => issue.Code == "output-collision");

        var raw = request.Inputs.Select(item =>
        {
            Assert.True(XnGineBsaBackend.TryParseNumberedName(item.RelativePath, out var recordName, out _),
                item.RelativePath);
            return ModelInputItem.ContainerEntry(item.Source, path, recordName);
        }).ToList();
        var rawPlan = await planner.PlanAsync(new ModelOutputRequest(raw, output, new ModelConvertOptions("glb")), token);
        Assert.Equal(14, rawPlan.Errors.Count(static issue => issue.Code == "output-collision"));
    }

    /// <summary>A memory gate that always admits (64 GiB available).</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}

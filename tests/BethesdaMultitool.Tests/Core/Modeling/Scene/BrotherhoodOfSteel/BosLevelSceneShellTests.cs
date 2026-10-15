using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using SharpGLTF.Schema2;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 hunks of the <c>scene</c> shell on the synthetic level written to disk: a loose level file reads with its
///     clumps beside it (the level companion source), a disc image opens as a container of levels with <c>--entry</c>
///     only, the memory pre-pass charges the clumps' sizes, and a converted GLB keeps the mirrored element's negative
///     determinant through Shared's writer (no reflected-face rule is declared and every material is double-sided). Only
///     the GLB writer runs.
/// </summary>
public sealed class BosLevelSceneShellTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bos-level-shell-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary><c>scene info DATA/C1/TST/TST.DDF</c> reads the level, its clumps resolved beside it on disk, and declares 3D.</summary>
    [Fact]
    public async Task Info_ReadsALooseLevelFileWithItsClumpsFromDisk()
    {
        var level = Install();

        var result = await BethesdaSceneWorkflow.InfoAsync(level, null, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal(SceneDimension.ThreeD, BethesdaSceneWorkflow.DescribeDimension(result));
        await Assert.ThrowsAsync<SceneUsageException>(() => BethesdaSceneWorkflow.InfoAsync(level,
            "DATA/C1/TST/TST.DDF", null, null, AmpleMemory(), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A disc image is a container: <c>scene info disc.iso --entry DATA/C1/TST/TST.DDF</c> reads the level and its
    ///     clumps out of the image; <c>--all</c> is a usage error with the disc message; without a selection it needs one.
    ///     Control: the same image renamed <c>.bin</c> is no container (the extension selects which signature is checked).
    /// </summary>
    [Fact]
    public async Task DiscImage_OpensAsAContainerOfLevelsWithEntryOnly()
    {
        var iso = Path.Combine(_directory, "disc.iso");
        await File.WriteAllBytesAsync(iso, BosLevelSceneDiscFixture.Build(Fixture.Files()),
            TestContext.Current.CancellationToken);
        var output = Path.Combine(_directory, "out");

        var result = await BethesdaSceneWorkflow.InfoAsync(iso, Fixture.DataFilePath, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        var all = await Assert.ThrowsAsync<SceneUsageException>(() => BethesdaSceneWorkflow.ConvertAsync(iso, null,
            true, output, new ModelConvertOptions("glb"), null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(BethesdaSceneWorkflow.DiscImageNeedsEntry, all.Message);
        var none = await Assert.ThrowsAsync<SceneUsageException>(() => BethesdaSceneWorkflow.InfoAsync(iso, null, null,
            null, AmpleMemory(), TestContext.Current.CancellationToken));
        Assert.Equal(BethesdaSceneWorkflow.ContainerNeedsEntry, none.Message);
        Assert.True(BethesdaSceneWorkflow.IsContainer(iso));
        var renamed = Path.ChangeExtension(iso, ".bin");
        File.Copy(iso, renamed);
        Assert.False(BethesdaSceneWorkflow.IsContainer(renamed));
    }

    /// <summary>
    ///     <c>scene convert</c> writes one GLB in which the mirrored element (rotation code 1) keeps a negative world
    ///     determinant and the others a positive one, every material double-sided: Shared's writer carries the reflection
    ///     as stored, which no face culling can hide.
    /// </summary>
    [Fact]
    public async Task Convert_KeepsTheMirroredElementsNegativeDeterminant()
    {
        var level = Install();
        var output = Path.Combine(_directory, "out");

        var result = await BethesdaSceneWorkflow.ConvertAsync(level, null, false, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, TestContext.Current.CancellationToken));
        Assert.True(Single(model, "element:1").WorldMatrix.GetDeterminant() < 0);
        Assert.True(Single(model, "element:0").WorldMatrix.GetDeterminant() > 0);
        Assert.True(Single(model, "element:2").WorldMatrix.GetDeterminant() > 0);
        Assert.All(model.LogicalMaterials, static material => Assert.True(material.DoubleSided));
    }

    /// <summary>
    ///     ⚑ The level's unit, one inch (Assumed since 2026-10-14, <see cref="BosLevelSceneUnits.Units" />), reaches the GLB:
    ///     Shared's writer applies 0.0254 once on its coordinate parent, so the axis-aligned element 0 (determinant 1 in the
    ///     level document) has the world determinant 0.0254^3 in the GLB's meters. ⛔ Controls: the factor-one fallback
    ///     declared before would leave 1, and the half inch would give 0.0127^3.
    /// </summary>
    [Fact]
    public async Task Convert_WritesTheLevelInMetersAtTheAssumedInch()
    {
        var level = Install();
        var output = Path.Combine(_directory, "meters");

        var result = await BethesdaSceneWorkflow.ConvertAsync(level, null, false, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, TestContext.Current.CancellationToken));
        var inch = Math.Pow(0.0254, 3);
        var halfInch = Math.Pow(0.0127, 3);
        double determinant = Single(model, "element:0").WorldMatrix.GetDeterminant();
        Assert.InRange(determinant, inch * 0.999, inch * 1.001);

        // ⛔ Controls: one unit a meter, and the half inch.
        Assert.NotInRange(determinant, 0.999, 1.001);
        Assert.NotInRange(determinant, halfInch * 0.999, halfInch * 1.001);
    }

    /// <summary>
    ///     <c>scene convert DATA out</c> (a directory batch) converts the level file, its clumps found beside it on disk,
    ///     and reports the two clumps as no model (no scene reader claims a <c>.CLP</c>).
    /// </summary>
    [Fact]
    public async Task Convert_ConvertsTheLevelFileOfADirectoryBatch()
    {
        var level = Install();
        var data = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(level)))!;
        var output = Path.Combine(_directory, "batch");

        var result = await BethesdaSceneWorkflow.ConvertAsync(data, null, false, output, new ModelConvertOptions("glb"),
            null, memory: AmpleMemory(), cancellationToken: TestContext.Current.CancellationToken);

        var outcomes = string.Join("; ", result.Items.Select(static item =>
            item.Item.Input.RelativePath + ": " + item.Outcome + " " + item.Reason));
        Assert.True(result.Items.Count == 3, outcomes);
        Assert.True(result.Items.Count(static item => item.Outcome == ModelItemOutcome.Converted) == 1, outcomes);
        var converted = result.Items.Single(static item => item.Outcome == ModelItemOutcome.Converted);
        Assert.EndsWith(Fixture.Code + ".DDF", converted.Item.Input.RelativePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Items.Count(static item => item.Outcome == ModelItemOutcome.NotAModel));
        // The level file and its clump share a stem, so the batch names the output after the whole file name.
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        Assert.Equal(Fixture.Code + ".DDF.glb", Path.GetFileName(glb), ignoreCase: true);
    }

    /// <summary>
    ///     The memory pre-pass charges the level file and its clumps by the sizes the companion resolver reports, and
    ///     every clump at its bound without a resolver; a file that is not a level falls to the generic estimate.
    /// </summary>
    [Fact]
    public async Task EstimateMemory_ChargesTheLevelsClumps()
    {
        var level = Install();
        var directory = Path.GetDirectoryName(level)!;
        var token = TestContext.Current.CancellationToken;
        await using var opened = await BethesdaModelWorkflow.OpenSingleAsync(level, null, token);
        await using var classic = BethesdaSceneWorkflow.OpenCompanions(level, null, null);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var resolver = BosLevelSceneCompanionSource.Compose(levels, classic);

        var sized = BethesdaSceneWorkflow.EstimateMemory(opened.Item, resolver, token);
        var bounded = BethesdaSceneWorkflow.EstimateMemory(opened.Item, null, token);

        var ddf = new FileInfo(level).Length;
        var clp = new FileInfo(Path.Combine(directory, "TST.CLP")).Length;
        var pack = new FileInfo(Path.Combine(directory, "TST_T.CLP")).Length;
        Assert.Equal(ddf + clp + pack, sized.SourceBytes);
        Assert.StartsWith("Brotherhood of Steel level pre-pass (clump sizes", sized.Evidence, StringComparison.Ordinal);
        Assert.Equal(ddf + 2L * BosLevelSceneFormat.MaximumClumpBytes, bounded.SourceBytes);
        var other = Path.Combine(_directory, "NOTALEVEL.DDF");
        await File.WriteAllBytesAsync(other, new byte[64], token);
        await using var plain = await BethesdaModelWorkflow.OpenSingleAsync(other, null, token);
        Assert.DoesNotContain("Brotherhood of Steel",
            BethesdaSceneWorkflow.EstimateMemory(plain.Item, resolver, token).Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The level companion source finds a clump beside the level file and in the two directories above it, without
    ///     regard to case, serves it as a file stream, and answers no other name (the classic companions keep those).
    ///     Control: a clump three directories up, above the data root, is not found.
    /// </summary>
    [Fact]
    public async Task LevelCompanions_ResolveBesideTheLevelAndAboveIt()
    {
        var level = Install();
        var token = TestContext.Current.CancellationToken;
        var data = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(level)))!;
        await File.WriteAllBytesAsync(Path.Combine(data, "global.clp"), [1, 2, 3], token);
        await File.WriteAllBytesAsync(Path.Combine(Path.GetDirectoryName(data)!, "INVENTRY.CLP"), [4], token);
        await using var opened = await BethesdaModelWorkflow.OpenSingleAsync(level, null, token);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);

        var global = Assert.Single(await levels.ResolveAsync(opened.Item.Source, "GLOBAL.CLP", token));
        var sibling = Assert.Single(await levels.ResolveAsync(opened.Item.Source, "tst_t.clp", token));

        await using (var stream = await global.OpenReadAsync(token))
        {
            Assert.IsType<FileStream>(stream);
            Assert.Equal(3, stream.Length);
        }

        Assert.EndsWith("TST_T.CLP", sibling.Entry.Provenance, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await levels.ResolveAsync(opened.Item.Source, "INVENTRY.CLP", token));
        Assert.Empty(await levels.ResolveAsync(opened.Item.Source, "TEXTURE.042", token));
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    private static Node Single(ModelRoot model, string name)
    {
        return Assert.Single(model.LogicalNodes, node => node.Name == name);
    }

    /// <summary>Writes the synthetic level under <c>DATA/C1/TST</c> and returns the level file's path.</summary>
    private string Install()
    {
        foreach (var (path, bytes) in Fixture.Files())
        {
            var full = Path.Combine(_directory, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }

        return Path.Combine(_directory, Fixture.DataFilePath.Replace('/', Path.DirectorySeparatorChar));
    }
}

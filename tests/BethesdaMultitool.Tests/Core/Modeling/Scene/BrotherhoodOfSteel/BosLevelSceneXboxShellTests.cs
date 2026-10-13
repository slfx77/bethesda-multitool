using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using SharpGLTF.Schema2;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneXboxFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S5 hunks of the <c>scene</c> shell on the synthetic Xbox level: a loose Xbox level file reads with its clumps
///     beside it on disk (spelled <c>TSX.clp</c> while the reader asks for <c>TSX.CLP</c>), an XDVDFS disc image without
///     the ISO 9660 stub opens as a container with <c>--entry</c>, and a converted GLB keeps the mirrored element's
///     negative determinant. Only the GLB writer runs.
/// </summary>
public sealed class BosLevelSceneXboxShellTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bos-xbox-shell-").FullName;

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

    /// <summary>
    ///     <c>scene info resx/c1/TSX/TSX.ddf</c> reads the Xbox level with its clumps from disk and declares 3D. The level
    ///     clump is stored as <c>TSX.clp</c> and asked for as <c>TSX.CLP</c>: the level companion source matches names
    ///     without regard to case.
    /// </summary>
    [Fact]
    public async Task Info_ReadsALooseXboxLevelFileWithItsClumpsFromDisk()
    {
        var level = Install();

        var result = await BethesdaSceneWorkflow.InfoAsync(level, null, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal(SceneDimension.ThreeD, BethesdaSceneWorkflow.DescribeDimension(result));
    }

    /// <summary>
    ///     An XDVDFS image is a container: <c>scene info disc.iso --entry resx/c1/TSX/TSX.ddf</c> reads the level and its
    ///     clumps out of the image, and the same image named <c>.xiso</c> is a container too. Controls: the image carries
    ///     no <c>CD001</c> at <c>0x8001</c>, so the S4 gate alone (the ISO 9660 descriptor) would not have admitted it; the
    ///     image renamed <c>.bin</c> is no container.
    /// </summary>
    [Fact]
    public async Task XboxDiscImage_OpensAsAContainerOfLevelsWithEntry()
    {
        var image = BosLevelSceneXboxDiscFixture.Build(Fixture.Files());
        var iso = Path.Combine(_directory, "xbox.iso");
        await File.WriteAllBytesAsync(iso, image, TestContext.Current.CancellationToken);

        var result = await BethesdaSceneWorkflow.InfoAsync(iso, Fixture.DataFilePath, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        Assert.True(BethesdaSceneWorkflow.IsContainer(iso));
        var xiso = Path.ChangeExtension(iso, ".xiso");
        File.Copy(iso, xiso);
        Assert.True(BethesdaSceneWorkflow.IsContainer(xiso));

        // ⛔ Controls.
        Assert.False("CD001"u8.SequenceEqual(image.AsSpan(16 * 2048 + 1, 5)));
        var renamed = Path.ChangeExtension(iso, ".bin");
        File.Copy(iso, renamed);
        Assert.False(BethesdaSceneWorkflow.IsContainer(renamed));
    }

    /// <summary>
    ///     <c>scene convert</c> writes one GLB of the Xbox level in which the mirrored element (rotation code 1) keeps a
    ///     negative world determinant and the others a positive one, every material double-sided, as on the PS2.
    /// </summary>
    [Fact]
    public async Task Convert_KeepsTheXboxMirroredElementsNegativeDeterminant()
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

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    private static Node Single(ModelRoot model, string name)
    {
        return Assert.Single(model.LogicalNodes, node => node.Name == name);
    }

    /// <summary>Writes the synthetic Xbox level under <c>resx/c1/TSX</c> and returns the level file's path.</summary>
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

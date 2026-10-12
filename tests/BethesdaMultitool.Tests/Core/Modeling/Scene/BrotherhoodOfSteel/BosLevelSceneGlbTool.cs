using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A generator, never a gate (BoS level plan, slice S4: "write a GLB per level under TestOutput in a Tool category
///     test (not a gate) for human review of a top-down render"): converts every PS2 level of the build tree with
///     <c>scene convert</c>'s own path to <c>TestOutput/bos-level-glb/&lt;chapter&gt;_&lt;code&gt;.glb</c> and logs each
///     outcome. It asserts nothing; it is explicit (run it by name) and needs <c>RUN_BUCKET_B=1</c>.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class BosLevelSceneGlbTool
{
    /// <summary>The output folder, under the repository's TestOutput.</summary>
    private const string OutputFolder = "bos-level-glb";

    /// <summary>Writes one GLB per PS2 level (see the type remarks).</summary>
    [Fact(Explicit = true)]
    public async Task WriteAGlbPerPs2Level()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        var token = TestContext.Current.CancellationToken;
        var output = Path.Combine(SourceContract.RepoRoot, "TestOutput", OutputFolder);
        Directory.CreateDirectory(output);
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            var input = Path.Combine(build, level.DataFilePath.Replace('/', Path.DirectorySeparatorChar));
            var target = Path.Combine(output, level.Chapter + "_" + level.Code + ".glb");
            var result = await BethesdaSceneWorkflow.ConvertAsync(input, null, false, target,
                new ModelConvertOptions("glb", overwrite: true), null, cancellationToken: token);
            foreach (var item in result.Items)
            {
                TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{level.Chapter}/{level.Code}: {item.Outcome}, {item.BytesWritten} bytes, {item.Elapsed.TotalSeconds:0.0} s {item.Reason}"));
            }
        }
    }
}

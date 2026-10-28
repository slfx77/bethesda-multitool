using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     A generator, never a gate (psp-zone-export, the owner's sky-export card): converts the card's zones of the
///     2007-1-31 build with <c>scene convert</c>'s own path to <c>TestOutput/oblivion-psp-zone-glb/&lt;zone&gt;.glb</c>
///     (a container entry's output is planned as a directory, so each zone converts into a staging folder and its one GLB
///     is moved to that name; the log names the planned and the final path)
///     (rhalta_7, entry 133: one sky dome of 10 atomics, 2 additive, 54 glows; the alternates Rhalta_5 and DaggerfallOb_1;
///     Hub_3 and Rhalta_2 for the additive pictures) and logs each outcome. The dome is exported as the reader exports
///     it, at the identity with the sky presentation (owner call O-1); production code never drops it, so the card's
///     "without" picture is made in the viewer by hiding the dome's root node. It asserts nothing; it is explicit (run
///     it by name) and needs <c>RUN_BUCKET_B=1</c>.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class OblivionPspZoneGlbTool
{
    /// <summary>The output folder, under the repository's TestOutput (a stable name, review R-20).</summary>
    private const string OutputFolder = "oblivion-psp-zone-glb";

    private static readonly string[] Zones = ["rhalta_7", "Rhalta_5", "DaggerfallOb_1", "Hub_3", "Rhalta_2"];

    /// <summary>Writes one GLB per listed zone (see the type remarks).</summary>
    [Fact(Explicit = true)]
    public async Task WriteTheSkyCardZones()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Travels.OblivionPspBuild("2007-1-31");
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-1-31"));
        var token = TestContext.Current.CancellationToken;
        var output = Path.Combine(SourceContract.RepoRoot, "TestOutput", OutputFolder);
        Directory.CreateDirectory(output);
        foreach (var zone in Zones)
        {
            var target = Path.Combine(output, zone + ".glb");
            var staging = Path.Combine(output, "staging-" + zone);
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }

            try
            {
                var result = await BethesdaSceneWorkflow.ConvertAsync(build, zone, false, staging,
                    new ModelConvertOptions("glb"), null, cancellationToken: token);
                foreach (var item in result.Items)
                {
                    var written = item.Outcome == ModelItemOutcome.Converted && item.Item.OutputPath is { } path
                        ? path
                        : null;
                    if (written is not null)
                    {
                        File.Move(written, target, true);
                    }

                    TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{zone}: {item.Outcome}, {item.BytesWritten} bytes, {item.Elapsed.TotalSeconds:0.0} s, " +
                        $"planned {item.Item.OutputPath ?? "none"}, " +
                        $"final {(written is null ? "none" : target)} {item.Reason}"));
                }
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
        }
    }
}

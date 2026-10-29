using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     A measurement, never a gate (FNV-SKYFX open item O-F3): for every NIF of the New Vegas Steam build's mounted
///     Data folder, every shape whose shader property is <c>BSShaderNoLightingProperty</c> is counted by (blend enable,
///     source nibble, destination nibble) with the fog code <see cref="ClassicFogRule" /> gives it and whether that code
///     fogs it differently from the blend-equation-only code the renderer carried before (in particular the blend-off
///     destination 0 / 2 shapes BSShaderNoLighting toggles without a blend-enable test, B1). Written to
///     <c>TestOutput/fnv-skyfx-nolighting-fog-census-&lt;yyyymmdd&gt;/census.tsv</c> and <c>summary.txt</c>; the
///     integrator records the counts and may then pin them. Fallout 3 is not covered: no Fallout 3 build tree is known
///     to <see cref="BuildDataFixtures" />. Explicit, and needs <c>RUN_BUCKET_B=1</c>.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class FalloutNoLightingFogCensusTool
{
    private const string OutputPrefix = "fnv-skyfx-nolighting-fog-census-";

    /// <summary>Counts the NoLighting shapes by blend class and writes the census (see the type summary).</summary>
    [Fact(Explicit = true)]
    public void WritesTheNoLightingFogClassCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var mount = BuildDataFixtures.OpenData(BuildDataFixtures.NewVegasPc, out var dataDirectory);
        Assert.SkipWhen(mount is null, "The New Vegas Steam build's Data folder is not available.");
        var token = TestContext.Current.CancellationToken;

        var rows = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int nifs = 0, unreadable = 0, shapes = 0, noLighting = 0, changed = 0;
        foreach (var entry in mount!.EnumerateFiles())
        {
            token.ThrowIfCancellationRequested();
            if (!entry.Path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            nifs++;
            NifRenderableModel? model;
            try
            {
                var bytes = mount.TryReadAllBytes(entry.Path);
                var nif = bytes is null ? null : NifParser.Parse(bytes);
                model = bytes is null || nif is null ? null : NifGeometryExtractor.Extract(bytes, nif);
            }
            catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException
                                           or InvalidOperationException or NotSupportedException
                                           or EndOfStreamException or OverflowException)
            {
                model = null;
            }

            if (model is null)
            {
                unreadable++;
                continue;
            }

            foreach (var submesh in model.Submeshes)
            {
                shapes++;
                if (!ClassicFogRule.IsNoLightingShaderProperty(submesh.ShaderMetadata))
                {
                    continue;
                }

                noLighting++;
                var alpha = NifAlphaClassifier.Classify(submesh, null);
                var equation = NifD3D12BlendMapper.ClassifyOperation(alpha.HasAlphaBlend, alpha.SrcBlendMode,
                    alpha.DstBlendMode);
                var code = ClassicFogRule.EncodeShaderCode(equation, ClassicFogFamily.FalloutNoLighting,
                    alpha.HasAlphaBlend, alpha.DstBlendMode);
                var differs = FogsDifferently(code, (float)equation);
                if (differs)
                {
                    changed++;
                }

                var key = string.Create(CultureInfo.InvariantCulture,
                    $"{(alpha.HasAlphaBlend ? 1 : 0)}\t{alpha.SrcBlendMode}\t{alpha.DstBlendMode}\t{equation}\t{code}\t{(differs ? 1 : 0)}");
                rows[key] = rows.TryGetValue(key, out var count) ? count + 1 : 1;
            }
        }

        var output = Path.Combine(SourceContract.RepoRoot, "TestOutput",
            OutputPrefix + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(output);
        var table = new StringBuilder("blend\tsrc\tdst\tequation\tcode\tfogs_differently_from_head\tshapes\n");
        foreach (var (key, count) in rows)
        {
            table.Append(key).Append('\t').Append(count.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        File.WriteAllText(Path.Combine(output, "census.tsv"), table.ToString());
        File.WriteAllText(Path.Combine(output, "summary.txt"), string.Create(CultureInfo.InvariantCulture,
            $"data {dataDirectory}\nnifs {nifs}\nunreadable {unreadable}\nshapes {shapes}\nnolighting {noLighting}\nfog_changed_against_head {changed}\n"));
        TestContext.Current.SendDiagnosticMessage(
            $"NoLighting census: {noLighting} NoLighting shapes in {nifs} NIFs, {changed} fogged differently; {output}");
    }

    /// <summary>Whether two fog codes give different results anywhere on a small grid of colors, fog colors and amounts.</summary>
    private static bool FogsDifferently(float code, float head)
    {
        foreach (var c in new[] { 0.1f, 0.5f, 0.9f })
        {
            foreach (var amount in new[] { 0.25f, 0.5f, 0.75f })
            {
                var color = new System.Numerics.Vector3(c, c * 0.5f, 1f - c);
                var fog = new System.Numerics.Vector3(0.3f, 0.6f, 0.8f);
                var difference = ClassicFogRule.Composite(color, fog, amount, code) -
                                 ClassicFogRule.Composite(color, fog, amount, head);
                if (MathF.Abs(difference.X) + MathF.Abs(difference.Y) + MathF.Abs(difference.Z) > 1e-4f)
                {
                    return true;
                }
            }
        }

        return false;
    }
}

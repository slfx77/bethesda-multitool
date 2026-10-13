using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the two object mesh readers on both discs (BoS level plan, slice S8): the
///     probes claim exactly each console's mesh sections and none of the other's, and every distinct mesh reads into a
///     structurally valid document whose totals match the Python mirror of the builders (scripts/census_probes.py,
///     scripts/census_documents.py, 2026-10-12).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosMeshModelRetailTests
{
    [Fact]
    public void TheProbesClaimExactlyEachConsolesMeshSectionsAndNoneOfTheOthers()
    {
        var ps2 = ProbeCensus(BosMeshRetailCorpus.RequirePs2Data());
        var xbox = ProbeCensus(BosMeshRetailCorpus.RequireXboxResx());

        // PS2: 2,356 mesh sections, 57 of them past the 64 KiB prefix; the Xbox probe claims none.
        Assert.Equal((2299, 57, 0, 0), ps2);

        // Xbox: 2,358 mesh sections, 127 past the prefix; the PS2 probe claims none.
        Assert.Equal((0, 0, 2231, 127), xbox);
    }

    [Fact]
    public void EveryDistinctPs2MeshReadsIntoAValidDocument()
    {
        var totals = ReadAll(BosMeshRetailCorpus.RequirePs2Data(), new BosPs2MeshModelReader(),
            static bytes => BosPs2Mesh.TryReadLayout(bytes, bytes.Length, out _, out _));

        // 615 documents, 1,188 submesh nodes (9 hidden by default), 337,719 triangles over 371,361 vertices: the strip
        // replay's kept triangles, one vertex per distinct (pool vertex, slot UV) of a batch.
        Assert.Equal((615, 1188, 9, 337719, 371361), totals);
    }

    [Fact]
    public void EveryDistinctXboxMeshReadsIntoAValidDocument()
    {
        var totals = ReadAll(BosMeshRetailCorpus.RequireXboxResx(), new BosXboxMeshModelReader(),
            static bytes => BosXboxMesh.IsMesh(bytes));

        // 614 documents, 1,187 segment nodes (9 hidden by default, each drawn alone), 336,943 triangles over 308,449
        // vertices; no kept triangle crosses a seam.
        Assert.Equal((614, 1187, 9, 336943, 308449), totals);
    }

    /// <summary>(PS2 Confirmed, PS2 Tentative, Xbox Confirmed, Xbox Tentative) over every section under a root.</summary>
    private static (int, int, int, int) ProbeCensus(string root)
    {
        int ps2Confirmed = 0, ps2Tentative = 0, xboxConfirmed = 0, xboxTentative = 0;
        foreach (var section in BosMeshRetailCorpus.Sections(root, out _, out _))
        {
            var prefix = BosMeshRetailCorpus.Read(section, ModelSourceCandidate.MaximumProbeBytes);
            var complete = prefix.Length == section.Section.Size;
            var ps2 = BosMeshModelProbe.ProbePs2(prefix, section.Section.Size, complete);
            var xbox = BosMeshModelProbe.ProbeXbox(prefix, section.Section.Size, complete);
            ps2Confirmed += ps2.Confidence == ModelProbeConfidence.Confirmed ? 1 : 0;
            ps2Tentative += ps2.Confidence == ModelProbeConfidence.Tentative ? 1 : 0;
            xboxConfirmed += xbox.Confidence == ModelProbeConfidence.Confirmed ? 1 : 0;
            xboxTentative += xbox.Confidence == ModelProbeConfidence.Tentative ? 1 : 0;
        }

        return (ps2Confirmed, ps2Tentative, xboxConfirmed, xboxTentative);
    }

    /// <summary>Reads every distinct mesh under a root and returns (documents, parts, hidden parts, triangles, vertices).</summary>
    private static (int, int, int, long, long) ReadAll(string root, IModelSourceReader reader, Func<byte[], bool> isMesh)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int documents = 0, parts = 0, hidden = 0;
        long triangles = 0, vertices = 0;
        foreach (var section in BosMeshRetailCorpus.Sections(root, out _, out _))
        {
            if (section.Section.Size > BosMeshModelFormat.MaximumSourceBytes)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (!isMesh(bytes) || !seen.Add(Convert.ToHexString(SHA256.HashData(bytes))))
            {
                continue;
            }

            var source = new InMemoryAssetSource("memory");
            var item = new ModelSourceItem(source, source.Add("#" + section.Section.Tag.ToString("X8", CultureInfo.InvariantCulture), bytes));
            using var input = new MemoryStream(bytes, false);
            var result = reader.Read(item, new ModelReadContext(item, input, BethesdaModelRegistration.CreateCache()),
                CancellationToken.None);
            SceneValidation.ValidateStructure(result.Document);
            Assert.True(result.Coverage.TotalCount > 0);

            documents++;
            parts += result.Document.Nodes.Count - 1;
            hidden += result.Document.LayerSets.Sum(static layer => layer.Members.Count);
            triangles += result.Document.Meshes.Sum(static mesh => mesh.Primitives.Sum(static p => p.Indices.Count / 3));
            vertices += result.Document.Meshes.Sum(static mesh => mesh.Primitives.Sum(static p => p.Vertices.Count));
        }

        return (documents, parts, hidden, triangles, vertices);
    }
}

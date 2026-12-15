using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the <c>.CLP</c> archive backend on both discs (BoS level plan, slice S8):
///     every clump opens through the probe chain with the names the backend gives, and <c>mesh info --entry</c> reaches a
///     mesh section of a level clump on each console. Numbers measured by scripts/census_entry_names.py (2026-10-12);
///     the PS2 disc's named sections went from 396 to 445 with MOVIES.CLP's names (BOS-PS2-MOVIES oracle/newnames.py),
///     and 468 more on each disc with the level scripts' stream names (BOS-PS2-AUDIO oracle/known.py).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosClumpBackendRetailTests
{
    [Fact]
    public void EveryPs2ClumpOpensThroughTheProbeChainWithKnownNamesAndRepeatedTags()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var (clumps, sections, known, repeated, lines) = Census(data);

        Assert.Equal((227, 21092, 913, 18), (clumps, sections, known, repeated));
        Assert.Equal((26, 1118, 268, 19), lines);
    }

    [Fact]
    public void EveryXboxClumpButTheEmptyMoviesClpOpensThroughTheProbeChain()
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var (clumps, sections, known, repeated, lines) = Census(resx);

        Assert.Equal((230, 21905, 802, 17), (clumps, sections, known, repeated));
        Assert.Equal((26, 1106, 256, 25), lines);

        // ⛔ The one refusal: movies.clp is an empty file, so it is not an archive and the probe chain does not claim it.
        var movies = Path.Combine(resx, "movies.clp");
        Assert.False(BosClumpBackend.TryProbe(movies));
        Assert.False(BethesdaModelWorkflow.IsArchive(movies));
    }

    [Fact]
    public async Task MeshInfoEntryReachesAMeshSectionOfBarOnBothConsoles()
    {
        var ps2 = Path.Combine(BosMeshRetailCorpus.RequirePs2Data(), "C1", "BAR", "BAR.CLP");
        var xbox = Path.Combine(BosMeshRetailCorpus.RequireXboxResx(), "c1", "BAR", "BAR.clp");

        foreach (var (clump, format) in new[] { (ps2, "bmt.bos.mesh.ps2"), (xbox, "bmt.bos.mesh.xbox") })
        {
            using var reader = ArchiveReader.Open(clump);
            var entry = reader.ListFiles().First(candidate => format.EndsWith("ps2", StringComparison.Ordinal)
                ? BosPs2Mesh.IsMesh(reader.Extract(candidate))
                : BosXboxMesh.IsMesh(reader.Extract(candidate)));

            var info = await BethesdaModelWorkflow.InfoAsync(clump, entry.FullPath, null, null,
                memory: new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)),
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(ModelInfoStatus.Completed, info.Status);
            Assert.Equal(format, info.Document!.Format);
            Assert.True(info.Document.Faces > 0);
        }
    }

    /// <summary>
    ///     Opens every clump under a root through <see cref="ArchiveReader" /> and counts what it lists: its sections,
    ///     and, for a level's streamed clump, the entries of its voice bank.
    /// </summary>
    private static (int Clumps, int Sections, int Known, int Repeated,
        (int Banks, int Entries, int Repeated, int Empty) Lines) Census(string root)
    {
        var (banks, entries, again, empty) = (0, 0, 0, 0);
        var clumps = 0;
        var sections = 0;
        var known = 0;
        var repeated = 0;
        foreach (var path in BosMeshRetailCorpus.ClumpFiles(root).Where(BosClumpBackend.TryProbe))
        {
            using var reader = ArchiveReader.Open(path);
            Assert.Equal("CLP (Brotherhood of Steel clump)", reader.FormatName);
            clumps++;
            var before = entries;
            foreach (var entry in reader.ListFiles())
            {
                if (entry.FolderPath == BosClumpBackend.VoiceFolder)
                {
                    entries++;
                    again += entry.Name.Contains(BosClumpBackend.DuplicateSeparator, StringComparison.Ordinal) ? 1 : 0;
                    empty += entry.Size == 0 ? 1 : 0;
                    continue;
                }

                sections++;
                repeated += entry.Name.Contains(BosClumpBackend.DuplicateSeparator, StringComparison.Ordinal) ? 1 : 0;
                known += entry.FullPath.StartsWith(BosClumpBackend.TagPrefix, StringComparison.Ordinal) ? 0 : 1;
            }

            banks += entries > before ? 1 : 0;
        }

        return (clumps, sections, known, repeated, (banks, entries, again, empty));
    }
}

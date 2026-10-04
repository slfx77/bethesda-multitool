using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Cut-1c plan decision D6 (slice 8): a numbered XnGine BSA lists the k-th later record of a repeated id as
///     <c>&lt;id&gt;~&lt;k&gt;</c>, so every record has its own path, the bare id names the first record, and a
///     <c>mesh convert --all</c> plan has no output collision. The archives are written by
///     <see cref="ClassicContainerFixture" />, which shares no code with the parser, and read back through the
///     production <see cref="ArchiveReader" /> and browse source.
/// </summary>
public sealed class XnGineBsaDuplicateNameTests : IDisposable
{
    private static readonly byte[] PayloadA = Encoding.ASCII.GetBytes("FIRST-5090");
    private static readonly byte[] PayloadB = Encoding.ASCII.GetBytes("ID-1");
    private static readonly byte[] PayloadC = Encoding.ASCII.GetBytes("SECOND-5090-LONGER");
    private static readonly byte[] PayloadD = Encoding.ASCII.GetBytes("THIRD-5090");

    private readonly ClassicContainerFixture _fixture = new();

    public void Dispose()
    {
        _fixture.Dispose();
    }

    /// <summary>
    ///     The listing names the later records of 5090 by their ordinal and each name extracts its own record; the bare id
    ///     names the first record. Control: the parser's own directory repeats the name, so the fixture really carries
    ///     the duplicates the listing resolves.
    /// </summary>
    [Fact]
    public void ANumberedArchive_NamesTheLaterRecordsOfARepeatedId_AndEachNameExtractsItsOwnRecord()
    {
        var path = _fixture.WriteNumberedBsa((5090u, PayloadA), (1u, PayloadB), (5090u, PayloadC), (5090u, PayloadD));
        using var reader = ArchiveReader.Open(path);

        var names = reader.ListFiles().Select(static entry => entry.FullPath).ToArray();

        Assert.Equal(["5090", "1", "5090~1", "5090~2"], names);
        Assert.Equal(PayloadA, reader.ReadFile("5090"));
        Assert.Equal(PayloadB, reader.ReadFile("1"));
        Assert.Equal(PayloadC, reader.ReadFile("5090~1"));
        Assert.Equal(PayloadD, reader.ReadFile("5090~2"));
        Assert.All(reader.ListFiles(), static entry => Assert.Equal(string.Empty, entry.Extension));
        Assert.Equal(["5090", "1", "5090", "5090"],
            XnGineBsaParser.Parse(path).Entries.Select(static entry => entry.Name).ToArray());
    }

    /// <summary>
    ///     The names are stable (two listings agree) and reversible: every listed name splits back into its record's
    ///     directory name and the number of earlier records with that id. Controls: names that are not a numbered
    ///     archive's listing (a named entry with a tilde, a leading zero, <c>~0</c>, an empty part) do not split.
    /// </summary>
    [Fact]
    public void TheNames_AreStableAndReversible()
    {
        var path = _fixture.WriteNumberedBsa((5090u, PayloadA), (1u, PayloadB), (5090u, PayloadC), (5090u, PayloadD));
        using var reader = ArchiveReader.Open(path);
        var first = reader.ListFiles();
        var second = reader.ListFiles();

        Assert.Equal(first.Select(static e => e.FullPath), second.Select(static e => e.FullPath));
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in first)
        {
            var record = (XnGineBsaEntry)entry.Record;
            var earlier = seen.GetValueOrDefault(record.Name);
            seen[record.Name] = earlier + 1;
            Assert.True(XnGineBsaBackend.TryParseNumberedName(entry.FullPath, out var recordName, out var occurrence));
            Assert.Equal(record.Name, recordName);
            Assert.Equal(earlier, occurrence);
            Assert.Equal(entry.FullPath, XnGineBsaBackend.DuplicateName(recordName, occurrence));
        }

        foreach (var name in new[] { "CYLIND~1.3D", "05090", "5090~0", "5090~01", "~1", "5090~", "", "12a", "4294967296" })
        {
            Assert.False(XnGineBsaBackend.TryParseNumberedName(name, out _, out _), name);
        }

        Assert.True(XnGineBsaBackend.TryParseNumberedName("4294967295~2", out var top, out var two));
        Assert.Equal(("4294967295", 2), (top, two));
    }

    /// <summary>
    ///     A named archive keeps its directory names: no retail named archive repeats a name, and a real name may carry a
    ///     tilde (3D.BSA's CYLIND~1.3D), so a suffix there could collide. Control: a suffixing rule applied to named
    ///     archives would list the second A.3D as A.3D~1.
    /// </summary>
    [Fact]
    public void ANamedArchive_KeepsItsNames_IncludingATildeAndARepeat()
    {
        var path = _fixture.WriteNamedBsa(("CYLIND~1.3D", PayloadA, false), ("A.3D", PayloadB, false),
            ("A.3D", PayloadC, false));
        using var reader = ArchiveReader.Open(path);

        Assert.Equal(["CYLIND~1.3D", "A.3D", "A.3D"], reader.ListFiles().Select(static e => e.FullPath).ToArray());
        Assert.DoesNotContain(reader.ListFiles(), static e => e.FullPath == "A.3D~1");
        Assert.Equal(".3d", reader.ListFiles()[0].Extension);
    }

    /// <summary>
    ///     <c>mesh convert &lt;archive&gt;</c> without an entry plans every record of a repeated id to its own output
    ///     (<c>5090.glb</c>, <c>5090~1.glb</c>) with no collision. Control: the same items planned under the directory's
    ///     own names (the listing before D6) map two records to <c>5090.glb</c>, which the Shared planner reports as an
    ///     output collision.
    /// </summary>
    [Fact]
    public async Task ConvertAllPlans_AnOutputPerRecord_AndTheDirectoryNamesWouldCollide()
    {
        var token = TestContext.Current.CancellationToken;
        var record = XnGineTestMeshBuilder.EightByteRecord();
        var path = _fixture.WriteNumberedBsa((5090u, record), (1u, record), (5090u, record));
        var output = Path.Combine(Path.GetDirectoryName(path)!, "out");
        await using var source = BethesdaModelWorkflow.OpenArchive(path);
        var planner = new ModelOutputPlanner(BethesdaModelWorkflow.CreateReaders(),
            new ModelWriterRegistry([new ModelGlbWriter()]));

        var request = await ModelInputExpansion.CreateRequestAsync(ModelInputExpansion.ContainerAsync(source, path,
            cancellationToken: token), output, new ModelConvertOptions("glb"), cancellationToken: token);
        var plan = await planner.PlanAsync(request, token);

        Assert.DoesNotContain(plan.Errors, static issue => issue.Code == "output-collision");
        Assert.Equal(["1.glb", "5090.glb", "5090~1.glb"],
            plan.Items.Select(static item => Path.GetFileName(item.OutputPath!)).Order(StringComparer.Ordinal).ToArray());

        var raw = request.Inputs.Select(item =>
        {
            Assert.True(XnGineBsaBackend.TryParseNumberedName(item.RelativePath, out var recordName, out _));
            return ModelInputItem.ContainerEntry(item.Source, path, recordName);
        }).ToList();
        var rawPlan = await planner.PlanAsync(new ModelOutputRequest(raw, output, new ModelConvertOptions("glb")), token);
        Assert.Single(rawPlan.Errors, static issue => issue.Code == "output-collision");
    }
}

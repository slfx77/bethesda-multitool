using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The <c>multitool.mesh-census/1</c> writer (plan section 2) on a small hand-built document: the schema id and the
///     fixed top-level property order, the per-file members, the vocabulary of every registered reader, and determinism
///     (one document writes the same bytes twice, and a map built in another insertion order writes the same bytes).
/// </summary>
/// <remarks>Control: one changed tag changes the bytes, so the comparison sees content.</remarks>
public sealed class MeshCensusJsonWriterTests
{
    private static readonly string[] TopLevelOrder =
        ["schema", "options", "readers", "inputs", "files", "keys", "tags", "vocabulary", "cover", "totals"];

    [Fact]
    public async Task TheDocument_HasTheSchemaThePropertyOrderAndTheRows()
    {
        var bytes = await WriteAsync(Document("blend=SRC_ALPHA/INV_SRC_ALPHA", reversedTypes: false));

        using var json = JsonDocument.Parse(bytes);
        var root = json.RootElement;
        Assert.Equal(TopLevelOrder, root.EnumerateObject().Select(static p => p.Name).ToArray());
        Assert.Equal(MeshCensusDocument.Schema, root.GetProperty("schema").GetString());
        Assert.Equal("multitool.mesh-census/1", MeshCensusDocument.Schema);
        Assert.Equal("fnv", root.GetProperty("options").GetProperty("game").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("options").GetProperty("platform").ValueKind);

        var files = root.GetProperty("files");
        Assert.Equal(2, files.GetArrayLength());
        var read = files[0];
        Assert.Equal("Supported", read.GetProperty("verdict").GetString());
        Assert.Equal("20.2.0.7/uv11/bs34/LE", read.GetProperty("key").GetString());
        Assert.Equal(["blend=SRC_ALPHA/INV_SRC_ALPHA", "normals=1"],
            read.GetProperty("tags").EnumerateArray().Select(static t => t.GetString()!).ToArray());
        Assert.Equal(2, read.GetProperty("blockTypes").GetProperty("NiNode").GetInt32());
        Assert.Equal(["NiNode", "NiTriShape"],
            read.GetProperty("blockTypes").EnumerateObject().Select(static p => p.Name).ToArray());
        Assert.Equal(3, read.GetProperty("coverage").GetProperty("total").GetInt32());
        Assert.Equal(4096, read.GetProperty("memory").GetProperty("estimatedBytes").GetInt64());
        Assert.Equal(JsonValueKind.Null, read.GetProperty("memory").GetProperty("peakPrivateBytes").ValueKind);
        Assert.False(read.GetProperty("stopsCensus").GetBoolean());

        var notModel = files[1];
        Assert.Equal("NotAModel", notModel.GetProperty("verdict").GetString());
        Assert.Equal(JsonValueKind.Null, notModel.GetProperty("sha256").ValueKind);
        Assert.Equal(JsonValueKind.Null, notModel.GetProperty("blockTypes").ValueKind);
        Assert.Equal(JsonValueKind.Null, notModel.GetProperty("coverage").ValueKind);

        Assert.Equal("directory", root.GetProperty("inputs")[0].GetProperty("kind").GetString());
        Assert.Equal(1, root.GetProperty("keys").GetArrayLength());
        Assert.Equal(1, root.GetProperty("tags").GetProperty("normals=1").GetInt32());
        var nifVocabulary = root.GetProperty("vocabulary").GetProperty("bmt.nif").GetProperty("absent");
        Assert.Equal(MeshCensusTagFamily.NonUnitNormals, nifVocabulary[0].GetProperty("family").GetString());
        Assert.Equal(0, root.GetProperty("vocabulary").GetProperty("bmt.xngine.3d").GetProperty("absent")
            .GetArrayLength());

        var cover = root.GetProperty("cover");
        Assert.Equal(MeshCensusCover.Method, cover.GetProperty("method").GetString());
        Assert.Equal(MeshCensusCover.TieRule, cover.GetProperty("tieRule").GetString());
        var coverFile = Assert.Single(cover.GetProperty("keys")[0].GetProperty("files").EnumerateArray().ToList());
        Assert.Equal("cover", coverFile.GetProperty("role").GetString());
        Assert.Equal(new string('a', 64), coverFile.GetProperty("sha256").GetString());

        var totals = root.GetProperty("totals");
        Assert.Equal(2, totals.GetProperty("files").GetInt32());
        Assert.Equal(1, totals.GetProperty("notModels").GetInt32());
        Assert.False(totals.GetProperty("stopped").GetBoolean());
    }

    [Fact]
    public async Task OneDocument_WritesTheSameBytesTwice_AndAnotherMapOrderChangesNothing()
    {
        var document = Document("blend=SRC_ALPHA/INV_SRC_ALPHA", reversedTypes: false);

        var first = await WriteAsync(document);
        var second = await WriteAsync(document);
        var reordered = await WriteAsync(Document("blend=SRC_ALPHA/INV_SRC_ALPHA", reversedTypes: true));

        Assert.Equal(first, second);
        Assert.Equal(first, reordered);
    }

    [Fact]
    public async Task Control_OneChangedTag_ChangesTheBytes()
    {
        var first = await WriteAsync(Document("blend=SRC_ALPHA/INV_SRC_ALPHA", reversedTypes: false));
        var changed = await WriteAsync(Document("blend=SRC_ALPHA/ONE", reversedTypes: false));

        Assert.NotEqual(first, changed);
    }

    [Fact]
    public async Task TheRelaxedEscaper_KeepsPlusAndSlashLiteral()
    {
        var text = System.Text.Encoding.UTF8.GetString(
            await WriteAsync(Document("blend+test=1", reversedTypes: false)));

        Assert.Contains("\"blend+test=1\"", text, StringComparison.Ordinal);
        Assert.Contains("\"20.2.0.7/uv11/bs34/LE\"", text, StringComparison.Ordinal);
    }

    /// <summary>A two-row document: one read NIF with the given first tag, one non-model, over one directory input.</summary>
    private static MeshCensusDocument Document(string firstTag, bool reversedTypes)
    {
        var types = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, count) in reversedTypes
                     ? new[] { ("NiTriShape", 1), ("NiNode", 2) }
                     : new[] { ("NiNode", 2), ("NiTriShape", 1) })
        {
            types[name] = count;
        }

        var read = new MeshCensusRecord
        {
            InputIndex = 0,
            Entry = "a.nif",
            SourcePath = "a.nif",
            Provenance = @"C:\data\a.nif",
            ExplicitlyNamed = false,
            Size = 1234,
            Sha256 = new string('a', 64),
            Reader = "bmt.nif",
            Verdict = MeshCensusVerdict.Supported,
            Confidence = "Confirmed",
            Evidence = "NIF 20.2.0.7, user 11, BS 34, little-endian",
            Key = "20.2.0.7/uv11/bs34/LE",
            Variants = ["NIF 20.2.0.7, user 11, BS 34, little-endian"],
            BlockTypes = types,
            Tags = [firstTag, "normals=1"],
            Coverage = new MeshCensusCoverageCounts(3, 3, 0, 0),
            NativeRows = 5,
            ElapsedSeconds = 0.25,
            Memory = new MeshCensusMemory(4096, null, 8192)
        };
        var notModel = new MeshCensusRecord
        {
            InputIndex = 0,
            Entry = "notes.txt",
            SourcePath = "notes.txt",
            Size = 5,
            Verdict = MeshCensusVerdict.NotAModel
        };
        MeshCensusReaderInfo[] readers =
        [
            new("bmt.nif", "NIF", ["NIF 20.2.0.7"]),
            new("bmt.xngine.3d", null, [])
        ];
        return MeshCensusDocument.Create(
            MeshCensusOptions.Default with { Game = "fnv" }, readers,
            [new MeshCensusInput(@"C:\data", MeshCensusInputKind.Directory, 2, [])], [read, notModel], false, 1.5);
    }

    /// <summary>Writes a document to bytes.</summary>
    private static async Task<byte[]> WriteAsync(MeshCensusDocument document)
    {
        using var output = new MemoryStream();
        await MeshCensusJsonWriter.WriteAsync(output, document, TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}

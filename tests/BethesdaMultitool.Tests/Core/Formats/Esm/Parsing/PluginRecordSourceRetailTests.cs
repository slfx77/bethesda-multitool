using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Opt-in (RUN_BUCKET_B=1): every nav mesh and every LAND of the installed games reads from the loaded plugin as the
///     scan parsed it. The reading side is a load whose own view of the file is already closed.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class PluginRecordSourceRetailTests
{
    [Theory]
    [InlineData("Oblivion")]
    [InlineData("Fallout3")]
    [InlineData("FalloutNv")]
    [InlineData("Skyrim")]
    [InlineData("SkyrimX360")]
    [InlineData("Fallout4")]
    public async Task EveryRecordReadsAsItWasParsed(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = game switch
        {
            "Oblivion" => RealAssetPaths.Masters.Oblivion(),
            "Fallout3" => RealAssetPaths.Masters.Fallout3(),
            "FalloutNv" => RealAssetPaths.Masters.FalloutNv(),
            "Skyrim" => RealAssetPaths.Masters.Skyrim(),
            "SkyrimX360" => RealAssetPaths.Consoles.SkyrimX360Master(),
            _ => RealAssetPaths.Masters.Fallout4()
        };
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(game));
        var token = TestContext.Current.CancellationToken;

        var analysis = await EsmFileAnalyzer.AnalyzeAsync(path, cancellationToken: token);
        var parsedLands = Lands(analysis);
        var parsedNavMeshes = NavMeshes(ParseNavMeshes(path, analysis));

        using var loaded = SemanticFileLoader.LoadFromAnalysisResult(path, analysis, AnalysisFileType.EsmFile,
            (SemanticFileLoadOptions?)null, token);

        Assert.NotEmpty(parsedLands);
        Assert.Contains(analysis.EsmRecords!.LandRecords, static land => land.VisualData is { IsReadOnDemand: true });
        Assert.Equal(parsedLands, Lands(analysis));
        Assert.Equal(parsedNavMeshes, NavMeshes(loaded.Records.NavMeshes));
        if (game != "Oblivion") // Its pathgrids are parsed whole.
        {
            Assert.NotEmpty(parsedNavMeshes);
            Assert.All(loaded.Records.NavMeshes, static navMesh => Assert.NotNull(navMesh.RawSubrecordsSource));
        }

        TestContext.Current.SendDiagnosticMessage(
            $"{game}: {parsedLands.Count} LAND, {parsedNavMeshes.Count} nav mesh records");
    }

    private static List<NavMeshRecord> ParseNavMeshes(string path, AnalysisResult analysis)
    {
        var length = new FileInfo(path).Length;
        using var file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var accessor = file.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        var context = new RecordParserContext(analysis.EsmRecords!, analysis.FormIdMap, accessor, length);
        return new NavMeshHandler(context).ParseNavMeshes();
    }

    private static SortedDictionary<long, string> Lands(AnalysisResult analysis)
    {
        var digests = new SortedDictionary<long, string>();
        foreach (var land in analysis.EsmRecords!.LandRecords)
        {
            if (land.VisualData is { } visual)
            {
                digests.Add(land.Header.Offset, Digest(visual));
            }
        }

        return digests;
    }

    private static SortedDictionary<uint, string> NavMeshes(List<NavMeshRecord> navMeshes)
    {
        var digests = new SortedDictionary<uint, string>();
        foreach (var navMesh in navMeshes)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var subrecord in navMesh.RawSubrecords)
            {
                hash.AppendData(Encoding.ASCII.GetBytes($"{subrecord.Signature}:{subrecord.Bytes.Length};"));
                hash.AppendData(subrecord.Bytes);
            }

            digests[navMesh.FormId] = Convert.ToHexString(hash.GetHashAndReset());
        }

        return digests;
    }

    private static string Digest(LandVisualData visual)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var layers = visual.TextureLayers;
        hash.AppendData(Encoding.ASCII.GetBytes(
            $"{visual.HasVertexColors},{visual.HasVertexNormals},{visual.HasTextureLayers},{layers.Count};"));
        hash.AppendData(visual.VertexColors ?? []);
        hash.AppendData(visual.VertexNormals ?? []);
        foreach (var layer in layers)
        {
            hash.AppendData(Encoding.ASCII.GetBytes($"{layer with { BlendEntries = [] }}"));
            hash.AppendData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(layer.BlendEntries)));
        }

        hash.AppendData(Encoding.ASCII.GetBytes(string.Join(',', visual.LayerTextureFormIds)));
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

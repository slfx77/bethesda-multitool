using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena wilderness chunk reader: a raw and an RLE chunk read as one wilderness scene in the map frame (column 0
///     east, row 0 north), textured through the default wilderness .INF, with the chunk row keeping any bytes after the
///     stream and no markers row.
/// </summary>
public sealed class ArenaRmdSceneModelReaderTests
{
    /// <summary>
    ///     A raw chunk's wall at index 5 (column 5, row 0 of 64) stands at X 128 (64 - 1 - 5) = 7,424 to 7,552 and Z 0 to
    ///     128: the only geometry above the floor, because a wilderness chunk has no ceiling. The chunk asks for TWN.INF,
    ///     absent here, and says both that it is a default and that it is unavailable.
    /// </summary>
    [Fact]
    public void Read_ARawChunkIsOneWildernessSceneInTheMapFrame()
    {
        var result = ArenaSceneTestData.Read(ArenaSceneTestData.RawRmd(5), "WILD099.RMD");
        var document = result.Document;

        Assert.Equal(ArenaSceneFormat.RmdFormatId, document.SourceFormat);
        Assert.Equal("WILD099", Assert.Single(document.Scenes).Name);
        var raised = document.Meshes.SelectMany(static mesh => mesh.Primitives).SelectMany(static p => p.Vertices)
            .Select(static v => v.Position).Where(static p => p.Y > 0).ToList();
        Assert.NotEmpty(raised);
        Assert.Equal(7424f, raised.Min(static p => p.X));
        Assert.Equal(7552f, raised.Max(static p => p.X));
        Assert.Equal(0f, raised.Min(static p => p.Z));
        Assert.Equal(128f, raised.Max(static p => p.Z));
        Assert.Equal("TWN.INF",
            ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.InfKind)["requested"]!.GetValue<string>());
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.DefaultInf);
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.InfUnavailable);
        Assert.Equal("raw",
            ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.ChunkKind)["form"]!.GetValue<string>());
        Assert.DoesNotContain(document.NativeStates, static s => s.Kind == ArenaSceneNativeState.MarkersKind);
        Assert.Equal(ModelSourceCoverageKind.Typed, Assert.Single(result.Coverage.Classifications).Kind);
    }

    /// <summary>
    ///     An RLE chunk with two bytes after its stream reads the same wall, keeps the two bytes in the chunk row and the
    ///     census (native only), and says so.
    /// </summary>
    [Fact]
    public void Read_AnRleChunkKeepsItsTrailingBytes()
    {
        var bytes = ArenaSceneTestData.RleRmd(5, trailing: 2);

        var result = ArenaSceneTestData.Read(bytes, "WILD098.RMD");

        var row = ArenaMifSceneModelReaderTests.Row(result.Document, ArenaSceneNativeState.ChunkKind);
        Assert.Equal("word-rle", row["form"]!.GetValue<string>());
        Assert.Equal(2, row["trailingBytes"]!.GetValue<int>());
        Assert.Equal(bytes.Length - 2, row["streamBytes"]!.GetValue<int>());
        Assert.Equal("aaaa", row["trailingHex"]!.GetValue<string>());
        Assert.Contains(result.Document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.TrailingBytes);
        Assert.Equal(new[] { ModelSourceCoverageKind.Typed, ModelSourceCoverageKind.NativeOnly },
            result.Coverage.Classifications.Select(static c => c.Kind));
        var raised = result.Document.Meshes.SelectMany(static mesh => mesh.Primitives).SelectMany(static p => p.Vertices)
            .Where(static v => v.Position.Y > 0).ToList();
        Assert.Equal(7424f, raised.Min(static v => v.Position.X));
    }
}

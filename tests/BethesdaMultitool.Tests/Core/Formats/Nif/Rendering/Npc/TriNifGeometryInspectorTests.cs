using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class TriNifGeometryInspectorTests
{
    public TriNifGeometryInspectorTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    [Fact]
    public void Inspect_HeadHumanSiblingNif_HasExactGeometryMatch()
    {
        var triBytes = BuildDataFixtures.Read(
            BuildDataFixtures.NewVegasPcData + @"\meshes\characters\head\headhuman.tri").Data;
        var nifBytes = BuildDataFixtures.Read(
            BuildDataFixtures.NewVegasPcData + @"\meshes\characters\head\headhuman.nif").Data;

        var tri = Assert.IsType<TriParser>(TriParser.Parse(triBytes));
        var inspection = Assert.IsType<TriNifGeometryInspection>(
            TriNifGeometryInspector.Inspect(nifBytes, tri));

        Assert.True(inspection.HasExactGeometryMatch);
        Assert.True(inspection.HasDeclaredTriangleCountMatch);
        Assert.True(inspection.HasVertexCountMatch);
        Assert.Equal(1, inspection.ExactMatchingGeometryBlockCount);
        Assert.Equal(1, inspection.DeclaredTriangleMatchingGeometryBlockCount);
        Assert.Equal(1, inspection.VertexMatchingGeometryBlockCount);
        Assert.Single(inspection.GeometryBlocks);
        Assert.Equal(tri.VertexCount, inspection.GeometryBlocks[0].VertexCount);
        Assert.Equal(tri.TriangleCount, inspection.GeometryBlocks[0].TriangleCount);
        Assert.Equal(tri.TriangleCount, inspection.GeometryBlocks[0].DeclaredTriangleCount);
    }

    [Fact]
    public void Inspect_EyeLeftHumanSiblingNif_HasVertexCountMatchButNotExactTriangleMatch()
    {
        var triBytes = BuildDataFixtures.Read(
            BuildDataFixtures.NewVegasPcData + @"\meshes\characters\head\eyelefthuman.tri").Data;
        var nifBytes = BuildDataFixtures.Read(
            BuildDataFixtures.NewVegasPcData + @"\meshes\characters\head\eyelefthuman.nif").Data;

        var tri = Assert.IsType<TriParser>(TriParser.Parse(triBytes));
        var inspection = Assert.IsType<TriNifGeometryInspection>(
            TriNifGeometryInspector.Inspect(nifBytes, tri));

        Assert.False(inspection.HasExactGeometryMatch);
        Assert.True(inspection.HasDeclaredTriangleCountMatch);
        Assert.True(inspection.HasVertexCountMatch);
        Assert.Equal(0, inspection.ExactMatchingGeometryBlockCount);
        Assert.Equal(1, inspection.DeclaredTriangleMatchingGeometryBlockCount);
        Assert.Equal(1, inspection.VertexMatchingGeometryBlockCount);
        Assert.Single(inspection.GeometryBlocks);
        Assert.Equal(tri.VertexCount, inspection.GeometryBlocks[0].VertexCount);
        Assert.Equal(81, inspection.GeometryBlocks[0].TriangleCount);
        Assert.Equal(tri.TriangleCount, inspection.GeometryBlocks[0].DeclaredTriangleCount);
        Assert.Equal(116, inspection.GeometryBlocks[0].CandidateTriangleWindowCount);
        Assert.Equal(35, inspection.GeometryBlocks[0].DegenerateTriangleCount);
    }
}
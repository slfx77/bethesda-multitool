// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>The user indices are those of Deathclaw.nif: 1 to 10 on its body, 101 on its body cap, 102 on its cripple caps.</summary>
public sealed class FalloutHiddenSubSegmentsTests
{
    [Fact]
    public void AWornShapeLosesItsCapsAndKeepsTheRest()
    {
        var mesh = Mesh();
        var shown = FalloutHiddenSubSegments.WithoutCaps(mesh, [new(1, 0, 1), new(102, 3, 1), new(100, 6, 1)]);
        Assert.Equal(new ushort[] { 0, 1, 2 }, shown?.Triangles);
        Assert.Equal(9, mesh.Triangles.Length);
    }

    [Fact]
    public void AShapeThatIsAllCapIsLeftOut()
    {
        Assert.Null(FalloutHiddenSubSegments.WithoutCaps(Mesh(), [new(101, 0, 3)]));
    }

    [Theory]
    [InlineData(99u)]
    [InlineData(103u)]
    [InlineData(30u)]
    public void OtherSubSegmentsStay(uint user)
    {
        var mesh = Mesh();
        Assert.Same(mesh, FalloutHiddenSubSegments.WithoutCaps(mesh, [new(user, 0, 3)]));
    }

    private static RenderableSubmesh Mesh() => new()
    {
        ShapeName = "Deathclaw",
        Positions = new float[27],
        Triangles = [0, 1, 2, 3, 4, 5, 6, 7, 8]
    };
}

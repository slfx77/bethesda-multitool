using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public class DialogueFaceFramingTests
{
    [Theory]
    [InlineData(BethesdaGame.Oblivion, 0f)]
    [InlineData(BethesdaGame.FalloutNewVegas, -5f)]
    public void HorizontalReferenceCapIsConvertedToVertical(BethesdaGame game, float zOffset)
    {
        var face = new DialogueFaceFraming(new Vector3(3, 4, 70), 8);
        Assert.True(face.TryLens(game, 1, out var target, out var fov));
        Assert.Equal(new Vector3(3, 4, 70 + zOffset), target);
        Assert.InRange(fov * 180 / MathF.PI, 59.83f, 59.85f);
    }

    [Fact]
    public void SphereCoversOnlyProvidedVertices()
    {
        Vector3[] points = [new(-3, 0, 10), new(3, 0, 10), new(0, 2, 10), new(0, -2, 10)];
        var sphere = DialogueFaceFraming.Measure(() => points);
        Assert.Equal(new DialogueFaceFraming(new Vector3(0, 0, 10), 3), sphere);
        Assert.Null(DialogueFaceFraming.Measure(() => Array.Empty<Vector3>()));
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>A card keeps its middle in the tangent and the way to its corner, across the screen, in the bitangent.</summary>
public sealed class ViewerCardTransformTests
{
    [Fact]
    public void A_card_moves_and_grows_with_its_bone_and_does_not_turn()
    {
        GpuMeshUploader.GpuVertex[] corner =
        [
            new() { Position = new Vector3(11, 0, 2), Tangent = new Vector3(10, 0, 0), Bitangent = new Vector3(1, 2, 0.5f) }
        ];
        var world = Matrix4x4.CreateScale(3) * Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, 100);

        BethesdaViewerScenePoseMaterializer12.TransformCards(corner, world);

        Assert.Equal(0f, Vector3.Distance(new Vector3(0, 30, 100), corner[0].Tangent), 4);
        Assert.Equal(0f, Vector3.Distance(new Vector3(3, 30, 106), corner[0].Position), 4);
        Assert.Equal(0f, Vector3.Distance(new Vector3(3, 6, 0.5f), corner[0].Bitangent), 4);
    }

    /// <summary>The dark plane of a spectral hound reaches far under the ground and must not shrink the hound.</summary>
    [Fact]
    public void A_veil_counts_for_the_size_of_a_model_and_not_for_that_of_an_actor()
    {
        Assert.Equal([false, true], Clouds(BethesdaViewerScenePurpose.CreatureAppearance, false, true));
        Assert.Equal([false, false], Clouds(BethesdaViewerScenePurpose.RawNif, false, true));
        Assert.Equal([false, false], Clouds(BethesdaViewerScenePurpose.CreatureAppearance, true, true));
    }

    private static bool[] Clouds(BethesdaViewerScenePurpose purpose, params bool[] veils)
    {
        var scene = new BethesdaViewerScene("hound", purpose, game: BethesdaGame.Skyrim);
        foreach (var isVeil in veils)
        {
            scene.MeshParts.Add(new BethesdaViewerMeshPart
            {
                Name = "Part",
                NodeIndex = BethesdaViewerScene.RootNodeIndex,
                Submesh = new RenderableSubmesh
                {
                    Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
                    Triangles = [0, 1, 2],
                    IsBillboard = isVeil
                }
            });
        }

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        return [.. Enumerable.Range(0, veils.Length)
            .Select(part => BethesdaViewerScenePoseMaterializer12.IsCloudOnActor(decoded, part))];
    }
}

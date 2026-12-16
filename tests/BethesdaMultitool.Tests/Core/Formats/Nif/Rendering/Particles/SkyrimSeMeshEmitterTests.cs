using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

/// <summary>A spriggan's leaves start from small hidden spheres, whose shapes hold their own vertices in Skyrim SE.</summary>
public sealed class SkyrimSeMeshEmitterTests
{
    [Fact]
    public void Particles_start_on_a_shape_that_holds_its_own_vertices()
    {
        var builder = new NifTestFileBuilder(false, 100, 12);
        builder.AddBlock("BSTriShape", static writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0x0F).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.F32s(0, 0, 0, 5).Ref(-1).Ref(-1).Ref(-1);
            writer.U32(4).U32(1u << 12).U16(1).U16(3).U32(3 * 16 + 3 * 2);
            writer.F32s(0, 0, 0, 0, 2, 0, 0, 0, 0, 3, 0, 0).U16(0).U16(1).U16(2).U32(0);
        });
        var data = builder.Build();
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var emitter = new ParticleEmitterDefinition { Shape = ParticleEmitterShape.Mesh, EmitterMeshIndices = [0] };

        NifParticleSystemExtractor.ResolveMeshEmitterGeometry(data, nif, new ParticleSystemDefinition { Emitter = emitter },
            Matrix4x4.CreateTranslation(10, 0, 0),
            new Dictionary<int, Matrix4x4> { [0] = Matrix4x4.CreateTranslation(10, 0, 5) });

        Assert.Equal([new Vector3(0, 0, 5), new Vector3(2, 0, 5), new Vector3(0, 3, 5)], emitter.MeshVertices);
        Assert.Equal([0, 1, 2], emitter.MeshTriangles);
        Assert.Equal(new Vector3(2, 3, 5), emitter.MeshBoundsMax);
    }
}

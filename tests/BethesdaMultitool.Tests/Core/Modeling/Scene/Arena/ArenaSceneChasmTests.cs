using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The chasm surfaces in the Arena scene document (<see cref="ArenaSceneTextures" />, <see cref="ArenaChasmSurfaces" />)
///     on a 3 x 3 interior with a wet chasm at (1, 1) and a dry one at (0, 2), its wet wall texture WET.IMG holding index
///     0 first in row 19 (the WCAS family's water line, 27.6875 below the floor): the water binds rows 36 to 72 of frame 0
///     of WATERANI.RCI, unlit and double-sided, through a second sampler that mirrors in both axes, and lies at -27.6875;
///     the dry pit closes at -98 with an unlit material of PAL.COL entry 0x70; an inspection read resolves the water line
///     without the codec.
/// </summary>
public sealed class ArenaSceneChasmTests
{
    private const string ChasmInf =
        "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*DRYCHASM\r\nDRY.IMG\r\n*WETCHASM\r\nWET.IMG\r\n";

    /// <summary>
    ///     A conversion read: the water material samples a 320 x 37 image whose original is bytes 11,520 to 23,359 of the
    ///     file, through sampler 1 (mirrored repeat in both axes); its quad lies at -27.6875 with UVs of its world X / 320
    ///     and Z / 37; the wet walls span v 0.02 to 0.296875 (texels 1.28 and 19 of 64). The dry fill is the sRGB PAL.COL
    ///     entry 0x70 of the fixture palette, (112, 143, 56), linearized, with no texture.
    /// </summary>
    [Fact]
    public void Conversion_BindsTheCroppedFrameMirrored_AndTheDryFill()
    {
        var rci = Rci();
        var document = Read(Companions(rci), ModelReadPurpose.Conversion, new ArenaSceneTestData.SpyCodec()).Document;

        var water = Material(document, ArenaSceneTextures.WaterMaterialName);
        Assert.True(water.Unlit);
        Assert.True(water.DoubleSided);
        var binding = Assert.NotNull(water.Texture);
        Assert.Equal(1, binding.SamplerIndex);
        Assert.Equal(new SceneSampler(SceneTextureWrap.MirroredRepeat, SceneTextureWrap.MirroredRepeat),
            document.Samplers[1]);
        var source = document.Images[binding.ImageIndex].Source;
        Assert.NotNull(source);
        var original = source.Original;
        Assert.NotNull(original);
        Assert.Equal(rci.AsSpan(11520, 11840).ToArray(), original.Content.ToArray());
        var standard = source.StandardPayload;
        Assert.NotNull(standard);
        Assert.Equal(320, standard.Descriptor.Width);
        Assert.Equal(37, standard.Descriptor.Height);

        var surface = Assert.Single(Primitives(document, ArenaSceneTextures.WaterMaterialName));
        Assert.All(surface.Vertices, static vertex =>
        {
            Assert.Equal(-27.6875f, vertex.Position.Y);
            Assert.Equal(new Vector2(vertex.Position.X / 320f, vertex.Position.Z / 37f), vertex.TexCoord);
        });
        var wall = Assert.Single(Primitives(document, "WET.IMG"));
        Assert.Equal([0.02f, 0.296875f],
            wall.Vertices.Select(static vertex => MathF.Round(vertex.TexCoord.Y, 6)).Distinct().Order().ToArray());

        var dry = Material(document, ArenaSceneTextures.DryFillMaterialName);
        Assert.True(dry.Unlit);
        Assert.Null(dry.Texture);
        Assert.Equal(new Vector4(XnGineModelTextures.SrgbToLinear(112), XnGineModelTextures.SrgbToLinear(143),
            XnGineModelTextures.SrgbToLinear(56), 1f), dry.BaseColor);
        Assert.All(Assert.Single(Primitives(document, ArenaSceneTextures.DryFillMaterialName)).Vertices,
            static vertex => Assert.Equal(-98f, vertex.Position.Y));
    }

    /// <summary>
    ///     An inspection read decodes no pixel and encodes nothing, yet still reads the water line from WET.IMG's stored
    ///     bytes and still describes the water image (no standard payload).
    /// </summary>
    [Fact]
    public void Inspection_ReadsTheWaterLineWithoutTheCodec()
    {
        var codec = new ArenaSceneTestData.SpyCodec();
        var document = Read(Companions(Rci()), ModelReadPurpose.Inspection, codec).Document;

        Assert.Equal(0, codec.Decodes);
        Assert.Equal(0, codec.Encodes);
        Assert.All(Assert.Single(Primitives(document, ArenaSceneTextures.WaterMaterialName)).Vertices,
            static vertex => Assert.Equal(-27.6875f, vertex.Position.Y));
        var binding = Assert.NotNull(Material(document, ArenaSceneTextures.WaterMaterialName).Texture);
        Assert.Null(document.Images[binding.ImageIndex].Source!.StandardPayload);
    }

    /// <summary>
    ///     Without WATERANI.RCI the water keeps its unlit white material, its row and the unresolved-texture diagnostic name
    ///     it, and the document carries only the repeating sampler.
    /// </summary>
    [Fact]
    public void MissingSurfaceFile_LeavesTheWaterUntextured_AndSaysSo()
    {
        var companions = Companions(Rci());
        companions.Remove(ArenaChasmSurfaces.WaterFileName);
        var document = Read(companions, ModelReadPurpose.Inspection, null).Document;

        var water = Material(document, ArenaSceneTextures.WaterMaterialName);
        Assert.Null(water.Texture);
        Assert.Equal(Vector4.One, water.BaseColor);
        Assert.Single(document.Samplers);
        var diagnostic = Assert.Single(document.Diagnostics,
            static d => d.Code == ArenaSceneDiagnostics.TextureUnresolved);
        Assert.Contains(ArenaSceneTextures.WaterMaterialName, diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)),
            StringComparison.Ordinal);
    }

    private static ModelReadResult Read(Dictionary<string, byte[]> companions, ModelReadPurpose purpose,
        IArenaSceneTextureCodec? codec)
    {
        var map = new ArenaSceneTestData.Map(3, 3);
        map.AddLevel().SetFloorVoxel(1, 1, 0x0D00).SetFloorVoxel(0, 2, 0x0C00);
        return ArenaSceneTestData.Read(map.Build(), companions: companions, purpose: purpose, codec: codec);
    }

    private static Dictionary<string, byte[]> Companions(byte[] rci)
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ChasmInf);
        companions["DRY.IMG"] = ArenaSceneTestData.Wall(30);
        companions["WET.IMG"] = ArenaChasmSurfacesTests.Band(19);
        companions[ArenaChasmSurfaces.WaterFileName] = rci;
        return companions;
    }

    /// <summary>Five 320 x 100 frames; texel i of the file is 1 + i mod 251, so every row of frame 0 differs.</summary>
    private static byte[] Rci()
    {
        var bytes = new byte[5 * 320 * 100];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(1 + i % 251);
        }

        return bytes;
    }

    private static SceneMaterial Material(ModelDocument document, string name)
    {
        return Assert.Single(document.Materials, material => material.Name == name);
    }

    private static List<ScenePrimitive> Primitives(ModelDocument document, string materialName)
    {
        return document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(primitive => primitive.MaterialIndex is { } index && document.Materials[index].Name == materialName)
            .ToList();
    }
}

using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Palette index 0 transparent on the legacy paths (the 3D pane and <c>classic level export</c>): a keyed slot decodes
///     with alpha 0 exactly where its stored index is 0, and the GLB writes its material as an alpha mask while the same
///     slot drawn opaque (a solid wall) stays opaque.
/// </summary>
public sealed class ArenaLevelLibraryKeyedTests
{
    private const string InfText = "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n";

    /// <summary>
    ///     WALL.IMG holds index 0 at (5, 19) and on every row from 22 down (<see cref="ArenaChasmSurfacesTests.Band" />):
    ///     those texels decode with alpha 0 when keyed and 255 when not, and every other texel keeps 255.
    /// </summary>
    [Fact]
    public void KeyedSlot_DecodesIndexZeroTransparent()
    {
        using var install = Install();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);

        var keyed = Assert.IsType<DecodedTexture>(
            library.ResolveDecoded("WALL.IMG", null, keyed: true));
        var opaque = Assert.IsType<DecodedTexture>(
            library.ResolveDecoded("WALL.IMG", null));
        var band = ArenaChasmSurfacesTests.Band(19);
        for (var i = 0; i < 64 * 64; i++)
        {
            Assert.Equal(band[i] == 0 ? (byte)0 : (byte)255, keyed.Pixels[i * 4 + 3]);
            Assert.Equal((byte)255, opaque.Pixels[i * 4 + 3]);
        }
    }

    /// <summary>
    ///     A level with a solid wall and an edge plate on WALL.IMG exports two materials for it: the plate's keyed one as an
    ///     alpha mask at 0.5, the wall's opaque.
    /// </summary>
    [Fact]
    public void GlbExport_MasksTheKeyedMaterialOnly()
    {
        using var install = Install();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        var textures = ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "KEYED.INF"));
        var assembly = ArenaSceneAssembler.Assemble(
            ArenaAssemblyQuads.Planes(3, 1, map1: [(0, 0, 0x0202), (2, 0, 0xA002)]), textures, ArenaMapKind.Interior,
            "KEYED");

        var glb = XnGineMeshGlbExporter.WriteSceneToBytes("KEYED", assembly.Instances, library.TextureProviderFor(textures),
            XnGineGlbFrame.ArenaYFlip);

        var model = ModelRoot.ParseGLB(glb);
        var masked = model.LogicalMaterials.Where(static material => material.Alpha == AlphaMode.MASK).ToList();
        Assert.Single(masked);
        Assert.Equal(0.5f, masked[0].AlphaCutoff);
        Assert.Equal(model.LogicalMaterials.Count - 1,
            model.LogicalMaterials.Count(static material => material.Alpha == AlphaMode.OPAQUE));
    }

    private static ArenaWorldTestData.Install Install()
    {
        var install = new ArenaWorldTestData.Install();
        install.Write("PAL.COL", ArenaSceneTestData.PalCol());
        install.Write("FLOOR.IMG", ArenaSceneTestData.Wall(1));
        install.Write("WALL.IMG", ArenaChasmSurfacesTests.Band(19));
        return install;
    }
}

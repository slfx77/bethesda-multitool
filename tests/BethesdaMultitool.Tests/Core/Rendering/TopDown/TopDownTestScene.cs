using System.Numerics;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     A synthetic scene document for the top-down rasterizer's tests: RGBA images (written as truecolor PNGs, the form
///     a lowered document carries), materials, and horizontal quads and triangles in the map frame of <see cref="Space" />
///     (map (x, y) is document (X, Z), world up +Y), each its own primitive, so document order is the order they are
///     added.
/// </summary>
internal sealed class TopDownTestScene
{
    private readonly List<SceneImage> _images = [];
    private readonly List<SceneMaterial> _materials = [];
    private readonly List<ScenePrimitive> _primitives = [];
    private readonly List<SceneSampler> _samplers = [];

    /// <summary>The map frame: map (x, y) is document (X, Z), one unit per unit.</summary>
    public static MapCoordinateSpace Space { get; } =
        new("top-down-test", null, "unit", Vector3.Zero, Vector3.UnitX, Vector3.UnitZ);

    /// <summary>The projection of <see cref="Space" /> with world up +Y.</summary>
    public static TopDownProjection Projection => TopDownProjection.FromCoordinates(Space, Vector3.UnitY);

    /// <summary>Adds an RGBA image.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="texel">The straight RGBA of texel (x, y).</param>
    /// <returns>The image index.</returns>
    public int AddImage(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> texel)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = texel(x, y);
                var offset = (y * width + x) * 4;
                rgba[offset] = r;
                rgba[offset + 1] = g;
                rgba[offset + 2] = b;
                rgba[offset + 3] = a;
            }
        }

        _images.Add(new SceneImage("image" + _images.Count, TruecolorPngEncoder.Encode(width, height, rgba, true)));
        return _images.Count - 1;
    }

    /// <summary>Adds a textured material.</summary>
    /// <param name="name">The material name.</param>
    /// <param name="image">The image index.</param>
    /// <param name="alpha">The alpha mode.</param>
    /// <param name="wrap">The wrap of both axes.</param>
    /// <returns>The material index.</returns>
    public int AddTextured(string name, int image, SceneAlphaMode alpha = SceneAlphaMode.Opaque,
        SceneTextureWrap wrap = SceneTextureWrap.Repeat)
    {
        _samplers.Add(new SceneSampler(wrap, wrap));
        return AddMaterial(new SceneMaterial(name, Vector4.One, new SceneTextureBinding(image, _samplers.Count - 1),
            alpha, 0.5f, doubleSided: true, unlit: true));
    }

    /// <summary>Adds a material that paints its factor.</summary>
    /// <param name="name">The material name.</param>
    /// <param name="baseColor">The linear base color factor.</param>
    /// <param name="alpha">The alpha mode.</param>
    /// <returns>The material index.</returns>
    public int AddFactor(string name, Vector4 baseColor, SceneAlphaMode alpha = SceneAlphaMode.Opaque)
    {
        return AddMaterial(new SceneMaterial(name, baseColor, null, alpha, 0.5f, doubleSided: true, unlit: true));
    }

    /// <summary>
    ///     Adds a horizontal quad over a map rectangle at a height, its texture coordinates at the north-west, north-east,
    ///     south-east and south-west corners (map y grows south), facing up unless <paramref name="facingDown" />.
    /// </summary>
    /// <param name="rectangle">The map rectangle: x0, y0, x1, y1.</param>
    /// <param name="height">The height (document Y).</param>
    /// <param name="material">The material index.</param>
    /// <param name="uv">The corners' texture coordinates: north-west, north-east, south-east, south-west.</param>
    /// <param name="facingDown">Whether the quad's front faces down.</param>
    public void AddQuad((double X0, double Y0, double X1, double Y1) rectangle, float height, int material,
        (Vector2 NorthWest, Vector2 NorthEast, Vector2 SouthEast, Vector2 SouthWest) uv, bool facingDown = false)
    {
        var x0 = (float)rectangle.X0;
        var y0 = (float)rectangle.Y0;
        var x1 = (float)rectangle.X1;
        var y1 = (float)rectangle.Y1;
        SceneVertex[] vertices =
        [
            new(new Vector3(x0, height, y1), Vector3.UnitY, Vector4.One, uv.SouthWest),
            new(new Vector3(x1, height, y1), Vector3.UnitY, Vector4.One, uv.SouthEast),
            new(new Vector3(x1, height, y0), Vector3.UnitY, Vector4.One, uv.NorthEast),
            new(new Vector3(x0, height, y0), Vector3.UnitY, Vector4.One, uv.NorthWest)
        ];
        int[] indices = facingDown ? [0, 2, 1, 0, 3, 2] : [0, 1, 2, 0, 2, 3];
        _primitives.Add(new ScenePrimitive("quad" + _primitives.Count, vertices, indices, material));
    }

    /// <summary>Adds a quad whose texture spans it once, image column 0 at its west edge and row 0 at its north edge.</summary>
    /// <param name="rectangle">The map rectangle.</param>
    /// <param name="height">The height.</param>
    /// <param name="material">The material index.</param>
    public void AddQuad((double X0, double Y0, double X1, double Y1) rectangle, float height, int material)
    {
        AddQuad(rectangle, height, material, (Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY));
    }

    /// <summary>
    ///     Adds a horizontal triangle over three map points at a height, its corners ordered so its front faces up, its
    ///     texture coordinates zero (for a material that paints its factor).
    /// </summary>
    /// <param name="a">The first corner.</param>
    /// <param name="b">The second corner.</param>
    /// <param name="c">The third corner.</param>
    /// <param name="height">The height.</param>
    /// <param name="material">The material index.</param>
    public void AddTriangle(MapPoint a, MapPoint b, MapPoint c, float height, int material)
    {
        // Seen from above (+Y) with map y growing south, the front faces up when (b - a) x (c - a) has a positive Y.
        var upward = (b.Y - a.Y) * (c.X - a.X) - (b.X - a.X) * (c.Y - a.Y);
        if (upward < 0)
        {
            (b, c) = (c, b);
        }

        SceneVertex[] vertices =
        [
            new(new Vector3((float)a.X, height, (float)a.Y), Vector3.UnitY, Vector4.One, Vector2.Zero),
            new(new Vector3((float)b.X, height, (float)b.Y), Vector3.UnitY, Vector4.One, Vector2.Zero),
            new(new Vector3((float)c.X, height, (float)c.Y), Vector3.UnitY, Vector4.One, Vector2.Zero)
        ];
        _primitives.Add(new ScenePrimitive("triangle" + _primitives.Count, vertices, [0, 1, 2], material));
    }

    /// <summary>The document: one scene, one node at identity, one mesh of every primitive in order.</summary>
    /// <returns>The document.</returns>
    public ModelDocument Build()
    {
        return new ModelDocument("bmt.test.top-down", "top-down test", [new SceneDefinition("scene", [0])],
            [new SceneNode("level", Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh("primitives", _primitives)],
            _materials, _images, _samplers);
    }

    /// <summary>The surface set of the document at identity.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The set.</returns>
    public TopDownSurfaceSet Set(TopDownBuildOptions options)
    {
        var builder = new TopDownSurfaceBuilder(Projection, options);
        builder.Add(Build(), Matrix4x4.Identity, TestContext.Current.CancellationToken);
        return builder.Build(TestContext.Current.CancellationToken);
    }

    /// <summary>Options with a ladder from map (0, 0): a density, a level count and an extent.</summary>
    /// <param name="pixelsPerUnit">The finest density.</param>
    /// <param name="levels">The level count.</param>
    /// <param name="extent">The extent's side in map units.</param>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options(double pixelsPerUnit, int levels, double extent = 2048)
    {
        return new TopDownBuildOptions(new TopDownLevelLadder(new MapPoint(0, 0), pixelsPerUnit, levels, extent, extent));
    }

    /// <summary>The RGBA of one pixel of a render.</summary>
    /// <param name="rgba">The render.</param>
    /// <param name="width">Its width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel.</returns>
    public static (byte R, byte G, byte B, byte A) Pixel(byte[] rgba, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return (rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]);
    }

    private int AddMaterial(SceneMaterial material)
    {
        _materials.Add(material);
        return _materials.Count - 1;
    }
}

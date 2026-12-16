using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>Which state of a level's buildings a top view shows.</summary>
internal enum VanBurenWorldRoofs
{
    /// <summary>Every roof off, as the game shows the building somebody stands in: its walls at 40%.</summary>
    Lifted,

    /// <summary>Every roof on, as the level loads.</summary>
    On
}

/// <summary>
///     Draws a level from above out of its own triangles, lit as <c>F3.exe</c> lights them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Light.</b> The arithmetic is the game's texture-stage arithmetic on stored bytes (<see
///         cref="TopDownDisplayLight" />), not linear light. A shader named <c>SK_BASE_LM_2X</c> is 2 x texture x
///         light map: its row sets the ambient light to zero and adds only the lights of placed objects, which the
///         picture leaves out. <c>BASE_LM_2X</c> also multiplies by the vertex color and doubles once more, and one
///         without a light map is 2 x texture x vertex color. The map's own color darkens none of them: it is for
///         what stands in the level.
///     </para>
///     <para>
///         <b>Buildings.</b> Three bits of each triangle's surface word say what the game does with it when somebody
///         walks into the building whose number the word holds: a roof fades out, a wall fades to 40% (102 of 255) and
///         a cutaway surface, hidden at load, appears. <see cref="VanBurenWorldRoofs" /> takes every building of the
///         level in one state. The words count, not the material's copy of them: 25,286 of the build's 1,937,077
///         triangles differ from their material's word (measured December 15, 2026).
///     </para>
///     <para>
///         <b>Faces.</b> A face is drawn when it looks up, or when its word calls it two-sided. Placed objects and
///         creatures are not in the picture; the map's marker layers show them.
///     </para>
/// </remarks>
internal static class VanBurenWorldTopView
{
    /// <summary>The finest level's pixels per world unit: most levels' floors hold 12.5 texels a unit.</summary>
    public const double FinestPixelsPerUnit = 16;

    /// <summary>How many times a coarse level may be reduced from a drawn one.</summary>
    public const int ReductionSteps = 2;

    /// <summary>The opacity F3.exe fades a wall to, of 255.</summary>
    public const int LiftedWallOpacity = 102;

    /// <summary>The alpha an alpha-tested opaque surface needs: more than 127 of 255.</summary>
    public const float AlphaCutoff = (VanBurenShader.OpaqueAlphaReference + 0.5f) / 255f;

    /// <summary>The resolution ladder of a level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The ladder.</returns>
    public static TopDownLevelLadder Ladder(VanBurenWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return TopDownLevelLadder.ForExtent(level.Bounds, FinestPixelsPerUnit);
    }

    /// <summary>How opaque a triangle is, of 255; 0 leaves it out.</summary>
    /// <param name="flags">The triangle's surface word.</param>
    /// <param name="roofs">The buildings' state.</param>
    /// <returns>The opacity.</returns>
    public static int Opacity(VanBurenSurfaceFlags flags, VanBurenWorldRoofs roofs)
    {
        if (roofs == VanBurenWorldRoofs.On)
        {
            return flags.Cutaway ? 0 : byte.MaxValue;
        }

        if (flags.Roof)
        {
            return 0;
        }

        return flags.Wall ? LiftedWallOpacity : byte.MaxValue;
    }

    /// <summary>Builds the surfaces of one picture.</summary>
    /// <param name="level">The level, which has a scene.</param>
    /// <param name="pictures">Its pictures (<see cref="VanBurenWorldLevel.Pictures" />).</param>
    /// <param name="roofs">The buildings' state.</param>
    /// <param name="ladder">The resolution ladder.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surfaces.</returns>
    /// <exception cref="ArgumentException">The level has no scene.</exception>
    public static TopDownSurfaceSet Build(VanBurenWorldLevel level, TopDownImage?[] pictures, VanBurenWorldRoofs roofs,
        TopDownLevelLadder ladder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(ladder);
        if (level.Scene is not { } scene)
        {
            throw new ArgumentException(level.File.Stem + " has no scene to draw.", nameof(level));
        }

        var surfaces = new Surfaces(level, scene, pictures, roofs, ladder);
        foreach (var leaf in scene.Leaves)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var run in leaf.Runs)
            {
                surfaces.Add(leaf, run);
            }
        }

        return surfaces.ToSet(cancellationToken);
    }

    /// <summary>What sets one painted material apart from another.</summary>
    private readonly record struct Key(int Material, int LightMap, int Texture, int Opacity, bool TwoSided, uint Light);

    /// <summary>The triangles, materials and corner values of one picture as they are gathered.</summary>
    private sealed class Surfaces(
        VanBurenWorldLevel level,
        VanBurenSceneGeometry scene,
        TopDownImage?[] pictures,
        VanBurenWorldRoofs roofs,
        TopDownLevelLadder ladder)
    {
        private readonly TopDownCensus _census = new();
        private readonly List<(Vector4 A, Vector4 B, Vector4 C)> _corners = [];
        private readonly Dictionary<Key, int> _keys = [];
        private readonly List<TopDownMaterial> _materials = [];

        private readonly TopDownProjection _projection =
            TopDownProjection.FromCoordinates(VanBurenWorldFrame.Coordinates(level.EntryId),
                VanBurenWorldFrame.WorldUp);

        private readonly VanBurenShader[] _shaders =
            [.. scene.Materials.Select(static material => VanBurenShader.Of(material.Shader))];

        private readonly List<TopDownTriangle> _triangles = new(scene.TriangleCount);

        public void Add(VanBurenSceneLeaf leaf, VanBurenSceneRun run)
        {
            _census.Instances++;
            var shader = _shaders[run.Material];
            if (!shader.Drawn)
            {
                return;
            }

            var page = shader.LightMapped && run.LightMap > 0 ? scene.TextureCount + run.LightMap - 1 : -1;
            page = page >= 0 && pictures[page] is not null ? page : -1;
            var picture = shader.Textured && run.Texture > 0 && pictures[run.Texture - 1] is not null
                ? run.Texture - 1
                : -1;
            var vertices = scene.Buffers[leaf.Buffer];
            for (var at = run.Start; at < run.Start + run.Count; at += 3)
            {
                var flags = new VanBurenSurfaceFlags(leaf.Flags[at / 3]);
                _census.TrianglesSeen++;
                var opacity = Opacity(flags, roofs);
                if (opacity > 0)
                {
                    Add(run, shader, flags, opacity, page, picture, vertices[leaf.Indices[at]],
                        vertices[leaf.Indices[at + 1]], vertices[leaf.Indices[at + 2]]);
                }
            }
        }

        public TopDownSurfaceSet ToSet(CancellationToken cancellationToken)
        {
            return new TopDownSurfaceSet(_projection,
                new TopDownBuildOptions(ladder) { MaximumReductionSteps = ReductionSteps }, [.. _triangles],
                [.. _materials], pictures, [.. _corners], _census, cancellationToken);
        }

        private void Add(VanBurenSceneRun run, VanBurenShader shader, VanBurenSurfaceFlags flags, int opacity, int page,
            int picture, in VanBurenSceneVertex a, in VanBurenSceneVertex b, in VanBurenSceneVertex c)
        {
            if (!TopDownFacing.FacesUp(a.Position, b.Position, c.Position, 1, _projection.UpDirection, flags.TwoSided))
            {
                _census.DroppedByFacing++;
                return;
            }

            // BASE_LM multiplies the light map by the vertex color, which is one gray (127) on all 2,977 triangles of
            // the build that use it: it goes into the material, since the corners hold the light map's coordinates.
            var light = page >= 0 && !shader.BakedAlone ? a.Color & 0x00FF_FFFF : 0u;
            var material = Material(new Key(run.Material, page, picture, opacity, flags.TwoSided, light), shader);
            var (pa, pb, pc) = (_projection.ToMap(a.Position), _projection.ToMap(b.Position),
                _projection.ToMap(c.Position));
            var triangle = new TopDownTriangle(pa.X, pa.Y, pb.X, pb.Y, pc.X, pc.Y, _projection.Height(a.Position),
                _projection.Height(b.Position), _projection.Height(c.Position), a.Texture.X, a.Texture.Y, b.Texture.X,
                b.Texture.Y, c.Texture.X, c.Texture.Y, material, _corners.Count, 0);
            _corners.Add((Corner(a, page), Corner(b, page), Corner(c, page)));
            _triangles.Add(triangle);
            _census.TrianglesKept++;
            _census.Material(_materials[material].Name).Triangles++;
            if (TopDownRasterizer.IsMinified(triangle, picture < 0 ? null : pictures[picture],
                    ladder.FinestPixelsPerUnit))
            {
                _census.MinifiedTriangles++;
            }

            if (TopDownSurfaceSet.LeavesLadder(triangle, ladder))
            {
                _census.TrianglesOutsideLadder++;
            }
        }

        /// <summary>A corner's light map coordinate, or its own light; its alpha either way.</summary>
        private static Vector4 Corner(in VanBurenSceneVertex vertex, int page)
        {
            var alpha = (vertex.Color >> 24) / 255f;
            return page >= 0
                ? new Vector4(vertex.Light, 0, alpha)
                : new Vector4(Rgb(vertex.Color), alpha);
        }

        private int Material(Key key, VanBurenShader shader)
        {
            if (_keys.TryGetValue(key, out var index))
            {
                return index;
            }

            var source = scene.Materials[key.Material];
            var blended = source.Blended || key.Opacity < byte.MaxValue;
            var mode = shader.AlphaTested ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque;
            var scale = key.LightMap >= 0 && !shader.BakedAlone
                ? shader.Scale * Rgb(key.Light)
                : new Vector3(shader.Scale);
            index = _materials.Count;
            _keys.Add(key, index);
            _materials.Add(new TopDownMaterial(source.Shader + " " + source.Blend,
                blended ? SceneAlphaMode.Blend : mode, AlphaCutoff,
                new Vector4(1, 1, 1, key.Opacity / 255f), key.Texture, SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
                key.TwoSided,
                new TopDownVertexColors(true, shader.Alpha != VanBurenAlphaSource.Texture, Vector4.One))
            {
                Light = new TopDownDisplayLight(key.LightMap, scale, shader.Alpha != VanBurenAlphaSource.Vertex)
            });
            return index;
        }

        private static Vector3 Rgb(uint color)
        {
            return new Vector3((color >> 16) & 0xFF, (color >> 8) & 0xFF, color & 0xFF) / 255f;
        }
    }
}

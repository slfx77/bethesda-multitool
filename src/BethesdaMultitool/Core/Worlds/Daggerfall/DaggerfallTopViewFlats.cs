using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     How Daggerfall's 2D top views (<see cref="DaggerfallExteriorTopView" />,
///     <see cref="DaggerfallDungeonTopView" />, <see cref="DaggerfallWildernessTopView" />) draw a flat: as its sprite,
///     the very quad the 3D view draws (<see cref="DaggerfallSceneFlats" />: the TEXTURE.nnn record's frame 0, index 0
///     see-through, sized by FALL.EXE's factor), laid flat as FALL.EXE's own flat matrix lays it under a camera looking
///     straight down (<see cref="Rendering.TopDown.TopDownBuildOptions.LayBillboard" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The engine's rule.</b> FALL.EXE builds one flat matrix a frame from the camera's pitch alone and places
///         every flat's corners at its anchor plus that matrix times the corner offsets, the width along the camera's
///         right and the height up the screen, hung up from the anchor (mode 4;
///         <see cref="DaggerfallSceneFlats.FacingEvidence" />, <see cref="DaggerfallSceneFlats.AnchorRule" />). With
///         the camera pitched straight down, the camera of a top view facing north, that matrix lays every flat
///         parallel to the screen: its bottom edge on its anchor's map point, its width east to west across it, its
///         height toward the map's top (north), its picture upright and never mirrored. FALL.EXE has no such view and
///         the game's pitch is never read at a right angle: this is the engine's own construction taken to the top
///         view's camera, not a measured picture.
///     </para>
///     <para>
///         <b>Size.</b> The quad's own size, unchanged: (width x factor) by (height x factor) native units, factor =
///         (256 + the record's ScaleX) &amp; 0xFFFF (<see cref="DaggerfallSceneFlats.SizeRule" />), so a map shows a
///         flat at the game's size, one block unit a texel at scale 0 (measured on the Steam install,
///         DF-FLATS-TOP-VIEWS measure/: GRVEAL00.RMB's six TEXTURE.210 record 6 lamps, 16 x 94, scale 0; TVRNGS04.RMB's
///         TEXTURE.301 record 2, 21 x 68 at ScaleX 128, drawn 31.5 x 102 block units; N0000000.RDB's TEXTURE.210 record
///         19, 41 x 93, lift 46).
///     </para>
///     <para>
///         <b>Height (a presentation choice, approximation A-T1).</b> Exteriors and wildernesses (<see cref="Lay" />):
///         the laid sprite lies at the height of its top, the highest point the standing sprite reaches, so a top view,
///         which keeps the highest surface, shows it over the ground it stands on and under a roof above its top; laid
///         at its anchor's height it would tie with the ground, and the terrain rising north of it on a slope would
///         cover it. Dungeons (<see cref="LayAtStoredPoint" />, coordinator's ruling in the fix pass): at the flat's
///         stored point, the height BMT already uses for the Objects layer's dot and the start storey; an RDB flat's
///         stored point is its sprite's center within one block unit (the loader's lift), so it never ties with the
///         floor, and a storey slice keeps a flat with the floor it stands on more often than at its top: the review
///         measured, over the 7,763 non-editor flat placements of the retail RDB blocks, the slice differing from the
///         storey of that floor (approximated as storey(bottom + 2)) on 175 (2.25%) at the stored point against 369
///         (4.75%) at the top (DF-FLATS-TOP-VIEWS review/slice_options.py).
///     </para>
///     <para>
///         <b>Not drawn.</b> The editor flats (TEXTURE.199) build no sprite (the 3D view keeps them as marker rows), so
///         no top view draws them; a flat whose sprite does not resolve or whose factor is 0 has no quad; an animated
///         record shows frame 0, as the 3D view does.
///     </para>
/// </remarks>
internal static class DaggerfallTopViewFlats
{
    /// <summary>
    ///     The laid transform of an exterior's or a wilderness's flat (see the type remarks): its quad's x along the
    ///     map's east, its y from the quad's bottom toward the map's top (<see cref="DaggerfallWorldFrame.MapUp" />),
    ///     the whole quad at the height of its top, all at the placed node's scale; null for a node that is not a
    ///     camera-plane billboard with a mesh.
    /// </summary>
    /// <param name="document">The document that holds the node.</param>
    /// <param name="node">The billboard node.</param>
    /// <param name="world">The node's placed world transform (its local transform times its parent's).</param>
    /// <returns>The node-to-document transform of the laid quad, or null.</returns>
    public static Matrix4x4? Lay(ModelDocument document, SceneNode node, Matrix4x4 world)
    {
        return Laid(document, node, world, true);
    }

    /// <summary>
    ///     The laid transform of a dungeon's flat (see the type remarks): as <see cref="Lay" />, but the whole quad at
    ///     the height of the flat's stored point (the node's origin) rather than its top.
    /// </summary>
    /// <param name="document">The document that holds the node.</param>
    /// <param name="node">The billboard node.</param>
    /// <param name="world">The node's placed world transform (its local transform times its parent's).</param>
    /// <returns>The node-to-document transform of the laid quad, or null.</returns>
    public static Matrix4x4? LayAtStoredPoint(ModelDocument document, SceneNode node, Matrix4x4 world)
    {
        return Laid(document, node, world, false);
    }

    private static Matrix4x4? Laid(ModelDocument document, SceneNode node, Matrix4x4 world, bool atTop)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(node);
        if (node.Billboard is not { Aim: SceneBillboardAim.CameraPlane } || node.MeshIndex is not { } mesh ||
            mesh < 0 || mesh >= document.Meshes.Count)
        {
            return null;
        }

        var bottom = float.PositiveInfinity;
        var top = float.NegativeInfinity;
        foreach (var primitive in document.Meshes[mesh].Primitives)
        {
            foreach (var vertex in primitive.Vertices)
            {
                bottom = Math.Min(bottom, vertex.Position.Y);
                top = Math.Max(top, vertex.Position.Y);
            }
        }

        if (!(top >= bottom))
        {
            return null;
        }

        var across = new Vector3(world.M11, world.M12, world.M13).Length();
        var along = new Vector3(world.M21, world.M22, world.M23).Length();
        var up = DaggerfallWorldFrame.WorldUp;
        var north = DaggerfallWorldFrame.MapUp;
        var east = Vector3.Cross(north, up);
        var height = atTop ? top : 0f;
        var origin = world.Translation + along * (height * up - bottom * north);
        return new Matrix4x4(
            across * east.X, across * east.Y, across * east.Z, 0,
            along * north.X, along * north.Y, along * north.Z, 0,
            along * up.X, along * up.Y, along * up.Z, 0,
            origin.X, origin.Y, origin.Z, 1);
    }
}

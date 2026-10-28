using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>Snapshots one Shadowkey mesh frame as a shared <see cref="ModelDocument" />.</summary>
/// <remarks>
///     <para>
///         Shadowkey differs from the NIF path in three ways that matter, each measured from the format rather
///         than assumed.
///     </para>
///     <list type="number">
///         <item>
///             <b>The basis already matches.</b> The second vertex component is the up axis, which is glTF's
///             convention, so nothing here crosses a basis. Applying the NIF path's Z-up to Y-up rotation would
///             rotate correct data into incorrect data. The record is shown as <c>6r51.app</c> draws it: its x negated
///             and each triangle's corners written in the order 0, 2, 1 (<see cref="ShadowkeyRecordHandedness" />), so
///             the face normal stays the outward one and the picture is not the game's mirror image.
///         </item>
///         <item>
///             <b>UVs are 8.8 fixed point in texels, not normalised</b>, and they legitimately exceed the texture
///             size — the retail pack has pairs reaching 7.875 times the width, which the game samples by wrapping.
///             glTF expects normalised coordinates, so they are divided by the texture width and the shown rows. That
///             is a change of unit, not a requantisation: the authored eighths survive exactly, and values outside
///             0 to 1 are preserved rather than clamped so the wrap still reads correctly. The game masks BOTH
///             coordinates with the width's mask and fetches one texel with no blend
///             (<see cref="ShadowkeyMeshTexelFetch" />), so the image holds min(w, h) rows and the sampler is Nearest.
///         </item>
///         <item>
///             <b>A face carries separate vertex and UV index triples and no texture index.</b> Extra textures
///             are alternative whole-mesh skins chosen by the entity table, not per-face materials, so a skin is
///             selected by the caller and the rest decline.
///         </item>
///     </list>
///     <para>
///         Keyframe animation is <b>not</b> carried. The pack stores whole-frame copies and its sequence rates are
///         in unrecorded units, so a time-based clip cannot be produced without inventing a frame duration. One
///         frame is snapshotted per call and the animation declines, rather than a guessed rate being baked in.
///     </para>
///     <para>
///         The skin is the game's: <see cref="ShadowkeyMesh.DecodeSkin" /> decodes the texels the engine displays (the
///         stored ones one word later) and keys 0x0F0F to alpha 0, and a skin holding such a texel gets a MASK material,
///         as the engine's mesh rasterizers skip that pixel (reverse-engineered 2026-10-12). There is no opaque option.
///     </para>
/// </remarks>
internal static class ShadowkeyNeutralSceneAdapter
{
    /// <summary>Copies one frame of a Shadowkey mesh, or reports why the frame retains its native handling.</summary>
    /// <param name="mesh">The parsed mesh record.</param>
    /// <param name="frame">The frame to snapshot.</param>
    /// <param name="skin">Which alternative skin to resolve as the material's image.</param>
    /// <param name="scene">The neutral snapshot when this returns true.</param>
    /// <param name="unsupportedReason">The declining capability when this returns false.</param>
    /// <param name="cancellationToken">Cancels a large walk.</param>
    /// <param name="sourceIdentity">Optional exact source occurrence supplied by the caller, including pack and slot when known; never inferred from the mesh label.</param>
    /// <returns>True when the frame was snapshotted; false otherwise.</returns>
    internal static bool TryAdapt(
        ShadowkeyMesh mesh,
        int frame,
        int skin,
        [NotNullWhen(true)] out ModelDocument? scene,
        out string? unsupportedReason,
        CancellationToken cancellationToken,
        string? sourceIdentity = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        cancellationToken.ThrowIfCancellationRequested();

        scene = null;
        unsupportedReason = UnsupportedReason(mesh, frame, skin);
        if (unsupportedReason is not null) return false;

        var triangles = mesh.ToUnrolledTriangles(frame);
        cancellationToken.ThrowIfCancellationRequested();

        // The unrolled form is already in draw order with a trivial index list, so every triangle owns its
        // three vertices and a flat normal is exact rather than averaged.
        var vertices = new SceneVertex[triangles.Positions.Length];
        for (var index = 0; index < triangles.Positions.Length; index += 3)
        {
            if ((index & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            // Shown as the game draws the record: x negated, corners in the order 0, 2, 1, so the normal stays outward.
            ReadOnlySpan<int> order = [0, 2, 1];
            Span<Vector3> drawn =
            [
                ShadowkeyRecordHandedness.Drawn(triangles.Positions[index + order[0]]),
                ShadowkeyRecordHandedness.Drawn(triangles.Positions[index + order[1]]),
                ShadowkeyRecordHandedness.Drawn(triangles.Positions[index + order[2]])
            ];
            var normal = FaceNormal(drawn);
            for (var corner = 0; corner < 3; corner++)
            {
                vertices[index + corner] = new SceneVertex(
                    drawn[corner],
                    normal,
                    Vector4.One,
                    Normalise(triangles.TexelUvs[index + order[corner]], mesh.Textures));
            }
        }

        var image = new SceneImage($"{mesh.Name}.skin{skin}", Png(mesh, skin));
        var keyedTexels = ShownKeyedTexelCount(mesh, skin);
        cancellationToken.ThrowIfCancellationRequested();
        var material = new SceneMaterial(
            $"{mesh.Name}.skin{skin}",
            Vector4.One,
            new SceneTextureBinding(0, 0),
            alphaMode: keyedTexels > 0 ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque,
            unlit: true);

        var primitive = new ScenePrimitive($"{mesh.Name}.frame{frame}", vertices, triangles.Indices, 0);
        var metadata = new JsonObject
        {
            ["sourceIdentity"] = sourceIdentity,
            ["selectedFrame"] = frame,
            ["selectedSkin"] = skin,
            ["sourceFrameCount"] = mesh.FrameCount,
            ["keyedTexels"] = keyedTexels
        }.ToJsonString();
        var node = new SceneNode(mesh.Name, Matrix4x4.Identity, meshIndex: 0, extrasJson: metadata);

        scene = new ModelDocument(
            "shadowkey",
            mesh.Name,
            [new SceneDefinition(mesh.Name, [0])],
            [node],
            [new SceneMesh(mesh.Name, [primitive])],
            [material],
            [image],
            // UVs legitimately exceed the 0 to 1 range and the game wraps, so the sampler must wrap too; the game
            // fetches one texel with no blend (0x1005116C), so the sampler is Nearest.
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest)],
            sourceIdentity: sourceIdentity,
            extrasJson: metadata);
        SceneValidation.Validate(scene, cancellationToken);
        return true;
    }

    /// <summary>The exact triangle normal, which the unrolled form makes well defined per face.</summary>
    private static Vector3 FaceNormal(ReadOnlySpan<Vector3> corners)
    {
        var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
        // A degenerate face has no meaningful normal. Emitting a zero vector is what the shared validator
        // rejects, so fall back to up rather than propagate it.
        return normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : Vector3.UnitY;
    }

    /// <summary>
    ///     Converts a texel coordinate to glTF's normalised space over the width and the shown rows
    ///     (<see cref="ShadowkeyMeshTexelFetch.ShownRows" />). Values outside 0 to 1 are kept, because the source wraps
    ///     and clamping them would move geometry onto the wrong part of the skin.
    /// </summary>
    private static Vector2 Normalise(Vector2 texels, ShadowkeyTextureSet textures)
    {
        return new Vector2(texels.X / textures.Width,
            texels.Y / ShadowkeyMeshTexelFetch.ShownRows(textures.Width, textures.Height));
    }

    /// <summary>
    ///     Resolves one alternative skin to PNG bytes through the format's own decoder (displayed texels, keyed), cropped
    ///     to the rows the game shows (<see cref="ShadowkeyMeshTexelFetch.ShownRows" />).
    /// </summary>
    private static byte[] Png(ShadowkeyMesh mesh, int skin)
    {
        var decoded = mesh.DecodeSkin(skin);
        var bitmap = decoded.Bitmap;
        var shown = ShadowkeyMeshTexelFetch.ShownRows(bitmap.Width, bitmap.Height);
        if (shown != bitmap.Height)
        {
            bitmap = new IndexedBitmap(bitmap.Width, shown, bitmap.Indices[..(bitmap.Width * shown)]);
        }

        return NpcGlbTextureEncoder.EncodePng(bitmap.ToDecodedTexture(decoded.Palette));
    }

    /// <summary>The displayed 0x0F0F texels of one skin's shown rows (a key past them is never drawn).</summary>
    private static int ShownKeyedTexelCount(ShadowkeyMesh mesh, int skin)
    {
        var shown = ShadowkeyMeshTexelFetch.ShownTexels(mesh.DisplayedSkinTexels(skin), mesh.Textures.Width,
            mesh.Textures.Height);
        return shown.Count(static texel => texel == ShadowkeyMesh.MagentaColourKey);
    }

    /// <summary>Identifies what this snapshot cannot express before any array is copied.</summary>
    private static string? UnsupportedReason(ShadowkeyMesh mesh, int frame, int skin)
    {
        if (mesh.FrameCount == 0 || mesh.Faces.Count == 0)
            return "An empty Shadowkey mesh retains its native handling.";
        if ((uint)frame >= (uint)mesh.FrameCount)
            return "A frame outside the record's range retains its native handling.";
        if (mesh.Textures.Skins.Count == 0)
            return "A Shadowkey mesh with no skin retains its native handling.";
        if ((uint)skin >= (uint)mesh.Textures.Skins.Count)
            return "A skin outside the record's set retains its native handling.";
        if (mesh.Textures.Width <= 0 || mesh.Textures.Height <= 0)
            return "A skin with no dimensions cannot normalise its texel coordinates.";
        if (mesh.Sequences.Count > 0 && mesh.FrameCount > 1)
            return "Keyframe animation retains its native handling: the pack's sequence rates are in " +
                   "unrecorded units, so a clip cannot be timed without inventing a frame duration.";
        return null;
    }
}

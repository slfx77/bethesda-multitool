using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The preview scene of a <c>B3D</c> model of the Van Buren prototype: each triangle group as the rule of its
///     shader name draws it (<see cref="VanBurenShader" />), with the picture it names, found through
///     <c>resource.rht</c> (<see cref="VanBurenModelTextures" />). The scene says which picture was used and where it
///     lies, or why there is none.
/// </summary>
/// <remarks>
///     <para>
///         The stored frame is left-handed with Y up and clockwise fronts; the viewer's is right-handed with Z up and
///         counter-clockwise fronts. Exchanging Y and Z mirrors the frame once, and exchanging each triangle's last
///         two corners keeps the normals on the front side.
///     </para>
///     <para>
///         The viewer multiplies texture, vertex color and light, and has no doubling; where that of a <c>_2X</c>
///         group goes, <see cref="VanBurenModelSurface" /> says.
///     </para>
///     <para>
///         ⚠ The texture coordinates of the people's models address a picture that the game joins of the skin and
///         everything worn, not the one a group names: they are converted (<see cref="VanBurenJoinedPicture" />).
///     </para>
///     <para>
///         A skinned model is drawn in the pose it is stored in. A level's own baked light is not the model's and is
///         not drawn.
///     </para>
/// </remarks>
internal static class VanBurenMeshPreview
{
    /// <summary>The note of a model made for a level's baked light.</summary>
    internal const string LevelLightNote = "the game also adds the level's baked light, which no model holds";

    /// <summary>Alpha test GREATER, as a NIF's alpha property numbers it.</summary>
    private const byte TestGreater = 4;

    /// <summary>Blend factors as a NIF's alpha property numbers them.</summary>
    private const byte BlendOne = 0;

    private const byte BlendSourceAlpha = 6;
    private const byte BlendInverseSourceAlpha = 7;

    /// <summary>One index per folder and session: a gallery page of models reads <c>resource.rht</c> once.</summary>
    private static readonly ConditionalWeakTable<AssetBrowseSession,
        ConcurrentDictionary<string, Lazy<VanBurenModelTextures?>>> Indexes = new();

    /// <summary>Builds the scene of one model.</summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The model; its source is the <c>.grp</c> that lists it.</param>
    /// <param name="bytes">The whole payload.</param>
    /// <param name="token">Observed between the groups.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">The payload does not parse, or the game draws none of it.</exception>
    internal static BethesdaViewerScene Load(AssetBrowseSession session, AssetNode node, byte[] bytes,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        var file = VanBurenB3DFile.Parse(bytes, node.Name);
        var groups = VanBurenJoinedPicture.MeshesOf(file)
            .SelectMany(static mesh => mesh.Groups, static (mesh, group) => (mesh, group))
            .Where(static pair => pair.group.Indices.Length > 0).ToList();
        var pictures = new VanBurenModelPictures(Index(session, node.Source));
        var parts = new List<BethesdaViewerMeshPart>(groups.Count);
        var bounds = new Extent();
        foreach (var (mesh, group) in groups)
        {
            token.ThrowIfCancellationRequested();
            if (VanBurenShader.Of(group.Shader).Drawn)
            {
                parts.Add(Part(mesh, group, parts.Count, pictures, bounds));
            }
        }

        if (parts.Count == 0)
        {
            throw new InvalidDataException($"{node.Name}: the game draws none of this model's {groups.Count} parts.");
        }

        if (parts.Count < groups.Count)
        {
            pictures.Note(string.Create(CultureInfo.InvariantCulture,
                $"{groups.Count - parts.Count} of {groups.Count} parts not drawn: the game never shows them"));
        }

        if (groups.Exists(static pair => pair.group.Shader.Contains("_LM", StringComparison.OrdinalIgnoreCase)))
        {
            pictures.Note(LevelLightNote);
        }

        var scene = new BethesdaViewerScene(node.Name, BethesdaViewerScenePurpose.ClassicMesh, bounds.ToBounds(),
            BethesdaGame.VanBuren);
        foreach (var (path, texture) in pictures.Used)
        {
            scene.AddGeneratedTexture(path, texture);
        }

        scene.MeshParts.AddRange(parts);
        scene.SourceNotes.AddRange(pictures.Notes);
        return scene;
    }

    private static VanBurenModelTextures? Index(AssetBrowseSession session, string archive)
    {
        return Path.GetDirectoryName(archive) is not { } folder
            ? null
            : Indexes.GetOrCreateValue(session).GetOrAdd(folder,
                _ => new Lazy<VanBurenModelTextures?>(() => VanBurenModelTextures.TryLoadBeside(archive))).Value;
    }

    /// <summary>One triangle group as the viewer draws it, over the vertices it uses.</summary>
    private static BethesdaViewerMeshPart Part(VanBurenB3DMesh mesh, VanBurenB3DGroup group, int ordinal,
        VanBurenModelPictures pictures, Extent bounds)
    {
        var used = group.Indices.Distinct().ToArray();
        if (used.Length > ushort.MaxValue + 1)
        {
            throw new InvalidDataException(
                $"Group {group.Name} has {used.Length} vertices, more than 16-bit indices address.");
        }

        var slots = new Dictionary<int, ushort>(used.Length);
        for (var i = 0; i < used.Length; i++)
        {
            slots[used[i]] = (ushort)i;
        }

        var picture = pictures.Find(group, VanBurenShader.Of(group.Shader));
        var surface = VanBurenModelSurface.Of(mesh, group, picture is not null);
        var name = string.Create(CultureInfo.InvariantCulture, $"group:{ordinal}");
        var part = new BethesdaViewerMeshPart
        {
            Name = name,
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = new RenderableSubmesh
            {
                ShapeName = name,
                Positions = new float[used.Length * 3],
                Triangles = new ushort[group.Indices.Length],
                Normals = new float[used.Length * 3],
                UVs = new float[used.Length * 2],
                VertexColors = new byte[used.Length * 4],
                UseVertexColors = true,
                DiffuseTexturePath = picture is null ? null : pictures.Use(picture, surface),
                IsDoubleSided = group.TwoSided,
                HasAlphaBlend = surface.Blended,
                SrcBlendMode = BlendSourceAlpha,
                DstBlendMode = surface.Additive ? BlendOne : BlendInverseSourceAlpha,
                HasAlphaTest = surface.Tested,
                AlphaTestFunction = TestGreater,
                AlphaTestThreshold = VanBurenShader.OpaqueAlphaReference,
                MaterialDiffuse = (1f, 1f, 1f)
            }
        };
        for (var i = 0; i < used.Length; i++)
        {
            Write(mesh.Vertices[used[i]], part.Submesh, i, surface);
            bounds.Add(ToViewer(mesh.Vertices[used[i]].Position));
        }

        for (var i = 0; i + 2 < group.Indices.Length; i += 3)
        {
            part.Submesh.Triangles[i] = slots[group.Indices[i]];
            part.Submesh.Triangles[i + 1] = slots[group.Indices[i + 2]];
            part.Submesh.Triangles[i + 2] = slots[group.Indices[i + 1]];
        }

        if (!surface.Blended && !IsOpaque(group.BlendState))
        {
            pictures.Note($"drawn solid: the blend {group.BlendState} is not shown");
        }

        return part;
    }

    /// <summary>One vertex, with its color as the surface writes it.</summary>
    private static void Write(in VanBurenB3DVertex vertex, RenderableSubmesh submesh, int slot,
        in VanBurenModelSurface surface)
    {
        ToViewer(vertex.Position).CopyTo(submesh.Positions, slot * 3);
        ToViewer(vertex.Normal).CopyTo(submesh.Normals!, slot * 3);
        vertex.TexCoord.CopyTo(submesh.UVs!, slot * 2);
        var color = surface.Color(vertex.Colour);
        for (var channel = 0; channel < 4; channel++)
        {
            submesh.VertexColors![slot * 4 + channel] = VanBurenModelSurface.ToByte(color[channel]);
        }
    }

    /// <summary>The stored left-handed, Y up frame as the viewer's right-handed, Z up one.</summary>
    private static Vector3 ToViewer(Vector3 stored)
    {
        return new Vector3(stored.X, stored.Z, stored.Y);
    }

    private static bool IsOpaque(string state)
    {
        return state.Length == 0 || state.Equals("OPAQUE", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The box around the vertices the scene draws.</summary>
    private sealed class Extent
    {
        private Vector3 _maximum = new(float.NegativeInfinity);
        private Vector3 _minimum = new(float.PositiveInfinity);

        public void Add(Vector3 position)
        {
            _minimum = Vector3.Min(_minimum, position);
            _maximum = Vector3.Max(_maximum, position);
        }

        public BethesdaViewerBounds ToBounds()
        {
            return new BethesdaViewerBounds(_minimum, _maximum);
        }
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The preview scene of a <c>B3D</c> model of the Van Buren prototype: each triangle group as the rule of its
///     shader name draws it (<see cref="VanBurenShader" />), with the picture it names, found through
///     <c>resource.rht</c> (<see cref="VanBurenModelTextures" />). The scene says what the model is called, which
///     picture was used and where it lies, or why there is none.
/// </summary>
/// <remarks>
///     <para>
///         The stored frame is left-handed with Y up and clockwise fronts; the viewer's is right-handed with Z up and
///         counter-clockwise fronts. Exchanging Y and Z mirrors the frame once, and exchanging each triangle's last
///         two corners keeps the normals on the front side.
///     </para>
///     <para>
///         ⚑ The viewer multiplies texture, vertex color and light, and has no doubling. A <c>_2X</c> group's double
///         goes where it is not clamped away: into its vertex colors while none passes half, else into the texture by
///         twice the group's brightest channel, with the colors divided by that channel. Against the game's own
///         product over the retail models that is wrong by 0.008 of full scale on average, where clamping the doubled
///         texture is wrong by 0.178 (VB-MODEL-PREVIEW oracle/bright.py).
///     </para>
///     <para>
///         A skinned model is drawn in the pose it is stored in. A level's own baked light is not the model's and is
///         not drawn.
///     </para>
/// </remarks>
internal static class VanBurenMeshPreview
{
    /// <summary>The virtual path prefix a scene binds its textures under.</summary>
    internal const string TexturePathPrefix = "vanburen/";

    /// <summary>The note of a model whose archive has no <c>resource.rht</c>, or that lies outside one.</summary>
    internal const string NoIndexNote =
        "untextured: resource.rht, which says where a model's textures are, was not found for this file";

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
        var index = Index(session, node.Source);
        var notes = new List<string>();
        if (VanBurenPicture.TryPosition(node.Name, out var position) &&
            index?.NameOf(node.Source, position) is { } authored)
        {
            notes.Add($"model {authored}, as resource.rht names it");
        }

        var groups = file.Meshes.SelectMany(static mesh => mesh.Groups, static (mesh, group) => (mesh, group))
            .Where(static pair => pair.group.Indices.Length > 0).ToList();
        var pictures = new Pictures(index, notes);
        var parts = new List<BethesdaViewerMeshPart>(groups.Count);
        var bounds = new Extent();
        foreach (var (mesh, group) in groups)
        {
            token.ThrowIfCancellationRequested();
            var shader = VanBurenShader.Of(group.Shader);
            if (shader.Drawn)
            {
                parts.Add(Part(mesh, group, shader, parts.Count, pictures, bounds));
            }
        }

        if (parts.Count == 0)
        {
            throw new InvalidDataException($"{node.Name}: the game draws none of this model's {groups.Count} parts.");
        }

        if (parts.Count < groups.Count)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{groups.Count - parts.Count} of {groups.Count} parts not drawn: the game never shows them"));
        }

        if (groups.Exists(static pair => pair.group.Shader.Contains("_LM", StringComparison.OrdinalIgnoreCase)))
        {
            notes.Add(LevelLightNote);
        }

        var scene = new BethesdaViewerScene(node.Name, BethesdaViewerScenePurpose.ClassicMesh, bounds.ToBounds(),
            BethesdaGame.VanBuren);
        foreach (var (path, texture) in pictures.Used)
        {
            scene.AddGeneratedTexture(path, texture);
        }

        scene.MeshParts.AddRange(parts);
        scene.SourceNotes.AddRange(notes);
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
    private static BethesdaViewerMeshPart Part(VanBurenB3DMesh mesh, VanBurenB3DGroup group, VanBurenShader shader,
        int ordinal, Pictures pictures, Extent bounds)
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

        var blends = IsBlended(group.BlendState);
        var tested = shader.AlphaTested && !blends;
        var alpha = blends || tested ? shader.Alpha : (VanBurenAlphaSource?)null;
        var brightest = used.Max(at => Brightest(mesh.Vertices[at].Colour));
        var picture = shader.Textured && group.Textures.Count > 0 ? pictures.Find(group.Textures[0]) : null;

        // The doubling, as the remarks say: all in the colors, or the colors at full range and the rest in the texture.
        var inTexture = shader.Scale == 2 && picture is not null && brightest > 0.5f;
        var colorScale = inTexture ? 1f / brightest : shader.Scale;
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
                DiffuseTexturePath = picture is null
                    ? null
                    : pictures.Use(picture, inTexture ? 2f * brightest : 1f,
                        alpha is VanBurenAlphaSource.Texture or VanBurenAlphaSource.Product),
                IsDoubleSided = group.TwoSided,
                HasAlphaBlend = blends,
                SrcBlendMode = BlendSourceAlpha,
                DstBlendMode = IsAdditive(group.BlendState) ? BlendOne : BlendInverseSourceAlpha,
                HasAlphaTest = tested,
                AlphaTestFunction = TestGreater,
                AlphaTestThreshold = VanBurenShader.OpaqueAlphaReference,
                MaterialDiffuse = (1f, 1f, 1f)
            }
        };
        for (var i = 0; i < used.Length; i++)
        {
            Write(mesh.Vertices[used[i]], part.Submesh, i, colorScale,
                alpha is VanBurenAlphaSource.Vertex or VanBurenAlphaSource.Product);
            bounds.Add(ToViewer(mesh.Vertices[used[i]].Position));
        }

        for (var i = 0; i + 2 < group.Indices.Length; i += 3)
        {
            part.Submesh.Triangles[i] = slots[group.Indices[i]];
            part.Submesh.Triangles[i + 1] = slots[group.Indices[i + 2]];
            part.Submesh.Triangles[i + 2] = slots[group.Indices[i + 1]];
        }

        if (!blends && !IsOpaque(group.BlendState))
        {
            pictures.Note($"drawn solid: the blend {group.BlendState} is not shown");
        }

        return part;
    }

    /// <summary>One vertex, with its color scaled and its alpha kept only where the group's shader reads it.</summary>
    private static void Write(in VanBurenB3DVertex vertex, RenderableSubmesh submesh, int slot, float colorScale,
        bool vertexAlpha)
    {
        ToViewer(vertex.Position).CopyTo(submesh.Positions, slot * 3);
        ToViewer(vertex.Normal).CopyTo(submesh.Normals!, slot * 3);
        vertex.TexCoord.CopyTo(submesh.UVs!, slot * 2);
        var colors = submesh.VertexColors!;
        colors[slot * 4] = ToByte(vertex.Colour.X * colorScale);
        colors[slot * 4 + 1] = ToByte(vertex.Colour.Y * colorScale);
        colors[slot * 4 + 2] = ToByte(vertex.Colour.Z * colorScale);
        colors[slot * 4 + 3] = vertexAlpha ? ToByte(vertex.Colour.W) : byte.MaxValue;
    }

    /// <summary>The stored left-handed, Y up frame as the viewer's right-handed, Z up one.</summary>
    private static Vector3 ToViewer(Vector3 stored)
    {
        return new Vector3(stored.X, stored.Z, stored.Y);
    }

    private static float Brightest(Vector4 color)
    {
        return MathF.Max(color.X, MathF.Max(color.Y, color.Z));
    }

    private static byte ToByte(float unit)
    {
        return (byte)MathF.Round(Math.Clamp(unit, 0f, 1f) * 255f, MidpointRounding.AwayFromZero);
    }

    private static bool IsAdditive(string state)
    {
        return state.Equals("ADD", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBlended(string state)
    {
        return IsAdditive(state) || state.Equals("ALPHABLEND", StringComparison.OrdinalIgnoreCase);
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

    /// <summary>One picture a model names, decoded.</summary>
    private sealed record Picture(string Name, DecodedTexture Texture);

    /// <summary>The pictures of one model: each name read once, each variant a group needs made once.</summary>
    private sealed class Pictures(VanBurenModelTextures? index, List<string> notes)
    {
        private readonly Dictionary<string, Picture?> _byName = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The textures the scene binds, by virtual path.</summary>
        public Dictionary<string, DecodedTexture> Used { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The picture a group names, or null with a note that says why there is none.</summary>
        public Picture? Find(string reference)
        {
            if (!_byName.TryGetValue(reference, out var picture))
            {
                picture = Read(reference);
                _byName[reference] = picture;
            }

            return picture;
        }

        /// <summary>
        ///     The virtual path of a picture with its colors multiplied by <paramref name="gain" /> and its alpha kept
        ///     or left out.
        /// </summary>
        public string Use(Picture picture, float gain, bool alpha)
        {
            var path = string.Create(CultureInfo.InvariantCulture,
                $"{TexturePathPrefix}{picture.Name}@{gain:0.####}{(alpha ? "a" : string.Empty)}");
            if (!Used.ContainsKey(path))
            {
                Used[path] = Variant(picture.Texture, gain, alpha);
            }

            return path;
        }

        /// <summary>Adds a note once.</summary>
        public void Note(string note)
        {
            if (!notes.Contains(note))
            {
                notes.Add(note);
            }
        }

        private Picture? Read(string reference)
        {
            if (index is null)
            {
                Note(NoIndexNote);
                return null;
            }

            var name = Path.ChangeExtension(reference, null);
            if (index.Find(reference) is not { } entry)
            {
                Note($"untextured: the model names texture {name}, which this build does not hold");
                return null;
            }

            try
            {
                var bytes = index.Read(entry);
                var extension = VanBurenPicture.ExtensionOf(bytes, bytes.Length)
                                ?? throw new InvalidDataException("it is no TGA or BMP");
                var texture = StandardImageDecoder.Decode(bytes, entry.Name + extension);
                Note(string.Create(CultureInfo.InvariantCulture,
                    $"texture {entry.Name}, entry {entry.Index:D5} of {entry.Group}.grp"));
                return new Picture(entry.Name, texture);
            }
            catch (Exception failure) when (failure is IOException or InvalidDataException
                                                or UnauthorizedAccessException)
            {
                Note($"untextured: texture {name} of {entry.Group}.grp cannot be read: {failure.Message}");
                return null;
            }
        }

        private static DecodedTexture Variant(DecodedTexture texture, float gain, bool alpha)
        {
            var pixels = (byte[])texture.Pixels.Clone();
            for (var at = 0; at < pixels.Length; at += 4)
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    pixels[at + channel] = ToByte(pixels[at + channel] / 255f * gain);
                }

                if (!alpha)
                {
                    pixels[at + 3] = byte.MaxValue;
                }
            }

            return DecodedTexture.FromBaseLevel(pixels, texture.Width, texture.Height);
        }
    }
}

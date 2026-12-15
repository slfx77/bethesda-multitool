using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The preview scene of an object mesh in a Fallout: Brotherhood of Steel clump, PS2 or Xbox: the submeshes the
///     game draws by default, at their stored positions, with the texture a game record names for the mesh
///     (<see cref="BosMeshTextureIndex" />) and that texture's alpha drawn by the rule the level scene follows
///     (<see cref="BosObjectAlpha" />). The scene says which texture it is and which data file names it, or why
///     there is none.
/// </summary>
/// <remarks>
///     The texture is looked for in the mesh's own clump, then in the other clumps of the same folder by name. Every
///     material is double-sided, since winding carries no facing on either console. A skinned mesh is drawn in the pose
///     it is stored in.
/// </remarks>
internal static class BosClumpMeshPreview
{
    /// <summary>The note of a mesh no record names a texture for.</summary>
    internal const string NoRecordNote =
        "untextured: no record in the data files around the clump names a texture for this model";

    /// <summary>The virtual path prefix a scene binds its texture under, before the texture's entry name.</summary>
    internal const string TexturePathPrefix = "bos/";

    /// <summary>Alpha test GREATER, as a NIF's alpha property numbers it.</summary>
    private const byte TestGreater = 4;

    /// <summary>The cutoff of a texture whose lowered alpha is 0 or 255.</summary>
    private const byte HalfAlpha = 128;

    /// <summary>Blend factors as a NIF's alpha property numbers them.</summary>
    private const byte BlendOne = 0;

    private const byte BlendSourceAlpha = 6;
    private const byte BlendInverseSourceAlpha = 7;

    /// <summary>One index per clump and session: a gallery page of meshes reads the data files once.</summary>
    private static readonly ConditionalWeakTable<AssetBrowseSession,
        ConcurrentDictionary<string, Lazy<BosMeshTextureIndex>>> Indexes = new();

    /// <summary>
    ///     Whether the bytes are an object mesh of either console. The probes read a section's first 64 KiB and its
    ///     length, and refuse to state evidence past that.
    /// </summary>
    /// <param name="bytes">A whole section.</param>
    internal static bool CanRead(ReadOnlySpan<byte> bytes)
    {
        var head = bytes[..Math.Min(bytes.Length, ModelSourceCandidate.MaximumProbeBytes)];
        var whole = head.Length == bytes.Length;
        return BosMeshModelProbe.ProbePs2(head, bytes.Length, whole).Kind == ModelProbeKind.Supported ||
               BosMeshModelProbe.ProbeXbox(head, bytes.Length, whole).Kind == ModelProbeKind.Supported;
    }

    /// <summary>Builds the scene of one mesh section.</summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The mesh (<see cref="AssetNode.IsClumpMesh" />).</param>
    /// <param name="bytes">The whole section.</param>
    /// <param name="token">Observed between the steps.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">The section is not a mesh, or none of its triangles is drawn.</exception>
    internal static BethesdaViewerScene Load(AssetBrowseSession session, AssetNode node, byte[] bytes,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        var mesh = Mesh.Read(bytes, node.Name);
        var notes = new List<string>();
        var texture = FindTexture(session, node, mesh.Platform, notes);
        token.ThrowIfCancellationRequested();

        var parts = mesh.Parts(texture?.Width ?? 0, texture?.Height ?? 0);
        var drawn = parts.Where(static part => part.VisibleByDefault && part.Triangles > 0).ToList();
        if (drawn.Count == 0)
        {
            throw new InvalidDataException($"{node.Name}: the game draws none of this model's {parts.Count} parts.");
        }

        var hidden = parts.Count(static part => !part.VisibleByDefault && part.Triangles > 0);
        if (hidden > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{hidden} of {parts.Count} parts not drawn: the model hides them until the game shows them"));
        }

        var scene = new BethesdaViewerScene(node.Name, BethesdaViewerScenePurpose.ClassicMesh, Bounds(drawn),
            BethesdaGame.FalloutBrotherhoodOfSteel);
        var mode = BosObjectAlphaMode.Opaque;
        string? path = null;
        if (texture is not null)
        {
            token.ThrowIfCancellationRequested();
            var mask = drawn.Aggregate(0UL, static (bits, part) => bits | (1UL << part.Index));
            path = TexturePathPrefix + BosClumpBackend.TagName(texture.Tag);
            scene.AddGeneratedTexture(path, mesh.Lower(texture, mask, out mode));
        }

        foreach (var part in drawn)
        {
            token.ThrowIfCancellationRequested();
            scene.MeshParts.Add(Part(part, mesh.TextureScale(texture), path, mode));
        }

        scene.SourceNotes.AddRange(notes);
        return scene;
    }

    /// <summary>
    ///     The texture a record names for the node's mesh, read from the clumps around it, or null with a note.
    /// </summary>
    private static Texture? FindTexture(AssetBrowseSession session, AssetNode node, BosPlatform platform,
        List<string> notes)
    {
        var clump = node.Source;
        if (!BosClumpBackend.TryReadTag(node.VirtualPath, out var mesh) ||
            Index(session, clump).Find(mesh) is not { } named)
        {
            notes.Add(NoRecordNote);
            return null;
        }

        var name = BosClumpBackend.TagName(named.Texture);
        foreach (var path in Homes(clump))
        {
            if (TryReadTexture(path, named.Texture, platform, out var bytes))
            {
                notes.Add($"texture {name} in {Path.GetFileName(path)}, named by {named.File}");
                return Texture.Of(named.Texture, name, bytes, platform);
            }
        }

        notes.Add($"untextured: {named.File} names texture {name}, which no clump in this folder holds");
        return null;
    }

    private static BosMeshTextureIndex Index(AssetBrowseSession session, string clump)
    {
        return Indexes.GetOrCreateValue(session).GetOrAdd(clump,
            static path => new Lazy<BosMeshTextureIndex>(() => BosMeshTextureIndex.Around(path))).Value;
    }

    /// <summary>The clumps a mesh's texture is looked for in: its own, then the others of its folder by name.</summary>
    private static IEnumerable<string> Homes(string clump)
    {
        if (!File.Exists(clump))
        {
            yield break;
        }

        yield return clump;
        var others = Directory.EnumerateFiles(Path.GetDirectoryName(clump)!, "*.CLP",
            new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive });
        foreach (var other in others.Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!string.Equals(Path.GetFileName(other), Path.GetFileName(clump), StringComparison.OrdinalIgnoreCase))
            {
                yield return other;
            }
        }
    }

    private static bool TryReadTexture(string path, uint tag, BosPlatform platform, out byte[] bytes)
    {
        bytes = [];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out _) ||
            !clump.TryFind(tag, out var section) || section.Size > ClassicMeshPreviewSource.MeshProbeBudget)
        {
            return false;
        }

        var read = BosClumpFile.ReadSection(stream, section);
        if (platform == BosPlatform.Ps2 ? !BosTexture.IsTexture(read) : !BosXboxTexture.IsTexture(read))
        {
            return false;
        }

        bytes = read;
        return true;
    }

    private static BethesdaViewerBounds Bounds(List<BosMeshPart> parts)
    {
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var vertex in parts.SelectMany(static part => part.Vertices))
        {
            minimum = Vector3.Min(minimum, vertex.Position);
            maximum = Vector3.Max(maximum, vertex.Position);
        }

        return new BethesdaViewerBounds(minimum, maximum);
    }

    /// <summary>One submesh as the viewer draws it.</summary>
    private static BethesdaViewerMeshPart Part(BosMeshPart part, Vector2 scale, string? texture,
        BosObjectAlphaMode mode)
    {
        if (part.Vertices.Length > ushort.MaxValue + 1)
        {
            throw new InvalidDataException(
                $"Part {part.Index} has {part.Vertices.Length} vertices, more than 16-bit indices address.");
        }

        var positions = new float[part.Vertices.Length * 3];
        var normals = new float[positions.Length];
        var uvs = new float[part.Vertices.Length * 2];
        for (var i = 0; i < part.Vertices.Length; i++)
        {
            var vertex = part.Vertices[i];
            vertex.Position.CopyTo(positions, i * 3);
            vertex.Normal.CopyTo(normals, i * 3);
            (vertex.TexCoord * scale).CopyTo(uvs, i * 2);
        }

        var name = string.Create(CultureInfo.InvariantCulture, $"submesh:{part.Index}");
        var blends = mode is BosObjectAlphaMode.Blend or BosObjectAlphaMode.Additive;
        return new BethesdaViewerMeshPart
        {
            Name = name,
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = new RenderableSubmesh
            {
                ShapeName = name,
                Positions = positions,
                Triangles = Array.ConvertAll(part.Indices, static index => (ushort)index),
                Normals = normals,
                UVs = uvs,
                DiffuseTexturePath = texture,
                IsDoubleSided = true,
                HasAlphaBlend = blends,
                SrcBlendMode = BlendSourceAlpha,
                DstBlendMode = mode == BosObjectAlphaMode.Additive ? BlendOne : BlendInverseSourceAlpha,
                HasAlphaTest = mode == BosObjectAlphaMode.Mask,
                AlphaTestFunction = TestGreater,
                AlphaTestThreshold = HalfAlpha,
                MaterialDiffuse = (1f, 1f, 1f)
            }
        };
    }

    /// <summary>A texture section as its clump stores it, with the size its header states.</summary>
    private sealed record Texture(uint Tag, string Name, byte[] Bytes, int Width, int Height)
    {
        public static Texture Of(uint tag, string name, byte[] bytes, BosPlatform platform)
        {
            if (platform == BosPlatform.Ps2)
            {
                var ps2 = BosTexture.Parse(bytes, name);
                return new Texture(tag, name, bytes, ps2.Width, ps2.Height);
            }

            var xbox = BosXboxTexture.Parse(bytes, name);
            return new Texture(tag, name, bytes, xbox.Width, xbox.Height);
        }
    }

    /// <summary>A mesh section of either console.</summary>
    private sealed record Mesh(byte[] Bytes, BosPs2Mesh? Ps2, BosXboxMesh? Xbox)
    {
        public BosPlatform Platform => Ps2 is null ? BosPlatform.Xbox : BosPlatform.Ps2;

        public static Mesh Read(byte[] bytes, string name)
        {
            if (BosPs2Mesh.TryParse(bytes, name, out var ps2, out var ps2Error))
            {
                return new Mesh(bytes, ps2, null);
            }

            return BosXboxMesh.TryParse(bytes, name, out var xbox, out var xboxError)
                ? new Mesh(bytes, null, xbox)
                : throw new InvalidDataException(
                    $"{name} is not an object mesh of either console. PS2: {ps2Error} Xbox: {xboxError}");
        }

        /// <summary>The submeshes; a PS2 mesh's UVs are divided by the texture's size when one is given.</summary>
        public List<BosMeshPart> Parts(int width, int height)
        {
            return Ps2 is not null
                ? BosMeshModelGeometry.BuildPs2(Ps2, width, height)
                : BosMeshModelGeometry.BuildXbox(Xbox!, Bytes);
        }

        /// <summary>
        ///     What an Xbox UV is multiplied by: it addresses the power-of-two texture the loader creates, whose corner
        ///     the stored image fills (spec 7.4). 1 on the PS2 and without a texture.
        /// </summary>
        public Vector2 TextureScale(Texture? texture)
        {
            return Ps2 is not null || texture is null
                ? Vector2.One
                : new Vector2(BosLevelSceneObjectTextures.PowerOfTwo(texture.Width) / (float)texture.Width,
                    BosLevelSceneObjectTextures.PowerOfTwo(texture.Height) / (float)texture.Height);
        }

        /// <summary>The texture's pixels with the alpha this mesh draws them with, and how it draws them.</summary>
        public DecodedTexture Lower(Texture texture, ulong drawnMask, out BosObjectAlphaMode mode)
        {
            return Ps2 is not null
                ? LowerPs2(Ps2, texture, drawnMask, out mode)
                : LowerXbox(Xbox!, texture, out mode);
        }

        private static DecodedTexture LowerPs2(BosPs2Mesh mesh, Texture texture, ulong drawnMask,
            out BosObjectAlphaMode mode)
        {
            var decoded = BosTexture.Parse(texture.Bytes, texture.Name);
            var additive = BosObjectAlphaTable.IsAdditiveTexture(texture.Tag);
            var alphaClass = BosObjectAlpha.Classify(mesh.Alpha1);
            var (blended, unblended) = BosObjectAlpha.CountPrims(mesh, drawnMask);
            var stored = new int[256];
            mode = decoded.Clut is not null && BosTexture.TryCountStoredAlpha(texture.Bytes, stored)
                ? BosObjectAlpha.Decide(alphaClass, unblended > 0 && blended == 0,
                    BosObjectAlpha.Counts(BosPlatform.Ps2, stored, additive))
                : BosObjectAlphaMode.Opaque;
            if (decoded is not { Clut: { } clut, Indices: { } indices })
            {
                return Opaque(decoded.Rgba, decoded.Width, decoded.Height);
            }

            return Paint(indices, clut,
                BosObjectAlpha.Transparency(clut, BosPlatform.Ps2, additive, alphaClass, mode), decoded.Width,
                decoded.Height);
        }

        private static DecodedTexture LowerXbox(BosXboxMesh mesh, Texture texture, out BosObjectAlphaMode mode)
        {
            var decoded = BosXboxTexture.Parse(texture.Bytes, texture.Name);
            var stored = new int[256];
            mode = BosXboxTexture.TryCountStoredAlpha(texture.Bytes, stored)
                ? BosObjectAlpha.XboxDecide(mesh.RenderFlags, BosObjectAlpha.XboxDiscarded(stored))
                : BosObjectAlphaMode.Opaque;
            var colors = decoded.IsSaturationBoosted ? BosXboxTexture.BoostPalette(decoded.Palette) : decoded.Palette;
            return Paint(decoded.Indices, colors, BosObjectAlpha.XboxTransparency(decoded.Palette, mode), decoded.Width,
                decoded.Height);
        }

        /// <summary>
        ///     The indices through the colors, with one alpha byte per entry or none for an opaque picture.
        /// </summary>
        private static DecodedTexture Paint(byte[] indices, uint[] colors, byte[] transparency, int width, int height)
        {
            var rgba = new byte[indices.Length * 4];
            for (var i = 0; i < indices.Length; i++)
            {
                var color = colors[indices[i]];
                rgba[i * 4] = (byte)color;
                rgba[i * 4 + 1] = (byte)(color >> 8);
                rgba[i * 4 + 2] = (byte)(color >> 16);
                rgba[i * 4 + 3] = transparency.Length == 0 ? byte.MaxValue : transparency[indices[i]];
            }

            return DecodedTexture.FromBaseLevel(rgba, width, height);
        }

        private static DecodedTexture Opaque(byte[] rgba, int width, int height)
        {
            var pixels = (byte[])rgba.Clone();
            for (var at = 3; at < pixels.Length; at += 4)
            {
                pixels[at] = byte.MaxValue;
            }

            return DecodedTexture.FromBaseLevel(pixels, width, height);
        }
    }
}

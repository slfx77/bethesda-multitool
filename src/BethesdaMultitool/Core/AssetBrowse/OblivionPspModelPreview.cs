using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The preview scene of a model inside a member of an Oblivion PSP pack: the document <c>mesh convert</c> writes,
///     with the textures the model's member binds.
/// </summary>
/// <remarks>
///     <para>
///         The document's vertex colors are the game's own colors turned linear, as a glTF states them; the viewer
///         multiplies a texture and a vertex color as they are stored, as the PSP does, so they are turned back.
///         Nothing lights the model: the game would light it with the place it stands in.
///     </para>
///     <para>
///         The stored frame has Y up and is right-handed; the viewer's has Z up. The turn is a rotation, so the fronts
///         stay fronts.
///     </para>
/// </remarks>
internal static class OblivionPspModelPreview
{
    /// <summary>The virtual path prefix a scene binds its textures under, before the texture's name.</summary>
    internal const string TexturePathPrefix = "psp/";

    /// <summary>Alpha test GREATER, as a NIF's alpha property numbers it.</summary>
    private const byte TestGreater = 4;

    /// <summary>Blend factors as a NIF's alpha property numbers them.</summary>
    private const byte BlendOne = 0;

    private const byte BlendSourceAlpha = 6;
    private const byte BlendInverseSourceAlpha = 7;

    /// <summary>Builds the scene of one model.</summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The model (<see cref="AssetNode.ModelAddress" />).</param>
    /// <param name="token">Observed between the steps.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">The model does not read, or has nothing to draw.</exception>
    /// <exception cref="NotSupportedException">The model is over a bound of the reader.</exception>
    internal static BethesdaViewerScene Load(AssetBrowseSession session, AssetNode node, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        if (node.ModelAddress is not { } address || OblivionPspModelFileSystem.Of(session.FileSystem) is not { } models)
        {
            throw new InvalidDataException($"{node.Name} is no model of an Oblivion PSP pack.");
        }

        return Scene(node.Name, models.BuildModel(address, token), token);
    }

    /// <summary>The scene of a model's document.</summary>
    /// <param name="name">The scene's name.</param>
    /// <param name="read">The model.</param>
    /// <param name="token">Observed for each mesh.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">The model has nothing to draw.</exception>
    internal static BethesdaViewerScene Scene(string name, OblivionPspMemberModelRead read, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Scene(name, [read], token);
    }

    /// <summary>
    ///     The scene of several models' documents drawn together, each where it is stored and with its own textures: two
    ///     models may bind different textures of one name, so each model after the first has its own path prefix.
    /// </summary>
    /// <param name="name">The scene's name.</param>
    /// <param name="reads">The models, at least one.</param>
    /// <param name="token">Observed for each mesh.</param>
    /// <param name="motion">
    ///     The clips of the first model's skeleton. With any, every skinned part of every model hangs from that skeleton;
    ///     without, all are drawn as stored.
    /// </param>
    /// <param name="character">
    ///     Whether the models are a character, turned half around: a character is stored with its back to where the
    ///     viewer's camera starts.
    /// </param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">No model has anything to draw.</exception>
    internal static BethesdaViewerScene Scene(string name, IReadOnlyList<OblivionPspMemberModelRead> reads,
        CancellationToken token, OblivionPspActorMotion? motion = null, bool character = false)
    {
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentOutOfRangeException.ThrowIfZero(reads.Count);
        var skeleton = motion is { Clips.Count: > 0 } ? reads[0].Skeleton : null;
        var binds = skeleton is null ? [] : Binds(skeleton);
        var toViewer = character ? CharacterToViewer : StoredToViewer;
        var parts = new List<BethesdaViewerMeshPart>();
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        for (var model = 0; model < reads.Count; model++)
        {
            var document = reads[model].Document;
            foreach (var (mesh, world, skin) in Meshes(document))
            {
                token.ThrowIfCancellationRequested();
                foreach (var primitive in mesh.Primitives)
                {
                    var part = Part(string.Create(CultureInfo.InvariantCulture, $"part:{parts.Count}"), primitive,
                        world, document, PrefixOf(model), Skin(primitive, skin, binds, toViewer), toViewer);
                    parts.Add(part);
                    for (var at = 0; at < part.Submesh.Positions.Length; at += 3)
                    {
                        var position = new Vector3(part.Submesh.Positions.AsSpan(at, 3));
                        minimum = Vector3.Min(minimum, position);
                        maximum = Vector3.Max(maximum, position);
                    }
                }
            }
        }

        if (parts.Count == 0)
        {
            throw new InvalidDataException(reads.SelectMany(static read => read.Atomics)
                .Any(static atomic => !atomic.DrawClass.DrawsMesh)
                ? $"{name} is a particle emitter, not drawn."
                : $"{name} holds no triangle to draw.");
        }

        var scene = new BethesdaViewerScene(name, BethesdaViewerScenePurpose.ClassicMesh,
            new BethesdaViewerBounds(minimum, maximum), BethesdaGame.OblivionPsp);
        for (var model = 0; model < reads.Count; model++)
        {
            var textures = Textures(reads[model].Atomics);
            foreach (var image in reads[model].Document.Images)
            {
                var texture = textures[image.Name];
                scene.AddGeneratedTexture(PrefixOf(model) + image.Name,
                    DecodedTexture.FromBaseLevel(texture.Rgba, texture.Width, texture.Height));
            }
        }

        scene.MeshParts.AddRange(parts);
        if (skeleton is not null)
        {
            scene.AnimationClips.AddRange(motion!.ViewerClips(AddSkeleton(scene, skeleton, binds, toViewer)));
        }

        scene.SourceNotes.AddRange(motion?.Notes ?? []);
        scene.SourceNotes.AddRange(reads.SelectMany(read => Notes(read, skeleton is not null))
            .Distinct(StringComparer.Ordinal));
        return scene;
    }

    /// <summary>The scene node of a hierarchy's first node: the scene's root is 0 and the frame's turn 1.</summary>
    private const int FirstJoint = 2;

    /// <summary>Each node's stored place in the model.</summary>
    private static Matrix4x4[] Binds(OblivionPspSkeleton skeleton)
    {
        var worlds = new Matrix4x4[skeleton.Nodes.Count];
        for (var node = 0; node < worlds.Length; node++)
        {
            var (_, _, parent, local) = skeleton.Nodes[node];
            worlds[node] = parent < 0 ? local : local * worlds[parent];
        }

        return worlds;
    }

    /// <summary>
    ///     Adds the hierarchy below a node that turns the stored frame into the viewer's, so that a clip's keys are used
    ///     as they are stored.
    /// </summary>
    /// <returns>The scene node of each hierarchy node.</returns>
    private static int[] AddSkeleton(BethesdaViewerScene scene, OblivionPspSkeleton skeleton, Matrix4x4[] binds,
        Matrix4x4 toViewer)
    {
        var frame = scene.AddNode("stored frame", BethesdaViewerScene.RootNodeIndex, toViewer, toViewer,
            BethesdaViewerNodeRole.Skeleton);
        var joints = new int[skeleton.Nodes.Count];
        for (var node = 0; node < joints.Length; node++)
        {
            var bone = skeleton.Nodes[node];
            joints[node] = scene.AddNode(string.Create(CultureInfo.InvariantCulture, $"bone {bone.Id}"),
                bone.Parent < 0 ? frame : joints[bone.Parent], bone.Local, binds[node] * toViewer,
                BethesdaViewerNodeRole.Skeleton);
        }

        if (joints.Length > 0 && joints[0] != FirstJoint)
        {
            throw new InvalidOperationException("The skeleton is not at the scene nodes its parts were joined to.");
        }

        return joints;
    }

    /// <summary>
    ///     A primitive's join to the scene's skeleton, or null when it has none. A bone of the part follows the skeleton's
    ///     bone of the same number. Where the two are stored alike the part's own matrix is used. Two guards of 2006-11-21
    ///     name a head whose bones turn otherwise (Measured: PSP-ACTORS/stage2/heads.py): there the head follows from
    ///     where it is stored, through the skeleton's matrix.
    /// </summary>
    private static BethesdaViewerSkinBinding? Skin(ScenePrimitive primitive, SceneSkin? skin, Matrix4x4[] binds,
        Matrix4x4 toViewer)
    {
        if (binds.Length == 0 || skin is null || primitive.SkinInfluences is not { } influences ||
            skin.JointNodeIndices.Count != binds.Length)
        {
            return null;
        }

        var toStored = Matrix4x4.Transpose(toViewer);
        var inverses = new Matrix4x4[binds.Length];
        for (var bone = 0; bone < binds.Length; bone++)
        {
            var inverse = skin.InverseBindMatrices[bone];
            if (!IsIdentity(inverse * binds[bone]) && !Matrix4x4.Invert(binds[bone], out inverse))
            {
                return null;
            }

            inverses[bone] = toStored * inverse;
        }

        var stride = influences.InfluencesPerVertex;
        var perVertex = new (int BoneIdx, float Weight)[primitive.Vertices.Count][];
        for (var vertex = 0; vertex < perVertex.Length; vertex++)
        {
            perVertex[vertex] =
            [
                .. Enumerable.Range(vertex * stride, stride).Where(slot => influences.Weights[slot] > 0)
                    .Select(slot => (influences.JointIndices[slot], influences.Weights[slot]))
            ];
        }

        return new BethesdaViewerSkinBinding
        {
            JointNodeIndices = [.. Enumerable.Range(FirstJoint, binds.Length)],
            InverseBindMatrices = inverses,
            PerVertexInfluences = perVertex
        };
    }

    private static bool IsIdentity(Matrix4x4 matrix)
    {
        const float tolerance = 0.001f;
        var rest = matrix - Matrix4x4.Identity;
        for (var cell = 0; cell < 16; cell++)
        {
            if (!(MathF.Abs(rest[cell / 4, cell % 4]) < tolerance))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The texture path prefix of a scene's model: the plain one for the first, then one with its number.</summary>
    private static string PrefixOf(int model)
    {
        return model == 0
            ? TexturePathPrefix
            : string.Create(CultureInfo.InvariantCulture, $"{TexturePathPrefix}{model}/");
    }

    /// <summary>Every mesh the document shows at first, with its place in the model.</summary>
    private static IEnumerable<(SceneMesh Mesh, Matrix4x4 World, SceneSkin? Skin)> Meshes(ModelDocument document)
    {
        var hidden = document.LayerSets.Where(static set => !set.DefaultOn).SelectMany(static set => set.Members)
            .ToHashSet();
        var roots = document.Scenes.SelectMany(static scene => scene.RootNodeIndices).Reverse();
        var open = new Stack<(int Node, Matrix4x4 Parent)>(roots.Select(static root => (root, Matrix4x4.Identity)));
        while (open.TryPop(out var next))
        {
            if (hidden.Contains(next.Node))
            {
                continue;
            }

            var node = document.Nodes[next.Node];
            var world = node.LocalTransform * next.Parent;
            if (node.MeshIndex is { } mesh)
            {
                yield return (document.Meshes[mesh], world,
                    node.SkinIndex is { } skin ? document.Skins[skin] : null);
            }

            foreach (var child in node.Children.Reverse())
            {
                open.Push((child, world));
            }
        }
    }

    /// <summary>One primitive as the viewer draws it.</summary>
    private static BethesdaViewerMeshPart Part(string name, ScenePrimitive primitive, Matrix4x4 world,
        ModelDocument document, string texturePrefix, BethesdaViewerSkinBinding? skin, Matrix4x4 toViewer)
    {
        var vertices = primitive.Vertices;
        if (vertices.Count > ushort.MaxValue + 1)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{primitive.Name} has {vertices.Count} vertices, more than 16-bit indices address."));
        }

        var material = document.Materials[primitive.MaterialIndex!.Value];
        var sampler = material.Texture is { } bound ? document.Samplers[bound.SamplerIndex] : default;
        var part = new BethesdaViewerMeshPart
        {
            Name = name,
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Skin = skin,
            Submesh = new RenderableSubmesh
            {
                ShapeName = name,
                Positions = new float[vertices.Count * 3],
                Triangles = [.. primitive.Indices.Select(static index => (ushort)index)],
                UVs = new float[vertices.Count * 2],
                VertexColors = new byte[vertices.Count * 4],
                UseVertexColors = true,
                DiffuseTexturePath = material.Texture is { } texture
                    ? texturePrefix + document.Images[texture.ImageIndex].Name
                    : null,
                ClampTextureU = sampler.WrapU == SceneTextureWrap.ClampToEdge,
                ClampTextureV = sampler.WrapV == SceneTextureWrap.ClampToEdge,
                IsDoubleSided = material.DoubleSided,
                IsEmissive = true,
                HasAlphaBlend = material.AlphaMode is SceneAlphaMode.Blend or SceneAlphaMode.Additive,
                SrcBlendMode = BlendSourceAlpha,
                DstBlendMode = material.AlphaMode == SceneAlphaMode.Additive ? BlendOne : BlendInverseSourceAlpha,
                HasAlphaTest = material.AlphaMode == SceneAlphaMode.Mask,
                AlphaTestFunction = TestGreater,
                AlphaTestThreshold = (byte)(material.AlphaCutoff * byte.MaxValue),
                MaterialDiffuse = (1f, 1f, 1f)
            }
        };
        for (var i = 0; i < vertices.Count; i++)
        {
            var vertex = vertices[i];
            Vector3.Transform(Vector3.Transform(vertex.Position, world), toViewer).CopyTo(part.Submesh.Positions, i * 3);
            vertex.TexCoord.CopyTo(part.Submesh.UVs!, i * 2);
            var color = part.Submesh.VertexColors.AsSpan(i * 4, 4);
            color[0] = TopDownImage.LinearToSrgb(vertex.Color.X);
            color[1] = TopDownImage.LinearToSrgb(vertex.Color.Y);
            color[2] = TopDownImage.LinearToSrgb(vertex.Color.Z);
            color[3] = (byte)MathF.Round(Math.Clamp(vertex.Color.W, 0f, 1f) * byte.MaxValue);
        }

        return part;
    }

    /// <summary>The decoded textures of a model's materials by name, the name the document's images carry.</summary>
    private static Dictionary<string, OblivionPspDecodedTexture> Textures(
        IReadOnlyList<OblivionPspPlacedAtomic> atomics)
    {
        var textures = new Dictionary<string, OblivionPspDecodedTexture>(StringComparer.Ordinal);
        foreach (var material in atomics.SelectMany(static atomic => atomic.Materials))
        {
            if (material.Texture?.Texture is { } texture)
            {
                textures.TryAdd(texture.Name, texture);
            }
        }

        return textures;
    }

    /// <summary>What the picture leaves out or cannot show, and where its textures lie.</summary>
    private static List<string> Notes(OblivionPspMemberModelRead read, bool posed)
    {
        var notes = new List<string>();
        var drawn = read.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh && atomic.IsRendered).ToList();
        var found = Textures(drawn).Values.ToList();
        if (found.Count > 0)
        {
            notes.Add("textures: " + string.Join("; ", found.GroupBy(static texture => texture.Source)
                .Select(static source => string.Join(", ", source.Select(static texture => texture.Name)) + " from " +
                                         source.Key)));
        }

        foreach (var missing in drawn.SelectMany(static atomic => atomic.Materials)
                     .Where(static material => material.Texture is { Texture: null })
                     .Select(static material => material.Material.Texture?.Name).Distinct(StringComparer.Ordinal))
        {
            notes.Add($"untextured part: the texture {missing} is not among those this model loads");
        }

        Count(read.Atomics.Count(static atomic => !atomic.DrawClass.DrawsMesh),
            "is a particle emitter, not drawn", "are particle emitters, not drawn");
        Count(read.Atomics.Count(static atomic => atomic.DrawClass.DrawsMesh && !atomic.IsRendered),
            "is not drawn: the game never shows it", "are not drawn: the game never shows them");
        if (!posed && drawn.Exists(static atomic => atomic.IsSkinned))
        {
            notes.Add("drawn in the pose it is stored in");
        }

        if (Has(OblivionPspMemberModel.UnlitCode))
        {
            notes.Add("drawn without light: the game lights it with the place it stands in");
        }

        if (Has(OblivionPspPlacedObjectModel.UvAnimationCode))
        {
            notes.Add("the game moves a texture over this model; it is drawn still");
        }

        if (Has(OblivionPspPlacedObjectModel.DualPassCode))
        {
            notes.Add("the game draws a second texture over a part; only the first is drawn");
        }

        if (Has(OblivionPspPlacedObjectModel.SubtractiveCode))
        {
            notes.Add("the game darkens what is behind a part; it is drawn see-through");
        }

        if (read.Problem is { } problem)
        {
            notes.Add("a part is not drawn: " + problem);
        }

        notes.Add($"{read.Model.Address} of the pack, {read.Model.Wrapper.Guid}");
        return notes;

        bool Has(string code) => read.Document.Diagnostics.Any(row => row.Code == code);

        void Count(int parts, string one, string more)
        {
            if (parts > 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{parts} of {read.Atomics.Count} parts {(parts == 1 ? one : more)}"));
            }
        }
    }

    /// <summary>The stored right-handed, Y up frame as the viewer's, Z up, a matrix of rows.</summary>
    private static readonly Matrix4x4 StoredToViewer = new(1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1);

    /// <summary>The same with a half turn about the viewer's Z, for a character.</summary>
    private static readonly Matrix4x4 CharacterToViewer = new(-1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1);
}

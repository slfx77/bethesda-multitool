using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     Writes a deterministic, invariant-culture text dump of a <see cref="ModelDocument" /> for <c>mesh dump</c> (plan
///     section 5, "Debug commands"): identity and units, scenes, nodes, meshes and primitives, materials, images,
///     samplers, skins, layer sets, animations, diagnostics and native-state rows, every list in document order.
/// </summary>
/// <remarks>
///     <para>
///         Format: one <c>key: value</c> field per line, ended by a line feed on every platform, with two spaces of
///         indentation per level. Floating-point values use the round-trip ("R") format, so equal bits print equal text
///         and a changed value changes the dump; vectors are parenthesized and matrices are sixteen row-major values.
///         Strings are quoted with backslash escapes, and a null prints as <c>null</c>. JSON payloads and extras print
///         verbatim, with any literal control character escaped. Bulk data (vertices, indices, attribute streams, morph
///         vectors, influences, tangents, texture coordinates, image payloads, raw native bytes) prints as a count and the
///         SHA-256 of a fixed little-endian serialization, never element by element.
///     </para>
///     <para>
///         Determinism: nothing iterates a hash-ordered collection, and the output depends only on the document and the
///         options. Asset source ids are often process-local (a GUID per archive or companion source) or machine-local (a
///         folder's URI), so the caller names each one with an alias that replaces every occurrence of the id in every
///         printed string, JSON payloads included (an id the JSON writer escaped is not recognized there).
///     </para>
/// </remarks>
public static class ModelDocumentDumper
{
    /// <summary>Writes the dump.</summary>
    /// <param name="destination">The borrowed destination, neither flushed nor closed.</param>
    /// <param name="document">The document to dump.</param>
    /// <param name="includeNativePayloads">
    ///     Whether to print each native-state row's payload JSON and raw bytes (<c>--native full</c>); otherwise only its
    ///     kind, version, target and location.
    /// </param>
    /// <param name="sourceAliases">Asset source ids and the names printed in their place, applied in order.</param>
    /// <param name="cancellationToken">Cancels between lines; already written text remains.</param>
    /// <exception cref="OperationCanceledException">The dump was canceled.</exception>
    public static void Write(TextWriter destination, ModelDocument document, bool includeNativePayloads = false,
        IReadOnlyList<KeyValuePair<string, string>>? sourceAliases = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();
        var aliases = (sourceAliases ?? Array.Empty<KeyValuePair<string, string>>())
            .Where(alias => !string.IsNullOrEmpty(alias.Key)).ToArray();
        new Session(destination, aliases, includeNativePayloads, cancellationToken).Write(document);
    }

    /// <summary>An indexed key, for example <c>node[3]</c>.</summary>
    private static string Key(string name, int index)
    {
        return name + "[" + N(index) + "]";
    }

    /// <summary>An invariant integer.</summary>
    private static string N(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>An invariant integer, or <c>null</c>.</summary>
    private static string N(int? value)
    {
        return value is { } known ? N(known) : "null";
    }

    /// <summary>An invariant long.</summary>
    private static string N(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>An invariant long, or <c>null</c>.</summary>
    private static string N(long? value)
    {
        return value is { } known ? N(known) : "null";
    }

    /// <summary>An invariant unsigned long, or <c>null</c>.</summary>
    private static string N(ulong? value)
    {
        return value is { } known ? known.ToString(CultureInfo.InvariantCulture) : "null";
    }

    /// <summary>A single in round-trip form.</summary>
    private static string F(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>A single in round-trip form, or <c>null</c>.</summary>
    private static string F(float? value)
    {
        return value is { } known ? F(known) : "null";
    }

    /// <summary>A double in round-trip form.</summary>
    private static string D(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>A double in round-trip form, or <c>null</c>.</summary>
    private static string D(double? value)
    {
        return value is { } known ? D(known) : "null";
    }

    /// <summary><c>true</c> or <c>false</c>.</summary>
    private static string B(bool value)
    {
        return value ? "true" : "false";
    }

    /// <summary><c>true</c>, <c>false</c> or <c>null</c>.</summary>
    private static string B(bool? value)
    {
        return value is { } known ? B(known) : "null";
    }

    /// <summary>An enum member name, or <c>null</c>.</summary>
    private static string E<T>(T? value)
        where T : struct, Enum
    {
        return value is { } known ? known.ToString() : "null";
    }

    /// <summary>A parenthesized two-component vector.</summary>
    private static string V(Vector2 value)
    {
        return "(" + F(value.X) + ", " + F(value.Y) + ")";
    }

    /// <summary>A parenthesized three-component vector.</summary>
    private static string V(Vector3 value)
    {
        return "(" + F(value.X) + ", " + F(value.Y) + ", " + F(value.Z) + ")";
    }

    /// <summary>A parenthesized three-component vector, or <c>null</c>.</summary>
    private static string V(Vector3? value)
    {
        return value is { } known ? V(known) : "null";
    }

    /// <summary>A parenthesized four-component vector.</summary>
    private static string V(Vector4 value)
    {
        return "(" + F(value.X) + ", " + F(value.Y) + ", " + F(value.Z) + ", " + F(value.W) + ")";
    }

    /// <summary>A quaternion as (x, y, z, w).</summary>
    private static string Q(Quaternion value)
    {
        return "(" + F(value.X) + ", " + F(value.Y) + ", " + F(value.Z) + ", " + F(value.W) + ")";
    }

    /// <summary>A matrix as sixteen row-major values.</summary>
    private static string M(Matrix4x4 value)
    {
        return "[" + string.Join(", ",
            F(value.M11), F(value.M12), F(value.M13), F(value.M14),
            F(value.M21), F(value.M22), F(value.M23), F(value.M24),
            F(value.M31), F(value.M32), F(value.M33), F(value.M34),
            F(value.M41), F(value.M42), F(value.M43), F(value.M44)) + "]";
    }

    /// <summary>A bracketed integer list.</summary>
    private static string List(IEnumerable<int> values)
    {
        return "[" + string.Join(", ", values.Select(value => N(value))) + "]";
    }

    /// <summary>A bracketed single list in round-trip form, or <c>null</c>.</summary>
    private static string Floats(IReadOnlyList<float>? values)
    {
        return values is null ? "null" : "[" + string.Join(", ", values.Select(value => F(value))) + "]";
    }

    /// <summary>The lowercase hexadecimal SHA-256 of bytes.</summary>
    private static string Sha(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The SHA-256 of every vertex as twelve little-endian singles (position, normal, color, UV 0).</summary>
    private static string HashVertices(IReadOnlyList<SceneVertex> vertices)
    {
        using var hash = new HashBuilder();
        foreach (var vertex in vertices)
        {
            hash.Add(vertex.Position);
            hash.Add(vertex.Normal);
            hash.Add(vertex.Color);
            hash.Add(vertex.TexCoord);
        }

        return hash.Finish();
    }

    /// <summary>The SHA-256 of one or two integer lists as little-endian 32-bit values, in order.</summary>
    private static string HashInts(IReadOnlyList<int> first, IReadOnlyList<int>? second = null)
    {
        using var hash = new HashBuilder();
        foreach (var value in first)
        {
            hash.Add(value);
        }

        foreach (var value in second ?? Array.Empty<int>())
        {
            hash.Add(value);
        }

        return hash.Finish();
    }

    /// <summary>The SHA-256 of singles as little-endian bits.</summary>
    private static string HashFloats(IReadOnlyList<float> values)
    {
        using var hash = new HashBuilder();
        foreach (var value in values)
        {
            hash.Add(value);
        }

        return hash.Finish();
    }

    /// <summary>The SHA-256 of two-component vectors as little-endian singles.</summary>
    private static string Hash(IReadOnlyList<Vector2> values)
    {
        using var hash = new HashBuilder();
        foreach (var value in values)
        {
            hash.Add(value);
        }

        return hash.Finish();
    }

    /// <summary>The SHA-256 of three-component vectors as little-endian singles.</summary>
    private static string Hash(IReadOnlyList<Vector3> values)
    {
        using var hash = new HashBuilder();
        foreach (var value in values)
        {
            hash.Add(value);
        }

        return hash.Finish();
    }

    /// <summary>The SHA-256 of four-component vectors as little-endian singles.</summary>
    private static string Hash(IReadOnlyList<Vector4> values)
    {
        using var hash = new HashBuilder();
        foreach (var value in values)
        {
            hash.Add(value);
        }

        return hash.Finish();
    }

    /// <summary>The component-wise minimum and maximum position, or <c>null</c> for no vertex.</summary>
    private static string Bounds(IReadOnlyList<SceneVertex> vertices)
    {
        if (vertices.Count == 0)
        {
            return "null";
        }

        var minimum = vertices[0].Position;
        var maximum = minimum;
        foreach (var vertex in vertices)
        {
            minimum = Vector3.Min(minimum, vertex.Position);
            maximum = Vector3.Max(maximum, vertex.Position);
        }

        return "min " + V(minimum) + " | max " + V(maximum);
    }

    /// <summary>
    ///     Writes one dump: owns the destination for its duration, the aliases, the native option and the diagnostic
    ///     catalog it resolves messages with.
    /// </summary>
    private sealed class Session
    {
        private readonly KeyValuePair<string, string>[] _aliases;
        private readonly CancellationToken _cancellationToken;
        private readonly TextWriter _destination;
        private readonly bool _includeNativePayloads;
        private IStringCatalog? _catalog;

        /// <summary>Captures the options of one dump.</summary>
        public Session(TextWriter destination, KeyValuePair<string, string>[] aliases, bool includeNativePayloads,
            CancellationToken cancellationToken)
        {
            _destination = destination;
            _aliases = aliases;
            _includeNativePayloads = includeNativePayloads;
            _cancellationToken = cancellationToken;
        }

        /// <summary>Writes every section in its fixed order.</summary>
        public void Write(ModelDocument document)
        {
            Document(document);
            Scenes(document);
            Nodes(document);
            Meshes(document);
            Materials(document);
            Images(document);
            Samplers(document);
            Skins(document);
            LayerSets(document);
            Animations(document);
            Diagnostics(document);
            NativeStates(document);
        }

        /// <summary>The document's identity, units, basis and extras.</summary>
        private void Document(ModelDocument document)
        {
            Line(0, "document", Quote(document.Name));
            Line(1, "format", Quote(document.SourceFormat));
            Line(1, "sourceIdentity", Quote(document.SourceIdentity));
            Line(1, "provenance", document.SourceProvenance is { } provenance
                ? Quote(provenance.RelativePath) + " | sha256 " + provenance.Sha256
                : "null");
            Line(1, "units", document.Units is { } units
                ? D(units.MetersPerUnit) + " m per unit | " + units.Provenance + " | " + Quote(units.Evidence)
                : "null");
            Line(1, "basis", document.SourceBasis is { } basis
                ? "up " + V(basis.Up) + " | forward " + V(basis.Forward) + " | right " + V(basis.Right) + " | " +
                  basis.Handedness + " | normalizedByReader " + B(basis.NormalizedByReader) + " | " +
                  basis.Provenance + " | " + Quote(basis.Evidence)
                : "null");
            Line(1, "defaultScene", N(document.DefaultSceneIndex));
            Line(1, "extras", Json(document.ExtrasJson));
        }

        /// <summary>The scene definitions and their roots.</summary>
        private void Scenes(ModelDocument document)
        {
            Line(0, "scenes", N(document.Scenes.Count));
            for (var i = 0; i < document.Scenes.Count; i++)
            {
                var scene = document.Scenes[i];
                Line(1, Key("scene", i), Quote(scene.Name));
                Line(2, "roots", List(scene.RootNodeIndices));
                Line(2, "extras", Json(scene.ExtrasJson));
            }
        }

        /// <summary>Every node with its parents (derived from the children lists), transform, role and layer membership.</summary>
        private void Nodes(ModelDocument document)
        {
            var nodes = document.Nodes;
            var parents = new List<int>[nodes.Count];
            var layers = new List<string>[nodes.Count];
            for (var i = 0; i < nodes.Count; i++)
            {
                parents[i] = [];
                layers[i] = [];
            }

            for (var i = 0; i < nodes.Count; i++)
            {
                foreach (var child in nodes[i].Children)
                {
                    if ((uint)child < (uint)nodes.Count)
                    {
                        parents[child].Add(i);
                    }
                }
            }

            foreach (var set in document.LayerSets)
            {
                foreach (var member in set.Members)
                {
                    if ((uint)member < (uint)nodes.Count)
                    {
                        layers[member].Add(set.Id);
                    }
                }
            }

            Line(0, "nodes", N(nodes.Count));
            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                Line(1, Key("node", i), Quote(node.Name));
                Line(2, "parents", List(parents[i]));
                Line(2, "children", List(node.Children));
                if (node.LocalTrs is { } trs)
                {
                    Line(2, "trs", "translation " + V(trs.Translation) + " | rotation " + Q(trs.Rotation) +
                                   " | scale " + V(trs.Scale));
                }
                else
                {
                    Line(2, "matrix", M(node.LocalTransform));
                }

                Line(2, "role", E(node.Role));
                Line(2, "mesh", N(node.MeshIndex));
                Line(2, "skin", N(node.SkinIndex));
                Line(2, "layers", "[" + string.Join(", ", layers[i].Select(id => Quote(id))) + "]");
                Line(2, "morphWeights", Floats(node.MorphWeights));
                Line(2, "presentation", node.Presentation is { } presentation
                    ? "sky " + B(presentation.IsSky) + " | billboard " + presentation.Billboard + " | flipbook " +
                      (presentation.Flipbook is { } flipbook
                          ? Quote(flipbook.GroupIdentity) + " frame " + N(flipbook.FrameIndex) + " of " +
                            N(flipbook.FrameCount) + " period " + D(flipbook.PeriodSeconds)
                          : "null")
                    : "null");
                Line(2, "billboard", node.Billboard is { } billboard
                    ? "aim " + E(billboard.Aim) + " | lockedAxis " + V(billboard.LockedAxis) + " | rigid " +
                      B(billboard.Rigid) + " | pivot " + V(billboard.Pivot) + " | anchor " + V(billboard.Anchor) +
                      " | rawMode " + N(billboard.RawMode) + " | front " + V(billboard.Front) + " | up " +
                      V(billboard.Up) + " | roll " + E(billboard.Roll)
                    : "null");
                Line(2, "extras", Json(node.ExtrasJson));
            }
        }

        /// <summary>Every mesh and its primitives.</summary>
        private void Meshes(ModelDocument document)
        {
            Line(0, "meshes", N(document.Meshes.Count));
            for (var i = 0; i < document.Meshes.Count; i++)
            {
                var mesh = document.Meshes[i];
                Line(1, Key("mesh", i), Quote(mesh.Name));
                Line(2, "morphWeights", Floats(mesh.MorphWeights));
                Line(2, "extras", Json(mesh.ExtrasJson));
                Line(2, "primitives", N(mesh.Primitives.Count));
                for (var j = 0; j < mesh.Primitives.Count; j++)
                {
                    Primitive(3, j, mesh.Primitives[j]);
                }
            }
        }

        /// <summary>One primitive: counts, digests, attribute streams, morph targets, influences and UV sets.</summary>
        private void Primitive(int depth, int index, ScenePrimitive primitive)
        {
            var inner = depth + 1;
            Line(depth, Key("primitive", index), Quote(primitive.Name));
            Line(inner, "purpose", primitive.Purpose.ToString());
            Line(inner, "material", N(primitive.MaterialIndex));
            Line(inner, "colorEncoding", primitive.ColorEncoding.ToString());
            Line(inner, "normalMode", primitive.NormalMode.ToString());
            Line(inner, "normalProvenance", primitive.NormalProvenance is { } normal
                ? normal.Kind + " | rule " + Quote(normal.RuleId)
                : "null");
            Line(inner, "vertices", N(primitive.Vertices.Count) + " | sha256 " + HashVertices(primitive.Vertices));
            Line(inner, "positionBounds", Bounds(primitive.Vertices));
            Line(inner, "indices", N(primitive.Indices.Count) + " | triangles " + N(primitive.Indices.Count / 3) +
                                   " | sha256 " + HashInts(primitive.Indices));
            Line(inner, "faces", primitive.Faces is { } faces
                ? N(faces.FaceCount) + " faces | " + N(faces.CornerCount) + " corners | sha256 " +
                  HashInts(faces.FaceSizes, faces.CornerIndices)
                : "null");
            Line(inner, "pointIndices", primitive.PointIndices is { } points
                ? "points " + N(points.PointCount) + " | values " + N(points.Values.Count) + " | sha256 " +
                  HashInts(points.Values)
                : "null");
            Line(inner, "primaryColorAttribute", N(primitive.PrimaryColorAttributeIndex));
            Line(inner, "attributes", N(primitive.Attributes.Count));
            for (var k = 0; k < primitive.Attributes.Count; k++)
            {
                var attribute = primitive.Attributes[k];
                Line(inner + 1, Key("attribute", k),
                    Quote(attribute.Name) + " | semantic " + Quote(attribute.Semantic) + " | " + attribute.Domain +
                    " | " + attribute.ComponentType + " x" + N(attribute.Components) + " (" +
                    N(attribute.ComponentByteSize) + " bytes each) | count " + N(attribute.Count) + " | stride " +
                    N(attribute.ByteStride) + " | bytes " + N(attribute.ByteLength) + " | normalized " +
                    B(attribute.Normalized) + " | colorSpace " + attribute.ColorSpace + " " +
                    attribute.ColorSpaceProvenance + " " + Quote(attribute.ColorSpaceEvidence) + " | sha256 " +
                    Sha(attribute.CopyContent()));
            }

            Line(inner, "morphTargets", N(primitive.MorphTargets.Count));
            for (var m = 0; m < primitive.MorphTargets.Count; m++)
            {
                var target = primitive.MorphTargets[m];
                Line(inner + 1, Key("morph", m),
                    Quote(target.Name) + " | positionDeltas " + Vectors(target.PositionDeltas) +
                    " | absolutePositions " + Vectors(target.AbsolutePositions) + " | normalDeltas " +
                    Vectors(target.NormalDeltas) + " | tangentDeltas " + Vectors(target.TangentDeltas));
            }

            Line(inner, "skinInfluences", primitive.SkinInfluences is { } skin
                ? "per vertex " + N(skin.InfluencesPerVertex) + " | joints " + N(skin.JointIndices.Count) +
                  " sha256 " + HashInts(skin.JointIndices) + " | weights " + N(skin.Weights.Count) + " sha256 " +
                  HashFloats(skin.Weights)
                : "null");
            Line(inner, "tangents", primitive.Tangents is { } tangents
                ? N(tangents.Values.Count) + " | sha256 " + Hash(tangents.Values)
                : "null");
            Line(inner, "uvSets", N(primitive.AdditionalTextureCoordinates.Count));
            for (var k = 0; k < primitive.AdditionalTextureCoordinates.Count; k++)
            {
                var set = primitive.AdditionalTextureCoordinates[k];
                Line(inner + 1, Key("uv", k + 1), N(set.Values.Count) + " | sha256 " + Hash(set.Values));
            }

            Line(inner, "extras", Json(primitive.ExtrasJson));
        }

        /// <summary>Every material field, its source form and its render state.</summary>
        private void Materials(ModelDocument document)
        {
            Line(0, "materials", N(document.Materials.Count));
            for (var i = 0; i < document.Materials.Count; i++)
            {
                var material = document.Materials[i];
                Line(1, Key("material", i), Quote(material.Name));
                Line(2, "baseColor", V(material.BaseColor));
                Line(2, "texture", Binding(material.Texture));
                Line(2, "alphaMode", material.AlphaMode.ToString());
                Line(2, "alphaCutoff", F(material.AlphaCutoff));
                Line(2, "doubleSided", B(material.DoubleSided));
                Line(2, "unlit", B(material.Unlit));
                Line(2, "lightingModel", material.LightingModel.ToString());
                Line(2, "normalTexture", Binding(material.NormalTexture));
                Line(2, "normalScale", F(material.NormalScale));
                Line(2, "metallicRoughnessTexture", Binding(material.MetallicRoughnessTexture));
                Line(2, "metallicFactor", F(material.MetallicFactor));
                Line(2, "roughnessFactor", F(material.RoughnessFactor));
                Line(2, "indexOfRefraction", F(material.IndexOfRefraction));
                Line(2, "transmissionFactor", F(material.TransmissionFactor));
                Line(2, "transmissionTexture", Binding(material.TransmissionTexture));
                Line(2, "specularTexture", Binding(material.SpecularTexture));
                Line(2, "specularFactor", F(material.SpecularFactor));
                Line(2, "specularColorTexture", Binding(material.SpecularColorTexture));
                Line(2, "specularColorFactor", V(material.SpecularColorFactor));
                Line(2, "occlusionTexture", Binding(material.OcclusionTexture));
                Line(2, "occlusionStrength", F(material.OcclusionStrength));
                Line(2, "emissiveTexture", Binding(material.EmissiveTexture));
                Line(2, "emissiveFactor", V(material.EmissiveFactor));
                Line(2, "emissiveStrength", F(material.EmissiveStrength));
                Line(2, "extras", Json(material.ExtrasJson));
                MaterialSource(2, material.Source);
                RenderState(2, material.RenderState);
            }
        }

        /// <summary>A material's source scalars and texture layers.</summary>
        private void MaterialSource(int depth, SceneMaterialSource? source)
        {
            if (source is null)
            {
                Line(depth, "source", "null");
                return;
            }

            var inner = depth + 1;
            Line(depth, "source", "present");
            Line(inner, "baseColor", V(source.BaseColor));
            Line(inner, "unlit", B(source.Unlit));
            Line(inner, "lightingModel", source.LightingModel.ToString());
            Line(inner, "ambientColor", V(source.AmbientColor));
            Line(inner, "specularColor", V(source.SpecularColor));
            Line(inner, "glossiness", F(source.Glossiness));
            Line(inner, "emissiveColor", V(source.EmissiveColor));
            Line(inner, "emissiveMultiplier", F(source.EmissiveMultiplier));
            Line(inner, "indexOfRefraction", F(source.IndexOfRefraction));
            Line(inner, "metallicFactor", F(source.MetallicFactor));
            Line(inner, "roughnessFactor", F(source.RoughnessFactor));
            Line(inner, "specularFactor", F(source.SpecularFactor));
            Line(inner, "normalScale", F(source.NormalScale));
            Line(inner, "occlusionStrength", F(source.OcclusionStrength));
            Line(inner, "normalGreen", source.NormalGreen is { } green
                ? green.Green + " | " + green.Provenance + " | " + Quote(green.Evidence)
                : "null");
            Line(inner, "requiredPreparation", source.RequiredPreparation is { } preparation
                ? Quote(preparation.Code) + " | " + Quote(preparation.Reason)
                : "null");
            Line(inner, "layers", N(source.Layers.Count));
            for (var j = 0; j < source.Layers.Count; j++)
            {
                var layer = source.Layers[j];
                Line(inner + 1, Key("layer", j), layer.Role.ToString());
                Line(inner + 2, "binding", Binding(layer.Binding));
                Line(inner + 2, "swizzle", layer.Swizzle is { } swizzle
                    ? swizzle.Red + " " + swizzle.Green + " " + swizzle.Blue + " " + swizzle.Alpha
                    : "null");
                Line(inner + 2, "colorOp", Equation(layer.ColorOp));
                Line(inner + 2, "alphaOp", Equation(layer.AlphaOp));
                Line(inner + 2, "resultScale", V(layer.ResultScale));
                Line(inner + 2, "constant", V(layer.Constant));
                Line(inner + 2, "clampResult", B(layer.ClampResult));
            }
        }

        /// <summary>A material's render state.</summary>
        private void RenderState(int depth, SceneRenderState? state)
        {
            if (state is null)
            {
                Line(depth, "renderState", "null");
                return;
            }

            var inner = depth + 1;
            Line(depth, "renderState", "present");
            Line(inner, "blend", state.Blend is { } blend
                ? "enabled " + B(blend.Enabled) + " | color " + Equation(blend.ColorEquation) + " | alpha " +
                  Equation(blend.AlphaEquation)
                : "null");
            Line(inner, "alphaTest", state.AlphaTest is { } alpha
                ? "enabled " + B(alpha.Enabled) + " | " + alpha.Compare + " " + D(alpha.Reference) + " | raw " +
                  N(alpha.RawReference)
                : "null");
            Line(inner, "depth", state.Depth is { } depthState
                ? "test " + B(depthState.Test) + " | write " + B(depthState.Write) + " | " + depthState.Compare +
                  " | constantBias " + D(depthState.ConstantBias) + " | slopeBias " + D(depthState.SlopeBias)
                : "null");
            Line(inner, "stencil", state.Stencil is { } stencil
                ? "draw " + stencil.DrawMode + " | test " + (stencil.Test is { } test
                    ? "enabled " + B(test.Enabled) + " " + test.Compare + " reference " + test.Reference.ToString(
                          CultureInfo.InvariantCulture) + " readMask 0x" + test.ReadMask.ToString("X8",
                          CultureInfo.InvariantCulture) + " writeMask 0x" + test.WriteMask.ToString("X8",
                          CultureInfo.InvariantCulture) + " fail " + test.FailOperation + " depthFail " +
                      test.DepthFailOperation + " pass " + test.PassOperation
                    : "null")
                : "null");
            Line(inner, "cull", E(state.Cull));
            Line(inner, "frontFace", E(state.FrontFace));
            Line(inner, "drawOrder", state.DrawOrder is { } order
                ? "priority " + N(order.Priority) + " | " + order.Sort
                : "null");
            Line(inner, "vertexColorUse", state.VertexColorUse is { } vertexColor
                ? vertexColor.Source + " | " + vertexColor.Lighting + " | neutralScale " + V(vertexColor.NeutralScale) +
                  " | alphaForOpacity " + B(vertexColor.UseAlphaForOpacity)
                : "null");
            Line(inner, "viewAngleOpacity", state.ViewAngleOpacity is { } view
                ? "enabled " + B(view.Enabled) + " | start cos " + D(view.StartCosine) + " opacity " +
                  D(view.StartOpacity) + " | stop cos " + D(view.StopCosine) + " opacity " + D(view.StopOpacity) +
                  " | absoluteDot " + B(view.AbsoluteDot) + " | degenerate tolerance " +
                  D(view.DegenerateSpanTolerance) + " weight " + D(view.DegenerateWeight) + " | " + view.Provenance +
                  " | " + Quote(view.Evidence)
                : "null");
        }

        /// <summary>Every image: legacy content, mip levels and source representation.</summary>
        private void Images(ModelDocument document)
        {
            Line(0, "images", N(document.Images.Count));
            for (var i = 0; i < document.Images.Count; i++)
            {
                var image = document.Images[i];
                Line(1, Key("image", i), Quote(image.Name));
                Line(2, "legacy", image.ByteLength == 0
                    ? "0 bytes"
                    : N(image.ByteLength) + " bytes | sha256 " + Sha(image.LegacyContent));
                Line(2, "mipLevels", N(image.MipLevels.Count));
                for (var k = 0; k < image.MipLevels.Count; k++)
                {
                    var level = image.MipLevels[k];
                    Line(3, Key("mip", k), N(level.Width) + " x " + N(level.Height) + " | " + N(level.ByteLength) +
                                           " bytes | sha256 " + Sha(level.CopyContent()));
                }

                Line(2, "extras", Json(image.ExtrasJson));
                ImageSource(2, image.Source);
            }
        }

        /// <summary>An image's source: origin, location, original, descriptor, standard payload and derivation.</summary>
        private void ImageSource(int depth, SceneImageSource? source)
        {
            if (source is null)
            {
                Line(depth, "source", "null");
                return;
            }

            var inner = depth + 1;
            Line(depth, "source", Quote(source.Container));
            Line(inner, "origin", source.Origin.ToString());
            Line(inner, "missingReason", Quote(source.MissingReason));
            Line(inner, "location", Location(source.Location));
            Line(inner, "original", Payload(source.Original));
            Descriptor(inner, "descriptor", source.Descriptor);
            if (source.StandardPayload is { } standard)
            {
                Line(inner, "standardPayload", Payload(standard.Payload));
                Line(inner + 1, "note", Quote(standard.Note));
                Line(inner + 1, "evidence", Quote(standard.Evidence));
                Descriptor(inner + 1, "descriptor", standard.Descriptor);
            }
            else
            {
                Line(inner, "standardPayload", "null");
            }

            Line(inner, "displayTransforms", N(source.DisplayTransforms.Count));
            for (var k = 0; k < source.DisplayTransforms.Count; k++)
            {
                var transform = source.DisplayTransforms[k];
                Line(inner + 1, Key("displayTransform", k), transform is SceneNormalZReconstruction normalZ
                    ? "NormalZReconstruction | inputSigned " + B(normalZ.InputSigned) + " | positiveZ " +
                      B(normalZ.PositiveZ) + " | " + transform.Provenance + " | " + Quote(transform.Evidence)
                    : transform.GetType().Name + " | " + transform.Provenance + " | " + Quote(transform.Evidence));
            }

            if (source.Derivation is { } derivation)
            {
                Line(inner, "derivation", Quote(derivation.Recipe));
                Line(inner + 1, "inputs", List(derivation.InputImageIndices));
                Line(inner + 1, "reason", Quote(derivation.Reason));
                Line(inner + 1, "details", Json(derivation.DetailsJson));
                Line(inner + 1, "payload", Payload(derivation.Payload));
                if (derivation.Descriptor is { } derived)
                {
                    Descriptor(inner + 1, "descriptor", derived);
                }
                else
                {
                    Line(inner + 1, "descriptor", "null");
                }
            }
            else
            {
                Line(inner, "derivation", "null");
            }
        }

        /// <summary>A texture descriptor and its mip declarations.</summary>
        private void Descriptor(int depth, string key, SceneTextureDescriptor descriptor)
        {
            var inner = depth + 1;
            Line(depth, key, "size " + N(descriptor.Width) + " x " + N(descriptor.Height) + " x " +
                             N(descriptor.Depth) + " | arrayLayers " + N(descriptor.ArrayLayers) + " | cube " +
                             B(descriptor.IsCube));
            Line(inner, "pixelFormat", Quote(descriptor.PixelFormatNamespace) + " " +
                                       Quote(descriptor.PixelFormatCode) + " | bitsPerPixel " +
                                       D(descriptor.BitsPerPixel));
            Line(inner, "channels", descriptor.Channels.ToString());
            Line(inner, "compression", Quote(descriptor.Compression));
            Line(inner, "colorSpace", descriptor.ColorSpace + " | " + descriptor.ColorSpaceProvenance + " | " +
                                      Quote(descriptor.ColorSpaceEvidence));
            Line(inner, "alphaMeaning", descriptor.AlphaMeaning.ToString());
            Line(inner, "layout", Quote(descriptor.Layout));
            Line(inner, "mips", N(descriptor.MipLevels.Count));
            for (var k = 0; k < descriptor.MipLevels.Count; k++)
            {
                var mip = descriptor.MipLevels[k];
                Line(inner + 1, Key("mip", k), "level " + N(mip.Level) + " | " + mip.Presence + " | " + N(mip.Width) +
                                               " x " + N(mip.Height) + " x " + N(mip.Depth));
            }
        }

        /// <summary>Every sampler.</summary>
        private void Samplers(ModelDocument document)
        {
            Line(0, "samplers", N(document.Samplers.Count));
            for (var i = 0; i < document.Samplers.Count; i++)
            {
                var sampler = document.Samplers[i];
                Line(1, Key("sampler", i), "wrap " + sampler.WrapU + " " + sampler.WrapV + " | min " +
                                           sampler.MinFilter + " | mag " + sampler.MagFilter);
            }
        }

        /// <summary>Every skin with its joints and inverse bind matrices.</summary>
        private void Skins(ModelDocument document)
        {
            Line(0, "skins", N(document.Skins.Count));
            for (var i = 0; i < document.Skins.Count; i++)
            {
                var skin = document.Skins[i];
                Line(1, Key("skin", i), Quote(skin.Name));
                Line(2, "bindMode", skin.BindMode.ToString());
                Line(2, "joints", List(skin.JointNodeIndices));
                Line(2, "skeletonRoot", N(skin.SkeletonRootNodeIndex));
                Line(2, "inverseBinds", N(skin.InverseBindMatrices.Count));
                for (var j = 0; j < skin.InverseBindMatrices.Count; j++)
                {
                    Line(3, Key("inverseBind", j), M(skin.InverseBindMatrices[j]));
                }

                Line(2, "extras", Json(skin.ExtrasJson));
            }
        }

        /// <summary>Every layer set with its members.</summary>
        private void LayerSets(ModelDocument document)
        {
            Line(0, "layerSets", N(document.LayerSets.Count));
            for (var i = 0; i < document.LayerSets.Count; i++)
            {
                var set = document.LayerSets[i];
                Line(1, Key("layerSet", i), Quote(set.Id));
                Line(2, "label", Quote(set.Label));
                Line(2, "defaultOn", B(set.DefaultOn));
                Line(2, "sourceKind", Quote(set.SourceKind));
                Line(2, "exclusiveGroup", Quote(set.ExclusiveGroup));
                Line(2, "members", List(set.Members));
            }
        }

        /// <summary>Every animation's name, duration and track counts.</summary>
        private void Animations(ModelDocument document)
        {
            Line(0, "animations", N(document.Animations.Count));
            for (var i = 0; i < document.Animations.Count; i++)
            {
                var animation = document.Animations[i];
                Line(1, Key("animation", i), Quote(animation.Name));
                Line(2, "duration", F(animation.DurationSeconds));
                Line(2, "tracks", "morph " + N(animation.MorphTracks.Count) + " | transform " +
                                  N(animation.TransformTracks.Count) + " | matrix " + N(animation.MatrixTracks.Count) +
                                  " | transformBases " + N(animation.TransformBases.Count));
                Line(2, "extras", Json(animation.ExtrasJson));
            }
        }

        /// <summary>Every diagnostic's code and invariant message.</summary>
        private void Diagnostics(ModelDocument document)
        {
            Line(0, "diagnostics", N(document.Diagnostics.Count));
            for (var i = 0; i < document.Diagnostics.Count; i++)
            {
                var diagnostic = document.Diagnostics[i];
                _catalog ??= SharedStrings.Create(CultureInfo.InvariantCulture);
                Line(1, Key("diagnostic", i),
                    Quote(diagnostic.Code) + " " + Quote(diagnostic.Message.Resolve(_catalog)));
            }
        }

        /// <summary>Every native-state row; its payload and raw bytes only when the dump includes them.</summary>
        private void NativeStates(ModelDocument document)
        {
            Line(0, "nativeStates", N(document.NativeStates.Count) + (_includeNativePayloads
                ? " | payloads included"
                : " | payloads omitted (--native full prints them)"));
            for (var i = 0; i < document.NativeStates.Count; i++)
            {
                var state = document.NativeStates[i];
                var target = state.Target;
                Line(1, Key("native", i), Quote(state.Kind) + " | version " + N(state.Version) + " | target " +
                                          target.Kind + "/" + N(target.Index) + "/" + N(target.PrimitiveIndex) + "/" +
                                          N(target.MorphTargetIndex));
                Line(2, "location", Location(state.SourceLocation));
                if (!_includeNativePayloads)
                {
                    continue;
                }

                Line(2, "payload", Json(state.PayloadJson));
                Line(2, "raw", state.HasRawContent
                    ? N(state.RawByteLength) + " bytes | sha256 " + Sha(state.CopyRawContent())
                    : "none");
            }
        }

        /// <summary>A texture binding with its transform, or <c>null</c>.</summary>
        private string Binding(SceneTextureBinding? binding)
        {
            if (binding is not { } known)
            {
                return "null";
            }

            return "image " + N(known.ImageIndex) + " | sampler " + N(known.SamplerIndex) + " | uv " +
                   N(known.TextureCoordinateSet) + " | transform " + (known.Transform is { } transform
                       ? "offset " + V(transform.Offset) + " scale " + V(transform.Scale) + " rotation " +
                         F(transform.Rotation) + " uvOverride " + N(transform.TextureCoordinateOverride)
                       : "null");
        }

        /// <summary>A blend equation, or <c>null</c>.</summary>
        private string Equation(SceneBlendEquation? equation)
        {
            return equation is null
                ? "null"
                : "[src " + Term(equation.SourceFactor) + ", dst " + Term(equation.DestinationFactor) + ", " +
                  equation.Operation + ", clamp " + B(equation.Clamp) + "]";
        }

        /// <summary>A blend term, or <c>null</c>.</summary>
        private string Term(SceneBlendTerm? term)
        {
            return term is null
                ? "null"
                : "(constant " + V(term.Constant) + " scale " + V(term.Scale) + " " + term.Input + ")";
        }

        /// <summary>An image payload's container, length and digest, or <c>null</c>.</summary>
        private string Payload(SceneImagePayload? payload)
        {
            return payload is null
                ? "null"
                : Quote(payload.Container) + " | " + N(payload.ByteLength) + " bytes | sha256 " + payload.Sha256;
        }

        /// <summary>A source location with aliased identities, or <c>null</c>.</summary>
        private string Location(SceneSourceLocation? location)
        {
            return location is null
                ? "null"
                : "source " + Quote(location.SourceIdentity) + " | element " + Quote(location.ElementIdentity) +
                  " | offset " + N(location.ByteOffset) + " | length " + N(location.ByteLength) + " | asset " +
                  Asset(location.AssetReference);
        }

        /// <summary>An asset reference with an aliased source id, or <c>null</c>.</summary>
        private string Asset(AssetReference? reference)
        {
            return reference is null
                ? "null"
                : Quote(reference.SourceId) + ":" + Quote(reference.Path) + " occurrence " +
                  Quote(reference.OccurrenceId);
        }

        /// <summary>A vector list's count and digest, or <c>null</c>.</summary>
        private string Vectors(IReadOnlyList<Vector3>? values)
        {
            return values is null ? "null" : N(values.Count) + " sha256 " + Hash(values);
        }

        /// <summary>A string field: aliased, backslash-escaped and quoted; a null prints as <c>null</c>.</summary>
        private string Quote(string? value)
        {
            if (value is null)
            {
                return "null";
            }

            var aliased = Alias(value);
            var builder = new StringBuilder(aliased.Length + 2);
            builder.Append('"');
            foreach (var character in aliased)
            {
                switch (character)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        AppendVisible(builder, character);
                        break;
                }
            }

            return builder.Append('"').ToString();
        }

        /// <summary>A JSON field: aliased and printed verbatim, with any literal control character escaped.</summary>
        private string Json(string? value)
        {
            if (value is null)
            {
                return "null";
            }

            var aliased = Alias(value);
            var builder = new StringBuilder(aliased.Length);
            foreach (var character in aliased)
            {
                AppendVisible(builder, character);
            }

            return builder.ToString();
        }

        /// <summary>Appends a character, escaping a control, format or separator character as a <c>\u</c> escape.</summary>
        private static void AppendVisible(StringBuilder builder, char character)
        {
            if (char.IsControl(character) || char.GetUnicodeCategory(character) is UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(character);
            }
        }

        /// <summary>Replaces every aliased source id in a string, in alias order.</summary>
        private string Alias(string value)
        {
            foreach (var (id, alias) in _aliases)
            {
                if (value.Contains(id, StringComparison.Ordinal))
                {
                    value = value.Replace(id, alias, StringComparison.Ordinal);
                }
            }

            return value;
        }

        /// <summary>Writes one indented <c>key: value</c> line ended by a line feed.</summary>
        private void Line(int depth, string key, string value)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < depth; i++)
            {
                _destination.Write("  ");
            }

            _destination.Write(key);
            _destination.Write(": ");
            _destination.Write(value);
            _destination.Write('\n');
        }
    }

    /// <summary>SHA-256 over a fixed little-endian serialization, buffered in 4 KiB appends.</summary>
    private sealed class HashBuilder : IDisposable
    {
        private readonly byte[] _buffer = new byte[4096];
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private int _count;

        /// <summary>Releases the hash.</summary>
        public void Dispose()
        {
            _hash.Dispose();
        }

        /// <summary>Appends a 32-bit integer.</summary>
        public void Add(int value)
        {
            Reserve();
            BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_count), value);
            _count += 4;
        }

        /// <summary>Appends a single's exact bits.</summary>
        public void Add(float value)
        {
            Reserve();
            BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(_count), value);
            _count += 4;
        }

        /// <summary>Appends X, Y.</summary>
        public void Add(Vector2 value)
        {
            Add(value.X);
            Add(value.Y);
        }

        /// <summary>Appends X, Y, Z.</summary>
        public void Add(Vector3 value)
        {
            Add(value.X);
            Add(value.Y);
            Add(value.Z);
        }

        /// <summary>Appends X, Y, Z, W.</summary>
        public void Add(Vector4 value)
        {
            Add(value.X);
            Add(value.Y);
            Add(value.Z);
            Add(value.W);
        }

        /// <summary>The lowercase hexadecimal digest of everything appended.</summary>
        public string Finish()
        {
            Flush();
            return Convert.ToHexStringLower(_hash.GetHashAndReset());
        }

        /// <summary>Flushes when the next value would not fit the buffer.</summary>
        private void Reserve()
        {
            if (_count + 4 > _buffer.Length)
            {
                Flush();
            }
        }

        /// <summary>Appends the buffered bytes to the hash.</summary>
        private void Flush()
        {
            if (_count > 0)
            {
                _hash.AppendData(_buffer, 0, _count);
                _count = 0;
            }
        }
    }
}

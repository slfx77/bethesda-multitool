using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using ImageMagick;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>Compares encoded corpus exports without depending on vertex welding or mesh/material index order.</summary>
internal static class NifCorpusExportAssertions
{
    /// <summary>Requires matching material content and every oriented triangle's complete vertex attributes.</summary>
    /// <param name="native">The parsed legacy GLB oracle.</param>
    /// <param name="shared">The parsed shared GLB being checked.</param>
    /// <param name="source">Optional exact source used to prove that unmapped fallback tangents were unauthored.</param>
    /// <param name="resolver">The same material resolver used for that source's two exports.</param>
    internal static void Equivalent(ModelRoot native, ModelRoot shared, GlbScene? source = null,
        NifTextureResolver? resolver = null)
    {
        var nativeMaterials = native.LogicalMaterials.Select(MaterialSignature).ToArray();
        var sharedMaterials = shared.LogicalMaterials.Select(MaterialSignature).ToArray();
        // The legacy toolkit can coalesce content-identical material rows from different missing
        // texture paths. Their table multiplicity has no render meaning; every triangle below must
        // still retain its full material content signature and occurrence count.
        Assert.Equal(nativeMaterials.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
            sharedMaterials.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        var allowUnauthoredFallback = source is not null && UnmappedTangentsAreUnauthored(source, resolver!);
        var expected = Triangles(native, nativeMaterials, allowUnauthoredFallback);
        var actual = Triangles(shared, sharedMaterials, allowUnauthoredFallback);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Length, actual.Length);
        for (var triangle = 0; triangle < expected.Length; triangle++)
        {
            Assert.Equal(expected[triangle].Identity, actual[triangle].Identity);
            for (var corner = 0; corner < 3; corner++)
            {
                var distance = Vector3.Distance(expected[triangle].World[corner], actual[triangle].World[corner]);
                Assert.True(distance <= 0.001f,
                    $"Triangle {triangle}, corner {corner}: bind-world position differs by {distance:R}.");
            }
        }
    }

    /// <summary>Requires every un-normal-mapped source surface to lack authored tangents before allowing inert fallback differences.</summary>
    private static bool UnmappedTangentsAreUnauthored(GlbScene source, NifTextureResolver resolver)
    {
        Assert.NotNull(resolver);
        var cache = new Dictionary<NifMaterialCacheKey, NifPreparedMaterial>();
        return source.MeshParts.All(part => NifMaterialPreparation.Prepare(part.Submesh, resolver, cache,
                StarfieldGlbVertexLerpProjection.Resolve(part.Submesh)).NormalImage is not null ||
            part.Submesh.Tangents is null);
    }

    /// <summary>Hashes all emitted channel factors, addressing and independently decoded image pixels.</summary>
    private static string MaterialSignature(Material material)
    {
        var signature = new StringBuilder();
        signature.Append(material.Alpha).Append('|').Append(Number(material.AlphaCutoff))
            .Append('|').Append(material.DoubleSided).Append('|').Append(material.Unlit);
        foreach (var channel in material.Channels.OrderBy(static value => value.Key, StringComparer.Ordinal))
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            signature.Append('|').Append(channel.Key);
            foreach (var parameter in channel.Parameters.OrderBy(static value => value.Name, StringComparer.Ordinal))
                signature.Append('|').Append(parameter.Name).Append('=').Append(Value(parameter.Value));
            signature.Append('|').Append(channel.TextureCoordinate);
            var sampler = channel.TextureSampler;
            signature.Append('|').Append(sampler?.WrapS).Append('|').Append(sampler?.WrapT)
                .Append('|').Append(sampler?.MinFilter).Append('|').Append(sampler?.MagFilter);
            if (channel.Texture is not { } texture)
            {
                signature.Append("|no-image");
                continue;
            }
            Assert.Null(channel.TextureTransform);
            using var pixels = new MagickImage(texture.PrimaryImage.Content.Content.ToArray());
            var rgba = Assert.IsType<byte[]>(pixels.GetPixels().ToByteArray(PixelMapping.RGBA));
            signature.Append('|').Append(pixels.Width).Append('x').Append(pixels.Height)
                .Append('|').Append(Convert.ToHexString(SHA256.HashData(rgba)));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature.ToString())));
    }

    /// <summary>Retains winding, material association and duplicate triangle multiplicity across writer ordering.</summary>
    private static NifCorpusTriangle[] Triangles(ModelRoot model, string[] materials, bool allowUnauthoredFallback)
    {
        var result = new List<NifCorpusTriangle>();
        Assert.NotNull(model.DefaultScene);
        foreach (var node in DrawNodes(model.DefaultScene.VisualChildren))
        {
            foreach (var primitive in node.Mesh.Primitives)
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
                var uvs = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                var colors = primitive.GetVertexAccessor("COLOR_0")?.AsVector4Array();
                var tangents = primitive.GetVertexAccessor("TANGENT")?.AsVector4Array();
                if (allowUnauthoredFallback && primitive.Material.FindChannel("Normal")?.Texture is null)
                    tangents = null;
                var corners = new string[positions.Count];
                var worlds = WorldPositions(node, primitive, positions);
                for (var vertex = 0; vertex < positions.Count; vertex++)
                {
                    corners[vertex] = Value(positions[vertex]) + ";" + Value(normals[vertex]) + ";" +
                        Value(uvs?[vertex] ?? Vector2.Zero) + ";" + Value(colors?[vertex] ?? Vector4.One) + ";" +
                        (tangents is null ? "no-tangent" : Value(tangents[vertex]));
                }
                var indices = primitive.GetIndices();
                Assert.Equal(0, indices.Count % 3);
                Assert.NotNull(primitive.Material);
                var material = materials[primitive.Material.LogicalIndex];
                for (var index = 0; index < indices.Count; index += 3)
                {
                    var first = corners[(int)indices[index]];
                    var second = corners[(int)indices[index + 1]];
                    var third = corners[(int)indices[index + 2]];
                    // Cyclic rotation preserves triangle winding; reversal must remain detectable.
                    var rotations = new[] { first + "/" + second + "/" + third,
                        second + "/" + third + "/" + first, third + "/" + first + "/" + second };
                    var rotation = 0;
                    for (var candidate = 1; candidate < rotations.Length; candidate++)
                        if (StringComparer.Ordinal.Compare(rotations[candidate], rotations[rotation]) < 0)
                            rotation = candidate;
                    result.Add(new NifCorpusTriangle(material + ":" + rotations[rotation],
                        [worlds[(int)indices[index + rotation]],
                         worlds[(int)indices[index + (rotation + 1) % 3]],
                         worlds[(int)indices[index + (rotation + 2) % 3]]]));
                }
            }
        }
        // Include every scene occurrence, including repeated meshes. Local content pairs equivalent
        // triangles, then world coordinates distinguish separate placements of the same geometry.
        return result.OrderBy(static triangle => triangle.Identity, StringComparer.Ordinal)
            .ThenBy(static triangle => triangle.World[0].X)
            .ThenBy(static triangle => triangle.World[0].Y)
            .ThenBy(static triangle => triangle.World[0].Z)
            .ThenBy(static triangle => triangle.World[1].X)
            .ThenBy(static triangle => triangle.World[1].Y)
            .ThenBy(static triangle => triangle.World[1].Z)
            .ThenBy(static triangle => triangle.World[2].X)
            .ThenBy(static triangle => triangle.World[2].Y)
            .ThenBy(static triangle => triangle.World[2].Z).ToArray();
    }

    /// <summary>Walks the selected encoded scene, retaining each drawable node occurrence.</summary>
    private static IEnumerable<Node> DrawNodes(IEnumerable<Node> roots)
    {
        foreach (var node in roots)
        {
            if (node.Mesh is not null) yield return node;
            foreach (var child in DrawNodes(node.VisualChildren)) yield return child;
        }
    }

    /// <summary>Evaluates rest-world positions independently from all encoded joint/weight sets without normalization.</summary>
    private static Vector3[] WorldPositions(Node node, MeshPrimitive primitive, IReadOnlyList<Vector3> positions)
    {
        if (node.Skin is null)
            return positions.Select(position => Vector3.Transform(position, node.WorldMatrix)).ToArray();

        var jointSets = primitive.VertexAccessors.Keys
            .Where(static key => key.StartsWith("JOINTS_", StringComparison.Ordinal))
            .Select(static key => int.Parse(key.AsSpan(7), CultureInfo.InvariantCulture)).Order().ToArray();
        Assert.NotEmpty(jointSets);
        Assert.Equal(Enumerable.Range(0, jointSets.Length), jointSets);
        var weightSetCount = primitive.VertexAccessors.Keys.Count(static key =>
            key.StartsWith("WEIGHTS_", StringComparison.Ordinal));
        Assert.Equal(jointSets.Length, weightSetCount);
        var worlds = new Vector3[positions.Count];
        var sums = new float[positions.Count];
        foreach (var set in jointSets)
        {
            var joints = primitive.GetVertexAccessor($"JOINTS_{set}").AsVector4Array();
            var weights = primitive.GetVertexAccessor($"WEIGHTS_{set}").AsVector4Array();
            Assert.Equal(positions.Count, joints.Count);
            Assert.Equal(positions.Count, weights.Count);
            for (var vertex = 0; vertex < positions.Count; vertex++)
            {
                for (var slot = 0; slot < 4; slot++)
                {
                    var weight = weights[vertex][slot];
                    Assert.True(float.IsFinite(weight) && weight >= 0);
                    sums[vertex] += weight;
                    if (weight.Equals(0f)) continue;
                    var jointIndex = joints[vertex][slot];
                    Assert.Equal(MathF.Truncate(jointIndex), jointIndex);
                    Assert.InRange(jointIndex, 0, node.Skin.JointsCount - 1);
                    var (joint, inverseBind) = node.Skin.GetJoint((int)jointIndex);
                    // glTF skinning already produces world coordinates; applying the mesh node's world
                    // transform again would double-transform the skin. Row vectors use bind * jointWorld.
                    worlds[vertex] += Vector3.Transform(positions[vertex], inverseBind * joint.WorldMatrix) * weight;
                }
            }
        }
        Assert.All(sums, static sum => Assert.InRange(sum, 0.9999f, 1.0001f));
        return worlds;
    }

    /// <summary>Formats the glTF parameter and geometry value types consistently on every host culture.</summary>
    private static string Value(object value) => value switch
    {
        float scalar => Number(scalar),
        Vector2 vector => Number(vector.X) + "," + Number(vector.Y),
        Vector3 vector => Number(vector.X) + "," + Number(vector.Y) + "," + Number(vector.Z),
        Vector4 vector => Number(vector.X) + "," + Number(vector.Y) + "," + Number(vector.Z) + "," + Number(vector.W),
        _ => throw new InvalidDataException($"Unexpected glTF comparison value: {value.GetType().FullName}")
    };

    /// <summary>Quantizes float round-trip noise to five decimal places and treats signed zero identically.</summary>
    private static string Number(float value)
    {
        Assert.True(float.IsFinite(value));
        var rounded = Math.Round(value, 5, MidpointRounding.ToEven);
        return rounded.Equals(0d) ? "0" : rounded.ToString("F5", CultureInfo.InvariantCulture);
    }
}

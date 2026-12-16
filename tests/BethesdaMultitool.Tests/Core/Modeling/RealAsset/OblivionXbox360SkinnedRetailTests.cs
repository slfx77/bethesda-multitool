using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the skinned models on Oblivion's Xbox 360 disc: creatures, clothes,
///     armor, heads, banners and ropes.
/// </summary>
/// <remarks>
///     The expected numbers come from a reader of our own outside the app (Python,
///     TestOutput/matrix-plan-20261116/OB-X360-SKINS/oracle), whose reading of the rows was compared with the Steam
///     game's models first: the weights equal the partitions' within 0.00025 on 1,572 of 1,573 pairs.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionXbox360SkinnedRetailTests
{
    /// <summary>
    ///     Every packed skin of the disc, once from the disc's own form and once from the PC form the draw routes get:
    ///     each vertex's place, normal, texture coordinates, color and weighted bones and each triangle, as one SHA-256
    ///     a file. Texture coordinates stored as no number (16 vertices of three files) read as 0, as everywhere in
    ///     the app. The three files without a packed skin keep their bytes.
    /// </summary>
    [Fact]
    public void EveryPackedSkin_ReadsAsItsRowsSay()
    {
        using var files = OpenConsole();
        var disc = new List<string>();
        var pc = new List<string>();
        var untouched = 0;
        foreach (var path in files.EnumerateFiles()
                     .Where(static entry => Path.GetFileName(entry.Source)
                         .Equals("Oblivion - Meshes.bsa", StringComparison.OrdinalIgnoreCase))
                     .Select(static entry => entry.Path.Replace('\\', '/').ToLowerInvariant())
                     .Where(static path => path.EndsWith(".nif", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var model = ReadConsole(files, path);
            if (NifParser.Parse(model) is not { } nif || !NifLittleEndianPackedGeometry.HoldsPackedGeometry(nif) ||
                !nif.BlockTypeNames.Contains("NiSkinInstance"))
            {
                continue;
            }

            var data = model;
            Assert.True(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal),
                $"{path}: {refusal}");
            if (ReferenceEquals(model, data))
            {
                untouched++;
                continue;
            }

            var (shapes, digest) = Digest(Read(model, path: path).Document, null);
            disc.Add($"{path} {shapes.Count} {digest}");
            var (expanded, pcDigest) = Digest(Read(data, path: path).Document, shapes);
            pc.Add($"{path} {expanded.Count} {pcDigest}");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{disc.Count} models, {untouched} without a packed skin; {Sha256(disc)} {Sha256(pc)}");
        var differing = disc.Zip(pc).FirstOrDefault(static pair => pair.First != pair.Second);
        Assert.True(differing.First is null, $"disc {differing.First}, PC form {differing.Second}");
        Assert.Equal(3, untouched);
        Assert.Equal(727, disc.Count);
        Assert.True(Sha256(disc) == "afc71e7df841adc9d52b7936697d68ce6e2edb445f90d3de994477260886f7dd",
            string.Join('\n', disc));
    }

    /// <summary>
    ///     Drawn with their own bones, the disc's models are the Steam game's: the same shapes, and every triangle has
    ///     its counterpart, corner by corner, within a tenth of a unit: the disc rounds each coordinate to half
    ///     precision, and beyond 128 units, where the Xivilai's head is, that alone moves a corner by up to 0.062.
    ///     The triangles are paired by place, because a shape of two partitions has its vertices in another order.
    /// </summary>
    [Theory]
    [InlineData("meshes/creatures/mudcrab/skincrab.nif")]
    [InlineData("meshes/creatures/dog/dogbody.nif")]
    [InlineData("meshes/creatures/xivilai/xivilai.nif")]
    [InlineData("meshes/creatures/spiderdaedra/spiderdaedra.nif")]
    [InlineData("meshes/clothes/robelc01/hood.nif")]
    public void Models_AreDrawnAsTheSteamTwins(string path)
    {
        using var files = OpenConsole();
        var console = Drawn(ReadConsole(files, path));
        var twin = Drawn(BuildDataFixtures.Read(BuildDataFixtures.OblivionPcData + "/" + path).Data);

        Assert.Equal(twin.Submeshes.Count, console.Submeshes.Count);
        var triangles = 0;
        for (var s = 0; s < twin.Submeshes.Count; s++)
        {
            var mine = Corners(console.Submeshes[s]);
            var theirs = Corners(twin.Submeshes[s]);
            Assert.Equal(theirs.Count, mine.Count);
            triangles += mine.Count;
            var missing = mine.Count(triangle => !theirs.Exists(other => IsSame(triangle, other)));
            Assert.True(missing == 0, $"{path} shape {s}: {missing} of {mine.Count} triangles have no counterpart");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{path}: {twin.Submeshes.Count} shapes, {triangles} triangles");
        Assert.True(triangles > 0);
    }

    private static NifRenderableModel Drawn(byte[] data)
    {
        var nif = NifParser.Parse(data);
        Assert.NotNull(nif);
        Assert.True(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal), refusal);
        var model = NifGeometryExtractor.Extract(data, nif);
        Assert.NotNull(model);
        return model;
    }

    private static List<Vector3[]> Corners(RenderableSubmesh submesh)
    {
        return [.. submesh.Triangles.Chunk(3).Select(triangle => triangle.Select(vertex => new Vector3(
            submesh.Positions[vertex * 3], submesh.Positions[vertex * 3 + 1],
            submesh.Positions[vertex * 3 + 2])).ToArray())];
    }

    /// <summary>The same three corners in the same order around, whichever comes first.</summary>
    private static bool IsSame(Vector3[] a, Vector3[] b)
    {
        for (var first = 0; first < 3; first++)
        {
            if (Vector3.Distance(a[0], b[first]) <= 0.1f && Vector3.Distance(a[1], b[(first + 1) % 3]) <= 0.1f &&
                Vector3.Distance(a[2], b[(first + 2) % 3]) <= 0.1f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The digest of the packed skinned shapes of a document, in the order of their data blocks: those whose data
    ///     names a packed block, or the given ones.
    /// </summary>
    private static (HashSet<int> Shapes, string Digest) Digest(ModelDocument document, HashSet<int>? shapes)
    {
        var found = new HashSet<int>();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var (primitive, payload) in NifPackedGeometryComparison.Shapes(document)
                     .OrderBy(static shape => (int)shape.Payload["geometryBlock"]!))
        {
            var block = (int)payload["geometryBlock"]!;
            if (shapes?.Contains(block) ??
                (payload["packed"] is JsonObject && primitive.SkinInfluences is not null))
            {
                found.Add(block);
                Write(writer, primitive);
            }
        }

        writer.Flush();
        return (found, Convert.ToHexStringLower(SHA256.HashData(stream.ToArray())));
    }

    private static void Write(BinaryWriter writer, ScenePrimitive primitive)
    {
        writer.Write(primitive.Vertices.Count);
        foreach (var vertex in primitive.Vertices)
        {
            WriteVector(writer, vertex.Position);
        }

        foreach (var vertex in primitive.Vertices)
        {
            WriteVector(writer, vertex.Normal);
        }

        foreach (var vertex in primitive.Vertices)
        {
            writer.Write(vertex.TexCoord.X);
            writer.Write(vertex.TexCoord.Y);
        }

        if (primitive.PrimaryColorAttributeIndex is not null)
        {
            foreach (var color in primitive.Vertices.Select(static vertex => vertex.Color))
            {
                writer.Write((byte)MathF.Round(color.X * 255f));
                writer.Write((byte)MathF.Round(color.Y * 255f));
                writer.Write((byte)MathF.Round(color.Z * 255f));
                writer.Write((byte)MathF.Round(color.W * 255f));
            }
        }

        foreach (var index in primitive.Indices)
        {
            writer.Write(index);
        }

        var influences = primitive.SkinInfluences;
        Assert.NotNull(influences);
        for (var v = 0; v < primitive.Vertices.Count; v++)
        {
            var bones = Enumerable.Range(v * influences.InfluencesPerVertex, influences.InfluencesPerVertex)
                .Where(slot => influences.Weights[slot] > 0f)
                .Select(slot => (Bone: influences.JointIndices[slot], Weight: influences.Weights[slot]))
                .Order()
                .ToList();
            writer.Write(bones.Count);
            foreach (var (bone, weight) in bones)
            {
                writer.Write(bone);
                writer.Write(weight);
            }
        }
    }

    private static void WriteVector(BinaryWriter writer, Vector3 vector)
    {
        writer.Write(vector.X);
        writer.Write(vector.Y);
        writer.Write(vector.Z);
    }

    private static string Sha256(List<string> lines)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    private static byte[] ReadConsole(LayeredGameFileSystem files, string path)
    {
        var read = files.TryReadAllBytesBounded(path, BuildDataFixtureResolver.MaximumFixtureBytes);
        Assert.NotNull(read);
        return read.Data;
    }

    /// <summary>The disc's data folder, archives only, as production mounts it.</summary>
    private static LayeredGameFileSystem OpenConsole()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.OblivionX360Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("The Oblivion Xbox 360 build (2006-2-13)"));
        return GameFileSystem.OpenDataFolder(Path.Combine(Path.GetFullPath(build), "data"), includeLooseFiles: false);
    }
}

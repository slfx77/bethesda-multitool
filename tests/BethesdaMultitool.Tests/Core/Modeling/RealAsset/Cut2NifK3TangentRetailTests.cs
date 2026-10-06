using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Digest-pinned historical retail tangent evidence checked against the new full ModelDocument route.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK3TangentRetailTests
{
    /// <summary>Literal attachment offsets establish both raw streams, their shape bindings and raw-magnitude tangents.</summary>
    [Theory]
    [InlineData("greaves", "B6F4C148487771B9EE7273DA4A68B3A24EC8E108712AA715B51838169F54646D")]
    [InlineData("boots", "47D736A606CC1EB63C29C283B8600AD495E970D0C0302BA2C7556256B57DD3BC")]
    [InlineData("cuirass", "C02C9A80C4DE1F9AA3DFEA20A69EA9577E8ADEFAD01E2570CDD38D6AC32A3C9B")]
    public void ModelDocumentKeepsEveryPinnedShapeBasis(string asset, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("Oblivion - Meshes.bsa"));
        using var archive = ArchiveReader.Open(archivePath);
        var path = $"meshes/armor/iron/f/{asset}.nif";
        var bytes = Assert.IsType<byte[]>(archive.ReadFile(path));
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(bytes)));
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var result = NifModelTestSupport.Read(bytes, path: path);
        SceneValidation.ValidateStructure(result.Document);
        var rows = NifModelTestSupport.Rows(result.Document, NifModelGeometryReader.PrimitiveKind);
        foreach (var (shape, geometry, extra, count) in Targets(asset))
        {
            var block = info.Blocks[extra];
            Assert.Equal("NiBinaryExtraData", block.TypeName);
            Assert.Equal(50 + count * 24, block.Size);
            Assert.Equal(42u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(block.DataOffset)));
            Assert.Equal("Tangent space (binormal & tangent vectors)",
                Encoding.ASCII.GetString(bytes, block.DataOffset + 4, 42));
            Assert.Equal((uint)(count * 24), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(block.DataOffset + 46)));
            var row = Assert.Single(rows, row => JsonNode.Parse(row.PayloadJson)!["geometryBlock"]!.GetValue<int>() == shape);
            var primitive = Assert.Single(result.Document.Meshes[row.Target.Index!.Value].Primitives);
            Assert.Equal(count, primitive.Vertices.Count);
            Assert.NotNull(primitive.Tangents);
            var u = Assert.Single(primitive.Attributes, static stream => stream.Name == "bmt.nif.tangent-extra.u");
            var v = Assert.Single(primitive.Attributes, static stream => stream.Name == "bmt.nif.tangent-extra.v");
            var normalsOffset = info.Blocks[geometry].DataOffset + 12 + count * 12;
            for (var vertex = 0; vertex < count; vertex++)
            {
                var vOffset = block.DataOffset + 50 + vertex * 12;
                var uOffset = block.DataOffset + 50 + count * 12 + vertex * 12;
                Assert.Equal(bytes.AsSpan(vOffset, 12).ToArray(), v.GetTupleBytes(vertex).ToArray());
                Assert.Equal(bytes.AsSpan(uOffset, 12).ToArray(), u.GetTupleBytes(vertex).ToArray());
                var normal = Vector(bytes, normalsOffset + vertex * 12);
                var directionU = Vector(bytes, uOffset);
                var directionV = Vector(bytes, vOffset);
                var determinant = ((double)normal.Y * directionU.Z - (double)normal.Z * directionU.Y) * directionV.X +
                                  ((double)normal.Z * directionU.X - (double)normal.X * directionU.Z) * directionV.Y +
                                  ((double)normal.X * directionU.Y - (double)normal.Y * directionU.X) * directionV.Z;
                Assert.Equal(new Vector4(directionU, determinant > 0 ? -1f : 1f), primitive.Tangents.Values[vertex]);
            }
        }
    }

    private static Vector3 Vector(byte[] bytes, int offset)
    {
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset)),
            BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset + 4)),
            BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset + 8)));
    }

    private static (int Shape, int Geometry, int Extra, int Count)[] Targets(string asset)
    {
        return asset switch
        {
            "greaves" => [(1, 6, 2, 484), (18, 23, 19, 725), (27, 30, 28, 454)],
            "boots" => [(1, 6, 2, 1840)],
            "cuirass" => [(1, 6, 2, 444), (23, 25, 24, 214), (32, 37, 33, 282), (41, 43, 42, 1331), (49, 52, 50, 932)],
            _ => throw new ArgumentOutOfRangeException(nameof(asset))
        };
    }
}

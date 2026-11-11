// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>Retains the original FO4 material-only TXST shape through the terrain lookup.</summary>
public sealed class Fallout4LandscapeMaterialTests
{
    private const uint LandscapeId = 0x0014EC5C;
    private const uint TextureSetId = 0x0014EC5E;
    private const string Material = @"Landscape\Ground\DebrisGroundTile.BGSM";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaterialOnlyTextureSetRetainsItsPathAndLandscapeLink(bool bigEndian)
    {
        // The little-endian shape is the original pair; the second case independently checks FormID byte order.
        var (land, texture) = Parse(Material, null, bigEndian);
        Assert.Equal(TextureSetId, land.TextureSetFormId);
        Assert.Null(land.MaterialPath); // LTEX.MNAM is a MATT FormID, not TXST's MNAM string.
        Assert.Equal(Material, texture.MaterialPath);
        Assert.Null(texture.DiffuseTexture);
        var path = Resolve(land, texture);
        Assert.Equal(Material, path);
        Assert.Equal(@"materials\landscape\ground\debrisgroundtile.bgsm",
            NifTexturePathUtility.Normalize(path!));
        Assert.Null(LandscapeTexturePathResolver.ResolveNormal(LandscapeId,
            new Dictionary<uint, LandscapeTextureRecord> { [LandscapeId] = land },
            new Dictionary<uint, TextureSetRecord> { [TextureSetId] = texture }));
    }

    [Fact]
    public void ExistingInlineDiffuseKeepsPrecedenceOverTheRetainedMaterial()
    {
        const string diffuse = @"landscape\explicit.dds";
        var (land, texture) = Parse(Material, diffuse);
        Assert.Equal(Material, texture.MaterialPath);
        Assert.Equal(diffuse, texture.DiffuseTexture);
        Assert.Equal(diffuse, Resolve(land, texture));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingOrBlankMaterialDoesNotInventADiffuse(string? material)
    {
        var (land, texture) = Parse(material, null);
        Assert.Null(Resolve(land, texture));
    }

    [Fact]
    public void MissingLinkedTextureSetDoesNotUseAnUnrelatedMaterial()
    {
        var (land, texture) = Parse(Material, null);
        Assert.Null(LandscapeTexturePathResolver.ResolveDiffuse(LandscapeId,
            new Dictionary<uint, LandscapeTextureRecord> { [LandscapeId] = land },
            new Dictionary<uint, TextureSetRecord> { [TextureSetId + 1] = texture with { FormId = TextureSetId + 1 } }));
    }

    [Fact]
    public void MissingMaterialPayloadStaysUnresolvedInTheExistingMaterialLoader()
    {
        var (land, texture) = Parse(Material, null);
        var path = NifTexturePathUtility.Normalize(Resolve(land, texture)!);
        Assert.Null(MaterialTexturePathResolver.ResolveDiffuseTexturePath(path, []));
    }

    private static string? Resolve(LandscapeTextureRecord land, TextureSetRecord texture) =>
        LandscapeTexturePathResolver.ResolveDiffuse(LandscapeId,
            new Dictionary<uint, LandscapeTextureRecord> { [LandscapeId] = land },
            new Dictionary<uint, TextureSetRecord> { [TextureSetId] = texture });

    private static (LandscapeTextureRecord Land, TextureSetRecord Texture) Parse(
        string? material, string? diffuse, bool bigEndian = false)
    {
        var link = new byte[4];
        var materialType = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(link, TextureSetId);
            BinaryPrimitives.WriteUInt32BigEndian(materialType, 0x00012F35);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(link, TextureSetId);
            BinaryPrimitives.WriteUInt32LittleEndian(materialType, 0x00012F35);
        }
        var land = BuildRecordBytes(LandscapeId, "LTEX", bigEndian,
            ("EDID", NullTermString("LDebrisGround")), ("TNAM", link), ("MNAM", materialType));
        var fields = new List<(string, byte[])> { ("EDID", NullTermString("LandscapeDebrisGround")) };
        if (diffuse is not null) { fields.Add(("TX00", NullTermString(diffuse))); }
        if (material is not null) { fields.Add(("MNAM", NullTermString(material))); }
        var texture = BuildRecordBytes(TextureSetId, "TXST", bigEndian, fields.ToArray());
        byte[] bytes = [.. land, .. texture];
        var scan = MakeScanResult([
            new DetectedMainRecord("LTEX", (uint)land.Length - 24, 0, LandscapeId, 0, bigEndian),
            new DetectedMainRecord("TXST", (uint)texture.Length - 24, 0, TextureSetId, land.Length, bigEndian)
        ]);
        using var mapping = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = mapping.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);
        var handler = new TerrainTextureRecordHandler(new RecordParserContext(scan,
            accessor: accessor, fileSize: bytes.Length));
        return (Assert.Single(handler.ParseLandscapeTextures()), Assert.Single(handler.ParseTextureSets()));
    }
}

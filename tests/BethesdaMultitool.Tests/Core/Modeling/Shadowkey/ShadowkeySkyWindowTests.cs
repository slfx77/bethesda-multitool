using System.Buffers.Binary;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The sky drawer's window (reverse-engineered from <c>6R51.APP</c> and independently verified 2026-10-12:
///     <c>TestOutput/shadowkey-sky-offset-re-20261012</c> and its <c>-verify-</c> sibling): whatever the texture header
///     declares, a <c>.zsk</c> sky shows 256 x 256 texels, texel (u, v) the u16 at record word <c>T + 4 + 256 v + u</c>,
///     unkeyed. On synthetic records whose headers do NOT declare 256 x 256, so a reader that trusted the header would
///     differ: a counted sky shows stored texel n + 1 and ends on the sequence-count word, an uncounted one shows stored
///     texel n + 2 and ends on the sequence-count word and the first sequence's start, 0x0F0F is drawn as a color, the
///     texture coordinates are divided by 256, and a payload too short for the window is refused, with the exact-fit
///     boundary on both sides. Each carries the stored reading (or the pack drawer's one-word shift) as a control it must
///     not match. The retail census is <c>ShadowkeyColorKeyRetailTests</c>.
/// </summary>
public sealed class ShadowkeySkyWindowTests
{
    private const int Side = 256;
    private const int Window = Side * Side;

    [Fact]
    public void ACountedSky_ShowsStoredTexelNPlusOne_WhateverItsHeaderDeclares()
    {
        // Four 128 x 128 skins: 65,536 stored texels, as many as the window, under a header that is not 256 x 256.
        var stored = ShadowkeyTestBuilder.Zone.SkyRamp(4 * 128 * 128);
        var record = Sky(counted: true, skins: 4, width: 128, height: 128, stored, frames: 1, [(0, 1, 1), (0, 1, 2)]);
        var mesh = Parse(record);
        Assert.Equal(ShadowkeyTextureHeader.Counted, mesh.TextureHeader);
        var header = mesh.Section("texture-header").Offset;

        var shown = mesh.SkyTexels();

        Assert.Equal(Window, shown.Length);
        Assert.Equal(1, mesh.SkyShiftWords);
        Assert.Equal((header + 8, 2 * Window), mesh.SkyTexelBlock());
        Assert.Equal(Words(record, header + 8, Window), shown);
        Assert.Equal(stored.Skip(1), shown.Take(Window - 1));
        Assert.Equal(2, shown[Window - 1]);
        // On a counted sky the window starts where the pack drawer's displayed skin 0 starts, and runs on through every
        // skin the header declares.
        Assert.Equal(mesh.DisplayedSkinTexelBlock(0).Offset, mesh.SkyTexelBlock().Offset);
        // Control: the stored reading.
        Assert.NotEqual(stored, shown);

        var document = SkyDocument(mesh, record);
        var image = Assert.Single(document.Images);
        Assert.Equal((Side, Side), (image.Source!.Descriptor.Width, image.Source.Descriptor.Height));
        Assert.Equal(record.AsSpan(header + 8, 2 * Window).ToArray(), image.Source.Original!.CopyContent());
        Assert.Equal(ShadowkeyModelImages.SkyCountedLayout, image.Source.Descriptor.Layout);
        Assert.Equal(ExpandTexels(shown), StandardPng(image).Rgba());
        Assert.Equal(ShadowkeyModelNativeState.SkyCountedTexelSampling, Header(document)["texelSampling"]!.GetValue<string>());
        // The header still records what the record declares; only the drawing ignores it.
        Assert.Equal(4, Header(document)["skins"]!.GetValue<int>());
        Assert.Equal(128, Header(document)["width"]!.GetValue<int>());

        // The texture coordinates are divided by the window's 256, not the header's 128 (8.8 texels over 256 x 256).
        var primitive = Assert.Single(Assert.Single(document.Meshes).Primitives);
        var expected = mesh.Uvs.SelectMany(static uv => new[] { uv.U / (256f * Side), uv.V / (256f * Side) }).ToArray();
        Assert.Equal(expected, TexCoords(primitive));
        var headerSides = mesh.Uvs.SelectMany(static uv => new[] { uv.U / (256f * 128), uv.V / (256f * 128) }).ToArray();
        Assert.NotEqual(headerSides, TexCoords(primitive));
    }

    [Fact]
    public void AnUncountedSky_ShowsStoredTexelNPlusTwo_ThenTheSequenceCountAndTheFirstStart()
    {
        // A 512 x 128 skin (65,536 texels) under the uncounted header, two frames, three sequences: the window's last two
        // texels are the sequence-count word (3) and the first sequence's start (1).
        var stored = ShadowkeyTestBuilder.Zone.SkyRamp(512 * 128);
        var record = Sky(counted: false, skins: 1, width: 512, height: 128, stored, frames: 2,
            [(1, 2, 5), (0, 1, 3), (0, 2, 4)]);
        var mesh = Parse(record);
        Assert.Equal(ShadowkeyTextureHeader.Uncounted, mesh.TextureHeader);
        var header = mesh.Section("texture-header").Offset;

        var shown = mesh.SkyTexels();

        Assert.Equal(Window, shown.Length);
        Assert.Equal(2, mesh.SkyShiftWords);
        Assert.Equal((header + 8, 2 * Window), mesh.SkyTexelBlock());
        Assert.Equal(Words(record, header + 8, Window), shown);
        Assert.Equal(stored.Skip(2), shown.Take(Window - 2));
        Assert.Equal(3, shown[Window - 2]);
        Assert.Equal(1, shown[Window - 1]);
        // Controls: the stored reading, and the one-word shift of a counted sky (and of the pack drawer), are both wrong
        // on this header.
        Assert.NotEqual(stored, shown);
        Assert.NotEqual(stored.Skip(1), shown.Take(Window - 1));

        var document = SkyDocument(mesh, record);
        var image = Assert.Single(document.Images);
        Assert.Equal((Side, Side), (image.Source!.Descriptor.Width, image.Source.Descriptor.Height));
        Assert.Equal(record.AsSpan(header + 8, 2 * Window).ToArray(), image.Source.Original!.CopyContent());
        Assert.Equal(ShadowkeyModelImages.SkyUncountedLayout, image.Source.Descriptor.Layout);
        Assert.Equal(ExpandTexels(shown), StandardPng(image).Rgba());
        Assert.Equal(ShadowkeyModelNativeState.SkyUncountedTexelSampling,
            Header(document)["texelSampling"]!.GetValue<string>());
        // A sky is drawn at frame 0 with no clips, whatever its sequences say.
        Assert.Empty(document.Animations);
    }

    [Fact]
    public void TheSkyIsNotKeyed_0x0F0FIsDrawnAsAnOpaqueColor()
    {
        var stored = ShadowkeyTestBuilder.Zone.SkyRamp(Window);
        stored[1] = 0x0F0F;
        stored[100] = 0x0F0F;
        var record = ShadowkeyTestBuilder.Zone.WindowSky(texels: stored);
        var mesh = Parse(record);

        var document = SkyDocument(mesh, record);

        var image = Assert.Single(document.Images);
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Source!.Descriptor.AlphaMeaning);
        var png = StandardPng(image);
        Assert.Empty(png.Alpha);
        var rgba = png.Rgba();
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, rgba.AsSpan(0, 4).ToArray());
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, rgba.AsSpan(99 * 4, 4).ToArray());
        var material = Assert.Single(document.Materials);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        Assert.True(material.Unlit);
        var header = Header(document);
        Assert.Equal(ShadowkeyModelNativeState.SkyColorKey, header["colorKey"]!.GetValue<string>());
        Assert.Null(header["keyedTexels"]);

        // Control: the same record read as a pack record is keyed (displayed texel 0 is the stored 0x0F0F): MASK.
        var pack = ShadowkeyMeshDocumentBuilder.Build(mesh, record, ShadowkeyMeshDocumentShape.Standalone,
            new ShadowkeyMeshDocumentSource("window", "window.bin", null, null, null, 0, string.Empty),
            ModelNativeDetail.Metadata, CancellationToken.None);
        Assert.Equal(SceneAlphaMode.Mask, Assert.Single(pack.Materials).AlphaMode);
        Assert.Equal(0, StandardPng(Assert.Single(pack.Images)).Rgba()[3]);
    }

    [Fact]
    public void APayloadTooShortForTheWindow_IsInvalidData_AtTheExactBoundary()
    {
        // A counted 256 x 256 skin with no sequence ends on the sequence-count word, which is the window's last texel: it
        // fits exactly. The uncounted header puts the texels one word earlier, so the same record ends one word short.
        var exact = Sky(counted: true, skins: 1, width: Side, height: Side, ShadowkeyTestBuilder.Zone.SkyRamp(Window),
            frames: 1, []);
        var exactMesh = Parse(exact);
        Assert.Equal(exact.Length, exactMesh.SkyTexelBlock().Offset + exactMesh.SkyTexelBlock().Length);
        Assert.Equal(0, exactMesh.SkyTexels()[^1]);
        Assert.Single(SkyDocument(exactMesh, exact).Images);

        var shortRecord = Sky(counted: false, skins: 1, width: Side, height: Side,
            ShadowkeyTestBuilder.Zone.SkyRamp(Window), frames: 1, []);
        var shortMesh = Parse(shortRecord);
        Assert.Equal(ShadowkeyTextureHeader.Uncounted, shortMesh.TextureHeader);
        Assert.Throws<InvalidDataException>(() => shortMesh.SkyTexelBlock());
        Assert.Throws<InvalidDataException>(() => shortMesh.SkyTexels());
        Assert.Throws<InvalidDataException>(() => SkyDocument(shortMesh, shortRecord));

        // The parse and layout tests' 2 x 2 sky parses, documents as a pack record, and is refused as a sky and as a
        // zone's sky, naming the file.
        var small = ShadowkeyTestBuilder.Zone.DefaultSky();
        var smallMesh = Parse(small);
        Assert.Single(ShadowkeyMeshDocumentBuilder.Build(smallMesh, small, ShadowkeyMeshDocumentShape.Standalone,
            new ShadowkeyMeshDocumentSource("small", "small.bin", null, null, null, 0, string.Empty),
            ModelNativeDetail.Metadata, CancellationToken.None).Images);
        Assert.Throws<InvalidDataException>(() => SkyDocument(smallMesh, small));
        var refused = Assert.Throws<InvalidDataException>(() =>
            ReadZone(new ShadowkeyTestBuilder.Zone { Sky = small }.Build()));
        Assert.Contains("testzone.zsk", refused.Message, StringComparison.Ordinal);
        // Control: the zone default sky holds the window.
        Assert.Single(ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document.Images,
            static i => i.Source?.Container == ShadowkeyModelImages.SkinContainer);
    }

    /// <summary>A sky record with the golden vertices, UVs and faces (frame 1 the golden second frame).</summary>
    private static byte[] Sky(bool counted, int skins, int width, int height, ushort[] texels, int frames,
        (int Start, int End, int Rate)[] sequences)
    {
        return new ShadowkeyTestBuilder.Record
        {
            Frames = frames,
            Positions = frames == 1
                ? ShadowkeyTestBuilder.GoldenFrame0
                : [.. ShadowkeyTestBuilder.GoldenFrame0, .. ShadowkeyTestBuilder.GoldenFrame1],
            Uvs = ShadowkeyTestBuilder.GoldenUvs,
            Faces = ShadowkeyTestBuilder.GoldenFaces,
            Counted = counted,
            Skins = skins,
            Width = width,
            Height = height,
            Texels = texels,
            Sequences = sequences
        }.Build();
    }

    private static ShadowkeyMesh Parse(byte[] record)
    {
        return ShadowkeyMesh.Parse(record, "window.zsk", ShadowkeyMesh.DetectTextureHeader(record, "window.zsk"));
    }

    private static ModelDocument SkyDocument(ShadowkeyMesh mesh, byte[] record)
    {
        return ShadowkeyMeshDocumentBuilder.Build(mesh, record, ShadowkeyMeshDocumentShape.Sky,
            new ShadowkeyMeshDocumentSource("window sky", "window.zsk", null, null, null, 0, string.Empty),
            ModelNativeDetail.Metadata, CancellationToken.None);
    }

    private static JsonNode Header(ModelDocument document)
    {
        return JsonNode.Parse(document.NativeStates.Single(static s =>
            s.Kind == ShadowkeyModelNativeState.MeshHeaderKind).PayloadJson)!;
    }

    private static ushort[] Words(byte[] bytes, int offset, int count)
    {
        var words = new ushort[count];
        for (var i = 0; i < count; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 2 * i));
        }

        return words;
    }
}

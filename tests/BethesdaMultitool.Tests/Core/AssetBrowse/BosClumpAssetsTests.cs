using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The textures and object meshes of a Brotherhood of Steel clump in Explore > Assets, over synthetic clumps and
///     data files written to a temporary folder in the discs' own layout (a level folder holding its clump and its data
///     file, <c>ALL.DDF</c> above it).
/// </summary>
public sealed class BosClumpAssetsTests : IDisposable
{
    private const uint Mesh = 0x11111111;
    private const uint OtherMesh = 0x12121212;
    private const uint LooseMesh = 0x13131313;
    private const uint Texture = 0x22222222;
    private const uint OtherTexture = 0x23232323;

    private readonly string _folder = Directory.CreateTempSubdirectory("bos-clump-assets-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     An Xbox clump: the sections list by what they hold, and each mesh takes the texture a record names.
    /// </summary>
    [Fact]
    public void AnXboxClumpListsItsPicturesAndModels_AndAModelWearsTheTextureItsRecordNames()
    {
        var token = TestContext.Current.CancellationToken;
        var path = WriteLevel(
            [(Mesh, XboxMesh()), (OtherMesh, XboxMesh()), (LooseMesh, XboxMesh()), (Texture, XboxTexture(0xC014))]);
        WriteClump(Path.Combine(_folder, "BAR", "BAR_A.CLP"), [(OtherTexture, XboxTexture(0xC014))]);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var mesh = Leaf(session.Root, "#11111111");
        var texture = Leaf(session.Root, "#22222222");

        Assert.Equal((AssetNodeKind.Model, true, false), (mesh.Kind, mesh.IsClumpMesh, mesh.IsClumpTexture));
        Assert.Equal((AssetNodeKind.Texture, false, true), (texture.Kind, texture.IsClumpMesh, texture.IsClumpTexture));
        Assert.False(AssetImageDecoding.TakesTextureDecode(texture));
        Assert.True(ClassicMeshThumbnailSource.IsCandidate(mesh));
        Assert.False(ClassicMeshThumbnailSource.IsCandidate(texture));

        // The record of the level's own data file names the texture of the first mesh, in its own clump.
        var scene = Assert.IsType<BethesdaViewerScene>(ClassicMeshPreviewSource.TryLoad(session, mesh, token));
        var part = Assert.Single(scene.MeshParts).Submesh;
        Assert.Equal("bos/#22222222", part.DiffuseTexturePath);
        Assert.Equal(["texture #22222222 in BAR.CLP, named by BAR.DDF"], scene.SourceNotes);
        Assert.True(scene.TryGetGeneratedTexture(part.DiffuseTexturePath!, out var image));
        Assert.Equal((4, 2), (image!.Width, image.Height));
        Assert.True(part.IsDoubleSided);
        Assert.Equal([0f, 0f, 0f, 6.25f, 0f, 0f, 0f, 12.5f, 0f, 6.25f, 12.5f, -18.75f], part.Positions);

        // ALL.DDF names the second one's, which another clump of the folder holds; nothing names the third's.
        var other = ClassicMeshPreviewSource.TryLoad(session, Leaf(session.Root, "#12121212"), token);
        Assert.Equal(["texture #23232323 in BAR_A.CLP, named by ALL.DDF"], other!.SourceNotes);
        var loose = ClassicMeshPreviewSource.TryLoad(session, Leaf(session.Root, "#13131313"), token);
        Assert.Equal([BosClumpMeshPreview.NoRecordNote], loose!.SourceNotes);
        Assert.Null(Assert.Single(loose.MeshParts).Submesh.DiffuseTexturePath);
    }

    /// <summary>
    ///     A PS2 clump: the hidden submesh is left out with a note, and a model no triangle of which is drawn gives
    ///     none.
    /// </summary>
    [Fact]
    public void APs2MeshDrawsTheSubmeshesTheGameDrawsByDefault()
    {
        var token = TestContext.Current.CancellationToken;
        var section = BosPs2MeshFixture.Section([Span(0), Span(160)], hidden: 0b10);
        var path = WriteLevel([(LooseMesh, section)]);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var node = Leaf(session.Root, "#13131313");
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, token);

        Assert.Equal((AssetNodeKind.Model, true), (node.Kind, node.IsClumpMesh));
        var part = Assert.Single(scene!.MeshParts);
        Assert.Equal("submesh:0", part.Name);
        Assert.Equal([0f, 0f, 0f, 2f, 0f, 0f, 0f, 3f, 1f], part.Submesh.Positions);
        Assert.Contains("1 of 2 parts not drawn: the model hides them until the game shows them", scene.SourceNotes);

        // Every submesh hidden: no scene, so the tile keeps its glyph and the pane the raw view.
        var hidden = WriteLevel([(LooseMesh, BosPs2MeshFixture.Section([Span(0)], hidden: 1))], "HID");
        using var empty = AssetBrowseSession.OpenArchive(hidden, sniffContent: true, cancellationToken: token);
        Assert.Null(ClassicMeshPreviewSource.TryLoad(empty, Leaf(empty.Root, "#13131313"), token));
    }

    /// <summary>
    ///     A mesh longer than the 64 KiB the model probes read, as 57 PS2 and 127 Xbox meshes of the discs are, has its
    ///     tile and its preview.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMeshLongerThanTheProbesPrefixIsDrawn(bool xbox)
    {
        var token = TestContext.Current.CancellationToken;
        var builder = new BosVifPacketBuilder();
        for (var batch = 0; batch < 1000 && !xbox; batch++)
        {
            BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0));
        }

        var section = xbox ? XboxMesh(5000) : BosPs2MeshFixture.Section([builder.Build()]);
        Assert.InRange(section.Length, ModelSourceCandidate.MaximumProbeBytes + 1, int.MaxValue);
        var path = WriteLevel([(LooseMesh, section)]);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var node = Leaf(session.Root, "#13131313");

        Assert.True(node.IsClumpMesh);
        var tile = ClassicMeshThumbnailSource.Prepare(session, node, token);
        Assert.True(tile.Scene is { MeshParts.Count: 1 }, $"{tile.Outcome} {tile.Detail}");
        Assert.Single(ClassicMeshPreviewSource.TryLoad(session, node, token)!.MeshParts);
    }

    /// <summary>
    ///     A texture section that is one byte short is neither a picture nor a model, whatever its header says.
    /// </summary>
    [Fact]
    public void ASectionThatMissesItsSizeStaysRaw()
    {
        var token = TestContext.Current.CancellationToken;
        var path = WriteLevel([(Texture, XboxTexture(0xC014)[..^1]), (Mesh, XboxMesh()[..^1])]);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);

        Assert.Equal(AssetNodeKind.Raw, Leaf(session.Root, "#22222222").Kind);
        Assert.Equal(AssetNodeKind.Raw, Leaf(session.Root, "#11111111").Kind);
    }

    /// <summary>
    ///     The alpha of an Xbox texture shown alone, for stored alphas 254, 128, 2 and 0: an object texture stores
    ///     256 - 2a, so 254 is solid, 128 half and 2 and 0 holes; an additive one stores 2a, an intensity; a screen one
    ///     is shown as stored. Reading any of them the other way gives another row.
    /// </summary>
    [Theory]
    [InlineData(0xC014u, Texture, new byte[] { 255, 128, 0, 0 })]
    [InlineData(0xC054u, 0x2DFD7523u, new byte[] { 0, 128, 2, 0 })]
    [InlineData(0xC044u, Texture, new byte[] { 254, 128, 2, 0 })]
    public void AnXboxTextureAloneShowsTheAlphaItsFlagsState(uint flags, uint tag, byte[] expected)
    {
        var name = BosClumpBackend.TagName(tag);
        var decoded = SpriteRenderPipeline.DecodeBytes(XboxTexture(flags), name, static _ => null);
        var frame = Assert.Single(decoded.Frames);

        Assert.Equal((4, 2), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(expected, Enumerable.Range(0, 4).Select(x => frame.Texture.MipLevels[0].Pixels[4 * x + 3]));

        // The colors are the loader's boosted ones: (10, 20, 30) has mean 20 and becomes (7, 20, 33).
        Assert.Equal<byte>([7, 20, 33], frame.Texture.MipLevels[0].Pixels[..3]);
    }

    /// <summary>The head tests read the header and the section's length, never past the head.</summary>
    [Fact]
    public void TheHeadTestsAgreeWithTheWholeSectionFromTheHeaderAlone()
    {
        var xbox = XboxTexture(0xC014);

        Assert.True(BosXboxTexture.IsTexture(xbox));
        Assert.True(BosXboxTexture.IsTextureHead(xbox.AsSpan(0, BosXboxTexture.HeaderLength), xbox.Length));
        Assert.False(BosXboxTexture.IsTextureHead(xbox.AsSpan(0, BosXboxTexture.HeaderLength), xbox.Length + 1));
        Assert.False(BosXboxTexture.IsTextureHead(xbox.AsSpan(0, BosXboxTexture.HeaderLength - 1), xbox.Length));

        var ps2 = new byte[BosTexture.HeaderLength + 64];
        ps2[0] = 8;
        ps2[2] = 8;
        ps2[6] = 3; // three quadwords of payload, then one of padding
        ps2[0x10] = 0x80;
        Assert.True(BosTexture.IsTexture(ps2));
        Assert.True(BosTexture.IsTextureHead(ps2.AsSpan(0, BosTexture.HeaderLength), ps2.Length));
        Assert.False(BosTexture.IsTextureHead(ps2.AsSpan(0, BosTexture.HeaderLength), ps2.Length + 8));
        ps2[^1] = 1;
        Assert.False(BosTexture.IsTextureHead(ps2, ps2.Length));
    }

    /// <summary>A section's tag comes back from the name it is listed under, repeated or named or neither.</summary>
    [Fact]
    public void ASectionsTagComesBackFromItsName()
    {
        var known = BosAssetHash.Compute("xbox_splash_screen.tex");

        Assert.True(BosClumpBackend.TryReadTag("#ABCD1234", out var tag));
        Assert.Equal(0xABCD1234u, tag);
        Assert.True(BosClumpBackend.TryReadTag("#ABCD1234~2", out tag));
        Assert.Equal(0xABCD1234u, tag);
        Assert.True(BosClumpBackend.TryReadTag(BosClumpBackend.EntryName(known).Replace('/', '\\').ToUpperInvariant(),
            out tag));
        Assert.Equal(known, tag);
        Assert.False(BosClumpBackend.TryReadTag("#ABCD123", out _));
        Assert.False(BosClumpBackend.TryReadTag("voice\\#ABCD1234.vag", out _));
        Assert.False(BosClumpBackend.TryReadTag("not a name", out _));
    }

    /// <summary>
    ///     The slots by class: the first pair with both words set wins, a second pair is read only where the class has
    ///     one, and class 6, which has no mesh, names nothing.
    /// </summary>
    [Fact]
    public void TheTextureIndexReadsThePairsOfEachClass()
    {
        var index = new BosMeshTextureIndex();

        Assert.True(index.Add(DataFile(
            Record(0, (0x30, 1), (0x34, 0xA1), (0x3C, 2), (0x40, 0xA2), (0xB8, 3), (0xBC, 0xA3)),
            Record(1, (0xB8, 4), (0xBC, 0xA4)),
            Record(3, (0x30, 5), (0x34, 0xA5), (0xC0, 1)),
            Record(4, (0x30, 6), (0x34, 0), (0x40, 6), (0x44, 0xA6)),
            Record(6, (0x30, 7), (0x34, 0xA7)),
            Record(12, (0x30, 1), (0x34, 0xB1))), "BAR.DDF"));
        Assert.False(index.Add("not a data file"u8, "X.DDF"));

        Assert.Equal((0xA1u, "BAR.DDF"), (index.Find(1)!.Value.Texture, index.Find(1)!.Value.File));
        Assert.Equal(0xA2u, index.Find(2)!.Value.Texture);
        Assert.Null(index.Find(3));
        Assert.Equal(0xA4u, index.Find(4)!.Value.Texture);
        Assert.Equal(0xA5u, index.Find(5)!.Value.Texture);
        Assert.Equal(0xA6u, index.Find(6)!.Value.Texture);
        Assert.Null(index.Find(7));
        Assert.Equal((5, 1), (index.Count, index.Files.Count));
    }

    /// <summary>The level folder's clump and data file, and the master data file above it.</summary>
    private string WriteLevel((uint Tag, byte[] Section)[] sections, string level = "BAR")
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, level)).FullName;
        File.WriteAllBytes(Path.Combine(folder, level + ".DDF"),
            DataFile(Record(1, (0x30, Mesh), (0x34, Texture))));
        File.WriteAllBytes(Path.Combine(_folder, BosMeshTextureIndex.MasterFile),
            DataFile(
                Record(1, (0x30, Mesh), (0x34, OtherTexture)),
                Record(1, (0x30, OtherMesh), (0x34, OtherTexture))));
        return WriteClump(Path.Combine(folder, level + ".CLP"), sections);
    }

    private static string WriteClump(string path, (uint Tag, byte[] Section)[] sections)
    {
        File.WriteAllBytes(path, BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
            [.. sections.Select(static section => new BosClumpFixture.Entry(section.Tag, section.Section))]));
        return path;
    }

    private static AssetNode Leaf(AssetNode root, string name)
    {
        return Assert.Single(root.Children, node => node.Name == name);
    }

    private static byte[] Span(int offset)
    {
        var builder = new BosVifPacketBuilder();
        return BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(offset), BosPs2MeshFixture.OpenRun(0))
            .Build();
    }

    /// <summary>
    ///     A 4 x 2 P8 section whose palette entries 0 to 3 are (10, 20, 30) with the stored alphas 254, 128, 2 and 0,
    ///     drawn in that order on both rows.
    /// </summary>
    private static byte[] XboxTexture(uint flags)
    {
        var section = new byte[BosXboxTexture.StandardDataOffset + BosXboxTexture.PaletteLength + 8];
        BinaryPrimitives.WriteUInt16LittleEndian(section, 4);
        BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(section.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(section.AsSpan(8), BosXboxTexture.StandardDataOffset);
        byte[] alphas = [254, 128, 2, 0];
        for (var i = 0; i < alphas.Length; i++)
        {
            byte[] entry = [10, 20, 30, alphas[i]];
            entry.CopyTo(section.AsSpan(BosXboxTexture.StandardDataOffset + 4 * i));
        }

        byte[] texels = [0, 1, 2, 3, 0, 1, 2, 3];
        texels.CopyTo(section.AsSpan(BosXboxTexture.StandardDataOffset + BosXboxTexture.PaletteLength));
        return section;
    }

    /// <summary>
    ///     One segment, the strip 0 1 2 3 and four 16-byte vertices of the static layout, then
    ///     <paramref name="unused" /> vertices at the origin that no index names.
    /// </summary>
    private static byte[] XboxMesh(int unused = 0)
    {
        const int indexBuffer = 0xF0;
        const int vertexBuffer = indexBuffer + 8;
        (short X, short Y, short Z)[] positions = [(0, 0, 0), (100, 0, 0), (0, 200, 0), (100, 200, -300)];
        var vertices = positions.Length + unused;
        var section = new byte[vertexBuffer + 4 + 16 * vertices];
        section[BosXboxMesh.SegmentCountOffset] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexBufferPointerOffset), vertexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.IndexBufferPointerOffset), indexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexCountOffset), vertices);
        section.AsSpan(BosXboxMesh.BonePaletteOffset, BosXboxMesh.BonePaletteLength)
            .Fill(BosXboxMesh.BonePaletteUnused);
        section.AsSpan(BosXboxMesh.SecondBonePaletteOffset, BosXboxMesh.BonePaletteLength)
            .Fill(BosXboxMesh.BonePaletteUnused);
        for (var i = 1; i < 4; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.SegmentTableOffset + 4 * i), 4);
        }

        for (var i = 0; i < positions.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(indexBuffer + 2 * i), (ushort)i);
            var at = vertexBuffer + 4 + 16 * i;
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at), positions[i].X);
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 2), positions[i].Y);
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 4), positions[i].Z);
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 10), 32767);
        }

        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(vertexBuffer), 16 * vertices);
        return section;
    }

    /// <summary>A 0xC4-byte record of a class with the given words.</summary>
    private static byte[] Record(uint type, params (int At, uint Value)[] words)
    {
        var record = new byte[0xC4];
        BinaryPrimitives.WriteUInt32LittleEndian(record, type);
        foreach (var (at, value) in words)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(at), value);
        }

        return record;
    }

    private static byte[] DataFile(params byte[][] records)
    {
        var directory = BosDataFile.HeaderLength + records.Length * BosDataFile.RecordLength;
        var file = new byte[directory + records.Sum(static record => record.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(file, (uint)records.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), BosDataFile.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), BosDataFile.SecondSignature);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), BosDataFile.ThirdSignature);
        var at = directory;
        for (var i = 0; i < records.Length; i++)
        {
            var hash = 0xA0000000u + (uint)i;
            var entry = file.AsSpan(BosDataFile.HeaderLength + i * BosDataFile.RecordLength);
            BinaryPrimitives.WriteUInt32LittleEndian(entry, hash);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], (uint)at);
            records[i].CopyTo(file.AsSpan(at));
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at + 4), hash);
            at += records[i].Length;
        }

        return file;
    }
}

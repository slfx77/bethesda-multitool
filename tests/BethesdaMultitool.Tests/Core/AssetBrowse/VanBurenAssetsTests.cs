using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Van Buren prototype's archives in the Assets pane: the pictures of its <c>.grp</c> files open, listed by
///     name or by position, and a <c>B3D</c> model draws with the picture it names, found through
///     <c>resource.rht</c>, by the rule of its shader name. The build is synthetic, written here.
/// </summary>
public sealed class VanBurenAssetsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-van-buren-assets-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Every stored shape opens top row first: a TGA whose bottom row is stored first (as 1,556 of the build's
    ///     1,614 are), one whose top row is, one with an image ID field, a run-length coded one and a BMP. Near misses
    ///     stay Raw: a TGA header whose pixels do not fit the member, a BMP that states another length, and text (a
    ///     text file where it has its name). So under the names <c>resource.rht</c> gives, and by position without it.
    /// </summary>
    /// <param name="named">Whether the build has its <c>resource.rht</c>.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pictures_OpenTopRowFirst(bool named)
    {
        var token = TestContext.Current.CancellationToken;
        byte[] red = [0, 0, 250], green = [0, 250, 0], blue = [250, 0, 0], white = [250, 250, 250];
        byte[] upsideDown = [.. blue, .. white, .. red, .. green];
        var cut = Tga(2, 64, 64, 24, 0, upsideDown);
        var bitmap = Bitmap([.. blue, .. white, 0, 0, .. red, .. green, 0, 0], 2, 2);
        var damaged = (byte[])bitmap.Clone();
        damaged[2]++;
        var path = Build([
            ("Interface", "bottom", 200, Tga(2, 2, 2, 24, 0, upsideDown)),
            ("Interface", "top", 200, Tga(2, 2, 2, 24, 0x20, [.. red, .. green, .. blue, .. white])),
            ("Interface", "named", 200, Tga(2, 2, 2, 24, 0, upsideDown, "id field"u8.ToArray())),
            ("Interface", "packed", 200, Tga(10, 2, 2, 24, 0, [0x01, .. blue, .. white, 0x01, .. red, .. green])),
            ("Interface", "bitmap", 200, bitmap),
            ("Interface", "cut", 200, cut),
            ("Interface", "damaged", 200, damaged),
            ("Interface", "text", 800, "//  a comment, not a picture"u8.ToArray())
        ], "Interface");

        if (!named)
        {
            File.Delete(Path.Combine(_folder, "resource.rht"));
        }

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);

        byte[] expected = [250, 0, 0, 255, 0, 250, 0, 255, 0, 0, 250, 255, 250, 250, 250, 255];
        string[] pictures = named
            ? ["bottom.tga", "top.tga", "named.tga", "packed.tga", "bitmap.bmp"]
            : ["00000.BIN", "00001.BIN", "00002.BIN", "00003.BIN", "00004.BMF"];
        foreach (var name in pictures)
        {
            var node = Leaf(session.Root, name);
            Assert.Equal((AssetNodeKind.Texture, false), (node.Kind, node.IsClumpTexture));
            var frame = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<AssetImageFrame>>(
                AssetImageDecoding.TryDecodeFrames(session, node)));
            Assert.Equal((2, 2), (frame.Width, frame.Height));
            Assert.Equal(expected, frame.Rgba);
        }

        Assert.All((string[])["00005.BIN", "00006.BMG"],
            name => Assert.Equal(AssetNodeKind.Raw, Leaf(session.Root, name).Kind));
        Assert.Equal(named ? AssetNodeKind.Text : AssetNodeKind.Raw,
            Leaf(session.Root, named ? "text.ini" : "00007.BIN").Kind);
        Assert.Equal("embedded (TGA)", SpriteRenderPipeline.Decode(path, pictures[0]).PaletteSource);

        // The same bytes under the same name in no .grp are not read: nothing says they are the build's.
        using var loose = new MemoryGameFileSystem(@"C:\fixture\data", ("00000.BIN", Tga(2, 2, 2, 24, 0, upsideDown)));
        var unread = Assert.Single(AssetTreeBuilder.Build(loose, "fixture", AssetTreeBuilder.HeadReader(loose), token)
            .Children);
        Assert.Equal((AssetNodeKind.Raw, 0), (unread.Kind, loose.Reads));
    }

    /// <summary>
    ///     A model's two groups, in the viewer's frame: the stored (1, 2, 3) is (10, 30, 20) there, the source
    ///     form being a tenth as large as the game draws it, and the last two corners trade places, so the face keeps
    ///     its normal. The picture lies in another archive. The shader doubles
    ///     the product: a group whose colors stay at or under half carries that in them, a brighter one in the picture
    ///     (by twice its brightest channel) with its colors at full range. Both are opaque, so no alpha is kept.
    /// </summary>
    [Fact]
    public void AModel_WearsThePictureItsGroupNames()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Build([
            ("Critters", "CR_Test", 100, Model(
                new Group("Dim", "BASE_2X", "OPAQUE", "CR_Test_LG.tga", new Vector4(0.25f, 0.5f, 0f, 0.5f)),
                new Group("Bright", "BASE_2X", "OPAQUE", "cr_test_lg.TGA", new Vector4(0.8f, 0.4f, 0f, 1f), 2))),
            ("Tiles", "CR_Test_LG", 200, Tga(2, 1, 1, 32, 8, [30, 60, 100, 40]))
        ], "Critters");

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var node = Leaf(session.Root, "CR_Test.b3d");
        Assert.Equal(AssetNodeKind.Model, node.Kind);
        Assert.True(ClassicMeshPreviewSource.CanPreview(session, node));
        var scene = Assert.IsType<BethesdaViewerScene>(ClassicMeshPreviewSource.TryLoad(session, node, token));

        Assert.Equal(["texture CR_Test_LG.tga of Tiles.grp"], scene.SourceNotes);
        Assert.Equal(2, scene.MeshParts.Count);
        var dim = scene.MeshParts[0].Submesh;
        Assert.Equal([0f, 0f, 0f, 10f, 30f, 20f, 0f, 10f, 0f], dim.Positions);
        Assert.Equal([(ushort)0, 2, 1], dim.Triangles);
        Assert.Equal([0f, 0f, 1f], dim.Normals![..3]);
        Assert.Equal([0f, 0f, 0.5f, 0.25f, 1f, 1f], dim.UVs!);
        Assert.Equal(new byte[] { 128, 255, 0, 255 }, dim.VertexColors![..4]);
        Assert.Equal(new byte[] { 100, 60, 30, 255 }, Pixels(scene, dim));
        Assert.Equal((false, false, false, true),
            (dim.HasAlphaBlend, dim.HasAlphaTest, dim.IsDoubleSided, dim.UseVertexColors));

        var bright = scene.MeshParts[1].Submesh;
        Assert.Equal(new byte[] { 255, 128, 0, 255 }, bright.VertexColors![..4]);
        Assert.Equal(new byte[] { 160, 96, 48, 255 }, Pixels(scene, bright));
        Assert.True(bright.IsDoubleSided);

        // The tile is the same scene, and its stored key follows the vertex colors.
        Assert.True(ClassicMeshThumbnailSource.IsCandidate(node));
        var tile = ClassicMeshThumbnailSource.Prepare(session, node, token);
        Assert.Equal(ClassicMeshTileOutcome.Prepared, tile.Outcome);
        var digest = ClassicMeshThumbnailSource.SceneDigest(tile.Scene!);
        Assert.Equal(ClassicMeshThumbnailSource.SceneDigest(scene), digest);
        dim.VertexColors[0]--;
        Assert.NotEqual(digest, ClassicMeshThumbnailSource.SceneDigest(scene));
    }

    /// <summary>
    ///     What each shader name and blend state makes of the alpha: the pass it is drawn in, and whose alpha is read.
    /// </summary>
    /// <param name="shader">The shader name.</param>
    /// <param name="blend">The blend state.</param>
    /// <param name="drawn">What is expected: solid, test, mix or add.</param>
    /// <param name="pictureAlpha">The picture's alpha as it is bound: 200 when the shader reads it.</param>
    /// <param name="vertexAlpha">The vertex alpha as it is bound: 51 when the shader reads it.</param>
    [Theory]
    [InlineData("BASE_2X", "OPAQUE", "solid", 255, 255)]
    [InlineData("BASE_VERTEX_ALPHA_2X", "OPAQUE", "test", 255, 51)]
    [InlineData("BASE_IMAGE_ALPHA_2X", "OPAQUE", "test", 200, 255)]
    [InlineData("SK_BASE_LM_IMAGE_VERTEX_ALPHA_2X", "OPAQUE", "test", 200, 51)]
    [InlineData("SK_BASE_LM_VERTEX_ALPHA_2X", "ALPHABLEND", "mix", 255, 51)]
    [InlineData("BASE_IMAGE_ALPHA_2X", "ADD", "add", 200, 255)]
    [InlineData("SK_BASE_LM_2X", "ALPHABLEND", "mix", 255, 51)]
    public void TheShaderName_DecidesTheAlpha(string shader, string blend, string drawn, int pictureAlpha,
        int vertexAlpha)
    {
        ArgumentNullException.ThrowIfNull(shader);
        var scene = Load(Model(new Group("G", shader, blend, "T.tga", new Vector4(0.5f, 0.5f, 0.5f, 0.2f))),
            ("Critters", "T", 200, Tga(2, 1, 1, 32, 8, [10, 20, 30, 200])));
        var part = Assert.Single(scene.MeshParts).Submesh;

        Assert.Equal(drawn is "mix" or "add", part.HasAlphaBlend);
        Assert.Equal(drawn == "test", part.HasAlphaTest);
        Assert.Equal((6, drawn == "add" ? 0 : 7), (part.SrcBlendMode, (int)part.DstBlendMode));
        Assert.Equal((4, 127), (part.AlphaTestFunction, (int)part.AlphaTestThreshold));
        Assert.Equal(pictureAlpha, Pixels(scene, part)[3]);
        Assert.Equal(vertexAlpha, part.VertexColors![3]);
        Assert.Equal(shader.Contains("_LM", StringComparison.Ordinal),
            scene.SourceNotes.Contains(VanBurenMeshPreview.LevelLightNote));
    }

    /// <summary>
    ///     A model says what it lacks: a picture the build does not hold (the doubling then stays in the colors), a
    ///     group the game never draws, and no <c>resource.rht</c> at all. A group that samples no texture asks for
    ///     none.
    /// </summary>
    [Fact]
    public void AModel_SaysWhatItLacks()
    {
        var color = new Vector4(0.75f, 0.25f, 0.5f, 1f);
        var lost = Load(Model(new Group("A", "BASE_2X", "OPAQUE", "Gone.tga", color),
            new Group("B", "INVISIBLE", "OPAQUE", null, color),
            new Group("C", "NO_TEXTURE", "OPAQUE", null, color)));
        Assert.Equal([
            "untextured: the model names texture Gone, which this build does not hold",
            "1 of 3 parts not drawn: the game never shows them"
        ], lost.SourceNotes);
        Assert.All(lost.MeshParts, static part => Assert.Null(part.Submesh.DiffuseTexturePath));
        Assert.Equal(new byte[] { 255, 128, 255, 255 }, lost.MeshParts[0].Submesh.VertexColors![..4]);
        Assert.Equal(new byte[] { 191, 64, 128, 255 }, lost.MeshParts[1].Submesh.VertexColors![..4]);

        File.Delete(Path.Combine(_folder, "resource.rht"));
        var bare = Open(Model(new Group("A", "BASE_2X", "OPAQUE", "Gone.tga", color)), "Bare");
        Assert.Equal([VanBurenModelPictures.NoIndexNote], bare.SourceNotes);

        // Nothing drawn is no scene, and the tile gives the reason.
        var path = Path.Combine(_folder, "data", "Hidden.grp");
        File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive(
            [Model(new Group("B", "INVISIBLE", "OPAQUE", null, color))]));
        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken);
        var tile = ClassicMeshThumbnailSource.Prepare(session, Leaf(session.Root, "00000.B3D"),
            TestContext.Current.CancellationToken);
        Assert.Equal((ClassicMeshTileOutcome.Failed, "00000.B3D: the game draws none of this model's 1 parts."),
            (tile.Outcome, tile.Detail));
    }

    /// <summary>
    ///     The models made for a person hold coordinates of the picture that the game joins of everything worn; each
    ///     group gets its own picture's instead, here the cells of hair and skin. ⚠ Near misses that stay as stored: a
    ///     name in another case or of another creature, and a person's model with one group in no cell.
    /// </summary>
    /// <param name="model">The model's name.</param>
    /// <param name="right">The right edge of the hair's triangle.</param>
    /// <param name="own">Whether the coordinates become the picture's own.</param>
    [Theory]
    [InlineData("HumMNor_HaiTest", 0.625f, true)]
    [InlineData("HumFLrg_HaiTest", 0.625f, true)]
    [InlineData("hummnor_HaiTest", 0.625f, false)]
    [InlineData("CR_HumMTest", 0.625f, false)]
    [InlineData("HumMNor_HaiTest", 0.63f, false)]
    public void APersonsCoordinates_AddressTheJoinedPicture(string model, float right, bool own)
    {
        Vector2[] hair = [new(0.5f, 0.25f), new(0.53125f, 0.3125f), new(right, 0.375f)];
        Vector2[] skin = [new(0, 0), new(0.25f, 0.125f), new(0.5f, 0.5f)];
        var color = new Vector4(0.5f, 0.5f, 0.5f, 1f);
        Build([
            ("Critters", model, 100, Model(new Group("Hair", "BASE_2X", "OPAQUE", "H.tga", color, 0, hair),
                new Group("Skin", "BASE_2X", "OPAQUE", "S.tga", color, 0, skin))),
            ("Critters", "H", 200, Tga(2, 1, 1, 24, 0, [10, 20, 30])),
            ("Critters", "S", 200, Tga(2, 1, 1, 24, 0, [40, 50, 60]))
        ], "Critters");

        var parts = Open(null, "Critters").MeshParts;

        Assert.Equal(own ? [0f, 0f, 0.25f, 0.5f, 1f, 1f] : [0.5f, 0.25f, 0.53125f, 0.3125f, right, 0.375f],
            parts[0].Submesh.UVs!);
        Assert.Equal(own ? [0f, 0f, 0.5f, 0.25f, 1f, 1f] : [0f, 0f, 0.25f, 0.125f, 0.5f, 0.5f],
            parts[1].Submesh.UVs!);
    }

    /// <summary>
    ///     A GLB holds what the preview draws: the picture a group names with the doubling in it, the alpha as a
    ///     cutoff or as a blend, the vertex colors linear, a person's own coordinates, and no group that the game never
    ///     shows. Without <c>resource.rht</c> it has no picture and says why.
    /// </summary>
    [Fact]
    public void AGlb_HoldsWhatIsDrawn()
    {
        var color = new Vector4(1f, 0.5f, 0f, 0.2f);
        Vector2[] beard = [new(0.5f, 0.375f), new(0.5625f, 0.375f), new(0.5625f, 0.4375f)];
        var payload = Model(new Group("Cut", "BASE_IMAGE_ALPHA_2X", "OPAQUE", "T.tga", color, 0, beard),
            new Group("Fade", "BASE_VERTEX_ALPHA_2X", "ALPHABLEND", "T.tga", color, 0, beard),
            new Group("Glow", "BASE_IMAGE_ALPHA_2X", "ADD", "T.tga", color, 0, beard),
            new Group("Solid", "NO_TEXTURE", "OPAQUE", null, color, 0, beard),
            new Group("Never", "INVISIBLE", "OPAQUE", null, color, 0, beard));
        var path = Build([
            ("Critters", "HumMNor_BeaTest", 100, payload),
            ("Critters", "T", 200, Tga(2, 1, 1, 32, 8, [30, 60, 100, 200]))
        ], "Critters");
        var file = VanBurenB3DFile.Parse(payload, "Critters.grp/HumMNor_BeaTest.b3d");
        var output = Path.Combine(_folder, "out", "beard.glb");

        Assert.Equal(["texture T.tga of Critters.grp"],
            VanBurenB3DGlbExporter.Write(file, output, VanBurenModelTextures.TryLoadBeside(path)));

        var primitives = Assert.Single(ModelRoot.Load(output).LogicalMeshes).Primitives;
        Assert.Equal(["T.tga MASK", "T.tga BLEND", "T.tga BLEND", "Solid OPAQUE"],
            primitives.Select(static primitive => $"{primitive.Material.Name} {primitive.Material.Alpha}"));
        Assert.Equal(0.5f, primitives[0].Material.AlphaCutoff);
        Assert.Equal(["OPAQUE", "ALPHABLEND", "ADD", "OPAQUE"],
            primitives.Select(static primitive => (string?)primitive.Material.Extras!["vanBurenBlend"]));

        // Twice the stored texel, its alpha kept where the shader reads it; the vertex color 0.5 is 0.2140 linear.
        Assert.Equal(new byte[] { 200, 120, 60, 200 }, Texel(primitives[0]));
        Assert.Equal(new byte[] { 200, 120, 60, 255 }, Texel(primitives[1]));
        Assert.Null(primitives[3].Material.FindChannel("BaseColor")!.Value.Texture);
        Assert.All(primitives, static primitive =>
            Assert.Equal((Vector2[])[Vector2.Zero, Vector2.One, Vector2.UnitX],
                primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array()));
        float[] alphas = [1f, 0.2f, 1f, 1f];
        for (var at = 0; at < alphas.Length; at++)
        {
            Assert.All(primitives[at].GetVertexAccessor("COLOR_0").AsVector4Array(), stored =>
                Assert.True(Vector4.Distance(new Vector4(1f, 0.2140f, 0f, alphas[at]), stored) < 0.004f, $"{stored}"));
        }

        Assert.Equal([VanBurenModelPictures.NoIndexNote], VanBurenB3DGlbExporter.Write(file, output));
        Assert.Empty(ModelRoot.Load(output).LogicalImages);
    }

    /// <summary>
    ///     One member is read without the rest of its archive, and a position past the directory or a file that is no
    ///     <c>.grp</c> is refused.
    /// </summary>
    [Fact]
    public void ReadMember_ReadsOneMember()
    {
        var path = Path.Combine(_folder, "Two.grp");
        File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive([[1, 2, 3], [4, 5]]));
        var text = Path.Combine(_folder, "note.txt");
        File.WriteAllText(text, "not an archive at all");

        Assert.Equal(new byte[] { 4, 5 }, VanBurenGrpArchive.ReadMember(path, 1));
        Assert.Throws<InvalidDataException>(() => VanBurenGrpArchive.ReadMember(path, 2));
        Assert.Throws<InvalidDataException>(() => VanBurenGrpArchive.ReadMember(text, 0));
    }

    private BethesdaViewerScene Load(byte[] model,
        params (string Group, string Name, uint Type, byte[] Payload)[] others)
    {
        Build([("Critters", "M", 100, model), .. others], "Critters");
        return Open(null, "Critters");
    }

    /// <summary>The scene of an archive's one model; a model given is written as that archive first.</summary>
    private BethesdaViewerScene Open(byte[]? model, string group)
    {
        var path = Path.Combine(_folder, "data", group + ".grp");
        if (model is not null)
        {
            File.WriteAllBytes(path, VanBurenSyntheticInstall.Archive([model]));
        }

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken);
        return Assert.IsType<BethesdaViewerScene>(ClassicMeshPreviewSource.TryLoad(session,
            Assert.Single(session.Root.Children, static node => node.Kind == AssetNodeKind.Model),
            TestContext.Current.CancellationToken));
    }

    /// <summary>Writes the archives and the <c>resource.rht</c> that names their members; returns one's path.</summary>
    private string Build((string Group, string Name, uint Type, byte[] Payload)[] members, string opened)
    {
        var data = Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
        var named = new List<(string Group, uint Index, uint Type, string Name)>();
        foreach (var group in members.GroupBy(static member => member.Group))
        {
            File.WriteAllBytes(Path.Combine(data, group.Key + ".grp"),
                VanBurenSyntheticInstall.Archive([.. group.Select(static member => member.Payload)]));
            named.AddRange(group.Select(static (member, at) => (member.Group, (uint)at, member.Type, member.Name)));
        }

        File.WriteAllBytes(Path.Combine(_folder, "resource.rht"), VanBurenSyntheticInstall.ResourceIndex(named));
        return Path.Combine(data, opened + ".grp");
    }

    private static AssetNode Leaf(AssetNode root, string name)
    {
        return Assert.Single(root.Children, node => node.Name == name);
    }

    private static byte[] Pixels(BethesdaViewerScene scene, RenderableSubmesh part)
    {
        Assert.True(scene.TryGetGeneratedTexture(part.DiffuseTexturePath!, out var texture));
        return texture!.Pixels;
    }

    /// <summary>The first pixel of the picture a material binds.</summary>
    private static byte[] Texel(MeshPrimitive primitive)
    {
        var image = primitive.Material.FindChannel("BaseColor")!.Value.Texture.PrimaryImage.Content;
        return PngImageDecoder.Decode(image.Content.Span).Pixels[..4];
    }

    /// <summary>A TGA: the 18-byte header, an image ID field and the stored pixels.</summary>
    private static byte[] Tga(byte type, ushort width, ushort height, byte depth, byte descriptor, byte[] pixels,
        byte[]? id = null)
    {
        var header = new byte[18];
        header[0] = (byte)(id?.Length ?? 0);
        header[2] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), height);
        header[16] = depth;
        header[17] = descriptor;
        return [.. header, .. id ?? [], .. pixels];
    }

    /// <summary>A 24-bit BMP with its bottom row first, each row padded to four bytes.</summary>
    private static byte[] Bitmap(byte[] rows, int width, int height)
    {
        var bytes = new byte[54 + rows.Length];
        "BM"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(34), rows.Length);
        rows.CopyTo(bytes, 54);
        return bytes;
    }

    /// <summary>
    ///     A source-form <c>B3D</c>: one triangle a group, (0, 0, 0), (1, 2, 3), (0, 0, 1), each group with its own
    ///     material and vertices of its own color.
    /// </summary>
    private static byte[] Model(params Group[] groups)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes(VanBurenB3DFile.Signature));
        foreach (var group in groups)
        {
            writer.Write((byte)7);
            Text(writer, group.Shader);
            Text(writer, group.Name);
            writer.Write(new byte[64 + 8]);
            Text(writer, group.Blend);
            Text(writer, "SILENT");
            writer.Write(0u);
            writer.Write(group.SurfaceBits);
        }

        writer.Write([0x0A, 0x0C]);
        Text(writer, "Scene Root");
        writer.Write([0x0A, 0x0C]);
        Text(writer, "Model");
        writer.Write((byte)0x0F);
        Text(writer, string.Empty);
        writer.Write(groups.Length * 3);
        (Vector3 Position, Vector2 Uv)[] corners =
        [
            (Vector3.Zero, Vector2.Zero), (new Vector3(1, 2, 3), new Vector2(0.5f, 0.25f)),
            (Vector3.UnitZ, Vector2.One)
        ];
        foreach (var group in groups)
        {
            for (var corner = 0; corner < corners.Length; corner++)
            {
                var position = corners[corner].Position;
                var uv = group.Coordinates?[corner] ?? corners[corner].Uv;
                foreach (var value in (float[])
                         [
                             position.X, position.Y, position.Z, 0, 1, 0, group.Color.X, group.Color.Y, group.Color.Z,
                             group.Color.W
                         ])
                {
                    writer.Write(value);
                }

                writer.Write(1);
                writer.Write(uv.X);
                writer.Write(uv.Y);
                writer.Write(0);
            }
        }

        writer.Write(groups.Length);
        for (var at = 0; at < groups.Length; at++)
        {
            writer.Write(at);
            Text(writer, groups[at].Name);
            writer.Write(groups[at].Texture is null ? 0 : 1);
            if (groups[at].Texture is { } texture)
            {
                Text(writer, texture);
            }

            writer.Write(0);
            writer.Write((byte)201);
            writer.Write(3);
            foreach (var corner in (int[])[0, 1, 2])
            {
                writer.Write(at * 3 + corner);
            }

            writer.Write(new byte[3]);
        }

        writer.Write([0x0B, 0x0B, 0x01]);
        writer.Flush();
        return stream.ToArray();
    }

    private static void Text(BinaryWriter writer, string text)
    {
        writer.Write((ushort)text.Length);
        writer.Write(Encoding.ASCII.GetBytes(text));
    }

    /// <summary>One triangle group of <see cref="Model" />.</summary>
    private sealed record Group(string Name, string Shader, string Blend, string? Texture, Vector4 Color,
        uint SurfaceBits = 0, Vector2[]? Coordinates = null);
}

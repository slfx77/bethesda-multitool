using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The quest page's faces on synthetic sheets: every candidate drawn through ART_PAL.COL with index 0 transparent
///     and scaled by whole pixels, the sheets a source does not give named instead of drawn, the cursor the page's
///     previous and next buttons step, its English texts, and the preparation that reads the sheets beside the quest.
///     Each test carries the near miss a plausible wrong rule would pass.
/// </summary>
public sealed class DaggerfallQuestFacePicturesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A plain CIF of <paramref name="records" /> raw 2 x 1 records; record k holds indices 0 and k + 1.
    /// </summary>
    internal static byte[] Sheet(int records)
    {
        var bytes = new byte[records * 14];
        for (var record = 0; record < records; record++)
        {
            var at = record * 14;
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 4), 2);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 6), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + 10), 2);
            bytes[at + 12] = 0;
            bytes[at + 13] = (byte)(record + 1);
        }

        return bytes;
    }

    /// <summary>A Daggerfall COL palette whose entry i is (i, 2i mod 256, 3i mod 256).</summary>
    internal static byte[] PaletteFile()
    {
        var bytes = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), Palette.DaggerfallColMagic);
        for (var entry = 0; entry < Palette.EntryCount; entry++)
        {
            bytes[8 + entry * 3] = (byte)entry;
            bytes[8 + entry * 3 + 1] = (byte)(entry * 2);
            bytes[8 + entry * 3 + 2] = (byte)(entry * 3);
        }

        return bytes;
    }

    /// <summary>
    ///     One op 55 for a woman of faction 40 (20 candidates) and one for a man of faction 514 (2 candidates).
    /// </summary>
    private static IReadOnlyList<DaggerfallQuestFace> Faces()
    {
        return DaggerfallQuestFaces.Of(QuestWithFaces("TEST0060"));
    }

    private static DaggerfallQuestView QuestWithFaces(string name)
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0201, -1, 40, Hash("healer")), Npc(1, 0x0401, -1, 514, Hash("boy"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 0)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 1))
            ]
        };
        return DaggerfallQuestView.Build(DaggerfallQuestFile.Create(name, null, Build(sections)));
    }

    /// <summary>A program whose one face action (#0, op 55) adds the face of P0, a woman of faction 40.</summary>
    private static byte[] WomanProgram()
    {
        return Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0201, -1, 40, Hash("healer"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 0))]
        });
    }

    private static Func<string, int, byte[]?> Reader(Dictionary<string, byte[]> files, List<string>? reads = null)
    {
        return (name, limit) =>
        {
            reads?.Add(name);
            return files.TryGetValue(name, out var bytes) && bytes.Length <= limit ? bytes : null;
        };
    }

    private static Dictionary<string, byte[]> Files(params string[] sheets)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["ART_PAL.COL"] = PaletteFile()
        };
        foreach (var sheet in sheets)
        {
            files[sheet] = sheet == "KIDS00I0.CIF" ? Sheet(4) : Sheet(10);
        }

        return files;
    }

    /// <summary>
    ///     Every candidate is drawn in candidate order: FACE10I0's ten images, FACE11I0's, then KIDS00I0 records 0 and
    ///     2; each 2 x 1 record becomes 6 x 3, index 0 transparent and the other texel its palette entry as
    ///     premultiplied BGRA; a record two candidates share is one pixel array. ⛔ Near misses: unscaled pixels (2 x
    ///     1), index 0 opaque, RGBA order, KIDS00I0 record 1 (2f + r) for the boy.
    /// </summary>
    [Fact]
    public void Draw_EveryCandidate_ThroughThePalette_IndexZeroTransparent_ScaledByWholePixels()
    {
        var gallery = DaggerfallQuestFacePictures.Draw(Faces(),
            Reader(Files("FACE10I0.CIF", "FACE11I0.CIF", "KIDS00I0.CIF")), Token);

        Assert.Empty(gallery.NotDrawn);
        Assert.Equal(22, gallery.Pictures.Count);
        var first = gallery.Pictures[0];
        Assert.Equal(("FACE10I0.CIF", 0), (first.Candidate.Sheet, first.Candidate.Record));
        Assert.Equal((6, 3), (first.Width, first.Height));
        Assert.Equal(6 * 3 * 4, first.PremultipliedBgra.Length);
        // Row 1, column 2: the left texel (index 0), transparent; column 3: the right texel, entry 1 = (1, 2, 3).
        Assert.Equal(0, first.PremultipliedBgra[(6 + 2) * 4 + 3]);
        Assert.Equal<byte>([3, 2, 1, 255], first.PremultipliedBgra.AsSpan((6 + 3) * 4, 4).ToArray());
        // FACE11I0 image 9's right texel is entry 10 = (10, 20, 30).
        var last = gallery.Pictures[19];
        Assert.Equal(("FACE11I0.CIF", 9), (last.Candidate.Sheet, last.Candidate.Record));
        Assert.Equal<byte>([30, 20, 10, 255], last.PremultipliedBgra.AsSpan(5 * 4, 4).ToArray());
        Assert.Equal("KIDS00I0.CIF 0, KIDS00I0.CIF 2", string.Join(", ", gallery.Pictures.Skip(20)
            .Select(picture => picture.Candidate.Sheet + " " + picture.Candidate.Record)));

        // A second face action of the same record shares the first one's pixels.
        var twice = DaggerfallQuestFacePictures.Draw([.. Faces(), Faces()[0]],
            Reader(Files("FACE10I0.CIF", "FACE11I0.CIF", "KIDS00I0.CIF")), Token);
        Assert.Same(twice.Pictures[0].PremultipliedBgra, twice.Pictures[22].PremultipliedBgra);
    }

    /// <summary>
    ///     A sheet the source does not give leaves its candidates out and is named once; the other sheets still draw. ⛔
    ///     Near miss: a gallery that drops the whole quest, or names the sheet once per candidate.
    /// </summary>
    [Fact]
    public void Draw_ASheetTheSourceDoesNotGive_IsNamed_AndTheOthersDraw()
    {
        var gallery = DaggerfallQuestFacePictures.Draw(Faces(), Reader(Files("FACE10I0.CIF", "KIDS00I0.CIF")), Token);

        Assert.Equal<string>(["FACE11I0.CIF"], gallery.NotDrawn);
        Assert.Equal(12, gallery.Pictures.Count);
        Assert.DoesNotContain(gallery.Pictures, picture => picture.Candidate.Sheet == "FACE11I0.CIF");
    }

    /// <summary>
    ///     Without a readable ART_PAL.COL nothing is drawn and the palette is named; a quest without a face action
    ///     reads nothing at all. ⛔ Near miss: faces drawn through an invented palette, or a read per quest.
    /// </summary>
    [Fact]
    public void Draw_WithoutThePalette_DrawsNothing_AndWithoutAFaceAction_ReadsNothing()
    {
        var files = Files("FACE10I0.CIF", "FACE11I0.CIF", "KIDS00I0.CIF");
        files.Remove("ART_PAL.COL");
        var reads = new List<string>();

        var noPalette = DaggerfallQuestFacePictures.Draw(Faces(), Reader(files), Token);
        var noFaces = DaggerfallQuestFacePictures.Draw([], Reader(files, reads), Token);

        Assert.Empty(noPalette.Pictures);
        Assert.Equal<string>(["ART_PAL.COL"], noPalette.NotDrawn);
        Assert.Same(DaggerfallQuestFaceGallery.Empty, noFaces);
        Assert.True(noFaces.IsEmpty);
        Assert.Empty(reads);
    }

    /// <summary>
    ///     A sheet is parsed only when its record headers tile the file within the page's bounds: a 64 x 64 record
    ///     passes and a 65 x 64 one does not, nor a negative width, data past the end, a truncated header, a 65th
    ///     record or no record. ⛔ Near miss:
    ///     a bound on the file's bytes alone, which a short file declaring a huge record passes.
    /// </summary>
    [Fact]
    public void Admit_RefusesASheetOutsideThePagesBounds()
    {
        static byte[] Record(short width, short height, ushort length)
        {
            var bytes = new byte[12 + length];
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(4), width);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(6), height);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), length);
            return bytes;
        }

        Assert.True(DaggerfallQuestFacePictures.Admit(Sheet(10)));
        Assert.True(DaggerfallQuestFacePictures.Admit(Record(64, 64, 4)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Record(65, 64, 4)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Record(-1, 4, 4)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Sheet(10).AsSpan(0, 139)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Record(2, 1, 2).AsSpan(0, 13)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Sheet(1).Concat(new byte[5]).ToArray()));
        Assert.True(DaggerfallQuestFacePictures.Admit(Sheet(64)));
        Assert.False(DaggerfallQuestFacePictures.Admit(Sheet(65)));
        Assert.False(DaggerfallQuestFacePictures.Admit([]));
    }

    /// <summary>Whole-pixel scaling copies each pixel into a block. ⛔ Near miss: rows and columns swapped.</summary>
    [Fact]
    public void ScaleUp_CopiesEachPixelIntoAScaleByScaleBlock()
    {
        byte[] rgba = [1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6];

        var scaled = DaggerfallQuestFacePictures.ScaleUp(rgba, 3, 2, 2);

        Assert.Equal(6 * 4 * 4, scaled.Length);
        var firstChannel = Enumerable.Range(0, 24).Select(pixel => scaled[pixel * 4]).ToArray();
        Assert.Equal<byte>([1, 1, 2, 2, 3, 3, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 4, 4, 5, 5, 6, 6], firstChannel);
        Assert.Throws<ArgumentException>(() => DaggerfallQuestFacePictures.ScaleUp(rgba, 2, 2, 2));
    }

    /// <summary>
    ///     The cursor starts at the first face, steps both ways and wraps past either end, and its caption says whose
    ///     face, which action, sheet and image (KIDS00I0's record, which the sex and race byte choose, is called a
    ///     record), the sex and race byte, and its place counted from 1. ⛔ Near misses: a cursor that stops at the
    ///     ends, a place counted from 0 ("0 of 22"), and a KIDS00I0 record called a random image.
    /// </summary>
    [Fact]
    public void Cursor_StepsBothWays_Wraps_AndCaptionsTheFaceShown()
    {
        var catalog = new EnglishQuestCatalog();
        var cursor = new DaggerfallQuestFaceCursor(DaggerfallQuestFacePictures.Draw(Faces(),
            Reader(Files("FACE10I0.CIF", "FACE11I0.CIF", "KIDS00I0.CIF")), Token));

        Assert.True(cursor.CanStep);
        Assert.Equal("Face of P0 (action #0): FACE10I0.CIF image 0, female, race byte 0. 1 of 22.",
            cursor.Caption()!.Resolve(catalog));
        cursor.Step(-1);
        Assert.Equal(21, cursor.Index);
        Assert.Equal("Face of P1 (action #1): KIDS00I0.CIF record 2, male, race byte 1. 22 of 22.",
            cursor.Caption()!.Resolve(catalog));
        cursor.Step(1);
        Assert.Equal(0, cursor.Index);
        cursor.Step(1);
        Assert.Equal("FACE10I0.CIF", cursor.Current!.Candidate.Sheet);
        Assert.Equal(1, cursor.Current.Candidate.Record);
        Assert.Null(cursor.NotDrawn());
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     With one picture there is nowhere to step; with none, no caption and no step, only the files not drawn. ⛔
    ///     Near miss: a step on an empty gallery that divides by zero.
    /// </summary>
    [Fact]
    public void Cursor_WithOneOrNoPicture_DoesNotStep()
    {
        var catalog = new EnglishQuestCatalog();
        var full = DaggerfallQuestFacePictures.Draw(Faces(), Reader(Files("KIDS00I0.CIF")), Token);
        var one = new DaggerfallQuestFaceCursor(full with { Pictures = [full.Pictures[0]] });
        var none = new DaggerfallQuestFaceCursor(new DaggerfallQuestFaceGallery([], ["ART_PAL.COL"]));

        Assert.False(one.CanStep);
        one.Step(1);
        Assert.Equal(0, one.Index);
        Assert.False(none.CanStep);
        none.Step(-1);
        Assert.Null(none.Current);
        Assert.Null(none.Caption());
        Assert.Equal("Faces not drawn from ART_PAL.COL: no readable copy beside the quest in this source, or the " +
                     "file does not read.", none.NotDrawn()!.Resolve(catalog));
        Assert.Equal("Faces not drawn from FACE10I0.CIF, FACE11I0.CIF: no readable copy beside the quest in this " +
                     "source, or the file does not read.",
            new DaggerfallQuestFaceCursor(full).NotDrawn()!.Resolve(catalog));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     Every key the faces use is authored, dash-free and used, the strip's name and buttons and both captions (a
    ///     FACE sheet's image, the last picture's KIDS00I0 record) included.
    /// </summary>
    [Fact]
    public void EveryFacesKeyIsAuthoredAndUsed()
    {
        var catalog = new EnglishQuestCatalog();
        var cursor = new DaggerfallQuestFaceCursor(DaggerfallQuestFacePictures.Draw(Faces(),
            Reader(Files("FACE10I0.CIF", "KIDS00I0.CIF")), Token));
        var faceCaption = cursor.Caption()!;
        cursor.Step(-1);
        DocumentText[] texts =
        [
            faceCaption,
            cursor.Caption()!,
            cursor.NotDrawn()!,
            DocumentText.Resource(DaggerfallQuestFaceCursor.StripNameKey),
            DocumentText.Resource(DaggerfallQuestFaceCursor.PreviousKey),
            DocumentText.Resource(DaggerfallQuestFaceCursor.NextKey)
        ];

        Assert.All(texts, text => Assert.False(string.IsNullOrWhiteSpace(text.Resolve(catalog))));
        Assert.Empty(catalog.Missing);
        Assert.Equal(DaggerfallQuestFaceCursor.ResourceKeys.Order(StringComparer.Ordinal),
            catalog.Keys.Where(key => key.StartsWith("DaggerfallQuestFaces_", StringComparison.Ordinal)));
        Assert.All(DaggerfallQuestFaceCursor.ResourceKeys, key =>
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        });
    }

    /// <summary>
    ///     The preparation draws a quest's faces from the sheets beside it in the opening, names a sheet the source
    ///     does not give, keeps the face links of the sheets the opening's tree lists and refuses the others, and reads
    ///     no face file for a quest without a face action. ⛔ Near misses: faces drawn without reading the source (a
    ///     sheet assumed present), and a face link navigable for a sheet the tree does not list.
    /// </summary>
    [Fact]
    public async Task Preparation_DrawsTheFacesBesideTheQuest_AndTheTreeDecidesTheirLinks()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QBN", WomanProgram());
        directory.Write("A.QRC", PreviewFixture.Text("A face."u8.ToArray()));
        directory.Write("B.QBN", Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        }));
        directory.Write("B.QRC", PreviewFixture.Text("No face."u8.ToArray()));
        directory.Write("ART_PAL.COL", PaletteFile());
        directory.Write("FACE10I0.CIF", Sheet(10));
        // The fixture's session disposes it first, when the fixture goes; a second Dispose does nothing.
        using var filesystem = new LooseFileSystem(directory.Path);
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);

        var withFace = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All, Token);
        var without = await fixture.Previews.PrepareAsync(fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All, Token);

        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, withFace.Status);
        Assert.Equal(10, withFace.Faces.Pictures.Count);
        Assert.All(withFace.Faces.Pictures, picture => Assert.Equal("FACE10I0.CIF", picture.Candidate.Sheet));
        Assert.Equal<string>(["FACE11I0.CIF"], withFace.Faces.NotDrawn);
        Assert.Equal("FACE10I0.CIF", Assert.Single(withFace.Document!.Targets,
            target => target.Kind == DaggerfallQuestLinkKind.Asset).FileName);
        Assert.Equal("FACE11I0.CIF", Assert.Single(withFace.Document.Refused).FileName);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, without.Status);
        Assert.Same(DaggerfallQuestFaceGallery.Empty, without.Faces);
    }

    /// <summary>
    ///     A quest in a folder below the opening's root reads its faces from that folder, through the real file
    ///     system and the joined path: the palette and FACE10I0 beside it draw, and a FACE11I0 at the root is not
    ///     beside it, so it is named and its link refused. ⛔ Near misses: the bare name read from the root (no palette
    ///     there: nothing drawn, ART_PAL.COL named), and the name found anywhere in the tree (FACE11I0 drawn too, 20
    ///     pictures).
    /// </summary>
    [Fact]
    public async Task Preparation_OfAQuestInAFolder_ReadsTheFacesOfThatFolder()
    {
        using var directory = new PreviewDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "ARENA2"));
        directory.Write(Path.Combine("ARENA2", "A.QBN"), WomanProgram());
        directory.Write(Path.Combine("ARENA2", "A.QRC"), PreviewFixture.Text("A face."u8.ToArray()));
        directory.Write(Path.Combine("ARENA2", "ART_PAL.COL"), PaletteFile());
        directory.Write(Path.Combine("ARENA2", "FACE10I0.CIF"), Sheet(10));
        directory.Write("FACE11I0.CIF", Sheet(10));
        // The fixture's session disposes it first, when the fixture goes; a second Dispose does nothing.
        using var filesystem = new LooseFileSystem(directory.Path);
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);

        var preview = await fixture.Previews.PrepareAsync(fixture.Node(@"ARENA2\A.QRC"), DaggerfallQuestLinkPolicy.All,
            Token);

        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, preview.Status);
        Assert.Equal(10, preview.Faces.Pictures.Count);
        Assert.All(preview.Faces.Pictures, picture => Assert.Equal("FACE10I0.CIF", picture.Candidate.Sheet));
        Assert.Equal<string>(["FACE11I0.CIF"], preview.Faces.NotDrawn);
        Assert.Equal("FACE10I0.CIF", Assert.Single(preview.Document!.Targets,
            target => target.Kind == DaggerfallQuestLinkKind.Asset).FileName);
        Assert.Equal("FACE11I0.CIF", Assert.Single(preview.Document.Refused).FileName);
    }
}

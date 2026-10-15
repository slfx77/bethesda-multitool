using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     An Oblivion PSP UMD image gives the records its extracted tree gives: <c>stats</c>, <c>list</c> and <c>show</c> on
///     the image (<see cref="ClassicGameAnalyzer.LoadAsync" />, which the disc probe routes there) synthesize one record
///     per entry of the <c>GR.ARC</c> inside the image, read in place, exactly as from the tree's file.
/// </summary>
/// <remarks>
///     The pack is written by this class in the layout the game's packer used (header, 16-byte records, 32-byte aligned
///     payloads, the name table ending at EOF), in both revisions: the tagged one and the June 2006 one (no tag, offsets
///     relative to the data area). Its nine entries cover every payload kind the record source tells apart, an empty entry
///     and one too short to sniff, and a 4,700-byte filler, so the pack spans several sectors and its name table starts
///     in one sector and ends in the next.
/// </remarks>
public sealed class OblivionPspRecordSourceDiscTests : IDisposable
{
    private const int Sector = 2048;
    private const string PackPath = "PSP_GAME/USRDIR/GR.ARC";

    /// <summary>The kinds the nine entries classify as, each by its bytes or name (see <see cref="Entries" />).</summary>
    private static readonly string[] Kinds =
        ["renderware", "renderware", "jpeg", "png", "xml", "sdb", "empty", "log", "unknown"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-records-{Guid.NewGuid():N}");

    public OblivionPspRecordSourceDiscTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     ⚑ The image and the tree give the same nine records, field for field (id, signature, editor id, name, index,
    ///     offset, size, kind, the empty flag), for both pack revisions; the offsets are the pack's own (the first payload
    ///     at 192 in the tagged pack, at 160 in the June one: 20 or 16 header bytes plus nine 16-byte records, aligned only
    ///     in the tagged pack). The near miss is the record source before images: it looked for the pack under the root as
    ///     a directory, found none in an image, and gave no records.
    /// </summary>
    /// <param name="tagged">Whether the pack carries the <c>A2.0</c> tag (else it is the June 2006 revision).</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnImage_GivesTheTreesRecords(bool tagged)
    {
        var files = Install(Pack(tagged, Entries()));
        var tree = Path.Combine(_root, "tree");
        foreach (var (path, bytes) in files)
        {
            var target = Path.Combine(tree, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, bytes, TestContext.Current.CancellationToken);
        }

        var image = Path.Combine(_root, "umd.iso");
        await File.WriteAllBytesAsync(image, BosLevelSceneDiscFixture.Build(files), TestContext.Current.CancellationToken);

        var fromTree = await ClassicGameAnalyzer.LoadAsync(tree, TestContext.Current.CancellationToken);
        var fromImage = await ClassicGameAnalyzer.LoadAsync(image, TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaGame.OblivionPsp, fromImage.Records.Game);
        var expected = fromTree.Records.GenericRecords;
        var actual = fromImage.Records.GenericRecords;
        Assert.Equal(Kinds, actual.Select(static record => (string?)record.Fields["Kind"]));
        Assert.Equal(tagged ? 192L : 160L, actual[0].Fields["Offset"]);
        Assert.Equal(expected.Count, actual.Count);
        for (var index = 0; index < expected.Count; index++)
        {
            Assert.Equal((expected[index].FormId, expected[index].RecordType, expected[index].EditorId,
                    expected[index].FullName),
                (actual[index].FormId, actual[index].RecordType, actual[index].EditorId, actual[index].FullName));
            Assert.Equal(expected[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
                actual[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>An image whose tree holds no pack gives no records, as a tree without one does.</summary>
    [Fact]
    public void AnImageWithoutThePack_GivesNoRecords()
    {
        var image = Path.Combine(_root, "umd.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["PSP_GAME/PARAM.SFO"] = [0],
            ["PSP_GAME/SYSDIR/EBOOT.BIN"] = [0]
        }));
        var records = new RecordCollection();

        OblivionPspRecordSource.Populate(image, records, TestContext.Current.CancellationToken);

        Assert.Empty(records.GenericRecords);
    }

    /// <summary>
    ///     A file at the pack's path in an image that is no pack is refused as the tree's would be, naming the pack.
    /// </summary>
    [Fact]
    public void AnImageWhosePackIsNoPack_IsRefused()
    {
        var image = Path.Combine(_root, "umd.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(Install(new byte[64])));

        var refused = Assert.Throws<InvalidDataException>(() =>
            OblivionPspRecordSource.Populate(image, new RecordCollection(), TestContext.Current.CancellationToken));

        Assert.Contains("'GR.ARC' is not an Oblivion PSP GR.ARC pack", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An image the install rule refuses (Daggerfall's markers at its root) that lies inside a tree opens the tree, as
    ///     any other file in it does: the analyzer looks for an install around a refused image, so the tree's nine records
    ///     come back under the tree's root. The near misses are a refusal that ignored the install around the image (an
    ///     <see cref="InvalidOperationException" />) and the analyzer before the rule (an empty Daggerfall collection).
    /// </summary>
    [Fact]
    public async Task AnImageOfAnotherGameInsideTheTree_OpensTheTree()
    {
        var token = TestContext.Current.CancellationToken;
        var tree = Path.Combine(_root, "tree");
        foreach (var (path, bytes) in Install(Pack(true, Entries())))
        {
            var target = Path.Combine(tree, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, bytes, token);
        }

        var image = Path.Combine(tree, "DAGGER.ISO");
        await File.WriteAllBytesAsync(image, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["ARENA2/ARCH3D.BSA"] = [0],
            ["ARENA2/MAPS.BSA"] = [0]
        }), token);

        var fromTree = await ClassicGameAnalyzer.LoadAsync(tree, token);
        var fromImage = await ClassicGameAnalyzer.LoadAsync(image, token);

        Assert.Equal(BethesdaGame.OblivionPsp, fromImage.Records.Game);
        Assert.Equal(fromTree.FilePath, fromImage.FilePath);
        Assert.Equal(Kinds, fromImage.Records.GenericRecords.Select(static record => (string?)record.Fields["Kind"]));
    }

    /// <summary>A tree's files: the install markers and the pack.</summary>
    private static Dictionary<string, byte[]> Install(byte[] pack)
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PSP_GAME/PARAM.SFO"] = [0x00, 0x50, 0x53, 0x46],
            ["PSP_GAME/SYSDIR/EBOOT.BIN"] = [0x7F, 0x45, 0x4C, 0x46],
            [PackPath] = pack
        };
    }

    /// <summary>
    ///     The nine entries, in the order of <see cref="Kinds" />: RenderWare 3.6 and 3.7 chunk headers (the library id at
    ///     +8), JPEG and PNG signatures, a leading <c>&lt;</c>, a magic-less <c>.sdb</c>, an empty entry, a 5-byte
    ///     <c>.log</c> (too short to sniff, so its extension names it) and a magic-less filler with no extension. The
    ///     filler is long enough that the name table straddles a sector boundary.
    /// </summary>
    private static (string Name, byte[] Data)[] Entries()
    {
        return
        [
            ("BootSequence", RenderWare(0x1802FFFF, 28)),
            ("Rhalta_2", RenderWare(0x1C020065, 3000)),
            ("LegalScreen.jpg", [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1]),
            ("Icon.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52]),
            ("journaldata.xml", Encoding.ASCII.GetBytes("<journal></journal>")),
            ("English.sdb", Enumerable.Repeat((byte)1, 30).ToArray()),
            ("Hub_5_Demo", []),
            ("game.log", Encoding.ASCII.GetBytes("short")),
            ("Filler", Enumerable.Range(0, 4700).Select(static i => (byte)(0x30 + i % 7)).ToArray())
        ];
    }

    /// <summary>A RenderWare chunk header (type 0x16, the body's size, the library id) and a body of that size.</summary>
    private static byte[] RenderWare(uint library, int bodyLength)
    {
        var bytes = new byte[12 + bodyLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x16);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bodyLength);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), library);
        for (var i = 12; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i * 13);
        }

        return bytes;
    }

    /// <summary>
    ///     A pack in the game packer's layout: the tag when <paramref name="tagged" />, four header dwords (count, data
    ///     start, name table offset and size), 16-byte records (name offset, data offset, size, zero), 32-byte aligned
    ///     payloads in record order, then the NUL-terminated names ending at EOF. A tagged pack aligns its data area and
    ///     stores absolute offsets; the June 2006 one starts the data area at the record table's end and stores offsets
    ///     relative to it, aligned in that space.
    /// </summary>
    private static byte[] Pack(bool tagged, (string Name, byte[] Data)[] entries)
    {
        static int Align(int value) => (value + 31) & ~31;
        var headerLength = tagged ? 20 : 16;
        var tableEnd = headerLength + 16 * entries.Length;
        var dataStart = tagged ? Align(tableEnd) : tableEnd;
        var offsets = new int[entries.Length];
        var cursor = tagged ? dataStart : 0;
        for (var i = 0; i < entries.Length; i++)
        {
            offsets[i] = cursor;
            cursor = Align(cursor + entries[i].Data.Length);
        }

        var payloadEnd = tagged ? cursor : dataStart + cursor;
        var names = new List<byte>();
        var nameOffsets = new int[entries.Length];
        for (var i = 0; i < entries.Length; i++)
        {
            nameOffsets[i] = names.Count;
            names.AddRange(Encoding.Latin1.GetBytes(entries[i].Name));
            names.Add(0);
        }

        Assert.NotEqual(payloadEnd / Sector, (payloadEnd + names.Count - 1) / Sector);
        var file = new byte[payloadEnd + names.Count];
        var fields = file.AsSpan(tagged ? 4 : 0);
        if (tagged)
        {
            "A2.0"u8.CopyTo(file);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(fields, (uint)entries.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[4..], (uint)dataStart);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[8..], (uint)payloadEnd);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[12..], (uint)names.Count);
        for (var i = 0; i < entries.Length; i++)
        {
            var record = file.AsSpan(headerLength + i * 16, 16);
            BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)nameOffsets[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(record[4..], (uint)offsets[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(record[8..], (uint)entries[i].Data.Length);
            entries[i].Data.CopyTo(file, tagged ? offsets[i] : dataStart + offsets[i]);
        }

        names.CopyTo(file, payloadEnd);
        return file;
    }
}

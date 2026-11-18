using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks on the Shadowkey script records (<c>SSIM</c>): hand-built script files in a temporary application
///     directory, read through <see cref="ShadowkeyRecordSource.Populate" /> over a <see cref="LooseFileSystem" />, the
///     path every command takes, and the byte bounds through the internal build over a <see cref="MemoryGameFileSystem" />.
///     A 0-byte <c>models.idx</c> lets the source find its root where no zone is written; a zone is a <c>.zon</c> with no
///     rectangle and, where rows are wanted, a <c>.ent</c> of 72-byte rows (a u32 count; per row the entity id, a u32 at
///     +28, and the 32-byte script field at +40, cut at its NUL). Every expected value is the fixture's own literal.
/// </summary>
public sealed class ShadowkeyScriptRecordsTests : IDisposable
{
    /// <summary>Each Shadowkey record type's one FormID domain, written out here and not read from the source.</summary>
    private static readonly Dictionary<string, byte> ExpectedDomains = new(StringComparer.Ordinal)
    {
        ["SZON"] = 0x48,
        ["SENT"] = 0x49,
        ["STRG"] = 0x4A,
        ["SSUR"] = 0x4A,
        ["SMSH"] = 0x4B,
        ["SSPR"] = 0x4B,
        ["STXT"] = 0x78,
        ["SSIM"] = 0x76
    };

    /// <summary>Every field a script record may hold; none comes from the Simkin reader.</summary>
    private static readonly HashSet<string> ReaderFreeFields = new(StringComparer.Ordinal)
    {
        "File",
        "Folder",
        "Bytes",
        "LineEndings",
        "PlacementsLoading",
        "ZonesLoading",
        "OtherSpellings",
        "Source",
        "SourceOmitted"
    };

    /// <summary>The fields of a script that a placement loads, in order.</summary>
    private static readonly string[] LoadedScriptFields =
        ["File", "Folder", "Bytes", "LineEndings", "PlacementsLoading", "ZonesLoading", "Source"];

    /// <summary>The fields of a script no placement loads, in order.</summary>
    private static readonly string[] UnloadedScriptFields =
        ["File", "Folder", "Bytes", "LineEndings", "PlacementsLoading", "Source"];

    /// <summary>The later spellings handed to the build in <see cref="OtherSpellingsAreNamedOnTheKeptRecord" />.</summary>
    private static readonly string[] TwoOtherSpellings = [@"MONSTERS\goblin.s", @"monsters\goblin.s"];

    /// <summary>The record types of a zone, a one-entry string table and one script, in the order the source emits them.</summary>
    private static readonly string[] ZoneThenStringThenScript = ["SZON", "STXT", "SSIM"];

    /// <summary>The files of <see cref="SourcesPastTheTotalBoundAreNamedNotCut" /> from the one that passes the bound on.</summary>
    private static readonly string[] PastTheTotalBound = ["c.s", "d.s"];

    /// <summary>A hand-made script file with no other spelling.</summary>
    private static readonly string[] NoSpellings = [];

    /// <summary>No zone loads anything in the direct builds.</summary>
    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-scripts-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyScriptRecordsTests()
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
            // A leftover temp directory is not a test failure.
        }
    }

    /// <summary>
    ///     <c>Azra.s</c> and <c>monsters\Goblin.s</c> give two records: FormID 0x76 and the 24-bit hash of the key, composed
    ///     here from the hash primitive; EditorIDs <c>azra_s</c> and <c>monsters_goblin_s</c>; File as spelled, Folder
    ///     <c>(root)</c> and <c>monsters</c>; FULL name the File. Catches: the EditorID without the extension (<c>azra</c>,
    ///     a zone's and a mesh's EditorID on retail); the EditorID in the file's case (<c>Azra_s</c>); another domain.
    /// </summary>
    [Fact]
    public void EveryScriptFileBecomesOneRecordKeyedByItsNormalizedPath()
    {
        WriteRootMarker();
        Write("Azra.s", "{ }"u8.ToArray());
        Write(@"monsters\Goblin.s", "{ }"u8.ToArray());

        var scripts = Scripts(Populate());

        Assert.Equal(2, scripts.Count);
        var azra = ByFile(scripts, "Azra.s");
        Assert.Equal((0x76u << 24) | ClassicNameHash.Of("azra.s", 24), azra.FormId);
        Assert.Equal("azra_s", azra.EditorId);
        Assert.Equal("Azra.s", azra.FullName);
        Assert.Equal("(root)", azra.Fields["Folder"]);

        var goblin = ByFile(scripts, @"monsters\Goblin.s");
        Assert.Equal((0x76u << 24) | ClassicNameHash.Of(@"monsters\goblin.s", 24), goblin.FormId);
        Assert.Equal("monsters_goblin_s", goblin.EditorId);
        Assert.Equal(@"monsters\Goblin.s", goblin.FullName);
        Assert.Equal("monsters", goblin.Fields["Folder"]);
        Assert.All(scripts, r => Assert.Equal(ShadowkeyRecordSource.ScriptRecordType, r.RecordType));
    }

    /// <summary>
    ///     <c>b.s</c> alone, then with <c>a.s</c> and <c>z\c.s</c> beside it: its FormID and EditorID do not move.
    ///     Catches: an index by position.
    /// </summary>
    [Fact]
    public void IdentityDoesNotDependOnOtherScripts()
    {
        WriteRootMarker();
        Write("b.s", "x"u8.ToArray());
        var alone = ByFile(Scripts(Populate()), "b.s");

        Write("a.s", "y"u8.ToArray());
        Write(@"z\c.s", "z"u8.ToArray());
        var scripts = Scripts(Populate());
        var together = ByFile(scripts, "b.s");

        Assert.Equal(3, scripts.Count);
        Assert.Equal(alone.FormId, together.FormId);
        Assert.Equal(alone.EditorId, together.EditorId);
        Assert.Equal("z", ByFile(scripts, @"z\c.s").Fields["Folder"]);
    }

    /// <summary>
    ///     A file of the 256 byte values, then CR, LF and CR LF: the source, encoded back as Latin-1, is the file's bytes;
    ///     its length and <c>Bytes</c> are 260, and the character of byte 0x80 is U+0080. Catches: UTF-8 decoding (0x80 to
    ///     0xFF become U+FFFD); a line end converted; stopping at 0x00; trimming.
    /// </summary>
    [Fact]
    public void TheSourceKeepsEveryByteAsLatin1()
    {
        WriteRootMarker();
        var bytes = new byte[260];
        for (var i = 0; i < 256; i++)
        {
            bytes[i] = (byte)i;
        }

        bytes[256] = 0x0D;
        bytes[257] = 0x0A;
        bytes[258] = 0x0D;
        bytes[259] = 0x0A;
        Write("all.s", bytes);

        var record = Assert.Single(Scripts(Populate()));
        var source = Assert.IsType<string>(record.Fields["Source"]);

        Assert.Equal(260, source.Length);
        Assert.Equal(bytes, Encoding.Latin1.GetBytes(source));
        Assert.Equal((char)0x80, source[0x80]);
        Assert.Equal(260L, record.Fields["Bytes"]);
        Assert.False(record.Fields.ContainsKey("SourceOmitted"));
    }

    /// <summary>
    ///     A 0-byte <c>empty.s</c> has a record: Bytes 0, LineEndings "none", Source the empty string. Catches: skipping
    ///     an empty file; a null or absent Source for it.
    /// </summary>
    [Fact]
    public void AZeroByteScriptStillHasARecord()
    {
        WriteRootMarker();
        Write("empty.s", []);

        var record = Assert.Single(Scripts(Populate()));

        Assert.Equal("empty.s", record.Fields["File"]);
        Assert.Equal(0L, record.Fields["Bytes"]);
        Assert.Equal("none", record.Fields["LineEndings"]);
        Assert.Equal("", record.Fields["Source"]);
    }

    /// <summary>
    ///     The line ends on the bytes: a CR LF pair is one CR LF, another CR a lone CR, another LF a lone LF; the kinds in
    ///     the order CR LF, CR, LF. Catches: CR and LF counted apart (a CR LF file becomes mixed); a CR LF counted as a
    ///     lone CR too; the kinds in another order.
    /// </summary>
    [Theory]
    [InlineData("a\r\nb\r\n", "CR LF only")]
    [InlineData("a\rb\r", "CR only")]
    [InlineData("a\nb\n", "LF only")]
    [InlineData("a\r\nb\rc", "mixed: CR LF 1, CR 1")]
    [InlineData("a\r\r\n", "mixed: CR LF 1, CR 1")]
    [InlineData("a\n\r", "mixed: CR 1, LF 1")]
    [InlineData("a\r\nb\rc\nd\r\n", "mixed: CR LF 2, CR 1, LF 1")]
    [InlineData("abc", "none")]
    [InlineData("", "none")]
    public void LineEndingsAreClassifiedOnTheBytes(string text, string expected)
    {
        Assert.Equal(expected, ShadowkeyScriptRecords.DescribeLineEndings(Encoding.ASCII.GetBytes(text)));
    }

    /// <summary>
    ///     <c>monsters\goblin.s</c> and <c>unused.s</c>. Zone alpha's rows: (10, <c>Monsters\Goblin.s</c>) and (10,
    ///     <c>monsters/goblin.s</c>) count; (1, ...), (0, ...) and (0xFFFFFFFF, ...) create no entity that loads it (ids
    ///     read signed, above 1); (10, <c>monsters\goblin</c>) fails the rule; (10, <c>teleporter.s</c>) names no file.
    ///     Zone beta: (20, <c>MONSTERS\GOBLIN.S</c>). So PlacementsLoading 3 and ZonesLoading "alpha 2, beta 1";
    ///     <c>unused.s</c> 0 with no ZonesLoading; no record for teleporter.s. Catches: case- or separator-sensitive keys
    ///     (fewer than 3); counting ids 1, 0 or 0xFFFFFFFF (an unsigned compare gives 4); a record for a field with no
    ///     file; zones joined in another order. Cannot catch: a row rule that skips the load test, since a field that
    ///     fails it normalizes to a key no listed file has (the listing applies the same test).
    /// </summary>
    [Fact]
    public void CreatedRowsThatLoadAScriptAreCountedPerZone()
    {
        Write(@"monsters\goblin.s", "{ }"u8.ToArray());
        Write("unused.s", "{ }"u8.ToArray());
        WriteZone("alpha", Ent(
            Row(10, @"Monsters\Goblin.s"),
            Row(10, "monsters/goblin.s"),
            Row(1, @"monsters\goblin.s"),
            Row(0, @"monsters\goblin.s"),
            Row(0xFFFFFFFF, @"monsters\goblin.s"),
            Row(10, @"monsters\goblin"),
            Row(10, "teleporter.s")));
        WriteZone("beta", Ent(Row(20, @"MONSTERS\GOBLIN.S")));

        var scripts = Scripts(Populate());

        Assert.Equal(2, scripts.Count);
        var goblin = ByFile(scripts, @"monsters\goblin.s");
        Assert.Equal(3, goblin.Fields["PlacementsLoading"]);
        Assert.Equal("alpha 2, beta 1", goblin.Fields["ZonesLoading"]);

        var unused = ByFile(scripts, "unused.s");
        Assert.Equal(0, unused.Fields["PlacementsLoading"]);
        Assert.False(unused.Fields.ContainsKey("ZonesLoading"));
    }

    /// <summary>
    ///     Under a byte bound of 4, a 5-byte <c>big.s</c> keeps its record with Bytes 5 (the listed size), no Source and
    ///     no LineEndings, and SourceOmitted names the size and the bound; a 4-byte <c>edge.s</c> keeps its source.
    ///     Catches: dropping the record; a truncated source; the bound compared with >= instead of >.
    /// </summary>
    [Fact]
    public void AScriptPastTheByteBoundKeepsItsRecordWithoutItsSource()
    {
        using var install = new MemoryGameFileSystem("test", ("big.s", "12345"u8.ToArray()), ("edge.s", "1234"u8.ToArray()));
        var token = TestContext.Current.CancellationToken;
        var scripts = ShadowkeyScriptInventory.List(install, "", token);

        var records = ShadowkeyScriptRecords.Build(install, scripts, NoRows, 4, ShadowkeyScriptRecords.MaximumSourceBytes,
            token);

        var big = ByFile(records, "big.s");
        Assert.Equal(5L, big.Fields["Bytes"]);
        Assert.False(big.Fields.ContainsKey("Source"));
        Assert.False(big.Fields.ContainsKey("LineEndings"));
        Assert.Equal("the install lists the file at 5 bytes, more than the 4 bytes a script record keeps",
            big.Fields["SourceOmitted"]);

        var edge = ByFile(records, "edge.s");
        Assert.Equal("1234", edge.Fields["Source"]);
        Assert.False(edge.Fields.ContainsKey("SourceOmitted"));
    }

    /// <summary>
    ///     Two files the bounded read refuses: <c>gone.s</c> is listed (3 bytes) and absent; <c>short.s</c> is listed at
    ///     2 bytes, holds 5, and the byte bound is 4, so the size check passes and the read does not. Each keeps its record
    ///     with Bytes the listed size, no LineEndings, no Source and SourceOmitted "the file did not read". Catches: a null
    ///     read turned into an empty Source; a dropped record; a missing file that throws.
    /// </summary>
    [Fact]
    public void AFileThatDoesNotReadKeepsItsRecordAndSaysSo()
    {
        var token = TestContext.Current.CancellationToken;
        using var empty = new MemoryGameFileSystem("test");
        ShadowkeyScriptFile[] gone = [new("gone.s", "gone.s", "gone.s", 3, NoSpellings)];
        var absent = Assert.Single(ShadowkeyScriptRecords.Build(empty, gone, NoRows, token));

        using var install = new MemoryGameFileSystem("test", ("short.s", "12345"u8.ToArray()));
        ShadowkeyScriptFile[] understated = [new("short.s", "short.s", "short.s", 2, NoSpellings)];
        var refused = Assert.Single(ShadowkeyScriptRecords.Build(
            install, understated, NoRows, 4, ShadowkeyScriptRecords.MaximumSourceBytes, token));

        Assert.Equal(3L, absent.Fields["Bytes"]);
        Assert.Equal(2L, refused.Fields["Bytes"]);
        foreach (var record in new[] { absent, refused })
        {
            Assert.False(record.Fields.ContainsKey("LineEndings"));
            Assert.False(record.Fields.ContainsKey("Source"));
            Assert.Equal("the file did not read", record.Fields["SourceOmitted"]);
        }
    }

    /// <summary>
    ///     A cancelled token stops the build of one readable script with <see cref="OperationCanceledException" />.
    ///     Catches: a build that never checks its token.
    /// </summary>
    [Fact]
    public void ACancelledTokenStopsTheBuild()
    {
        using var install = new MemoryGameFileSystem("test", ("a.s", "{ }"u8.ToArray()));
        ShadowkeyScriptFile[] scripts = [new("a.s", "a.s", "a.s", 3, NoSpellings)];
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => ShadowkeyScriptRecords.Build(install, scripts, NoRows, cancelled.Token));
    }

    /// <summary>
    ///     Under a total bound of 10, four files in key order: <c>a.s</c>, <c>b.s</c> and <c>c.s</c> of 4 bytes and a
    ///     0-byte <c>d.s</c>. a and b keep their sources (8 bytes); c would pass the bound, so c and every later record,
    ///     d too, name the bound; all four keep Bytes and LineEndings. Catches: a partial source; another order; d's
    ///     empty source kept after the bound was passed.
    /// </summary>
    [Fact]
    public void SourcesPastTheTotalBoundAreNamedNotCut()
    {
        using var install = new MemoryGameFileSystem(
            "test",
            ("c.s", "cccc"u8.ToArray()),
            ("a.s", "aaaa"u8.ToArray()),
            ("d.s", Array.Empty<byte>()),
            ("b.s", "bbbb"u8.ToArray()));
        var token = TestContext.Current.CancellationToken;
        var scripts = ShadowkeyScriptInventory.List(install, "", token);

        var records = ShadowkeyScriptRecords.Build(
            install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes, 10, token);

        Assert.Equal(4, records.Count);
        Assert.Equal("a.s", records[0].Fields["File"]);
        Assert.Equal("aaaa", ByFile(records, "a.s").Fields["Source"]);
        Assert.Equal("bbbb", ByFile(records, "b.s").Fields["Source"]);
        foreach (var file in PastTheTotalBound)
        {
            var record = ByFile(records, file);
            Assert.False(record.Fields.ContainsKey("Source"));
            Assert.Equal("the install's script sources pass the 10 bytes the records keep together",
                record.Fields["SourceOmitted"]);
        }

        Assert.Equal(4L, ByFile(records, "c.s").Fields["Bytes"]);
        Assert.Equal("none", ByFile(records, "d.s").Fields["LineEndings"]);
    }

    /// <summary>
    ///     A script file handed to the build with two later spellings: its record names them, joined by ", ", and has no
    ///     record of their own. Catches: the spellings dropped; each its own record.
    /// </summary>
    [Fact]
    public void OtherSpellingsAreNamedOnTheKeptRecord()
    {
        using var install = new MemoryGameFileSystem("test", (@"Monsters\Goblin.s", "{ }"u8.ToArray()));
        ShadowkeyScriptFile[] scripts =
        [
            new(@"monsters\goblin.s", @"Monsters\Goblin.s", @"Monsters\Goblin.s", 3, TwoOtherSpellings)
        ];

        var record = Assert.Single(ShadowkeyScriptRecords.Build(
            install, scripts, NoRows, TestContext.Current.CancellationToken));

        Assert.Equal(@"MONSTERS\goblin.s, monsters\goblin.s", record.Fields["OtherSpellings"]);
        Assert.Equal("{ }", record.Fields["Source"]);
    }

    /// <summary>
    ///     A zone row loads <c>talker.s</c>; <c>quiet.s</c> is loaded by none. Every field of every script record is one
    ///     of the nine the records state, and the two records hold them in the stated order. Catches: a parse state or a
    ///     member list from the Simkin reader (review M4 point 5; a later package changes this test on purpose); another
    ///     field order.
    /// </summary>
    [Fact]
    public void ScriptRecordsHoldNoReaderField()
    {
        Write("talker.s", "{ Init [ ] { } }"u8.ToArray());
        Write("quiet.s", "{ }"u8.ToArray());
        WriteZone("alpha", Ent(Row(10, "talker.s")));

        var scripts = Scripts(Populate());

        Assert.Equal(2, scripts.Count);
        Assert.All(scripts, r => Assert.All(r.Fields.Keys, key => Assert.Contains(key, ReaderFreeFields)));
        Assert.Equal(LoadedScriptFields, ByFile(scripts, "talker.s").Fields.Keys);
        Assert.Equal(UnloadedScriptFields, ByFile(scripts, "quiet.s").Fields.Keys);
        Assert.Equal("alpha 1", ByFile(scripts, "talker.s").Fields["ZonesLoading"]);
    }

    /// <summary>
    ///     A zone, a one-entry string table and one script: SZON, STXT, SSIM in that order, each record in its literal
    ///     domain (SSIM 0x76). Catches: a script domain of 0x71 or in 0x48 to 0x4B; a widened range; scripts emitted before
    ///     the strings or the zone.
    /// </summary>
    [Fact]
    public void ScriptRecordsSitInDomain0x76()
    {
        WriteZone("gate", null);
        Write("stringtable.eng", Table("Dead"));
        Write("gate.s", "{ }"u8.ToArray());

        var records = Populate();

        Assert.Equal(ZoneThenStringThenScript, records.Select(r => r.RecordType));
        Assert.All(records, r => Assert.Equal(ExpectedDomains[r.RecordType], ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.Equal((byte)0x76, ClassicFormIdScheme.DomainOf(Assert.Single(Scripts(records)).FormId));
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Scripts(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType).ToList();
    }

    private static GenericEsmRecord ByFile(List<GenericEsmRecord> records, string file)
    {
        return records.Single(r => (string?)r.Fields["File"] == file);
    }

    /// <summary>A 0-byte <c>models.idx</c>: the file the source finds its root by when no zone is present.</summary>
    private void WriteRootMarker()
    {
        Write("models.idx", []);
    }

    /// <summary>Writes a file below the temporary directory; a backslash in <paramref name="relative" /> is a folder.</summary>
    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>A zone: a <c>.zon</c> with no rectangle and, when given, its <c>.ent</c>.</summary>
    private void WriteZone(string stem, byte[]? ent)
    {
        Write(stem + ".zon", new byte[2]);
        if (ent is not null)
        {
            Write(stem + ".ent", ent);
        }
    }

    private static byte[] Ent(params byte[][] rows)
    {
        var bytes = new byte[4 + 72 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i].CopyTo(bytes.AsSpan(4 + i * 72));
        }

        return bytes;
    }

    /// <summary>One 72-byte <c>.ent</c> row: scale 256 at +24, the id at +28, "noname" at +32, the script at +40.</summary>
    private static byte[] Row(uint entityId, string script)
    {
        var record = new byte[72];
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(24), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(26), 0xCCCC);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), entityId);
        WriteFixedText(record.AsSpan(32, 8), "noname");
        WriteFixedText(record.AsSpan(40, 32), script);
        return record;
    }

    /// <summary>A fixed-width text field: the text, a NUL, then 0xCC fill, as the game's editor wrote them.</summary>
    private static void WriteFixedText(Span<byte> field, string text)
    {
        field.Fill(0xCC);
        var bytes = Encoding.Latin1.GetBytes(text);
        bytes.AsSpan(0, Math.Min(bytes.Length, field.Length)).CopyTo(field);
        if (bytes.Length < field.Length)
        {
            field[bytes.Length] = 0;
        }
    }

    /// <summary>A string table: a u32 count, then per entry a u32 count of UTF-16 units with the terminator and the units.</summary>
    private static byte[] Table(params string[] entries)
    {
        var bytes = new List<byte>();
        AppendUInt32(bytes, (uint)entries.Length);
        foreach (var entry in entries)
        {
            AppendUInt32(bytes, (uint)(entry.Length + 1));
            bytes.AddRange(Encoding.Unicode.GetBytes(entry));
            bytes.Add(0);
            bytes.Add(0);
        }

        return [.. bytes];
    }

    private static void AppendUInt32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }
}

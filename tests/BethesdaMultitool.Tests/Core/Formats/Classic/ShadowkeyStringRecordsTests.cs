using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks on the Shadowkey string records (<c>STXT</c>): hand-built string tables in a temporary
///     application directory, read through <see cref="ShadowkeyRecordSource.Populate" /> over a
///     <see cref="LooseFileSystem" />, the path every command takes. A table is written in the layout the reader states
///     (a u32 entry count, then per entry a u32 count of UTF-16 code units including the terminator and that many
///     little-endian units, the last 0). A 0-byte <c>models.idx</c> lets the source find its root without a zone; with no
///     <c>models.huge</c> beside it the packs are skipped. Every expected text is the fixture's own literal.
/// </summary>
public sealed class ShadowkeyStringRecordsTests : IDisposable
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
        ["SSIM"] = 0x76,
        ["SMNU"] = 0x77
    };

    /// <summary>The fields of a record whose four other languages read and differ from the English, in order.</summary>
    private static readonly string[] FourLanguageFields =
        ["Id", "Text", "TextFre", "TextGer", "TextIta", "TextSpa", "Length"];

    /// <summary>The record types of a zone with one rectangle and a two-entry table, in the order the source emits them.</summary>
    private static readonly string[] ZoneThenStrings = ["SZON", "STRG", "STXT", "STXT"];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-strings-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyStringRecordsTests()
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

    [Fact]
    public void EachEnglishEntryBecomesOneRecordKeyedByItsZeroBasedId()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table("Zero", "One", "Two"));

        var strings = Strings(Populate());

        Assert.Equal(3, strings.Count);
        AssertString(strings, 0x78000000u, "String0000", 0, "Zero");
        AssertString(strings, 0x78000001u, "String0001", 1, "One");
        AssertString(strings, 0x78000002u, "String0002", 2, "Two");
        Assert.Equal(4, ByFormId(strings, 0x78000000u).Fields["Length"]);
        Assert.Equal(3, ByFormId(strings, 0x78000002u).Fields["Length"]);
        Assert.Equal("Zero", ByFormId(strings, 0x78000000u).FullName);
    }

    [Fact]
    public void AnEmptyOrBlankEntryKeepsItsTextAndHasNoFullName()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table("", " ", "Game over "));

        var strings = Strings(Populate());

        Assert.Equal(3, strings.Count);
        var empty = ByFormId(strings, 0x78000000u);
        var blank = ByFormId(strings, 0x78000001u);
        var spaced = ByFormId(strings, 0x78000002u);
        Assert.Equal("", empty.Fields["Text"]);
        Assert.Equal(" ", blank.Fields["Text"]);
        Assert.Equal("Game over ", spaced.Fields["Text"]);
        Assert.Equal(0, empty.Fields["Length"]);
        Assert.Equal(1, blank.Fields["Length"]);
        Assert.Equal(10, spaced.Fields["Length"]);
        Assert.Null(empty.FullName);
        Assert.Null(blank.FullName);
        Assert.Equal("Game over", spaced.FullName);
    }

    [Fact]
    public void AFullNameIsTheEnglishCutAtSixtyCharacters()
    {
        WriteRootMarker();
        var text = new string('a', 61);
        Write("stringtable.eng", Table(text));

        var record = Assert.Single(Strings(Populate()));

        // ClassicRecordNaming.Summarize keeps 59 characters and appends U+2026 past 60; the stored text stays whole.
        Assert.Equal(text, record.Fields["Text"]);
        Assert.Equal(new string('a', 59) + (char)0x2026, record.FullName);
    }

    [Fact]
    public void TheOtherLanguagesStandBesideTheEnglish()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table("Dead", "Name"));
        Write("stringtable.fre", Table("Mort", "Name"));
        Write("stringtable.ger", Table("Tot", "Name"));
        Write("stringtable.ita", Table("Morto", "Nome"));
        Write("stringtable.spa", Table("Muerto", "Name"));

        var strings = Strings(Populate());

        var dead = ByFormId(strings, 0x78000000u);
        Assert.Equal("Mort", dead.Fields["TextFre"]);
        Assert.Equal("Tot", dead.Fields["TextGer"]);
        Assert.Equal("Morto", dead.Fields["TextIta"]);
        Assert.Equal("Muerto", dead.Fields["TextSpa"]);
        Assert.False(dead.Fields.ContainsKey("SameAsEnglish"));
        Assert.False(dead.Fields.ContainsKey("TextEuk"));
        Assert.Equal(FourLanguageFields, dead.Fields.Keys);

        var name = ByFormId(strings, 0x78000001u);
        Assert.Equal("Nome", name.Fields["TextIta"]);
        Assert.Equal("Name", name.Fields["TextFre"]);
        Assert.Equal("fre, ger, spa", name.Fields["SameAsEnglish"]);
    }

    [Fact]
    public void TheUkTableAppearsOnlyWhereItDiffers()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table("Dead", "Name"));
        Write("stringtable.euk", Table("Dead", "Nom UK"));

        var strings = Strings(Populate());

        var dead = ByFormId(strings, 0x78000000u);
        var name = ByFormId(strings, 0x78000001u);
        Assert.False(dead.Fields.ContainsKey("TextEuk"));
        Assert.Equal("Nom UK", name.Fields["TextEuk"]);

        // The UK table is never counted among the languages that equal the English.
        Assert.False(dead.Fields.ContainsKey("SameAsEnglish"));
        Assert.False(name.Fields.ContainsKey("SameAsEnglish"));
    }

    [Fact]
    public void AShorterTableSaysSoForItsMissingIds()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table("One", "Two", "Three"));
        Write("stringtable.fre", Table("Un"));

        var strings = Strings(Populate());

        Assert.Equal(3, strings.Count);
        Assert.Equal("Un", ByFormId(strings, 0x78000000u).Fields["TextFre"]);
        Assert.Equal("(stringtable.fre holds 1 entries; none has this id)",
            ByFormId(strings, 0x78000001u).Fields["TextFre"]);
        Assert.Equal("(stringtable.fre holds 1 entries; none has this id)",
            ByFormId(strings, 0x78000002u).Fields["TextFre"]);
        Assert.All(strings, r => Assert.False(r.Fields.ContainsKey("SameAsEnglish")));
    }

    [Fact]
    public void ATableThatDoesNotReadNeverStopsTheRecords()
    {
        Write("gate.zon", Zon());
        Write("stringtable.eng", Table("Dead", "Name"));

        // Declares 5 entries and holds 1: 4 + 4 + 2 x 4 = 16 bytes, which cannot hold 5 entries of 6 bytes or more.
        Write("stringtable.ger", TableDeclaring(5, "Tot"));

        var records = Populate();
        var strings = Strings(records);

        Assert.Single(records, r => r.RecordType == ShadowkeyRecordSource.ZoneRecordType);
        Assert.Equal(2, strings.Count);
        Assert.All(strings, r => Assert.Equal(
            "(not read: 'stringtable.ger': the header at byte 0 declares 5 entries, more than the 16-byte file can hold.)",
            r.Fields["TextGer"]));
        Assert.All(strings, r => Assert.False(r.Fields.ContainsKey("SameAsEnglish")));
    }

    [Fact]
    public void AMalformedEnglishTableStopsTheLoad()
    {
        WriteRootMarker();
        Write("stringtable.eng", TableDeclaring(3, "Dead"));

        var error = Assert.Throws<InvalidDataException>(() => Populate());

        Assert.Contains("stringtable.eng", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTheEnglishTableThereAreNoStringRecords()
    {
        WriteRootMarker();
        Write("stringtable.fre", Table("Mort", "Nom"));

        Assert.Empty(Populate());
    }

    [Fact]
    public void ACountPastSixteenBitsIsReadWhole()
    {
        WriteRootMarker();

        // 65,537 entries, each its terminator only: 4 + 65,537 x 6 = 393,226 bytes. A count read as 16 bits gives 1.
        const int count = 65537;
        var bytes = new byte[4 + count * 6];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, count);
        for (var i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 + i * 6), 1);
        }

        Assert.Equal(393226, bytes.Length);
        Write("stringtable.eng", bytes);

        var strings = Strings(Populate());

        Assert.Equal(count, strings.Count);
        var last = ByFormId(strings, 0x78010000u);
        Assert.Equal("", last.Fields["Text"]);
        Assert.Equal(65536, last.Fields["Id"]);
        Assert.Equal("String65536", last.EditorId);
        Assert.Null(last.FullName);
    }

    [Fact]
    public void AnEntryCountPastTheBoundIsRefused()
    {
        Write("stringtable.eng", Table("One", "Two", "Three"));
        using var install = new LooseFileSystem(_root);

        var error = Assert.Throws<InvalidDataException>(
            () => ShadowkeyStringRecords.Build(install, "", 2, TestContext.Current.CancellationToken));

        Assert.Contains("stringtable.eng", error.Message, StringComparison.Ordinal);
        Assert.Contains("more than the 2 ", error.Message, StringComparison.Ordinal);

        // The bound itself is admitted: three entries under a bound of three make three records.
        Assert.Equal(3, ShadowkeyStringRecords.Build(install, "", 3, TestContext.Current.CancellationToken).Count);
    }

    [Fact]
    public void StringRecordsSitInTheirOwnDomainBesideTheZone()
    {
        Write("gate.zon", Zon("door"));
        Write("stringtable.eng", Table("Dead", "Name"));

        var records = Populate();

        Assert.Single(records, r => r.RecordType == ShadowkeyRecordSource.ZoneRecordType);
        Assert.Single(records, r => r.RecordType == ShadowkeyRecordSource.TriggerRecordType);
        Assert.Equal(2, Strings(records).Count);
        Assert.Equal(4, records.Count);

        // The records the source made before keep their places; the string records come after them.
        Assert.Equal(ZoneThenStrings, records.Select(r => r.RecordType));
        Assert.All(records, r => Assert.Equal(ExpectedDomains[r.RecordType], ClassicFormIdScheme.DomainOf(r.FormId)));
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Strings(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.StringRecordType).ToList();
    }

    private static GenericEsmRecord ByFormId(List<GenericEsmRecord> records, uint formId)
    {
        return records.Single(r => r.FormId == formId);
    }

    private static void AssertString(
        List<GenericEsmRecord> strings, uint formId, string editorId, int id, string text)
    {
        var record = ByFormId(strings, formId);
        Assert.Equal(ShadowkeyRecordSource.StringRecordType, record.RecordType);
        Assert.Equal(editorId, record.EditorId);
        Assert.Equal(id, record.Fields["Id"]);
        Assert.Equal(text, record.Fields["Text"]);
    }

    /// <summary>A 0-byte <c>models.idx</c>: the file the source finds its root by when no zone is present.</summary>
    private void WriteRootMarker()
    {
        Write("models.idx", []);
    }

    private void Write(string name, byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(_root, name), bytes);
    }

    private static byte[] Table(params string[] entries)
    {
        return TableDeclaring(entries.Length, entries);
    }

    /// <summary>A string table whose header declares <paramref name="declared" /> entries and holds <paramref name="entries" />.</summary>
    private static byte[] TableDeclaring(int declared, params string[] entries)
    {
        var bytes = new List<byte>();
        AppendUInt32(bytes, (uint)declared);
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

    /// <summary>A <c>.zon</c> with one 72-byte rectangle per name (0, 0 to 1, 1), or none.</summary>
    private static byte[] Zon(params string[] names)
    {
        var bytes = new byte[2 + 72 * names.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)names.Length);
        for (var i = 0; i < names.Length; i++)
        {
            var record = bytes.AsSpan(2 + i * 72);
            BinaryPrimitives.WriteUInt16LittleEndian(record[4..], 1);
            BinaryPrimitives.WriteUInt16LittleEndian(record[6..], 1);
            Encoding.ASCII.GetBytes(names[i]).CopyTo(record[8..]);
        }

        return bytes;
    }
}

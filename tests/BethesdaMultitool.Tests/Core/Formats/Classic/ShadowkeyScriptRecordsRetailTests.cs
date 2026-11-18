using System.Globalization;
using System.Security.Cryptography;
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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Shadowkey script records (<c>SSIM</c>) on the retail application
///     directory, mounted through <see cref="LooseFileSystem" /> as <c>ShadowkeyRecordSourceRetailTests</c> mounts it.
///     Every expected value is a measurement by a census script that shares no code with the record source, under
///     <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>: script-files.txt (M7: sizes, line ends, SHA-256 values),
///     script-ids.txt (M3), editor-ids.txt (R1) and conversation-placements.txt (M8, whose line 2 restates the committed
///     row rule's figures of docs/formats/shadowkey-6r51-script-state-20261028.md section 1). A script is found by its
///     key, <see cref="ShadowkeyScriptFiles.Normalize" /> of its File field.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyScriptRecordsRetailTests
{
    /// <summary>The five files with no outer brace (script-files.txt lines 40 to 43 and 45); the first is 0 bytes.</summary>
    private static readonly string[] FilesWithNoOuterBrace =
    [
        @"delfhide\chest_verminbomb.s",
        @"delfhide\chest_warpaint.s",
        @"delfhide\lockeddoor_10.s",
        @"delfhide\lockeddoor_5.s",
        @"erthcave\skyrim.s"
    ];

    /// <summary>The pin files with their sizes and SHA-256 values (script-files.txt lines 9 to 14).</summary>
    private static readonly (string Key, long Bytes, string Sha256)[] PinnedFiles =
    [
        ("almatheaconvo.s", 2121, "37154ccb3ded801d7c6d25c9d930bdb8aec82f1b60b59234cdcfcb9f1693692a"),
        (@"raiders\devron_convo.s", 1548, "015ac19aaacc7155f71dd8910714c7d5170dbdd253b8eb3dfb2d2177d08da946"),
        (@"dstar_e\thief_convoasdf.s", 75, "66fab1f9b85642b8669cb385042f9160204daa76ab9168d782e40aabcc999543"),
        (@"monsters\blanden_grizzle.s", 925, "6fa4ecca66f3c57b7232272db6b0b967fe07fd93f8567ccb434db9f69147528e"),
        (@"crypt1\azra_zombie_q65.s", 709, "bdd388759b3a4cda6808d38de38eba7100ddbc2392d9f3fc41dfc9da513719bd"),
        ("options.s", 3756, "0fd518d8f7cb2d2c350864444adf67a9f8ffed6af0d53de5478219b7c66d8cf3")
    ];

    /// <summary>
    ///     One record per file of the script index: 1,535 (script-files.txt line 2), each in domain 0x76, their FormIDs
    ///     distinct (script-ids.txt line 3); 1,057,138 bytes in all (line 3); the largest crypt1\shadowkeygate.s at 21,784
    ///     and the 0-byte delfhide\chest_verminbomb.s (line 4) with LineEndings "none" and an empty Source; the five files
    ///     with no outer brace have records; every source is kept (all bytes are within both bounds). Catches: one record
    ///     per LOADED script (508); skipping empty or unparsable files; another domain.
    /// </summary>
    [Fact]
    public void TheScriptIndexBecomesOneRecordPerFile()
    {
        var scripts = Scripts(Populate());

        Assert.Equal(1535, scripts.Count);
        Assert.All(scripts, r => Assert.Equal((byte)0x76, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.Equal(1535, scripts.Select(r => r.FormId).Distinct().Count());
        Assert.Equal(1057138L, scripts.Sum(r => (long)r.Fields["Bytes"]!));

        var largest = scripts.MaxBy(r => (long)r.Fields["Bytes"]!)!;
        Assert.Equal(@"crypt1\shadowkeygate.s", KeyOf(largest));
        Assert.Equal(21784L, largest.Fields["Bytes"]);

        var empty = ByKey(scripts, @"delfhide\chest_verminbomb.s");
        Assert.Equal(0L, empty.Fields["Bytes"]);
        Assert.Equal("none", empty.Fields["LineEndings"]);
        Assert.Equal("", empty.Fields["Source"]);

        foreach (var key in FilesWithNoOuterBrace)
        {
            Assert.Equal(ShadowkeyRecordSource.ScriptRecordType, ByKey(scripts, key).RecordType);
        }

        Assert.All(scripts, r => Assert.False(r.Fields.ContainsKey("SourceOmitted")));
    }

    /// <summary>
    ///     The sources are the files' bytes unchanged: the SHA-256 of each pin file's source encoded back as Latin-1
    ///     (script-files.txt lines 9 to 14: crypt1\azra_zombie_q65.s is the ordinal-first CR-only file, options.s the one
    ///     file with a byte of 0x80 or more), and of all 1,535 sources in ordinal order of their keys (line 15); exactly one
    ///     source holds a character above U+007F, options.s's (lines 6 and 7). Catches: line ends converted (the CR-only
    ///     file's hash); UTF-8 decoding (options.s's hash: its byte would become U+FFFD, also above U+007F); any byte or
    ///     any order changed (the hash of all).
    /// </summary>
    [Fact]
    public void TheSourcesAreTheFilesBytesUnchanged()
    {
        var scripts = Scripts(Populate());

        foreach (var (key, bytes, sha256) in PinnedFiles)
        {
            var record = ByKey(scripts, key);
            Assert.Equal(bytes, (long)record.Fields["Bytes"]!);
            Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(SourceBytes(record))));
        }

        using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var record in scripts.OrderBy(KeyOf, StringComparer.Ordinal))
        {
            all.AppendData(SourceBytes(record));
        }

        Assert.Equal("9edb8343cd276190d17158b1c51b62cfe0f967e434adf05b3c7b51c1f02a7acb",
            Convert.ToHexStringLower(all.GetHashAndReset()));

        var high = Assert.Single(scripts, r => ((string)r.Fields["Source"]!).Any(c => c > (char)0x7F));
        Assert.Equal("options.s", KeyOf(high));
    }

    /// <summary>
    ///     The line-end census (script-files.txt line 5): CR LF only 1,367, CR only 6, mixed 157 (each CR LF and lone CR,
    ///     no lone LF), none 5, LF only 0; crypt1\azra_zombie_q65.s is CR only (line 13). Catches: CR and LF counted apart
    ///     (1,524 would be "mixed"); a CR LF counted as a lone CR too (no file would be "CR LF only").
    /// </summary>
    [Fact]
    public void LineEndingsFollowTheMeasuredCensus()
    {
        var scripts = Scripts(Populate());
        var endings = scripts.Select(r => (string)r.Fields["LineEndings"]!).ToList();

        Assert.Equal(1367, endings.Count(e => e == "CR LF only"));
        Assert.Equal(6, endings.Count(e => e == "CR only"));
        Assert.Equal(5, endings.Count(e => e == "none"));
        Assert.DoesNotContain("LF only", endings);

        var mixed = endings.Where(e => e.StartsWith("mixed: ", StringComparison.Ordinal)).ToList();
        Assert.Equal(157, mixed.Count);
        Assert.All(mixed, e =>
        {
            var kinds = e["mixed: ".Length..].Split(", ");
            Assert.Equal(2, kinds.Length);
            Assert.StartsWith("CR LF ", kinds[0], StringComparison.Ordinal);
            Assert.StartsWith("CR ", kinds[1], StringComparison.Ordinal);
            Assert.DoesNotContain("LF", kinds[1], StringComparison.Ordinal);
        });

        Assert.Equal("CR only", ByKey(scripts, @"crypt1\azra_zombie_q65.s").Fields["LineEndings"]);
    }

    /// <summary>
    ///     The created rows that load a script, counted on the script's record: 508 records with PlacementsLoading above 0,
    ///     2,443 rows in all (conversation-placements.txt line 2; the committed figures of
    ///     docs/formats/shadowkey-6r51-script-state-20261028.md line 20; the 5 rows naming the absent teleporter.s count
    ///     nowhere). Each such record's ZonesLoading names zones of the install and its counts sum to PlacementsLoading; a
    ///     record with none has no ZonesLoading. Catches: counting entities.txt names, id 1 rows or case-sensitive keys
    ///     (the field's case differs from the file's on 1,647 loaded rows, the same document line 21). The per-zone
    ///     lists themselves are not measured: their sum is a consistency check, not a falsifier.
    /// </summary>
    [Fact]
    public void ThePlacementsThatLoadAScriptAreCountedOnItsRecord()
    {
        var records = Populate();
        var scripts = Scripts(records);
        var stems = new HashSet<string>(
            records.Where(r => r.RecordType == ShadowkeyRecordSource.ZoneRecordType).Select(r => (string)r.Fields["Stem"]!),
            StringComparer.Ordinal);

        var loaded = scripts.Where(r => (int)r.Fields["PlacementsLoading"]! > 0).ToList();
        Assert.Equal(21, stems.Count);
        Assert.Equal(508, loaded.Count);
        Assert.Equal(2443, loaded.Sum(r => (int)r.Fields["PlacementsLoading"]!));
        Assert.All(loaded, r =>
        {
            var sum = 0;
            foreach (var zone in ((string)r.Fields["ZonesLoading"]!).Split(", "))
            {
                var space = zone.LastIndexOf(' ');
                Assert.Contains(zone[..space], stems);
                sum += int.Parse(zone[(space + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
            }

            Assert.Equal((int)r.Fields["PlacementsLoading"]!, sum);
        });
        Assert.All(
            scripts.Where(r => (int)r.Fields["PlacementsLoading"]! == 0),
            r => Assert.False(r.Fields.ContainsKey("ZonesLoading")));
    }

    /// <summary>
    ///     The script EditorIDs are the keys with their extension: distinct ignoring case among themselves and equal to no
    ///     other record's EditorID ignoring case (editor-ids.txt line 41, against the 9,365 zone and pack records; the
    ///     string records' <c>String</c> and four digits end in no <c>_s</c>); <c>azra_s</c> is the record of azra.s, where
    ///     the rule without the extension would meet the zone and the mesh named azra (line 15). No key has a second
    ///     spelling (script-ids.txt line 5), so no record carries OtherSpellings. Catches: the EditorID without the
    ///     extension (26 records of the zones and packs would share one, line 14).
    /// </summary>
    [Fact]
    public void NoScriptEditorIdEqualsAnotherRecordsIgnoringCase()
    {
        var records = Populate();
        var scripts = Scripts(records);
        var others = new HashSet<string>(
            records.Where(r => r.RecordType != ShadowkeyRecordSource.ScriptRecordType && r.EditorId is not null)
                .Select(r => r.EditorId!),
            StringComparer.OrdinalIgnoreCase);

        Assert.Empty(scripts.Where(r => others.Contains(r.EditorId!)).Select(r => r.EditorId));
        Assert.Equal(scripts.Count, scripts.Select(r => r.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("azra_s", ByKey(scripts, "azra.s").EditorId);
        Assert.All(scripts, r => Assert.False(r.Fields.ContainsKey("OtherSpellings")));
    }

    private static List<GenericEsmRecord> Populate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));

        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Scripts(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType).ToList();
    }

    private static string KeyOf(GenericEsmRecord record)
    {
        return ShadowkeyScriptFiles.Normalize((string)record.Fields["File"]!);
    }

    private static GenericEsmRecord ByKey(List<GenericEsmRecord> scripts, string key)
    {
        return scripts.Single(r => KeyOf(r) == key);
    }

    private static byte[] SourceBytes(GenericEsmRecord record)
    {
        return Encoding.Latin1.GetBytes((string)record.Fields["Source"]!);
    }
}

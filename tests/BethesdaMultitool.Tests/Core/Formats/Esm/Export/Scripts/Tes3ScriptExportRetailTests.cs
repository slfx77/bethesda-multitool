using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Tests.Helpers;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Scripts;

/// <summary>
///     <c>export scripts</c> over the Morrowind masters, through the command's own selection, source description and
///     writer (<see cref="ExportScriptsCommand.ExportLoaded" />) on the shared cached parse. Every exported file is
///     compared with the SCTX bytes read by <see cref="ReadScriptsIndependently" />, a test-local walker of the TES3
///     records that never touches the tool's parser.
///     <para>
///         Pinned values were read off the files on 2026-11-17 by MW-SCRIPTS-EXPORT's bounded census
///         (measure/scpt_census.py and scpt_detail.py, outputs census-steam.txt, census-xbox.txt, detail-steam.txt):
///         <list type="bullet">
///             <item>
///                 Steam 2026-6-15: Morrowind.esm 79,837,557 bytes, HEDR 1.2, no MAST, 632 SCPT; Tribunal.esm
///                 4,565,686 bytes, HEDR 1.3, MAST Morrowind.esm, 263 SCPT; Bloodmoon.esm 9,631,798 bytes, HEDR 1.3,
///                 MAST Morrowind.esm, 336 SCPT. Every SCPT has a 52-byte SCHD, SCDT and SCTX; every SCTX is CR LF,
///                 none ends in or holds a NUL, none is empty; names are unique in each file ignoring case, none holds
///                 a character a file name cannot, none is a device name, none ends in a space or dot.
///             </item>
///             <item>
///                 Bytes above 0x7F: Morrowind.esm vampdreamScript (5,415 bytes, four 0x92, SHA-256 a1a62968...c1ae),
///                 Tribunal.esm playScript (12,991 bytes, four 0x93 and four 0x94, SHA-256 1d59d864...a88b),
///                 Bloodmoon.esm WolfDoorScript (1,611 bytes, one 0x92). Bloodmoon.esm's record 260 stores the name
///                 "begin" (its SCHD name field: "begin", a zero byte, "venRock"), SCTX 2,017 bytes.
///             </item>
///             <item>
///                 Xbox: the 2002-5-18 Morrowind.esm 631 SCPT; the Game of the Year 2003-10-21 Morrowind.esm 1,207
///                 SCPT, names unique in it ignoring case; the same shape. The GOTY playScript is 12,805 bytes
///                 (SHA-256 87387451...e9a2), another text than Steam Tribunal's.
///             </item>
///         </list>
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Tes3ScriptExportRetailTests : IDisposable
{
    private const int MaxRecords = 2_000_000;
    private static readonly DateTimeOffset CreatedUtc = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt_mw_script_export_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    ///     Each Steam master: one .txt per SCPT, every file the stored SCTX bytes, nothing skipped or renamed, the
    ///     manifest naming Morrowind with the header's version and masters. Near misses: the command as it was (0
    ///     files); text read as ASCII; a master's scripts counted from another file.
    /// </summary>
    [Theory]
    [InlineData("Morrowind.esm", 632, 1.2f, null)]
    [InlineData("Tribunal.esm", 263, 1.3f, "Morrowind.esm")]
    [InlineData("Bloodmoon.esm", 336, 1.3f, "Morrowind.esm")]
    public async Task SteamMaster_ExportsEveryScriptVerbatim(
        string fileName, int scripts, float version, string? master)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var morrowind = RealAssetPaths.Masters.Morrowind();
        Assert.SkipWhen(morrowind is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var path = Path.Combine(Path.GetDirectoryName(morrowind)!, fileName);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(fileName));

        var outDir = await ExportAndCompareAsync(path, scripts);

        using var manifest = JsonDocument.Parse(await ReadTextAsync(Path.Combine(outDir, "scripts.manifest.json")));
        var source = manifest.RootElement.GetProperty("source");
        Assert.Equal("Morrowind", source.GetProperty("game").GetString());
        Assert.Equal("little", source.GetProperty("containerEndianness").GetString());
        var plugin = source.GetProperty("plugin");
        Assert.Equal(version, plugin.GetProperty("version").GetSingle());
        string[] masters = master is null ? [] : [master];
        Assert.Equal(
            masters, plugin.GetProperty("masters").EnumerateArray().Select(item => item.GetString()!).ToArray());
    }

    /// <summary>
    ///     The scripts with bytes above 0x7F, pinned by length and hash, and Bloodmoon's script whose stored name is
    ///     "begin". Near misses: a transcoded file (UTF-8 or '?'); the name read through all 32 bytes.
    /// </summary>
    [Fact]
    public async Task TheNonAsciiScriptsAndTheStoredNameBegin_ReadAsStored()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var morrowind = RealAssetPaths.Masters.Morrowind();
        Assert.SkipWhen(morrowind is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var folder = Path.GetDirectoryName(morrowind)!;

        var vampDream = Path.Combine(await ExportAndCompareAsync(morrowind, 632), "vampdreamScript.txt");
        AssertFile(vampDream, 5_415, "a1a6296811aa4da69b812e1caef6c52e148bf341f4174aeabb76565ab611c1ae");
        Assert.Equal(4, (await ReadBytesAsync(vampDream)).Count(value => value == 0x92));

        var tribunal = Path.Combine(folder, "Tribunal.esm");
        Assert.SkipUnless(File.Exists(tribunal), RealAssetPaths.SkipMessage("Tribunal.esm"));
        var play = await ReadBytesAsync(Path.Combine(await ExportAndCompareAsync(tribunal, 263), "playScript.txt"));
        AssertBytes(play, 12_991, "1d59d864ec93a79ee43e2ec0884a332b2492f40f9298dece2a0cbe83e5c3a88b");
        Assert.Equal(4, play.Count(value => value == 0x93));
        Assert.Equal(4, play.Count(value => value == 0x94));

        var bloodmoon = Path.Combine(folder, "Bloodmoon.esm");
        Assert.SkipUnless(File.Exists(bloodmoon), RealAssetPaths.SkipMessage("Bloodmoon.esm"));
        var bloodmoonOut = await ExportAndCompareAsync(bloodmoon, 336);
        AssertFile(
            Path.Combine(bloodmoonOut, "begin.txt"),
            2_017,
            "cf543f9a2e1f9b10bd6e9b3f2142a60fc3afb27e37c610654d32c6b379b25823");
        Assert.Single(await ReadBytesAsync(Path.Combine(bloodmoonOut, "WolfDoorScript.txt")), value => value == 0x92);
    }

    /// <summary>
    ///     The two Xbox masters, the same format: 631 and 1,207 files, every one the stored SCTX bytes; the GOTY
    ///     playScript pinned by length and hash (measure/detail-goty-playscript.txt).
    /// </summary>
    [Fact]
    public async Task XboxMasters_ExportEveryScriptVerbatim()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var xbox = RealAssetPaths.Consoles.MorrowindXboxBuild();
        Assert.SkipWhen(xbox is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build"));
        await ExportAndCompareAsync(Path.Combine(xbox, "Data Files", "Morrowind.esm"), 631);

        var goty = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(goty is null, RealAssetPaths.SkipMessage("The Morrowind GOTY Xbox build"));
        var gotyOut = await ExportAndCompareAsync(Path.Combine(goty, "Data Files", "Morrowind.esm"), 1_207);

        // The GOTY master's playScript is another text than Steam Tribunal's (12,805 bytes, not 12,991).
        var play = await ReadBytesAsync(Path.Combine(gotyOut, "playScript.txt"));
        AssertBytes(play, 12_805, "87387451793509c1dcc601dbd906dae91f93da39ec057d1c1c733db06ecce9a2");
        Assert.Equal(4, play.Count(value => value == 0x93));
        Assert.Equal(4, play.Count(value => value == 0x94));
    }

    /// <summary>
    ///     Exports <paramref name="path" /> through <see cref="ExportScriptsCommand.ExportLoaded" /> and checks that it
    ///     wrote <paramref name="expectedScripts" /> files, skipped and renamed nothing, and that each file is the SCTX
    ///     the independent walker read for that name. Returns the output folder.
    /// </summary>
    private async Task<string> ExportAndCompareAsync(string path, int expectedScripts)
    {
        var stored = ReadScriptsIndependently(path);
        Assert.Equal(expectedScripts, stored.Count);

        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var outDir = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        var output = new StringWriter();
        var error = new StringWriter();
        var outcome = ExportScriptsCommand.ExportLoaded(
            loaded,
            new ExportScriptsCommand.Request { InputPath = path, OutputDirectory = outDir },
            CreateConsole(output),
            CreateConsole(error),
            CreatedUtc);

        Assert.True(outcome.ExitCode == 0, error.ToString());
        var summary = outcome.Summary;
        Assert.NotNull(summary);
        Assert.Equal(expectedScripts, summary.ScriptCount);
        Assert.Equal(expectedScripts, summary.StoredSourceFiles);
        Assert.Equal(0, summary.SkippedScripts);
        Assert.DoesNotContain(summary.Entries, entry => entry.NameAdjustments.Count > 0);
        Assert.Equal(expectedScripts + 1, Directory.GetFiles(outDir).Length);
        foreach (var (name, sctx) in stored)
        {
            Assert.Equal(sctx, await ReadBytesAsync(Path.Combine(outDir, name + ".txt")));
        }

        return outDir;
    }

    /// <summary>
    ///     Every SCPT's name (SCHD bytes 0 to 31, up to the first zero byte, Windows-1252) and SCTX bytes, read from
    ///     the file by a walk of the 16-byte TES3 record headers and 8-byte subrecord headers. Names are unique in each
    ///     master (measured), so a repeated name fails the test instead of being overwritten.
    /// </summary>
    private static Dictionary<string, byte[]> ReadScriptsIndependently(string path)
    {
        var data = File.ReadAllBytes(path);
        var scripts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        long offset = 0;
        for (var records = 0; offset + 16 <= data.Length && records < MaxRecords; records++)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)offset + 4));
            var body = data.AsSpan((int)offset + 16, (int)size);
            if (Encoding.ASCII.GetString(data, (int)offset, 4) == "SCPT")
            {
                string? name = null;
                byte[]? sctx = null;
                for (var position = 0; position + 8 <= body.Length;)
                {
                    var signature = Encoding.ASCII.GetString(body.Slice(position, 4));
                    var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(body[(position + 4)..]);
                    var sub = body.Slice(position + 8, length);
                    if (signature == "SCHD" && name is null)
                    {
                        var field = sub[..32];
                        var zero = field.IndexOf((byte)0);
                        name = encoding.GetString(zero >= 0 ? field[..zero] : field);
                    }
                    else if (signature == "SCTX" && sctx is null)
                    {
                        sctx = sub.ToArray();
                    }

                    position += 8 + length;
                }

                Assert.NotNull(name);
                Assert.NotNull(sctx);
                Assert.True(scripts.TryAdd(name, sctx), name);
            }

            offset += 16 + size;
        }

        Assert.Equal(data.Length, offset);
        return scripts;
    }

    private static void AssertFile(string path, int length, string sha256)
    {
        AssertBytes(File.ReadAllBytes(path), length, sha256);
    }

    private static void AssertBytes(byte[] bytes, int length, string sha256)
    {
        Assert.Equal(length, bytes.Length);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    private static Task<byte[]> ReadBytesAsync(string path)
    {
        return File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
    }

    private static Task<string> ReadTextAsync(string path)
    {
        return File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
    }

    private static IAnsiConsole CreateConsole(StringWriter writer)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
        });
        console.Profile.Width = 400;
        return console;
    }
}

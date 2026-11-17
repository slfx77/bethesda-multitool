using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Analysis;

/// <summary>
///     <c>diff</c> on classic installs given as FOLDERS, run as the CLI runs it (<see cref="DiffCommand.Create" />)
///     against a recording console. Each side is resolved by the resolver of <c>stats</c>, <c>list</c> and
///     <c>show</c> (CliHelpers.ResolveAnalysisInput). Before, <c>diff</c> tested <c>File.Exists</c> on each side and
///     refused a folder with "Error: File not found: &lt;folder&gt;" and exit 1; each test names what it catches.
///     <para>
///         Two synthetic installs, nothing read from game data. An Oblivion PSP tree (the files of
///         <see cref="OblivionPspStringFixtures.Install" />, the pack of <see cref="OblivionPspFixtures.Pack" />) gives
///         four records keyed by identity: the pack entries <c>Quests</c> and the United States string member (OPAK,
///         name hashes), and two keys of that member (OPST 0x70E0D3BC <c>Hub2_Malif_s1</c>, named from the
///         <c>Quests</c> payload, and OPST 0x70E7DA64 <c>Sdb_7FE7DA64</c>). A Battlespire tree (the two install
///         markers, empty, and a <c>GAMEDATA\TXT.BSA</c>) gives one BTXT record per archive entry, numbered by the
///         entry's position (BattlespireRecordSource.PositionNumberedTypes).
///     </para>
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class DiffCommandFolderTests : IDisposable
{
    private const string UsMember = "English__United_States_.sdb";

    /// <summary>The later builds' key of <c>Hub2_Malif_s1</c>; its record is 0x70E0D3BC.</summary>
    private const uint HubKey = 0x01E0D3BC;

    /// <summary>A key no stored name gives; its record is 0x70E7DA64.</summary>
    private const uint OtherKey = 0x7FE7DA64;

    /// <summary>The key one build adds; its record is 0x70000001, below the other two in key order.</summary>
    private const uint AddedKey = 0x01000001;

    /// <summary>The warning line for Battlespire's text records (Cli_DiffCommand_PositionalIds, English).</summary>
    private const string BtxtWarning =
        "BTXT records are numbered by their position in the archive: across builds they pair by position, not by " +
        "identity.";

    /// <summary>What every warning line holds, whatever its types.</summary>
    private const string WarningWords = "are numbered by their position in the archive";

    /// <summary>One text of the four records changed: the same ids, one name (FULL) different.</summary>
    private static readonly string[] OneChangedSummary =
    [
        "  File A records (filtered): 4",
        "  File B records (filtered): 4",
        "  Identical: 3",
        "  Only in A: 0",
        "  Only in B: 0",
        "  Changed: 1"
    ];

    /// <summary>One key added in the second build: one record only in B, the four others identical.</summary>
    private static readonly string[] OneAddedSummary =
    [
        "  File A records (filtered): 4",
        "  File B records (filtered): 5",
        "  Identical: 4",
        "  Only in A: 0",
        "  Only in B: 1",
        "  Changed: 0"
    ];

    /// <summary>The same install on both sides.</summary>
    private static readonly string[] IdenticalSummary =
    [
        "  File A records (filtered): 4",
        "  File B records (filtered): 4",
        "  Identical: 4",
        "  Only in A: 0",
        "  Only in B: 0",
        "  Changed: 0"
    ];

    /// <summary>
    ///     Battlespire, one text entry inserted second: position 0 pairs ALPHA with ALPHA, position 1 GAMMA with BETA
    ///     (changed), position 2 is only in B.
    /// </summary>
    private static readonly string[] InsertedTextSummary =
    [
        "  File A records (filtered): 2",
        "  File B records (filtered): 3",
        "  Identical: 1",
        "  Only in A: 0",
        "  Only in B: 1",
        "  Changed: 1"
    ];

    private static readonly (string Name, string Text)[] TwoTexts =
    [
        ("ALPHA.TXT", "alpha"),
        ("GAMMA.TXT", "gamma")
    ];

    private static readonly (string Name, string Text)[] ThreeTexts =
    [
        ("ALPHA.TXT", "alpha"),
        ("BETA.TXT", "beta"),
        ("GAMMA.TXT", "gamma")
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-diff-folder-{Guid.NewGuid():N}");

    public DiffCommandFolderTests()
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
    ///     Two build folders that differ in one text: the heading names both folders and their type, the summary counts
    ///     three identical records and one changed, the changed table holds 0x70E0D3BC, and no position warning is
    ///     printed (every Oblivion PSP type is keyed by identity). Wrong implementations caught: today's existence
    ///     check (exit 1, "File not found: ...build-a"); a text change counted as removed plus added; the first side
    ///     analyzed twice (Identical 4); a warning printed for every classic game rather than for the declared types.
    /// </summary>
    [Fact]
    public async Task TwoBuildFolders_OneChangedText_CountsOneChanged()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));
        var b = WritePspTree("build-b", (HubKey, "line one, revised"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(a, b);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "Diff: build-a (ClassicGameData) vs build-b (ClassicGameData)");
        AssertLinesInOrder(text, OneChangedSummary);
        Assert.Contains("0x70E0D3BC", text, StringComparison.Ordinal);
        Assert.DoesNotContain("File not found:", text, StringComparison.Ordinal);
        Assert.DoesNotContain(WarningWords, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A key added in the second build is the one record only in B, and is listed under the second folder's name.
    ///     Wrong implementations caught: today's existence check; the sides swapped (Only in A 1); a heading of the
    ///     list that prints an empty name for a folder.
    /// </summary>
    [Fact]
    public async Task TwoBuildFolders_OneAddedKey_CountsOneOnlyInB()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));
        var b = WritePspTree("build-b", (AddedKey, "line three"), (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(a, b);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, OneAddedSummary);
        AssertLinesInOrder(text, "Only in build-b:");
        Assert.Contains("0x70000001", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A folder against itself reads every record identical. Wrong implementation caught: today's existence check
    ///     (exit 1 before any record is read).
    /// </summary>
    [Fact]
    public async Task AFolderAgainstItself_ReadsAllIdentical()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(a, a);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "Diff: build-a (ClassicGameData) vs build-a (ClassicGameData)");
        AssertLinesInOrder(text, IdenticalSummary);
    }

    /// <summary>
    ///     The two sides are independent: a folder against the pack file inside it. The pack file is read as part of
    ///     the install that holds it (ClassicGameAnalyzer locates its root), so both sides give the same four records.
    ///     Wrong implementations caught: today's existence check (the folder side refused); a resolution that requires
    ///     both sides to be of one kind (both folders or both files).
    /// </summary>
    [Fact]
    public async Task AFolderAgainstItsOwnPackFile_ReadsAllIdentical()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(a, OblivionPspStringFixtures.PackFile(a));

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "Diff: build-a (ClassicGameData) vs GR.ARC (ClassicGameData)");
        AssertLinesInOrder(text, IdenticalSummary);
    }

    /// <summary>
    ///     Two builds' pack files share their label, GR.ARC: each side is named with the folder where the two paths
    ///     part (build-a, build-b), in the heading and in the list of records only in B. Wrong implementation caught:
    ///     the package before its fix pass ("Diff: GR.ARC (ClassicGameData) vs GR.ARC (ClassicGameData)" and "Only in
    ///     GR.ARC:", which do not say which side); the parent folder's name alone (USRDIR on both sides).
    /// </summary>
    [Fact]
    public async Task TwoPackFilesOfOneName_AreNamedByTheirBuildFolders()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));
        var b = WritePspTree("build-b", (AddedKey, "line three"), (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(OblivionPspStringFixtures.PackFile(a),
            OblivionPspStringFixtures.PackFile(b));

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "Diff: GR.ARC (build-a) (ClassicGameData) vs GR.ARC (build-b) (ClassicGameData)");
        AssertLinesInOrder(text, OneAddedSummary);
        AssertLinesInOrder(text, "Only in GR.ARC (build-b):");
    }

    /// <summary>
    ///     Two Battlespire builds whose TXT.BSA differs by one entry inserted second: the BTXT ids are positions, so
    ///     GAMMA pairs with BETA (Changed 1) and the last position is only in B; the warning line names BTXT and comes
    ///     before the summary; the exit code stays 0. Wrong implementations caught: the package before its fix pass
    ///     (no warning); a warning that does not name the type; a warning after the summary; a warning that changes
    ///     the exit code.
    /// </summary>
    [Fact]
    public async Task TwoBattlespireBuilds_OneInsertedText_WarnThatBtxtPairsByPosition()
    {
        var a = WriteBattlespireTree("spire-a", TwoTexts);
        var b = WriteBattlespireTree("spire-b", ThreeTexts);

        var (exitCode, text) = await RunAsync(a, b);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "Diff: spire-a (ClassicGameData) vs spire-b (ClassicGameData)", BtxtWarning,
            "Summary:");
        AssertLinesInOrder(text, InsertedTextSummary);
        Assert.Single(Lines(text), static line => line.Contains(WarningWords, StringComparison.Ordinal));
    }

    /// <summary>
    ///     A Battlespire folder against itself pairs every record with itself: identical, and no warning. Wrong
    ///     implementation caught: a warning not gated on the two sides being one loaded source.
    /// </summary>
    [Fact]
    public async Task ABattlespireFolderAgainstItself_PrintsNoWarning()
    {
        var a = WriteBattlespireTree("spire-a", TwoTexts);

        var (exitCode, text) = await RunAsync(a, a);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "  Identical: 2", "  Changed: 0");
        Assert.DoesNotContain(WarningWords, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The same two Battlespire builds filtered to a type they do not hold (<c>-t BMSH</c>): the compared sets are
    ///     empty, so no warning. Wrong implementation caught: a warning decided on the unfiltered records.
    /// </summary>
    [Fact]
    public async Task TheWarning_FollowsTheFilteredRecords()
    {
        var a = WriteBattlespireTree("spire-a", TwoTexts);
        var b = WriteBattlespireTree("spire-b", ThreeTexts);

        var (exitCode, text) = await RunAsync(a, b, "-t", "BMSH");

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "  File A records (filtered): 0", "  File B records (filtered): 0");
        Assert.DoesNotContain(WarningWords, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A folder no game profile claims is refused with the sibling commands' sentence, escaped for the console (its
    ///     name holds markup brackets), and exit 1; nothing is compared. Wrong implementations caught: today's sentence
    ///     ("File not found:" for a folder that exists); the name passed to the console unescaped (Spectre would read
    ///     <c>[empty]</c> as a style and throw).
    /// </summary>
    [Fact]
    public async Task AnUnsupportedFolder_IsRefusedAsTheSiblingCommandsRefuseIt()
    {
        var empty = Directory.CreateDirectory(Path.Combine(_root, "[empty]")).FullName;
        var b = WritePspTree("build-b", (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(empty, b);

        Assert.Equal(1, exitCode);
        Assert.Contains($"Error: Unsupported analysis directory: {empty}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("File not found:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Diff:", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A second side that does not exist still fails with exit 1 and "File not found", naming THAT side, after the
    ///     first side, a folder, resolved; with a malformed <c>--formid</c> as well, the missing side is still what is
    ///     reported. Wrong implementations caught: today's existence check (the sentence names the first side, the
    ///     folder); the package before its fix pass, which parsed <c>--formid</c> first and threw a FormatException; a
    ///     missing path created or redirected (the folder would exist afterwards).
    /// </summary>
    /// <param name="formId">The <c>--formid</c> value, or null for none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("zz")]
    public async Task AMissingSecondSide_FailsWithFileNotFoundForThatSide(string? formId)
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));
        var missing = Path.Combine(_root, "[missing]");

        var (exitCode, text) = formId is null
            ? await RunAsync(a, missing)
            : await RunAsync(a, missing, "--formid", formId);

        Assert.Equal(1, exitCode);
        Assert.Contains($"Error: File not found: {missing}", text, StringComparison.Ordinal);
        Assert.DoesNotContain($"File not found: {a}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Diff:", text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(missing));
    }

    /// <summary>
    ///     Two existing sides with a malformed <c>--formid</c>: one "Error:" line and exit 1, no stack trace, nothing
    ///     compared. Wrong implementation caught: the package before its fix pass, whose parse outside the try let the
    ///     FormatException escape the command (the invoker propagates it, so the test fails with it).
    /// </summary>
    [Fact]
    public async Task AMalformedFormId_IsAnErrorLine()
    {
        var a = WritePspTree("build-a", (HubKey, "line one"), (OtherKey, "line two"));
        var b = WritePspTree("build-b", (HubKey, "line one"), (OtherKey, "line two"));

        var (exitCode, text) = await RunAsync(a, b, "--formid", "zz");

        Assert.Equal(1, exitCode);
        Assert.Single(Lines(text), static line => line.StartsWith("Error: ", StringComparison.Ordinal));
        Assert.DoesNotContain("   at ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Summary:", text, StringComparison.Ordinal);
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(DiffCommand.Create(), arguments,
            TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     Writes an Oblivion PSP tree under a new folder of this test:
    ///     <see cref="OblivionPspStringFixtures.Install" /> with a boot file holding no name (0x7F "ELF", under the
    ///     five characters a name needs) and a pack holding the payload <c>Quests</c> (the name
    ///     <c>Hub2_Malif_s1</c>) and the United States member of <paramref name="rows" />.
    /// </summary>
    private string WritePspTree(string folder, params (uint Key, string Text)[] rows)
    {
        var pack = OblivionPspFixtures.Pack(
            ("Quests", OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0")),
            (UsMember, OblivionPspStringFixtures.Database(rows)));
        return OblivionPspStringFixtures.WriteTree(Path.Combine(_root, folder),
            OblivionPspStringFixtures.Install(pack, eboot: [0x7F, 0x45, 0x4C, 0x46]));
    }

    /// <summary>
    ///     Writes a Battlespire install under a new folder of this test: its two install markers
    ///     (<c>GAMEDATA\3D.BS6</c>, <c>GAMEDATA\BSI.BSA</c>, empty) and <c>GAMEDATA\TXT.BSA</c> holding
    ///     <paramref name="texts" /> in the order given.
    /// </summary>
    private string WriteBattlespireTree(string folder, (string Name, string Text)[] texts)
    {
        var data = Directory.CreateDirectory(Path.Combine(_root, folder, "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(data, "3D.BS6"), []);
        File.WriteAllBytes(Path.Combine(data, "BSI.BSA"), []);
        File.WriteAllBytes(Path.Combine(data, "TXT.BSA"), NamedBsa(texts));
        return Path.Combine(_root, folder);
    }

    /// <summary>
    ///     A named XnGine BSA (the layout XnGineBsaParser reads; written here as XnGineBsaArchiveTests writes its
    ///     own, whose writer is private): u16 count, u16 type 0x0100, the payloads, then per entry a 12-byte NUL-padded
    ///     name, a u16 compression flag 0 and a u32 size.
    /// </summary>
    private static byte[] NamedBsa((string Name, string Text)[] entries)
    {
        var bytes = new List<byte>
        {
            (byte)(entries.Length & 0xFF),
            (byte)((entries.Length >> 8) & 0xFF),
            0x00,
            0x01
        };
        foreach (var (_, text) in entries)
        {
            bytes.AddRange(Encoding.ASCII.GetBytes(text + "\r\n"));
        }

        foreach (var (name, text) in entries)
        {
            var field = new byte[12];
            Encoding.ASCII.GetBytes(name).CopyTo(field, 0);
            bytes.AddRange(field);
            bytes.Add(0);
            bytes.Add(0);
            bytes.AddRange(BitConverter.GetBytes(text.Length + 2));
        }

        return [.. bytes];
    }

    /// <summary>The output's lines, each without its line end.</summary>
    private static List<string> Lines(string text)
    {
        return text.Split('\n').Select(static line => line.TrimEnd('\r')).ToList();
    }

    /// <summary>Asserts that each expected line is a whole line of the output, each after the one before it.</summary>
    private static void AssertLinesInOrder(string text, params string[] expected)
    {
        var lines = Lines(text);
        var from = 0;
        foreach (var line in expected)
        {
            var at = lines.IndexOf(line, from);
            Assert.True(at >= 0, $"The line '{line}' does not follow line {from} in:\n{text}");
            from = at + 1;
        }
    }
}

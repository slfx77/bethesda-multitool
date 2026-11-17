using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic text</c> on the Oblivion PSP inputs, run as the CLI runs it (<see cref="ClassicCommand.Create" />)
///     against a recording console: an extracted UMD tree, the same tree as an ISO image, the tree's <c>GR.ARC</c> by
///     itself, a loose <c>.sdb</c> and a loose <c>String.db</c>. Each prints a header (the database read, its counts, where
///     its names come from), one line per other string member, then one line per key in table order: the key's eight hex
///     digits, its id name when exactly one stored name gives it, and its text with backslash, CR and LF escaped. Before,
///     the tree was refused with "does not read OblivionPsp yet" and every other input by name, each with exit 1. Every
///     input here is synthetic: the packs are written by <see cref="OblivionPspFixtures.Pack" /> and the databases by
///     this class in the layout measured on the retail members (version 2, the key count, key and offset pairs, then a
///     UTF-16LE heap whose offsets count units).
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicTextOblivionPspTests : IDisposable
{
    /// <summary>The later builds' key of the id name <c>Hub2_Malif_s1</c> (h * 33 + byte, masked to 31 bits).</summary>
    private const uint HubKey = 0x01E0D3BC;

    /// <summary>A key no stored name gives; its text is one 0x0D unit, as 7FE7DA64's is in the 2007-4-27 build.</summary>
    private const uint CarriageReturnKey = 0x7FE7DA64;

    /// <summary>The June 2006 key of <c>main_title</c> (h * 33 XOR byte, 32 bits): above 0x7FFFFFFF.</summary>
    private const uint MainTitleKey = 0xF3A72074;

    /// <summary>The June 2006 key of <c>net_waiting</c>.</summary>
    private const uint NetWaitingKey = 0x09B4BFEB;

    private const string UsMember = "English__United_States_.sdb";
    private const string FrenchMember = "French__Standard_.sdb";

    private const string LooseClause = "no names (a database read alone has no pack or boot file to search)";

    /// <summary>The lines of the two-key tree with the name in the pack, in order (the profile line before them).</summary>
    private static readonly string[] TreeLines =
    [
        UsMember + "  2 keys, 2 heap strings, 1 named (names from the pack and EBOOT.BIN)",
        FrenchMember + ": identical to " + UsMember,
        "01E0D3BC Hub2_Malif_s1: line one",
        "7FE7DA64: \\r",
        "2 entries shown."
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-text-{Guid.NewGuid():N}");

    public ClassicTextOblivionPspTests()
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
    ///     A tree whose pack holds the name in a payload and two identical language files: the profile line, the header
    ///     with the boot file in its scope, the French member's line naming the file read, the named key, the unnamed key
    ///     with its CR escaped, and the footer. Wrong implementations caught: the old refusal ("does not read OblivionPsp
    ///     yet", exit 1); a raw CR in the line (the line reads <c>7FE7DA64: </c>); a status line without the member's name;
    ///     names not looked up (<c>01E0D3BC: line one</c>); offsets read as bytes (the member refused).
    /// </summary>
    [Fact]
    public async Task ATree_PrintsTheHeaderTheOtherMembersAndOneLinePerKey()
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(0, exitCode);
        Assert.StartsWith("OblivionPsp ", FirstLine(text), StringComparison.Ordinal);
        AssertLinesInOrder(text, TreeLines);
    }

    /// <summary>
    ///     The same files as an ISO image print the same lines: the image is the install, read in place, and its boot file
    ///     is found inside it. Wrong implementations caught: the image refused by name as before (exit 1, "does not read
    ///     'umd.iso'"); the image's pack opened without its boot file (scope "names from the pack only").
    /// </summary>
    [Fact]
    public async Task TheTreeAsAnIsoImage_PrintsTheSameLines()
    {
        var image = Path.Combine(_root, "umd.iso");
        await File.WriteAllBytesAsync(image,
            BosLevelSceneDiscFixture.Build(Install(TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf())),
            TestContext.Current.CancellationToken);

        var (exitCode, text) = await RunAsync(image);

        Assert.Equal(0, exitCode);
        Assert.StartsWith("OblivionPsp ", FirstLine(text), StringComparison.Ordinal);
        AssertLinesInOrder(text, TreeLines);
    }

    /// <summary>
    ///     A name stored only in the boot file names the key for the tree and not for the tree's <c>GR.ARC</c> given by
    ///     itself, whose header says it has no boot file and which prints no profile line. Wrong implementations caught: a
    ///     GR.ARC opened as an install (the name from the boot file, or the profile line first); a tree whose boot file is
    ///     not scanned (<c>01E0D3BC: line one</c> for the tree).
    /// </summary>
    [Fact]
    public async Task ANameOnlyInTheBootFile_NamesTheKeyForTheTreeAndNotForItsPackAlone()
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Nothing")),
            [.. Elf(), .. NamePayload("Hub2_Malif_s1")]);

        var (treeExit, treeText) = await RunAsync(tree);
        var (packExit, packText) = await RunAsync(Path.Combine(tree, "PSP_GAME", "USRDIR", "GR.ARC"));

        Assert.Equal(0, treeExit);
        AssertLinesInOrder(treeText,
            UsMember + "  2 keys, 2 heap strings, 1 named (names from the pack and EBOOT.BIN)",
            "01E0D3BC Hub2_Malif_s1: line one",
            "2 entries shown.");
        Assert.Equal(0, packExit);
        var header = UsMember + "  2 keys, 2 heap strings, 0 named (names from the pack only: this input has no boot file)";
        Assert.Equal(header, FirstLine(packText));
        AssertLinesInOrder(packText, header, FrenchMember + ": identical to " + UsMember, "01E0D3BC: line one",
            "7FE7DA64: \\r", "2 entries shown.");
    }

    /// <summary>
    ///     A loose <c>.sdb</c> prints its keys without names (there is no pack to search) and without a profile line.
    ///     Wrong implementations caught: the file refused by name as before; a name printed from nowhere.
    /// </summary>
    [Fact]
    public async Task ALooseSdb_PrintsItsKeysWithoutNames()
    {
        var path = await WriteLooseAsync(UsMember, Sdb((HubKey, "line one"), (CarriageReturnKey, "\r")));

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(0, exitCode);
        var header = UsMember + "  2 keys, 2 heap strings, " + LooseClause;
        Assert.Equal(header, FirstLine(text));
        AssertLinesInOrder(text, header, "01E0D3BC: line one", "7FE7DA64: \\r", "2 entries shown.");
    }

    /// <summary>
    ///     A loose June 2006 <c>String.db</c> (any case) keeps its stored key order and its full 32-bit keys, and says so.
    ///     Wrong implementations caught: keys sorted before printing (09B4BFEB first); keys masked to 31 bits (73A72074);
    ///     a name rule that takes only <c>.sdb</c> (refused by name).
    /// </summary>
    /// <param name="fileName">The file's name.</param>
    [Theory]
    [InlineData("String.db")]
    [InlineData("STRING.DB")]
    public async Task ALooseStringDb_KeepsItsStoredOrderAndItsFullKeys(string fileName)
    {
        var path = await WriteLooseAsync(fileName, Sdb((MainTitleKey, "MAIN MENU"), (NetWaitingKey, "WAITING")));

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, fileName + "  2 keys, 2 heap strings, " + LooseClause, "keys in stored order",
            "F3A72074: MAIN MENU", "09B4BFEB: WAITING", "2 entries shown.");
    }

    /// <summary>
    ///     A June 2006 tree (one <c>String.db</c>, no <c>.sdb</c>) names its keys with its own fold: <c>net_waiting</c> in a
    ///     payload names 09B4BFEB. Wrong implementations caught: the later builds' fold used for every member (the key
    ///     unnamed, <c>09B4BFEB: WAITING</c>); a <c>String.db</c> not taken as a string member (<c>GR.ARC holds no string
    ///     database.</c>).
    /// </summary>
    [Fact]
    public async Task AJuneTree_NamesItsKeysWithItsOwnFold()
    {
        var pack = OblivionPspFixtures.Pack(
            ("GlobalStream", NamePayload("net_waiting")),
            ("String.db", Sdb((MainTitleKey, "MAIN MENU"), (NetWaitingKey, "WAITING"))));
        var tree = await WriteTreeAsync("june", pack, Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "String.db  2 keys, 2 heap strings, 1 named (names from the pack and EBOOT.BIN)",
            "keys in stored order", "F3A72074: MAIN MENU", "09B4BFEB net_waiting: WAITING", "2 entries shown.");
    }

    /// <summary>
    ///     <c>--filter</c> matches the key's hex digits, the id name or the text as stored, ignoring case; never the escaped
    ///     form. Wrong implementations caught: a filter on the text only (the key and name rows print nothing); a filter on
    ///     the escaped text (the <c>\r</c> row prints 7FE7DA64); a case-sensitive filter.
    /// </summary>
    /// <param name="filter">The filter.</param>
    /// <param name="line">The one key line printed, or null when none is.</param>
    [Theory]
    [InlineData("hub2", "01E0D3BC Hub2_Malif_s1: line one")]
    [InlineData("LINE ONE", "01E0D3BC Hub2_Malif_s1: line one")]
    [InlineData("7fe7", "7FE7DA64: \\r")]
    [InlineData("\\r", null)]
    public async Task TheFilter_MatchesKeyNameOrStoredText(string filter, string? line)
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf());

        var (exitCode, text) = await RunAsync(tree, "--filter", filter);

        Assert.Equal(0, exitCode);
        var lines = Lines(text);
        if (line is null)
        {
            Assert.DoesNotContain(lines, static item => item.StartsWith("01E0D3BC", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, static item => item.StartsWith("7FE7DA64", StringComparison.Ordinal));
            Assert.Contains("0 entries shown.", lines);
        }
        else
        {
            var key = line[..8];
            Assert.Single(lines, item => item.StartsWith(key, StringComparison.Ordinal));
            AssertLinesInOrder(text, line, "1 entry shown.");
        }
    }

    /// <summary>
    ///     <c>--limit 1</c> prints the first key in table order and stops. Wrong implementation caught: the limit ignored
    ///     on this route (two key lines, <c>2 entries shown.</c>).
    /// </summary>
    [Fact]
    public async Task TheLimit_StopsAfterThatManyKeys()
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf());

        var (exitCode, text) = await RunAsync(tree, "--limit", "1");

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "01E0D3BC Hub2_Malif_s1: line one", "1 entry shown.");
        Assert.DoesNotContain("7FE7DA64: \\r", Lines(text));
    }

    /// <summary>
    ///     <c>--source</c> applies to a tree or an image: <c>all</c> and <c>text</c> print the strings, every other source
    ///     prints nothing of them and <c>0 entries shown.</c> with exit 0. Wrong implementations caught: the source
    ///     ignored (two entries for <c>books</c>); <c>text</c> not taken (zero entries).
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="prints">Whether the strings are printed.</param>
    [Theory]
    [InlineData("all", true)]
    [InlineData("text", true)]
    [InlineData("books", false)]
    [InlineData("template", false)]
    public async Task TheSource_SelectsTheStringsForATree(string source, bool prints)
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf());

        var (exitCode, text) = await RunAsync(tree, "--source", source);

        Assert.Equal(0, exitCode);
        var lines = Lines(text);
        Assert.Equal(prints ? 1 : 0,
            lines.Count(static item => item.StartsWith(UsMember + "  ", StringComparison.Ordinal)));
        Assert.Contains(prints ? "2 entries shown." : "0 entries shown.", lines);
    }

    /// <summary>
    ///     A text holding markup brackets prints as stored. Wrong implementation caught: a text not escaped for the console
    ///     (Spectre reads <c>[b]</c> as bold and prints <c>old </c>, or throws on an unknown style).
    /// </summary>
    [Fact]
    public async Task ATextWithBrackets_PrintsAsStored()
    {
        var sdb = Sdb((HubKey, "[b]old [/]"), (CarriageReturnKey, "\r"));
        var pack = OblivionPspFixtures.Pack(("Quests", NamePayload("Hub2_Malif_s1")), (UsMember, sdb));
        var tree = await WriteTreeAsync("tree", pack, Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(0, exitCode);
        Assert.Contains("01E0D3BC Hub2_Malif_s1: [b]old [/]", Lines(text));
    }

    /// <summary>
    ///     A pack without a string member says so and prints the footer, exit 0. Wrong implementation caught: an error for
    ///     a pack that simply holds no strings.
    /// </summary>
    [Fact]
    public async Task APackWithoutStrings_SaysSo()
    {
        var tree = await WriteTreeAsync("tree", OblivionPspFixtures.Pack(("Quests", NamePayload("Hub2_Malif_s1"))), Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "GR.ARC holds no string database.", "0 entries shown.");
    }

    /// <summary>
    ///     A loose <c>.sdb</c> that opens with version 2 but whose heap is cut by one byte exits 1 with the reader's
    ///     refusal and the sentence saying what the name is read as. Wrong implementations caught: a reader that reads a
    ///     damaged table (exit 0); a refusal that does not say what a .sdb is read as.
    /// </summary>
    [Fact]
    public async Task ALoosePspSdbTheReaderRefuses_SaysWhatTheNameIsReadAs()
    {
        var path = await WriteLooseAsync(UsMember, Sdb((HubKey, "line one"), (CarriageReturnKey, "\r"))[..^1]);

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(1, exitCode);
        var error = ErrorLine(text);
        Assert.StartsWith("Error: '" + UsMember + "' is not an Oblivion PSP string database: its text heap is", error,
            StringComparison.Ordinal);
        Assert.EndsWith("'classic text' reads a .sdb or String.db as an Oblivion PSP string database only.", error,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file of another game under one of the names this route takes keeps the refusal by name it had before:
    ///     Fallout: Brotherhood of Steel's string databases open with the dword 1499 (<c>BosStringDatabase.Magic</c>),
    ///     where every Oblivion PSP database opens with 2, and the bytes are no GR.ARC pack. Wrong implementations
    ///     caught: the name alone taking the route (the PSP reader's "its version is 1499", or the pack parser's refusal).
    /// </summary>
    /// <param name="fileName">The file's name.</param>
    [Theory]
    [InlineData("BAR.sdb")]
    [InlineData("String.db")]
    [InlineData("GR.ARC")]
    public async Task AFileOfAnotherGameUnderAPspName_KeepsItsRefusalByName(string fileName)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 1499);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 12);
        var path = await WriteLooseAsync(fileName, bytes);

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(1, exitCode);
        Assert.StartsWith("Error: 'classic text' does not read '" + fileName + "'", ErrorLine(text),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A tree whose read table holds no key states no scope: nothing was searched. Wrong implementation caught: the
    ///     header of an install saying "this input has no boot file".
    /// </summary>
    [Fact]
    public async Task ATreeWhoseTableHasNoKey_StatesNoScope()
    {
        var pack = OblivionPspFixtures.Pack(("Quests", NamePayload("Hub2_Malif_s1")), (UsMember, Sdb()));
        var tree = await WriteTreeAsync("tree", pack, Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, UsMember + "  0 keys, 0 heap strings, no key to name", "0 entries shown.");
    }

    /// <summary>
    ///     A file read by name prints whatever <c>--source</c> says, as every file read by name does. Wrong
    ///     implementation caught: the source applied to a GR.ARC given by itself (zero entries for <c>books</c>).
    /// </summary>
    [Fact]
    public async Task TheSource_IsIgnoredForAPackGivenByName()
    {
        var tree = await WriteTreeAsync("tree", TwoLanguagePack(NamePayload("Hub2_Malif_s1")), Elf());

        var (exitCode, text) = await RunAsync(Path.Combine(tree, "PSP_GAME", "USRDIR", "GR.ARC"), "--source", "books");

        Assert.Equal(0, exitCode);
        AssertLinesInOrder(text, "01E0D3BC Hub2_Malif_s1: line one", "7FE7DA64: \\r", "2 entries shown.");
    }

    /// <summary>
    ///     A tree whose only string member is refused prints that member's status and exits 1. Wrong implementations
    ///     caught: exit 0 with no key line, as if the pack held no strings; the status not printed.
    /// </summary>
    [Fact]
    public async Task ATreeWhoseOnlyStringMemberIsRefused_ExitsOne()
    {
        var pack = OblivionPspFixtures.Pack(("Quests", NamePayload("Hub2_Malif_s1")),
            (UsMember, Version3(Sdb((HubKey, "line one"), (CarriageReturnKey, "\r")))));
        var tree = await WriteTreeAsync("tree", pack, Elf());

        var (exitCode, text) = await RunAsync(tree);

        Assert.Equal(1, exitCode);
        var status = Assert.Single(Lines(text), static item => item.StartsWith(UsMember + ": ", StringComparison.Ordinal));
        Assert.Contains("its version is 3", status, StringComparison.Ordinal);
        Assert.StartsWith("Error: no string database of GR.ARC reads", ErrorLine(text), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A disc image of another game that opens as an install (Brotherhood of Steel's markers) keeps the refusal by name
    ///     it had. Wrong implementation caught: every disc install routed (the image would print the profile line and
    ///     "does not read FalloutBrotherhoodOfSteel yet").
    /// </summary>
    [Fact]
    public async Task ADiscImageOfAnotherGame_KeepsItsRefusalByName()
    {
        var image = Path.Combine(_root, "bos.iso");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["SYSTEM.CNF"] = [0x42],
            ["DATA/ALL.DDF"] = [0x42]
        };
        await File.WriteAllBytesAsync(image, BosLevelSceneDiscFixture.Build(files), TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, ClassicSourceProbe.TryDetectDiscInstall(image).Profile?.Game);

        var (exitCode, text) = await RunAsync(image);

        Assert.Equal(1, exitCode);
        Assert.StartsWith("Error: 'classic text' does not read 'bos.iso'", ErrorLine(text), StringComparison.Ordinal);
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["text", .. arguments],
            TestContext.Current.CancellationToken);
    }

    /// <summary>A pack with a payload, then the United States and French databases, byte-identical.</summary>
    private static byte[] TwoLanguagePack(byte[] payload)
    {
        var sdb = Sdb((HubKey, "line one"), (CarriageReturnKey, "\r"));
        return OblivionPspFixtures.Pack(("Quests", payload), (UsMember, sdb), (FrenchMember, sdb));
    }

    /// <summary>A name as the pack and the boot file store one: ASCII between two zero bytes.</summary>
    private static byte[] NamePayload(string name)
    {
        return Encoding.ASCII.GetBytes("\0" + name + "\0");
    }

    /// <summary>The first bytes of a boot file: 0x7F, then <c>ELF</c> (three letters, below the five a name needs).</summary>
    private static byte[] Elf()
    {
        return [0x7F, 0x45, 0x4C, 0x46];
    }

    /// <summary>
    ///     A string database in the measured layout: u32 version 2, u32 key count, the key and offset pairs in the order
    ///     given, then the heap; each distinct text once, UTF-16LE with its 0x0000 unit, its offset counted in units.
    /// </summary>
    private static byte[] Sdb(params (uint Key, string Text)[] rows)
    {
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var heap = new List<byte>();
        var units = 0;
        foreach (var (_, text) in rows)
        {
            if (offsets.TryAdd(text, units))
            {
                heap.AddRange(Encoding.Unicode.GetBytes(text));
                heap.Add(0);
                heap.Add(0);
                units += text.Length + 1;
            }
        }

        var bytes = new byte[8 + 8 * rows.Length + heap.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)rows.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8 + 8 * index), rows[index].Key);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + 8 * index), (uint)offsets[rows[index].Text]);
        }

        heap.CopyTo(bytes, 8 + 8 * rows.Length);
        return bytes;
    }

    /// <summary>The database with its version word set to 3.</summary>
    private static byte[] Version3(byte[] sdb)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(sdb, 3);
        return sdb;
    }

    /// <summary>A tree's files: the three install markers, the boot file among them.</summary>
    private static Dictionary<string, byte[]> Install(byte[] pack, byte[] eboot)
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PSP_GAME/PARAM.SFO"] = [0x00, 0x50, 0x53, 0x46],
            ["PSP_GAME/SYSDIR/EBOOT.BIN"] = eboot,
            ["PSP_GAME/USRDIR/GR.ARC"] = pack
        };
    }

    /// <summary>Writes a tree of <see cref="Install" />'s files under a new folder of this test and returns the folder.</summary>
    private async Task<string> WriteTreeAsync(string folder, byte[] pack, byte[] eboot)
    {
        var tree = Path.Combine(_root, folder);
        foreach (var (path, bytes) in Install(pack, eboot))
        {
            var target = Path.Combine(tree, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, bytes, TestContext.Current.CancellationToken);
        }

        return tree;
    }

    /// <summary>Writes one loose file under a new folder of this test and returns its path.</summary>
    private async Task<string> WriteLooseAsync(string fileName, byte[] bytes)
    {
        var folder = Path.Combine(_root, "loose");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        return path;
    }

    /// <summary>The output's lines, each without its line end.</summary>
    private static List<string> Lines(string text)
    {
        return text.Split('\n').Select(static line => line.TrimEnd('\r')).ToList();
    }

    /// <summary>The first line of the output that is not empty.</summary>
    private static string FirstLine(string text)
    {
        return Lines(text).First(static line => line.Length > 0);
    }

    /// <summary>The single output line that starts with <c>Error:</c>.</summary>
    private static string ErrorLine(string text)
    {
        return Assert.Single(Lines(text), static line => line.StartsWith("Error:", StringComparison.Ordinal));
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

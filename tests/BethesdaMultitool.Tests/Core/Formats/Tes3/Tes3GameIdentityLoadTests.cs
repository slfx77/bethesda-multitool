using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Which game a load of a WRITTEN plugin file carries, through the loader's own route (EsmFileAnalyzer, then
///     SemanticFileLoader): a TES3 file is Morrowind in its scan and in its parsed collection, a merged TES3 order
///     stays Morrowind, a TES4 plugin keeps its own game and a file that is no plugin stays Unknown (MW-GAME-IDENTITY
///     P1). Before P1 the file analyzer asked GameDetector only for a file with a TES4 header, so every TES3 load was
///     Unknown and every "is the game Morrowind" branch was passed over on a real file while tests that labeled their
///     collections Morrowind themselves passed; each TES3 case here fails on that gate. The hand-built <c>new
///     RecordCollection { IsTes3 = true }</c> cases of ClassicRecordCategoriesTests and RecordNamesGameTests stay the
///     guard that the record tables follow the TES3 framing, not the game.
/// </summary>
public sealed class Tes3GameIdentityLoadTests
{
    /// <summary>
    ///     A TES3 plugin file (Tes3CategoryPlugin) loaded as <c>stats</c>, <c>show</c> and the CLI load it
    ///     (SemanticFileLoader.LoadAsync): the scan and the collection both say Morrowind, with IsTes3, so <c>IsTes3 ==
    ///     (Game == Morrowind)</c> holds on the loader route. Near miss: the gate before P1 (all three game asserts
    ///     read Unknown).
    /// </summary>
    [Fact]
    public async Task APluginFile_LoadsAsMorrowind()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = await Tes3CategoryPlugin.WriteAsync(directory.Path, cancellationToken);

        using var loaded = await SemanticFileLoader.LoadAsync(path, cancellationToken: cancellationToken);

        var scan = loaded.RawResult.EsmRecords;
        Assert.NotNull(scan);
        Assert.True(scan.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, scan.Game);
        Assert.True(loaded.Records.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, loaded.Records.Game);
    }

    /// <summary>
    ///     The Records tab's route for an .esm (EsmFileAnalyzer.AnalyzeWithArtifactsAsync, then
    ///     SemanticFileLoader.LoadFromAnalysisResult over the retained buffer, as Tes3RecordCategoriesLoadTests loads
    ///     it): the same Morrowind label. Near miss: the gate before P1 (Unknown).
    /// </summary>
    [Fact]
    public async Task APluginFile_LoadsAsMorrowindOnTheRecordsTabRoute()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = await Tes3CategoryPlugin.WriteAsync(directory.Path, cancellationToken);

        var artifacts = await EsmFileAnalyzer.AnalyzeWithArtifactsAsync(path, null, false, cancellationToken);
        var buffer = artifacts.FileBuffer;
        Assert.NotNull(buffer);
        Assert.Equal(BethesdaGame.Morrowind, artifacts.Result.EsmRecords?.Game);
        using var loaded = SemanticFileLoader.LoadFromAnalysisResult(
            path,
            artifacts.Result,
            AnalysisFileType.EsmFile,
            new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile },
            new ByteArrayMemoryAccessor(buffer),
            buffer.LongLength,
            cancellationToken);

        Assert.True(loaded.Records.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, loaded.Records.Game);
    }

    /// <summary>
    ///     A written dialogue plugin: a Greeting topic ("Greeting 5", DIAL DATA 2) and a Regular Topic ("latest
    ///     rumors", DATA 0), one response each, loaded through the loader. The Dialogue tab draws the player's line by
    ///     DialogueStepRules.PlayerSpeaks with the load's game (SingleFileTab.DialogueViewer's DialogueGame): on the
    ///     loaded game the greeting is not the player's line and the regular topic is, so the test cannot pass on a
    ///     constant. Near miss: the gate before P1 (Unknown: PlayerSpeaks answers null for both, and the tab drew
    ///     "Player: Greeting 5").
    /// </summary>
    [Fact]
    public async Task ADialoguePlugin_PlayerDoesNotSpeakAGreeting()
    {
        var (records, _) = await LoadAsync(
            Record("DIAL", ("NAME", Z("Greeting 5")), ("DATA", new[] { (byte)Tes3DialogType.Greeting })),
            Response("1001"),
            Record("DIAL", ("NAME", Z("latest rumors")), ("DATA", new[] { (byte)Tes3DialogType.RegularTopic })),
            Response("1002"));
        var view = Tes3DialogueTreeBuilder.For(records);
        var greeting = view.FindTopic("Greeting 5");
        var regular = view.FindTopic("latest rumors");
        Assert.NotNull(greeting);
        Assert.NotNull(regular);
        Assert.Equal(Tes3DialogType.Greeting, greeting.Topic?.Tes3DialogType);
        Assert.Equal(Tes3DialogType.RegularTopic, regular.Topic?.Tes3DialogType);

        Assert.Equal(BethesdaGame.Morrowind, records.Game);
        var greetingSpeaks = DialogueStepRules.PlayerSpeaks(greeting, records.Game);
        var regularSpeaks = DialogueStepRules.PlayerSpeaks(regular, records.Game);
        Assert.NotNull(greetingSpeaks);
        Assert.False(greetingSpeaks ?? true);
        Assert.NotNull(regularSpeaks);
        Assert.True(regularSpeaks ?? false);
    }

    /// <summary>
    ///     The same TES3 bytes under a save's extension (.ess: a Morrowind save begins with the TES3 record; the CLI
    ///     takes it by its magic, the GUI does not offer .ess): Morrowind. A guard only: no rule reads the extension
    ///     today. Near miss: a later rule keyed on the file name or the extension.
    /// </summary>
    [Fact]
    public async Task ASaveFile_LoadsAsMorrowind()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "quiksave.ess");
        await File.WriteAllBytesAsync(path, Plugin(Tes3CategoryPlugin.Records()), cancellationToken);

        using var loaded = await SemanticFileLoader.LoadAsync(path, cancellationToken: cancellationToken);

        Assert.Equal(BethesdaGame.Morrowind, loaded.RawResult.EsmRecords?.Game);
        Assert.True(loaded.Records.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, loaded.Records.Game);
    }

    /// <summary>
    ///     Two loaded TES3 plugins merged as a Morrowind load order merges them (the second namespaced at load index 1,
    ///     then RecordCollection.MergeWith): Morrowind with IsTes3. Near misses: the gate before P1 (both Unknown, so
    ///     the merge is Unknown); a merge that rebuilds the collection without its game.
    /// </summary>
    [Fact]
    public async Task AMergedOrder_StaysMorrowind()
    {
        var (first, _) = await LoadAsync(Tes3CategoryPlugin.Records());
        var (second, _) = await LoadAsync(
            Record("DIAL", ("NAME", Z("Greeting 5")), ("DATA", new[] { (byte)Tes3DialogType.Greeting })),
            Response("2001"));

        var namespaced = Tes3LoadOrderNamespacer.Namespaced(second, 1);
        var merged = first.MergeWith(namespaced);

        // MergeWith keeps the first game that is not Unknown, so the namespaced side is asserted on its own too.
        Assert.Equal(BethesdaGame.Morrowind, namespaced.Game);
        Assert.True(merged.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, merged.Game);
    }

    /// <summary>
    ///     Files the analyzer reads that are no plugin, each with no TES4 header it can parse and no TES3 framing: a
    ///     "TES4" too short for a record header, a big-endian "4SET" too short for one, and bytes of no format. Each
    ///     stays Unknown. Near miss: the detector asked ungated (PluginFormat.Detect answers its New Vegas fallback for
    ///     each). A "TES4" long enough for a record header but without a HEDR is not among them: its header parses, so
    ///     the analyzer already names it New Vegas through the TES4 arm, before P1 and after.
    /// </summary>
    [Theory]
    [InlineData("short-tes4")]
    [InlineData("short-4set")]
    [InlineData("no-format")]
    public async Task ANonPluginFile_StaysUnknown(string input)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "t0.esp");
        await File.WriteAllBytesAsync(path, NonPluginBytes(input), cancellationToken);

        var result = await EsmFileAnalyzer.AnalyzeAsync(path, null, cancellationToken);

        Assert.NotNull(result.EsmRecords);
        Assert.False(result.EsmRecords.IsTes3);
        Assert.Equal(BethesdaGame.Unknown, result.EsmRecords.Game);
    }

    /// <summary>
    ///     A TES4 plugin keeps the game its header names: an Oblivion-framed plugin (20-byte record header, HEDR at 20)
    ///     and a New Vegas-framed one (24-byte header, HEDR version 1.34), each its header record alone, written under
    ///     a file name that holds no master hint (GameDetector refines the 24-byte family by file name). Near miss: a
    ///     family rule (every plugin labeled by its framing family, or TES4 plugins left Unknown).
    /// </summary>
    [Fact]
    public async Task ATes4Plugin_KeepsItsGame()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var oblivion = Path.Combine(directory.Path, "t1.esp");
        var newVegas = Path.Combine(directory.Path, "t2.esp");
        await File.WriteAllBytesAsync(oblivion, OblivionPlugin(), cancellationToken);
        await File.WriteAllBytesAsync(newVegas, NewVegasPlugin(), cancellationToken);

        var oblivionScan = (await EsmFileAnalyzer.AnalyzeAsync(oblivion, null, cancellationToken)).EsmRecords;
        var newVegasScan = (await EsmFileAnalyzer.AnalyzeAsync(newVegas, null, cancellationToken)).EsmRecords;

        Assert.NotNull(oblivionScan);
        Assert.NotNull(newVegasScan);
        Assert.Equal(BethesdaGame.Oblivion, oblivionScan.Game);
        Assert.Equal(BethesdaGame.FalloutNewVegas, newVegasScan.Game);
        Assert.False(oblivionScan.IsTes3);
        Assert.False(newVegasScan.IsTes3);
    }

    /// <summary>
    ///     One Morrowind response (INFO) with id <paramref name="id" />, as Tes3CategoryPlugin writes one.
    /// </summary>
    private static byte[] Response(string id)
    {
        return Record("INFO",
            ("INAM", Z(id)),
            ("PNAM", Z("")),
            ("NNAM", Z("")),
            ("DATA", new byte[12]),
            ("NAME", Z("A response.")));
    }

    /// <summary>
    ///     The bytes of a file that is no plugin: "TES4" or the big-endian "4SET" in 14 bytes (shorter than the 24-byte
    ///     record header of the layout PluginFormat.Detect falls back to), or 64 bytes of no known magic.
    /// </summary>
    private static byte[] NonPluginBytes(string input)
    {
        var (magic, length) = input switch
        {
            "short-tes4" => ("TES4", 14),
            "short-4set" => ("4SET", 14),
            "no-format" => ("ZZZZ", 64),
            _ => throw new ArgumentOutOfRangeException(nameof(input), input, "Unknown input.")
        };
        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(magic).CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>
    ///     An Oblivion plugin's header record: "TES4" with a 20-byte record header (data size 18: HEDR 6 + 12), HEDR
    ///     version 0.8 at offset 20 (GameDetectorTests' layout with the data size filled in).
    /// </summary>
    private static byte[] OblivionPlugin()
    {
        var bytes = new byte[20 + 18];
        "TES4"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 18);
        "HEDR"u8.CopyTo(bytes.AsSpan(20));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), 12);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(26), 0.8f);
        return bytes;
    }

    /// <summary>
    ///     A New Vegas plugin's header record: "TES4" with a 24-byte header and HEDR version 1.34, as
    ///     SemanticTes3DispatchTests writes it.
    /// </summary>
    private static byte[] NewVegasPlugin()
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.34f);
        return BuildRecordBytes(0, "TES4", false, ("HEDR", hedr));
    }
}

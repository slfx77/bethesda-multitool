using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The one log entry the Assets preview writes for a presented document's diagnostics, and for the legacy viewer's
///     scene notes, in place of the notes surfaces the owner rejected ("Notes are unnecessary", 2026-10-18): one string per
///     adoption, in English whatever the display language, nothing dropped, nothing repeated for the same adoption.
/// </summary>
public sealed class NativeDocumentDiagnosticLogTests
{
    /// <summary>
    ///     Two diagnostics give one string: a header with Shared's count texts (warnings before information, as the scene
    ///     notes summary orders them), then one indented line per diagnostic in reader order; a warning makes it Warn.
    /// </summary>
    [Fact]
    public void TwoDiagnostics_GiveOneEntryWithTheCountsAndOneLineEachInReaderOrder()
    {
        var document = Document("models.huge #12", "models.huge#12",
            new SceneDiagnostic("shadowkey.note", DocumentText.Raw("The slot has no skin."), SceneDiagnosticSeverity.Information),
            new SceneDiagnostic("shadowkey.texture", DocumentText.Raw("Texture 3 is unavailable."),
                SceneDiagnosticSeverity.Warning));

        var text = NativeDocumentDiagnosticLog.Format(document, 0);

        Assert.NotNull(text);
        string[] expected =
        [
            "[Assets] models.huge #12 (models.huge#12): Warnings: 1 · Information: 1",
            "  Information shadowkey.note: The slot has no skin.",
            "  Warning shadowkey.texture: Texture 3 is unavailable."
        ];
        Assert.Equal(expected, text.Split(Environment.NewLine));
        Assert.Equal(LogLevel.Warn, NativeDocumentDiagnosticLog.LevelOf(document));
    }

    /// <summary>Information alone is an Info entry; an error alone is Warn and counted first. ⛔ Control: both levels occur.</summary>
    [Fact]
    public void TheLevelIsWarnOnlyForAWarningOrAnError()
    {
        var information = Document("a", "a.src",
            new SceneDiagnostic("note", DocumentText.Raw("Fact."), SceneDiagnosticSeverity.Information));
        var error = Document("b", "b.src",
            new SceneDiagnostic("broken", DocumentText.Raw("Failed."), SceneDiagnosticSeverity.Error),
            new SceneDiagnostic("note", DocumentText.Raw("Fact."), SceneDiagnosticSeverity.Information));

        Assert.Equal(LogLevel.Info, NativeDocumentDiagnosticLog.LevelOf(information));
        Assert.Equal(LogLevel.Warn, NativeDocumentDiagnosticLog.LevelOf(error));
        Assert.StartsWith("[Assets] b (b.src): Errors: 1 · Information: 1", NativeDocumentDiagnosticLog.Format(error, 0),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The entry is English whatever the display language: a keyed message and the counts resolve through the en-US
    ///     catalog with its number format. ⛔ Control: the display catalog of the same moment (German, pseudo-localized)
    ///     renders both differently, so an entry that used it would fail.
    /// </summary>
    [Fact]
    public void TheEntryIsEnglishWhateverTheDisplayLanguage()
    {
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            var message = DocumentText.Resource("SceneDiagnostics.TextureUnavailable", "rock", "BC1");
            var diagnostics = Enumerable.Range(0, 1234)
                .Select(_ => new SceneDiagnostic("texture", message, SceneDiagnosticSeverity.Information))
                .ToArray();
            var english = SharedStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            var display = SharedStrings.Create(CultureInfo.CurrentUICulture, pseudoLocalize: true);

            var lines = NativeDocumentDiagnosticLog.Format(Document("zone", "zone.src", diagnostics), 0)!
                .Split(Environment.NewLine);

            Assert.Equal("[Assets] zone (zone.src): Information: 1,234", lines[0]);
            Assert.Equal("  Information texture: " + message.Resolve(english), lines[1]);
            Assert.NotEqual(english.Format("SceneDiagnostics.InformationCount", 1234),
                display.Format("SceneDiagnostics.InformationCount", 1234));
            Assert.NotEqual(message.Resolve(english), message.Resolve(display));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    /// <summary>Every diagnostic is written: a full document of 4,096 gives the header and 4,096 lines.</summary>
    [Fact]
    public void AFullDocument_WritesEveryDiagnostic()
    {
        var diagnostics = Enumerable.Range(0, ModelDocument.MaximumDiagnostics)
            .Select(index => new SceneDiagnostic("row", DocumentText.Raw("Row " + index.ToString(CultureInfo.InvariantCulture)),
                SceneDiagnosticSeverity.Information))
            .ToArray();

        var lines = NativeDocumentDiagnosticLog.Format(Document("big", "big.src", diagnostics), 0)!.Split(Environment.NewLine);

        Assert.Equal(4096, ModelDocument.MaximumDiagnostics);
        Assert.Equal(4097, lines.Length);
        Assert.Equal("[Assets] big (big.src): Information: 4,096", lines[0]);
        Assert.Equal("  Information row: Row 0", lines[1]);
        Assert.Equal("  Information row: Row 4095", lines[^1]);
    }

    /// <summary>A message's own line breaks become spaces, so each diagnostic stays one line of the entry.</summary>
    [Fact]
    public void AMultiLineMessage_StaysOneLine()
    {
        var document = Document("level", "level.src",
            new SceneDiagnostic("note", DocumentText.Raw("first\r\nsecond\nthird"), SceneDiagnosticSeverity.Information));

        var lines = NativeDocumentDiagnosticLog.Format(document, 0)!.Split(Environment.NewLine);

        string[] expected = ["[Assets] level (level.src): Information: 1", "  Information note: first second third"];
        Assert.Equal(expected, lines);
    }

    /// <summary>A document without diagnostics has no entry, key or level other than Info.</summary>
    [Fact]
    public void ADocumentWithoutDiagnostics_HasNoEntry()
    {
        var document = Document("quiet", "quiet.src");

        Assert.Null(NativeDocumentDiagnosticLog.Format(document, 0));
        Assert.Null(NativeDocumentDiagnosticLog.DedupeKey(document, 0));
        Assert.Equal(LogLevel.Info, NativeDocumentDiagnosticLog.LevelOf(document));
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeDocumentDiagnosticLog.Format(document, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeDocumentDiagnosticLog.Format(document, -1));
    }

    /// <summary>
    ///     Equal adoptions share a key; a changed message, a changed severity, another scene or another source does not.
    ///     ⛔ Control: each change alone changes the key.
    /// </summary>
    [Fact]
    public void TheDedupeKey_ChangesWithAnyPartOfTheEntry()
    {
        var note = new SceneDiagnostic("note", DocumentText.Raw("Fact."), SceneDiagnosticSeverity.Information);
        var key = NativeDocumentDiagnosticLog.DedupeKey(Document("slot", "pack#1", note), 0);

        Assert.NotNull(key);
        Assert.Equal(key, NativeDocumentDiagnosticLog.DedupeKey(Document("slot", "pack#1",
            new SceneDiagnostic("note", DocumentText.Raw("Fact."), SceneDiagnosticSeverity.Information)), 0));
        Assert.NotEqual(key, NativeDocumentDiagnosticLog.DedupeKey(Document("slot", "pack#1",
            new SceneDiagnostic("note", DocumentText.Raw("Another fact."), SceneDiagnosticSeverity.Information)), 0));
        Assert.NotEqual(key, NativeDocumentDiagnosticLog.DedupeKey(Document("slot", "pack#1",
            new SceneDiagnostic("note", DocumentText.Raw("Fact."), SceneDiagnosticSeverity.Warning)), 0));
        Assert.NotEqual(key, NativeDocumentDiagnosticLog.DedupeKey(Document("slot", "pack#2", note), 0));
        Assert.NotEqual(key, NativeDocumentDiagnosticLog.DedupeKey(TwoScenes("slot", "pack#1", note), 1));
        Assert.Equal(key, NativeDocumentDiagnosticLog.DedupeKey(TwoScenes("slot", "pack#1", note), 0));
    }

    /// <summary>
    ///     An adoption repeating the previous one writes nothing (a Shadowkey frame or skin change re-adopts the same slot);
    ///     a changed one writes; a document without diagnostics writes nothing and is the previous adoption from then on;
    ///     forgetting (a source closed) writes the next adoption again.
    /// </summary>
    [Fact]
    public void TryTake_WritesEachAdoptionOnceUntilItChanges()
    {
        var log = new NativeDocumentDiagnosticLog();
        var first = Document("slot", "pack#1",
            new SceneDiagnostic("texture", DocumentText.Raw("Missing."), SceneDiagnosticSeverity.Warning));
        var changed = Document("slot", "pack#1",
            new SceneDiagnostic("texture", DocumentText.Raw("Missing twice."), SceneDiagnosticSeverity.Warning));

        Assert.True(log.TryTake(first, 0, out var text, out var level));
        Assert.Equal(NativeDocumentDiagnosticLog.Format(first, 0), text);
        Assert.Equal(LogLevel.Warn, level);
        Assert.False(log.TryTake(first, 0, out text, out _));
        Assert.Null(text);
        Assert.True(log.TryTake(changed, 0, out _, out _));
        Assert.False(log.TryTake(Document("quiet", "pack#2"), 0, out _, out _));
        Assert.True(log.TryTake(changed, 0, out _, out _));
        log.Forget();
        Assert.True(log.TryTake(changed, 0, out _, out _));
    }

    /// <summary>
    ///     The legacy viewer's notes: one Info entry naming the file and the count, one indented line per note; none for
    ///     none. One note is counted in the singular.
    /// </summary>
    [Fact]
    public void SceneNotes_AreOneEntryWithOneLineEach()
    {
        var entry = NativeDocumentDiagnosticLog.FormatSceneNotes("B0000002.RDB",
            ["Model 44005 was not found in ARCH3D.BSA.", "Texture 210 frame 3\nis missing."]);
        var single = NativeDocumentDiagnosticLog.FormatSceneNotes("chair.nif", ["Its texture is missing."]);

        string[] expected =
        [
            "[Assets] B0000002.RDB: 2 notes",
            "  Model 44005 was not found in ARCH3D.BSA.",
            "  Texture 210 frame 3 is missing."
        ];
        Assert.Equal(expected, entry!.Split(Environment.NewLine));
        string[] expectedSingle = ["[Assets] chair.nif: 1 note", "  Its texture is missing."];
        Assert.Equal(expectedSingle, single!.Split(Environment.NewLine));
        Assert.Null(NativeDocumentDiagnosticLog.FormatSceneNotes("chair.nif", []));
    }

    /// <summary>A one-scene document with no geometry, carrying only what the log reads.</summary>
    /// <param name="name">The document name.</param>
    /// <param name="identity">The source identity.</param>
    /// <param name="diagnostics">The diagnostics in reader order.</param>
    /// <returns>The document.</returns>
    private static ModelDocument Document(string name, string identity, params SceneDiagnostic[] diagnostics)
    {
        return new ModelDocument("test.native-diagnostics", name, [new SceneDefinition("scene", [])], [], [],
            sourceIdentity: identity, diagnostics: diagnostics);
    }

    /// <summary>The same document with two scenes.</summary>
    /// <param name="name">The document name.</param>
    /// <param name="identity">The source identity.</param>
    /// <param name="diagnostics">The diagnostics in reader order.</param>
    /// <returns>The document.</returns>
    private static ModelDocument TwoScenes(string name, string identity, params SceneDiagnostic[] diagnostics)
    {
        return new ModelDocument("test.native-diagnostics", name,
            [new SceneDefinition("first", []), new SceneDefinition("second", [])], [], [], sourceIdentity: identity,
            diagnostics: diagnostics);
    }
}

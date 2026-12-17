using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Verifies original voice identity, ambiguous candidates, source provenance, and LIP companionship.</summary>
public sealed class DialogueAudioIndexTests
{
    /// <summary>Original Oblivion race and sex directories remain distinct, including same-race alternate voices.</summary>
    [Fact]
    public void OblivionRetainsRaceSexPluginAndProvenance()
    {
        const string file = "ms14_ms14returnhome_0001c1cd_1.mp3";
        var index = DialogueAudioIndex.Create([
            Entry("oblivion.esm", "high elf/f", file, "voices1.bsa"),
            Entry("oblivion.esm", "high elf/m", file, "voices2.bsa"),
            Entry("oblivion.esm", "imperial/f", file, "voices2.bsa"),
            Entry("oblivion.esm", "high elf/f", file, "override.bsa"),
            Entry("other.esp", "high elf/f", file, "mod.bsa")], TestContext.Current.CancellationToken);

        var identity = new DialogueAudioIdentity("Oblivion.esm", 0x0501C1CD, 1);
        Assert.Equal(4, index.Resolve(identity).Candidates.Count);
        Assert.Equal(DialogueAudioMatchState.Ambiguous, index.Resolve(identity with { VoiceType = "high elf/f" }).State);
        Assert.Equal(DialogueAudioMatchState.Missing, index.Resolve(identity with { VoiceType = "high elf" }).State);
        var exact = index.Resolve(identity with { VoiceType = "HIGH ELF/F", Provenance = "voices1.bsa" });
        Assert.Equal(DialogueAudioMatchState.Resolved, exact.State);
        Assert.Equal("high elf/f", Assert.Single(exact.Candidates).VoiceType);
        Assert.Equal("mod.bsa", Assert.Single(index.Resolve(identity with { Plugin = "other.esp" }).Candidates).Audio.Source);
    }

    /// <summary>Race/sex LIP companions match the exact stem and do not cross sex or response boundaries.</summary>
    [Fact]
    public void OblivionLipCompanionAndCatalogKeepOriginalResponseIdentity()
    {
        var audio = Entry("Oblivion.esm", "high elf/f", "ms14_ms14returnhome_0001c1cd_1.mp3", "voices.bsa");
        var lip = Entry("Oblivion.esm", "high elf/f", "ms14_ms14returnhome_0001c1cd_1.lip", "lips.bsa");
        var entries = new[] { audio, lip,
            Entry("Oblivion.esm", "high elf/m", "ms14_ms14returnhome_0001c1cd_1.lip", "other.bsa"),
            Entry("Oblivion.esm", "high elf/f", "ms14_ms14returnhome_0001c1cd_2.lip", "other.bsa") };
        var index = DialogueAudioIndex.Create(entries, TestContext.Current.CancellationToken);
        var candidate = Assert.Single(index.Resolve(new("Oblivion.esm", 0x1C1CD, 1)).Candidates);
        Assert.Same(lip, Assert.Single(candidate.LipCompanions));
        var rows = DialogueAudioCatalog.Build(entries,
            [new("Oblivion.esm", 0x1C1CD, "Oblivion.esm", 42, [new(1, "Original response")])],
            ["Oblivion.esm"], TestContext.Current.CancellationToken);
        var row = Assert.Single(rows);
        Assert.Equal("matched", row.State);
        Assert.Equal("high elf/f", row.VoiceType);
        Assert.Equal("Original response", Assert.Single(row.Matches).Text);
    }

    /// <summary>An arbitrary extra folder is not an Oblivion sex directory, and malformed IDs still refuse.</summary>
    [Fact]
    public void OblivionRejectsUnknownSexAndExtraNesting()
    {
        var index = DialogueAudioIndex.Create([
            Entry("Oblivion.esm", "high elf/other", "topic_00001234_1.mp3", "voices.bsa"),
            Entry("Oblivion.esm", "high elf/f/extra", "topic_00001234_1.mp3", "voices.bsa"),
            Entry("Oblivion.esm", "high elf/f", "topic_1234_1.mp3", "voices.bsa"),
            Entry("Oblivion.esm", "high elf/f", "topic_00001234_256.mp3", "voices.bsa")],
            TestContext.Current.CancellationToken);
        Assert.Empty(index.Entries);
    }

    /// <summary>
    ///     Oblivion Remastered's altvoice and beggar folders under race and sex are voices of their own: race/sex alone
    ///     never selects them, and any other third folder, or one under a folder that is not a sex, is refused.
    /// </summary>
    [Fact]
    public void OblivionRemasteredAltvoiceAndBeggarFoldersAreVoicesOfTheirOwn()
    {
        const string file = "arenaannouncer_announcer_0004216e_1.mp3";
        var index = DialogueAudioIndex.Create([
            Entry("oblivion.esm", "imperial/m", file, "Oblivion - Voices2.bsa"),
            Entry("oblivion.esm", "imperial/m/altvoice", file, "Oblivion - Voices2.bsa"),
            Entry("oblivion.esm", "imperial/m/Beggar", file, "Oblivion - Voices2.bsa"),
            Entry("oblivion.esm", "imperial/m/extra", file, "Oblivion - Voices2.bsa"),
            Entry("oblivion.esm", "imperial/x/altvoice", file, "Oblivion - Voices2.bsa")],
            TestContext.Current.CancellationToken);

        var identity = new DialogueAudioIdentity("Oblivion.esm", 0x0004216E, 1);
        // By path: "altvoice/" sorts before the race/sex file's "arenaannouncer_", and "Beggar/" after it.
        Assert.Equal(["imperial/m/altvoice", "imperial/m", "imperial/m/Beggar"],
            index.Resolve(identity).Candidates.Select(candidate => candidate.VoiceType));
        Assert.Equal("imperial/m", Assert.Single(index.Resolve(identity with { VoiceType = "imperial/m" }).Candidates)
            .VoiceType);
        Assert.Equal("sound/voice/oblivion.esm/imperial/m/altvoice/" + file,
            Assert.Single(index.Resolve(identity with { VoiceType = "IMPERIAL/M/ALTVOICE" }).Candidates).Audio.Path);
    }

    /// <summary>Verifies equal local INFO IDs in different plugins never cross-match.</summary>
    [Fact]
    public void KeepsPluginIdentityWhenLocalFormIdsCollide()
    {
        var index = DialogueAudioIndex.Create([
            Entry("FalloutNV.esm", "MaleAdult01", "quest_topic_00001234_1.wav", "voices.bsa"),
            Entry("Other.esp", "MaleAdult01", "quest_topic_00001234_1.wav", "mod.bsa")], TestContext.Current.CancellationToken);
        var result = index.Resolve(new DialogueAudioIdentity("FALLOUTNV.ESM", 0x03001234, 1, "maleadult01"));
        Assert.Equal(DialogueAudioMatchState.Resolved, result.State);
        Assert.Equal("voices.bsa", Assert.Single(result.Candidates).Audio.Source);
    }

    /// <summary>Verifies voice, response, and provenance filters narrow identities without choosing a stem.</summary>
    [Fact]
    public void ReportsAmbiguityUntilVoiceAndProvenanceAreExplicit()
    {
        var index = DialogueAudioIndex.Create([
            Entry("Fallout3.esm", "Male", "topic_00001234_1.wav", "retail.bsa"),
            Entry("Fallout3.esm", "Male", "topic_00001234_1.wav", "prototype.bsa"),
            Entry("Fallout3.esm", "Female", "topic_00001234_1.wav", "retail.bsa"),
            Entry("Fallout3.esm", "Male", "topic_00001234_2.wav", "retail.bsa")], TestContext.Current.CancellationToken);
        Assert.Equal(3, index.Resolve(new DialogueAudioIdentity("Fallout3.esm", 0x1234, 1)).Candidates.Count);
        Assert.Equal(DialogueAudioMatchState.Ambiguous,
            index.Resolve(new DialogueAudioIdentity("Fallout3.esm", 0x1234, 1, "Male")).State);
        var exact = index.Resolve(new DialogueAudioIdentity("Fallout3.esm", 0x1234, 1, "Male", "prototype.bsa"));
        Assert.Equal("prototype.bsa", Assert.Single(exact.Candidates).Audio.Source);
        Assert.Equal(DialogueAudioMatchState.Missing,
            index.Resolve(new DialogueAudioIdentity("Fallout3.esm", 0x1234, 3)).State);
    }

    /// <summary>Verifies only same-stem LIP files accompany an audio entry and retain their own provenance.</summary>
    [Fact]
    public void PreservesLipCompanionsWithoutConflatingFilenameStems()
    {
        var audio = Entry("FalloutNV.esm", "Male", "quest_topic_00001234_1.mp3", "audio.bsa");
        var index = DialogueAudioIndex.Create([audio, audio,
            Entry("FalloutNV.esm", "Male", "quest_topic_00001234_1.lip", "lip.bsa"),
            Entry("FalloutNV.esm", "Male", "different_topic_00001234_1.lip", "other.bsa")], TestContext.Current.CancellationToken);
        var candidate = Assert.Single(index.Resolve(new DialogueAudioIdentity("FalloutNV.esm", 0x1234, 1)).Candidates);
        Assert.Equal("lip.bsa", Assert.Single(candidate.LipCompanions).Source);
    }

    /// <summary>Skyrim FUZ responses retain plugin, voice and source ambiguity; external LIPs never replace embedded data.</summary>
    [Fact]
    public void SkyrimFuzKeepsOriginalResponseAndEmbeddedLipOwnership()
    {
        var index = DialogueAudioIndex.Create([
            Entry("Skyrim.esm", "Male", "quest__00001234_1.fuz", "retail.bsa"),
            Entry("Skyrim.esm", "Male", "quest__00001234_1.fuz", "override.bsa"),
            Entry("Skyrim.esm", "Female", "quest__00001234_1.fuz", "retail.bsa"),
            Entry("Skyrim.esm", "Male", "quest__00001234_2.fuz", "retail.bsa"),
            Entry("Other.esp", "Male", "quest__00001234_1.fuz", "mod.bsa"),
            Entry("Skyrim.esm", "Male", "quest__00001234_1.lip", "other-lip.bsa")],
            TestContext.Current.CancellationToken);

        Assert.Equal(DialogueAudioMatchState.Ambiguous,
            index.Resolve(new DialogueAudioIdentity("Skyrim.esm", 0x1234, 1)).State);
        var resolved = index.Resolve(new DialogueAudioIdentity("Skyrim.esm", 0x02001234, 1, "Male", "override.bsa"));
        var candidate = Assert.Single(resolved.Candidates);
        Assert.Equal(DialogueAudioMatchState.Resolved, resolved.State);
        Assert.Equal("Skyrim.esm", candidate.Plugin);
        Assert.Equal("override.bsa", candidate.Audio.Source);
        Assert.Equal((byte)1, candidate.ResponseNumber);
        Assert.Empty(candidate.LipCompanions);
        Assert.Equal((byte)2, Assert.Single(index.Resolve(
            new DialogueAudioIdentity("Skyrim.esm", 0x1234, 2, "Male")).Candidates).ResponseNumber);
        Assert.Equal("mod.bsa", Assert.Single(index.Resolve(
            new DialogueAudioIdentity("Other.esp", 0x1234, 1)).Candidates).Audio.Source);
    }

    /// <summary>
    ///     The plugin folders that hold a voice file, each once (case ignored), in name order: the Plugins list of a
    ///     capture, which has no load order. A folder that holds only LIP files is not one.
    /// </summary>
    [Fact]
    public void PluginsNameEachVoiceFolderOnce()
    {
        var index = DialogueAudioIndex.Create([
            Entry("FalloutNV.esm", "MaleAdult01", "quest_topic_00001234_1.ogg", "voices.bsa"),
            Entry("falloutnv.esm", "FemaleAdult01", "quest_topic_00001234_1.ogg", "voices.bsa"),
            Entry("DeadMoney.esm", "MaleAdult01", "quest_topic_00005678_1.ogg", "dm.bsa"),
            Entry("LipsOnly.esp", "MaleAdult01", "quest_topic_00001234_1.lip", "lips.bsa")],
            TestContext.Current.CancellationToken);

        Assert.Equal(["DeadMoney.esm", "FalloutNV.esm"], index.Plugins);
        Assert.Empty(DialogueAudioIndex.Create([], TestContext.Current.CancellationToken).Plugins);
    }

    /// <summary>Verifies malformed filenames and unrelated container formats do not become voice matches.</summary>
    [Fact]
    public void RejectsMalformedNamesAndObservesCancellationForEmptyInput()
    {
        var index = DialogueAudioIndex.Create([
            Entry("FalloutNV.esm", "Male", "topic_1234_1.wav", "voices.bsa"),
            Entry("FalloutNV.esm", "Male", "topic_00001234_256.wav", "voices.bsa"),
            Entry("FalloutNV.esm", "Male", "topic_00001234_1.txt", "voices.bsa")], TestContext.Current.CancellationToken);
        Assert.Equal(DialogueAudioMatchState.Missing,
            index.Resolve(new DialogueAudioIdentity("FalloutNV.esm", 0x1234, 1)).State);
        Assert.Throws<OperationCanceledException>(() => DialogueAudioIndex.Create([], new CancellationToken(true)));
    }

    /// <summary>
    ///     A New Vegas PlayStation 3 voice line (<c>.adp</c>, IMA ADPCM) is a voice file like the PC's <c>.ogg</c>: it
    ///     resolves by plugin, INFO and response, and its same-stem <c>.lip</c> is its companion.
    /// </summary>
    [Fact]
    public void ANewVegasPlayStation3VoiceLineResolvesWithItsLip()
    {
        const string stem = "ves34vault_greeting_0015a207_1";
        var lip = Entry("falloutnv.esm", "femaleadult04", stem + ".lip", "FALLOUT - VOICES1.BSA");
        var index = DialogueAudioIndex.Create([
            Entry("falloutnv.esm", "femaleadult04", stem + ".adp", "FALLOUT - VOICES1.BSA"), lip
        ], TestContext.Current.CancellationToken);

        var resolution = index.Resolve(new DialogueAudioIdentity("FalloutNV.esm", 0x0015A207, 1));
        Assert.Equal(DialogueAudioMatchState.Resolved, resolution.State);
        var candidate = Assert.Single(resolution.Candidates);
        Assert.EndsWith(".adp", candidate.Audio.Path, StringComparison.Ordinal);
        Assert.Same(lip, Assert.Single(candidate.LipCompanions));
    }

    /// <summary>Constructs a source-relative synthetic voice entry without reading private payloads.</summary>
    private static GameFileEntry Entry(string plugin, string voice, string file, string source)
        => new($"sound/voice/{plugin}/{voice}/{file}", 12, source);
}

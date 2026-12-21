using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     What Find audio searches since the owner's answer of 2026-12-08: the checked plugins' voice folders, for the
///     voice types the speaker establishes, with no typed plugin or voice type. The game reads a line's voice only
///     from its owner's folder, so a file with the same local INFO id in another plugin's folder is another line's.
///     Near misses walked: another plugin's lone file chosen and played as this line (retail New Vegas: OldWorldBlues
///     INFO 0134D0 response 2 got a DeadMoney file); other plugins' files listed beside the owner's own; "One audio
///     match" reported with nothing chosen; a voice type filter that hides the owner's only files when the detected
///     voice is wrong; a voice type filter that drops every file when the speaker establishes none; a path or a
///     capture's name offered as a plugin.
/// </summary>
public sealed class DialogueAudioSearchTests
{
    private const string Line = "vfreeformgoodsprings_greeting_00001234_1.ogg";
    private const string ElsewhereLine = "nvdlc01generic_greeting_01005678_1.ogg";

    /// <summary>The Plugins list is the load order's plugin names, each once, with an owner it lacks put first.</summary>
    [Fact]
    public void PluginChoicesAreTheLoadOrdersPluginsWithTheOwnerFirstWhenMissing()
    {
        string[] order = ["FalloutNV.esm", "DeadMoney.esm", "falloutnv.esm", "capture.dmp", @"C:\Data\Mod.esp", " ", "Mod.esp"];

        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm", "Mod.esp"], DialogueAudioSearch.PluginChoices(order, "FalloutNV.esm"));
        Assert.Equal(["HonestHearts.esm", "FalloutNV.esm", "DeadMoney.esm", "Mod.esp"],
            DialogueAudioSearch.PluginChoices(order, "HonestHearts.esm"));
        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm", "Mod.esp"], DialogueAudioSearch.PluginChoices(order, null));
        Assert.Equal(["Owner.esl"], DialogueAudioSearch.PluginChoices([], "Owner.esl"));
        Assert.Empty(DialogueAudioSearch.PluginChoices([], "capture.dmp"));
    }

    /// <summary>
    ///     Oblivion Remastered: for a speaker of imperial/m the race/sex file stays chosen and its altvoice copy
    ///     follows it; a line recorded only in altvoice lists that copy, chosen by nobody, and is no voice fallback.
    ///     Another sex's copy is not the speaker's.
    /// </summary>
    [Fact]
    public void ARemasterAltvoiceCopyFollowsTheRaceAndSexFileAndIsNeverChosen()
    {
        var index = DialogueAudioIndex.Create([
            new GameFileEntry("sound/voice/oblivion.esm/imperial/m/topic_0004216e_1.mp3", 12, "v2.bsa"),
            new GameFileEntry("sound/voice/oblivion.esm/imperial/m/altvoice/topic_0004216e_1.mp3", 12, "v2.bsa"),
            new GameFileEntry("sound/voice/oblivion.esm/imperial/m/altvoice/topic_0004216f_1.mp3", 12, "v2.bsa"),
            new GameFileEntry("sound/voice/oblivion.esm/imperial/f/altvoice/topic_0004216e_1.mp3", 12, "v2.bsa")],
            TestContext.Current.CancellationToken);

        var both = DialogueAudioSearch.Find(index, 0x0004216E, 1, ["Oblivion.esm"], ["imperial/m"], "Oblivion.esm");
        var altOnly = DialogueAudioSearch.Find(index, 0x0004216F, 1, ["Oblivion.esm"], ["imperial/m"], "Oblivion.esm");

        Assert.Equal((0, false), (both.Selected, both.VoiceFallback));
        Assert.Equal(["imperial/m", "imperial/m/altvoice"], both.Candidates.Select(candidate => candidate.VoiceType));
        Assert.Equal((-1, false), (altOnly.Selected, altOnly.VoiceFallback));
        Assert.Equal("imperial/m/altvoice", Assert.Single(altOnly.Candidates).VoiceType);
    }

    [Fact]
    public void RefreshRetainsOnlyTheExactManualRecording()
    {
        var index = Index();
        var ambiguous = DialogueAudioSearch.Find(index, 0x1234, 1, ["FalloutNV.esm"], [], "FalloutNV.esm");
        var selected = ambiguous.Candidates[1];
        Assert.Equal(-1, ambiguous.SelectionFor(null));
        Assert.Equal(1, ambiguous.SelectionFor(selected));
        var excluded = DialogueAudioSearch.Find(index, 0x1234, 1, ["FalloutNV.esm"], ["FemaleAdult01"], "FalloutNV.esm");
        Assert.Equal(0, excluded.SelectionFor(null));
        Assert.Equal(-1, excluded.SelectionFor(selected));
        Assert.Equal(1, ambiguous.SelectionFor(selected));
        Assert.Contains(selected.Audio.Source, index.SourcesForPlugins(["falloutnv.esm"]));
        Assert.Empty(index.SourcesForPlugins(["Missing.esp"]));
    }

    /// <summary>With no voice type established, every voice folder's file of the response is found.</summary>
    [Fact]
    public void NoVoiceTypeKeepsEveryVoice()
    {
        var result = DialogueAudioSearch.Find(Index(), 0x01001234, 1, ["FalloutNV.esm"], [], "FalloutNV.esm");

        Assert.Equal(["FemaleAdult01", "MaleAdult01"], result.Candidates.Select(candidate => candidate.VoiceType));
        Assert.Equal(-1, result.Selected);
        Assert.Equal("DialogueAudio_Ambiguous", result.StatusKey);
    }

    /// <summary>The speaker's voice types keep only their folders' files; the line's one file left is chosen.</summary>
    [Fact]
    public void TheSpeakersVoiceTypesNarrowTheFiles()
    {
        var one = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["FalloutNV.esm"], ["maleadult01"], "FalloutNV.esm");
        Assert.Equal("MaleAdult01", Assert.Single(one.Candidates).VoiceType);
        Assert.Equal(0, one.Selected);
        Assert.False(one.VoiceFallback);
        Assert.Equal("DialogueAudio_Resolved", one.StatusKey);

        var both = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["FalloutNV.esm"], ["MaleAdult01", "FemaleAdult01"],
            "FalloutNV.esm");
        Assert.Equal(2, both.Candidates.Count);
        Assert.Equal(-1, both.Selected);
        Assert.Equal("DialogueAudio_Ambiguous", both.StatusKey);
    }

    /// <summary>
    ///     A detected voice the line has no file in lists every voice of the line instead, with nothing chosen, even a
    ///     single file: the speaker rule is ours and nothing typed can correct it now. Other plugins' files stay out.
    /// </summary>
    [Fact]
    public void ADetectedVoiceWithNoFileListsEveryVoiceOfTheLine()
    {
        var every = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["FalloutNV.esm", "Mod.esp"], ["MaleOld"], "FalloutNV.esm");
        Assert.Equal(["FemaleAdult01", "MaleAdult01"], every.Candidates.Select(candidate => candidate.VoiceType));
        Assert.All(every.Candidates, candidate => Assert.Equal("FalloutNV.esm", candidate.Plugin));
        Assert.Equal(-1, every.Selected);
        Assert.True(every.VoiceFallback);
        Assert.Equal("DialogueAudio_VoiceNotFound", every.StatusKey);

        var single = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp"], ["MaleOld"], "Mod.esp");
        Assert.Equal("MaleAdult01", Assert.Single(single.Candidates).VoiceType);
        Assert.Equal(-1, single.Selected);
        Assert.Equal("DialogueAudio_VoiceNotFound", single.StatusKey);

        var unowned = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp", "FalloutNV.esm"], ["MaleOld"], null);
        Assert.Equal(3, unowned.Candidates.Count);
        Assert.Equal("DialogueAudio_VoiceNotFound", unowned.StatusKey);
    }

    /// <summary>
    ///     When the owner's folder holds the line, another plugin's file with the same local INFO id is another line's
    ///     and is not listed; without an owner (a capture) every folder's file counts and nothing is chosen among them.
    /// </summary>
    [Fact]
    public void TheOwnersFolderHoldsTheLine()
    {
        var owned = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp", "FalloutNV.esm"], ["MaleAdult01"],
            "FalloutNV.esm");
        Assert.Equal("FalloutNV.esm", Assert.Single(owned.Candidates).Plugin);
        Assert.Equal(0, owned.Selected);
        Assert.Equal("DialogueAudio_Resolved", owned.StatusKey);

        var unowned = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp", "FalloutNV.esm"], ["MaleAdult01"], null);
        Assert.Equal(["Mod.esp", "FalloutNV.esm"], unowned.Candidates.Select(candidate => candidate.Plugin));
        Assert.Equal(-1, unowned.Selected);
        Assert.Equal("DialogueAudio_Ambiguous", unowned.StatusKey);
    }

    /// <summary>
    ///     The owner's folder holds no file for the line, and one other plugin's folder holds a file with its local
    ///     id: that file is listed as another line's, and nothing is chosen (it is never reported as one match).
    /// </summary>
    [Fact]
    public void AnotherPluginsLoneFileIsNeverChosen()
    {
        var result = DialogueAudioSearch.Find(Index(), 0x00005678, 1, ["FalloutNV.esm", "DeadMoney.esm"], [],
            "FalloutNV.esm");

        Assert.Equal("DeadMoney.esm", Assert.Single(result.Candidates).Plugin);
        Assert.Equal(-1, result.Selected);
        Assert.True(result.OtherPluginsOnly);
        Assert.Equal("DialogueAudio_OtherPluginOnly", result.StatusKey);

        // Other plugins' files keep the voice filter: they are other lines, so no voice fallback reaches them.
        var filtered = DialogueAudioSearch.Find(Index(), 0x00005678, 1, ["FalloutNV.esm", "DeadMoney.esm"],
            ["FemaleAdult01"], "FalloutNV.esm");
        Assert.Empty(filtered.Candidates);
        Assert.Equal("DialogueAudio_Missing", filtered.StatusKey);
    }

    /// <summary>
    ///     Only the plugins passed are searched; a repeated, blank or path-like name is searched once or not at all.
    ///     The owner not checked leaves only other plugins' files, none chosen.
    /// </summary>
    [Fact]
    public void OnlyTheCheckedPluginsAreSearched()
    {
        var ownerNotChecked = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp", "MOD.ESP", " ", "sound/voice"],
            [], "FalloutNV.esm");
        Assert.Equal("Mod.esp", Assert.Single(ownerNotChecked.Candidates).Plugin);
        Assert.Equal(-1, ownerNotChecked.Selected);
        Assert.Equal("DialogueAudio_OtherPluginOnly", ownerNotChecked.StatusKey);

        var unowned = DialogueAudioSearch.Find(Index(), 0x1234, 1, ["Mod.esp", "MOD.ESP", " ", "sound/voice"], [], null);
        Assert.Equal("Mod.esp", Assert.Single(unowned.Candidates).Plugin);
        Assert.Equal(0, unowned.Selected);
        Assert.Equal("DialogueAudio_Resolved", unowned.StatusKey);

        Assert.Empty(DialogueAudioSearch.Find(Index(), 0x1234, 1, [], [], "FalloutNV.esm").Candidates);
    }

    /// <summary>The response number and the INFO's local 24 bits must both match.</summary>
    [Fact]
    public void TheResponseIdentityMustMatch()
    {
        Assert.Empty(DialogueAudioSearch.Find(Index(), 0x1234, 2, ["FalloutNV.esm"], [], null).Candidates);
        Assert.Empty(DialogueAudioSearch.Find(Index(), 0x1235, 1, ["FalloutNV.esm"], [], null).Candidates);
    }

    private static DialogueAudioIndex Index() => DialogueAudioIndex.Create([
        Entry("FalloutNV.esm", "MaleAdult01", Line, "voices.bsa"),
        Entry("FalloutNV.esm", "FemaleAdult01", Line, "voices.bsa"),
        Entry("Mod.esp", "MaleAdult01", Line, "mod.bsa"),
        Entry("DeadMoney.esm", "MaleAdult01", ElsewhereLine, "deadmoney.bsa")], TestContext.Current.CancellationToken);

    /// <summary>Constructs a source-relative synthetic voice entry without reading private payloads.</summary>
    private static GameFileEntry Entry(string plugin, string voice, string file, string source)
        => new($"sound/voice/{plugin}/{voice}/{file}", 12, source);
}

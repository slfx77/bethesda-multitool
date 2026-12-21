using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue audio box's Source details after the owner's answer of 2026-12-08: "I don't think the lip or ini
///     settings are necessary. The voice types should be detected automatically. The plugins should be a dropdown or
///     flyout with a list of checkboxes as we already have that list from the load order." App/** is compiled by no
///     test, so the shape is pinned in source; the search, the checks and the voice types are tested for real in
///     DialogueAudioSearchTests, DialogueAudioPluginChecksTests and DialogueVoiceTypesTests.
/// </summary>
public sealed class DialogueAudioSourceDetailsSourceContractTests
{
    /// <summary>
    ///     Source details holds the identity, the Plugins drop-down, Find audio, the files found and the two status
    ///     lines, in that order, and nothing typed: no plugin or voice box, no head-motion INI controls, no Inspect LIP.
    /// </summary>
    [Fact]
    public void SourceDetailsHoldThePluginsListAndNoTypedOrInspectionControls()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()",
            "internal void SetHostBoundsHeight(");
        SourceContract.AssertOrderIgnoringWhitespace(create, "var details = new StackPanel",
            "details.Children.Add(_identityText);", "details.Children.Add(_plugins.View);",
            "_recordingRow.Children.Add(_matches);", "Grid.SetColumn(_resolve, 1);", "_recordingRow.Children.Add(_resolve);",
            "details.Children.Add(_recordingRow);", "details.Children.Add(_selectionStatus);", "details.Children.Add(_missingRecording);",
            "details.Children.Add(_status);", "details.Children.Add(_speechStatus);", "_sourceDetails.Content = details;");
        Assert.Equal(7, SourceContract.CountOccurrences(create, "details.Children.Add("));

        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "private readonly DialogueAudioPluginList _plugins = new();", control);
        foreach (var removed in new[]
                 {
                     "TextBox _plugin", "TextBox _voice", "_inspectLip", "InspectLip_Click", "DialogueLipInspector.ShowAsync",
                     "\"DialogueAudio_PluginRequired\"", "\"DialogueAudio_AllVoices\"", "HeadSettings"
                 })
        {
            Assert.DoesNotContain(removed, control, StringComparison.Ordinal);
            Assert.DoesNotContain(removed, layout, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The head-motion INI input is gone with the part that held it, and the speaker preview keeps the original
    ///     game's default head-motion values: no settings travel to ActorSpeechPlayback.Prepare, whose default they are.
    ///     Only the Dialogue audio box's files are pinned: the CLI capture runner (DialogueSpeakNativeRunner) keeps
    ///     FnvSpeechHeadSettings for its --head-settings option.
    /// </summary>
    [Fact]
    public void TheHeadMotionIniInputIsGoneAndThePreviewKeepsTheGameDefaults()
    {
        Assert.DoesNotContain(SourceContract.ProductionSourcePaths, path =>
            Path.GetFileName(path).Equals("DialogueAudioControl.HeadSettings.cs", StringComparison.OrdinalIgnoreCase));
        foreach (var file in new[] { "DialogueAudioControl.cs", "DialogueAudioControl.Layout.cs",
                     "DialogueAudioControl.Speech.cs", "DialogueActorPreview.cs" })
        {
            Assert.DoesNotContain("HeadSettings", SourceContract.ReadAppSource(file), StringComparison.Ordinal);
        }

        var preview = SourceContract.ReadAppSource("DialogueActorPreview.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "ActorSpeechPlayback.Prepare(epoch, selection, timeline, face, updatesPerSecond, token);", preview);
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        var ready = SourceContract.Extract(speech, "var statusKey = (originalSkyrim, face.HeadTarget is not null) switch",
            "RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, statusKey,");
        SourceContract.AssertOrder(ready, "\"DialogueSpeech_SkyrimReady\"", "\"DialogueSpeech_Ready\"",
            "\"DialogueSpeech_HeadReady\"");

        var playback = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Actors", "Dialogue",
            "ActorSpeechPlayback.cs");
        Assert.Contains("headSettings ?? FnvSpeechHeadSettings.Defaults", playback, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The LIP reader the speaker preview needs stays; the Inspect LIP dialog and its frame browser are gone, and
    ///     the CLI's <c>lip inspect</c> still shows the stored weights.
    /// </summary>
    [Fact]
    public void OnlyTheLipReaderTheSpeakerPreviewNeedsRemains()
    {
        var inspector = SourceContract.ReadAppSource("DialogueLipInspector.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "internal static LipTimeline ReadTimeline(BethesdaBrowseSource source, GameFileEntry companion, CancellationToken token)",
            inspector);
        foreach (var removed in new[] { "ShowAsync", "ContentDialog", "NumberBox", "AddTimeline", "AddFuzMetadata",
                     "DialogueLip_Title" })
        {
            Assert.DoesNotContain(removed, inspector, StringComparison.Ordinal);
        }

        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Contains("DialogueLipInspector.ReadTimeline(source, candidate.LipCompanions[0], token)", speech,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A response reads its owner and its speaker's voice types before the search runs, and Find audio waits for
    ///     both; the search is Core's, over the checked plugins, and its status gets the file count, the owner and the
    ///     voice types (the VoiceNotFound text names them as {2}).
    /// </summary>
    [Fact]
    public void TheResponseFindsItsVoiceTypesBeforeSearchingTheCheckedPlugins()
    {
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var show = SourceContract.Extract(control, "internal async Task ShowResponseAsync(",
            "private async Task<IReadOnlyList<string>> ReadVoiceTypesAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(show, "IReadOnlyList<string> loadOrderPlugins,",
            "_resolve.IsEnabled = false;", "DialoguePluginIdentity.ResolveOwner(recordPath, originalInfo)",
            "await TrackMetadataAsync(() => ReadVoiceTypesAsync(speakerRecords, selectedInfo));",
            "if (generation != _generation || _disposed) return;",
            "_voiceTypes = voiceTypes;", "var choices = DialogueAudioSearch.PluginChoices(loadOrderPlugins, _owner);",
            "_plugins.Set(choices.Count > 0 ? choices : _indexPlugins);", "_resolve.IsEnabled = true;",
            "await ResolveAsync();");

        var resolve = SourceContract.Extract(control, "private async Task ResolveAsync()",
            "private static async Task<DialogueAudioIndex> BuildIndexAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(resolve, "var index = await _index;",
            "_indexPlugins = index.Plugins;", "if (_plugins.Count == 0) _plugins.Set(index.Plugins);", "var plugins = _plugins.Checked;",
            "\"DialogueAudio_NoPluginChecked\"", "DialogueAudioSearch.Find(index, identity.OriginalInfoFormId,",
            "plugins, voiceTypes, owner);",
            "var selected = result.SelectionFor(_userChoice);", "if (selected >= 0)",
            "_applyingSearchSelection = true;", "_matches.SelectedIndex = selected;",
            "index.SourcesForPlugins(plugins)", "_missingRecording.IsOpen = true;");
        Assert.DoesNotContain("index.Resolve(", resolve, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Reading the voice types cannot leave Find audio disabled on "Loading": any failure but cancellation is
    ///     logged and establishes none, so every voice is searched.
    /// </summary>
    [Fact]
    public void AVoiceTypeFailureSearchesEveryVoice()
    {
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var read = SourceContract.Extract(control, "private async Task<IReadOnlyList<string>> ReadVoiceTypesAsync(",
            "internal async Task ShowVoiceLineAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(read, "try",
            "return await Task.Run(() => DialogueVoiceTypes.Resolve(records, info, _lifetime.Token), _lifetime.Token);",
            "catch (Exception exception) when (exception is not OperationCanceledException)",
            "Logger.Instance.Warn(\"[DialogueAudio] Voice types could not be read: {0}\", exception);", "return [];");
    }

    /// <summary>
    ///     The Plugins list is a drop-down button whose flyout holds a check box per plugin, a collaborator class and
    ///     not another part of the control, with Core's checks as its state. Its accessible name is its visible text
    ///     (label in name): one key and the same counts for both.
    /// </summary>
    [Fact]
    public void ThePluginsListIsADropDownOfCheckBoxes()
    {
        var list = SourceContract.ReadAppSource("DialogueAudioPluginList.cs");
        Assert.Contains("internal sealed class DialogueAudioPluginList", list, StringComparison.Ordinal);
        Assert.DoesNotContain("partial", list, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(list, "View = new DropDownButton", "Flyout = new Flyout",
            "Content = new ScrollViewer", "Content = _items,");
        SourceContract.AssertOrderIgnoringWhitespace(list, "var checks = _checks.For(plugins);",
            "if (ReferenceEquals(checks, _checks))", "return;", "new CheckBox { Content = plugin, Tag = plugin, IsChecked = checks.IsChecked(plugin) };",
            "box.Checked += Plugin_Changed;", "box.Unchecked += Plugin_Changed;");
        SourceContract.AssertOrderIgnoringWhitespace(list, "_checks = _checks.With(plugin, box.IsChecked == true);",
            "ShowSummary();", "ChecksChanged?.Invoke();");
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        Assert.Contains("_plugins.ChecksChanged += Plugins_Changed;", control, StringComparison.Ordinal);
        Assert.Contains("_plugins.ChecksChanged -= Plugins_Changed;", control, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("if (_resolve.IsEnabled) await ResolveAsync();", control);
        SourceContract.AssertContainsIgnoringWhitespace("if (!_applyingSearchSelection) _userChoice = candidate;", control);
        var summary = SourceContract.Extract(list, "private void ShowSummary()", "\n    }");
        SourceContract.AssertOrderIgnoringWhitespace(summary,
            "RuntimeLocalization.Set(_summary, TextBlock.TextProperty, \"DialogueAudio_PluginsSummary\", checkedCount, total);",
            "RuntimeLocalization.Set(View, AutomationProperties.NameProperty, \"DialogueAudio_PluginsSummary\", checkedCount, total);");
        Assert.Equal(1, SourceContract.CountOccurrences(list, "AutomationProperties.NameProperty"));
        Assert.DoesNotContain("\"DialogueAudio_Plugins\"", list, StringComparison.Ordinal);
    }

    /// <summary>The Dialogue tab passes the load order's plugin names and the records the speakers come from.</summary>
    [Fact]
    public void TheTabPassesTheLoadOrdersPluginsAndRecords()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueAudio.cs");
        var lookup = SourceContract.Extract(tab, "private async Task ShowDialoguePartAsync(", "\n    }");
        SourceContract.AssertOrderIgnoringWhitespace(lookup, "var records = _session.EffectiveRecords;",
            "var view = _session.LoadOrder.SelectedView;", "view.Order.Entries.Select(entry => entry.Name)",
            "_session.LoadOrder.Entries.Select(entry => entry.FilePath)",
            "DialogueAudioPanel.ShowResponseAsync(origin.InfoFormId, number,",
            "origin.RecordPath, origin.UsePluginHeader, plugins, records, view,");
        Assert.DoesNotContain("VoiceTypes.FirstOrDefault", lookup, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The strings of the removed controls are gone, the new ones are present, and none of the new or reworded
    ///     ones holds a dash. Every status key Core's search result names has a string, and the strings the speaker
    ///     preview still shows no longer point to the removed Inspect LIP dialog.
    /// </summary>
    [Fact]
    public void TheStringsFollowTheControls()
    {
        var strings = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        foreach (var removed in new[]
                 {
                     "DialogueAudio_Plugin", "DialogueAudio_Plugins", "DialogueAudio_Voice", "DialogueAudio_AllVoices",
                     "DialogueAudio_PluginRequired", "DialogueAudio_OwnerResolved", "DialogueAudio_InspectLip",
                     "DialogueLip_Title", "DialogueLip_Frame", "DialogueLip_FuzTitle", "DialogueSpeech_HeadSettingsPath",
                     "DialogueSpeech_HeadSettingsApply", "DialogueSpeech_HeadSettingsDefaults",
                     "DialogueSpeech_HeadSettingsReady"
                 })
        {
            Assert.DoesNotContain($"<data name=\"{removed}\"", strings, StringComparison.Ordinal);
        }

        var result = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Media", "Audio", "Dialogue",
            "DialogueAudioSearchResult.cs");
        string[] statuses =
        [
            "DialogueAudio_Missing", "DialogueAudio_OtherPluginOnly", "DialogueAudio_VoiceNotFound",
            "DialogueAudio_Resolved", "DialogueAudio_Ambiguous"
        ];
        SourceContract.AssertOrder(result, statuses.Select(key => $"\"{key}\"").ToArray());
        foreach (var checkedText in statuses.Concat(new[]
                 {
                     "DialogueAudio_PluginsSummary", "DialogueAudio_NoPluginChecked", "DialogueLip_Ambiguous",
                     "DialogueLip_ReadFailed", "DialogueLip_SizeLimit", "DialogueLip_Unreadable",
                     "DialogueLip_ProvenanceChanged", "DialogueSpeech_SkyrimUnsupported"
                 }))
        {
            var value = SourceContract.Extract(strings, $"<data name=\"{checkedText}\"", "</data>");
            Assert.DoesNotContain("—", value, StringComparison.Ordinal);
            Assert.DoesNotContain("–", value, StringComparison.Ordinal);
            Assert.DoesNotContain("--", value, StringComparison.Ordinal);
            Assert.DoesNotContain("inspect", value, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("{2}", SourceContract.Extract(strings, "<data name=\"DialogueAudio_VoiceNotFound\"", "</data>"),
            StringComparison.Ordinal);
        Assert.Contains("{1}", SourceContract.Extract(strings, "<data name=\"DialogueAudio_OtherPluginOnly\"", "</data>"),
            StringComparison.Ordinal);

        // The keys the preview still reads stay.
        foreach (var kept in new[] { "DialogueLip_Missing", "DialogueLip_Ambiguous", "DialogueLip_ReadFailed",
                     "DialogueLip_SizeLimit", "DialogueLip_Unreadable", "DialogueLip_ProvenanceChanged",
                     "DialogueLip_FuzEmpty", "DialogueSpeech_HeadReady" })
        {
            Assert.Contains($"<data name=\"{kept}\"", strings, StringComparison.Ordinal);
        }
    }
}

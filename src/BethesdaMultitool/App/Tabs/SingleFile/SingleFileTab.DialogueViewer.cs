using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Dialogue tab: interactive conversation navigation with quest/NPC picker.
/// </summary>
public sealed partial class SingleFileTab
{
    #region Dialogue Reset

    private void ResetDialogueViewer()
    {
        DialogueViewsSidecar.Reset();
        DialogueAudioPanel.ResetResponse();
        DialogueViewerPlaceholder.Visibility = Visibility.Visible;
        DialogueViewerContent.Visibility = Visibility.Collapsed;
        DialogueViewerProgressBar.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(DialogueViewerStatusText, "Empty_RunAnalysisForDialogues");
        DialoguePickerTree.RootNodes.Clear();
        DialogueConversationPanel.Children.Clear();
        DialogueChoicesPanel.Children.Clear();
        DialogueChoicesHeader.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(DialogueHeaderText, "Empty_SelectDialogueTopic");
        DialogueBrowseMode.SelectedIndex = 0;
        DialogueSearchBox.Text = "";
        _dialoguePickerByQuest = true;
        _dialogueShowEditorIds = false;
        _visitedTopicFormIds.Clear();
        _currentDialogueTopic = null;
        _dialogueSpeakerFilter = null;
        _dialogueQuestFilter = null;
        _dialogueSearchDebounceToken?.Dispose();
        _dialogueSearchDebounceToken = null;
        _dialogueWhenContext = null;
    }

    #endregion

    #region Cross-Tab Dialogue Navigation

    /// <summary>
    ///     Attempts to navigate to a dialogue record (INFO or DIAL) in the Dialogue tab.
    ///     Returns true if the FormID was found and navigation was initiated.
    /// </summary>
    private bool TryNavigateToDialogueRecord(uint formId)
    {
        if (_session.DialogueFormIdIndex == null && IsUnpopulatedTes3DialogueRecord(formId))
        {
            // Morrowind: a Choice step, DIAL or INFO link invoked before the Dialogue tab was populated. Populate it
            // (single-flight), then route through the index it fills.
            TrySelectSubTab(AnalysisSubTab.Dialogue);
            _tasks.Post("navigate-dialogue", async navigationToken =>
            {
                await _tasks.RunExclusiveAsync("populate-dialogue", PopulateDialogueViewerAsync);
                if (!navigationToken.IsCancellationRequested
                    && _session.DialogueFormIdIndex?.ContainsKey(formId) == true)
                {
                    _ = TryNavigateToDialogueRecord(formId);
                }
            });
            return true;
        }

        if (_session.DialogueFormIdIndex == null || !_session.DialogueFormIdIndex.TryGetValue(formId, out var topic))
        {
            return false;
        }

        TrySelectSubTab(AnalysisSubTab.Dialogue);

        if (!_session.DialogueViewerPopulated && _session.SemanticResult != null)
        {
            _tasks.Post("populate-dialogue", PopulateDialogueViewerAsync);
        }

        _dialogueSpeakerFilter = null;
        _dialogueQuestFilter = null;
        var displayText = DialogueViewerHelper.ResolveTopicDisplayText(topic);
        var firstInfo = topic.InfoChain.FirstOrDefault()?.Info;
        NavigateToDialogueTopic(topic, pushToStack: _currentDialogueTopic != null,
            promptText: displayText, promptSourceInfo: firstInfo);
        return true;
    }

    /// <summary>
    ///     Morrowind before the Dialogue tab was populated: a Choice step id, or a DIAL or INFO of the primary (stamp
    ///     0x00) or of load-order entry i (stamp i + 1, as LoadOrder.BuildMergedRecordsFrom stamps it).
    /// </summary>
    private bool IsUnpopulatedTes3DialogueRecord(uint formId)
    {
        if (_session.DialogueViewerPopulated || _session.SemanticResult is not { IsTes3: true } primary)
        {
            return false;
        }

        if (formId >= Tes3DialogueTreeBuilder.FirstChoiceStepFormId)
        {
            return true;
        }

        var stamp = (int)(formId >> 24);
        RecordCollection? records = primary;
        if (stamp > 0)
        {
            records = stamp <= _session.LoadOrder.Entries.Count ? _session.LoadOrder.Entries[stamp - 1].Records : null;
        }

        var local = formId & 0x00FFFFFFu;
        return records is not null &&
               (records.DialogTopics.Exists(topic => topic.FormId == local) ||
                records.Dialogues.Exists(info => info.FormId == local));
    }

    #endregion

    #region Dialogue Fields

    private readonly HashSet<uint> _visitedTopicFormIds = new();

    private bool _dialoguePickerByQuest = true;
    private bool _dialogueShowEditorIds;
    private TopicDialogueNode? _currentDialogueTopic;
    private InfoDialogueNode? _selectedResponseNode;
    private uint? _dialogueSpeakerFilter;
    private uint? _dialogueQuestFilter;
    private CancellationTokenSource? _dialogueSearchDebounceToken;
    private ResponseWhenContext? _dialogueWhenContext;
    private BethesdaGame DialogueGame => _session.EffectiveRecords?.Game ?? _session.SemanticResult?.Game ?? GameProfiles.DefaultGame;

    #endregion

    #region Dialogue Population

    private async Task PopulateDialogueViewerAsync(CancellationToken cancellationToken)
    {
        if (_session.DialogueViewerPopulated)
        {
            return;
        }

        DialogueViewerProgressBar.Visibility = Visibility.Visible;
        DialogueViewerStatusText.Text = _session.IsEsmFile
            ? Strings.Status_LoadingDialogueData
            : Strings.Status_ParsingDialogueData;

        try
        {
            if (_session.SemanticResult == null)
            {
                DialogueViewerProgressBar.IsIndeterminate = false;
                await EnsureSemanticParseAsync();
            }

            // A new-file load may have canceled this populate while the parse ran; stop before
            // writing into the (possibly reopened) session.
            cancellationToken.ThrowIfCancellationRequested();

            var selectedView = await GetSelectedLoadOrderViewAsync();
            cancellationToken.ThrowIfCancellationRequested();
            var result = selectedView?.Records ?? _session.SemanticResult;
            if (result?.DialogueTree == null)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                return;
            }

            RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_BuildingDialogueViewer");

            Tes3DialogueContext? tes3 = null;
            if (result.IsTes3)
            {
                // Morrowind: the whole load order, topics merged by name (the selection view is FO3/FNV/Skyrim
                // only, so the entries are merged here as the Data tab merges them). Every other game reads what
                // it read before.
                var primary = result;
                var entries = _session.LoadOrder.Entries.ToList();
                var primaryPath = _session.IsEsmFile ? _session.FilePath : null;
                string[] pluginNames =
                [
                    Path.GetFileName(_session.FilePath ?? ""),
                    .. entries.Select(entry => entry.DisplayName)
                ];
                var generation = _session.DialogueLoadOrderGeneration;
                (result, tes3) = await Task.Run(() =>
                {
                    var merged = (entries.Count == 0 ? null : LoadOrder.BuildMergedRecordsFrom(entries, primaryPath))
                        ?.MergeWith(primary) ?? primary;
                    Tes3PluginNames.Register(merged, pluginNames);
                    return (merged, Tes3DialogueContext.For(merged));
                }, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (generation != _session.DialogueLoadOrderGeneration)
                {
                    // The load order changed during the merge: drop this result; the tab is not marked populated.
                    return;
                }
            }

            _session.DialogueTes3 = tes3;
            _session.DialogueTree = tes3?.Dialogue.Tree ?? result.DialogueTree;

            var npcsWithFullName = new HashSet<uint>(
                result.Npcs.Where(n => n.FullName != null || result.FormIdToDisplayName.ContainsKey(n.FormId))
                    .Select(n => n.FormId));
            npcsWithFullName.UnionWith(
                result.Creatures.Where(c => c.FullName != null || result.FormIdToDisplayName.ContainsKey(c.FormId))
                    .Select(c => c.FormId));
            _session.TopicsBySpeaker =
                DialogueMetadataBuilder.BuildTopicsBySpeaker(_session.DialogueTree, npcsWithFullName);

            _session.DialogueFormIdIndex =
                DialogueMetadataBuilder.BuildDialogueFormIdIndex(_session.DialogueTree);
            if (tes3 is not null)
            {
                // Back and Forward restore a Choice step, and a link to a DIAL the merge folded opens its topic.
                foreach (var step in tes3.Dialogue.ChoiceSteps)
                {
                    _session.DialogueFormIdIndex.TryAdd(step.TopicFormId, step);
                }

                foreach (var (alias, aliasTopic) in tes3.Dialogue.TopicAliases)
                {
                    _session.DialogueFormIdIndex.TryAdd(alias, aliasTopic);
                }
            }

            _session.DialogueQuestTopics = DialogueQuestTopicIndex.Build(_session.DialogueTree, result.Game);

            // Each response's condition lines and, for Oblivion, Fallout 3 and New Vegas, its new-game mark.
            var whenRecords = result;
            var whenResolver = _session.EffectiveResolver ?? result.CreateResolver();
            IStringCatalog whenStrings = MainWindow.Instance?.DisplayLanguage
                                         ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
            _dialogueWhenContext = await Task.Run(
                () => DialogueResponseWhen.CreateContext(whenRecords, whenResolver, whenStrings), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            BuildDialoguePickerTree(_session.DialogueTree, byQuest: true);

            DialogueViewerPlaceholder.Visibility = Visibility.Collapsed;
            DialogueViewerContent.Visibility = Visibility.Visible;
            _session.DialogueViewerPopulated = true;
        }
        finally
        {
            DialogueViewerProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private string ResolveFormName(uint formId)
    {
        return _session.EffectiveResolver?.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}";
    }

    private string ResolveEditorId(uint formId)
    {
        return _session.EffectiveResolver?.ResolveEditorId(formId) ?? $"0x{formId:X8}";
    }

    private string? ResolveQuestVariable(uint questFormId, uint varIndex)
    {
        var quests = _session.EffectiveRecords?.Quests;
        if (quests == null)
        {
            return null;
        }

        var quest = quests.FirstOrDefault(q => q.FormId == questFormId);
        return quest?.Variables.FirstOrDefault(v => v.Index == varIndex)?.Name;
    }

    #endregion

    #region Dialogue Picker Tree

    private void BuildDialoguePickerTree(DialogueTreeResult tree, bool byQuest, string? searchQuery = null)
    {
        _dialoguePickerByQuest = byQuest;
        DialoguePickerTree.RootNodes.Clear();

        List<TreeViewNode> nodes;
        if (byQuest)
        {
            if (_session.DialogueQuestTopics is not { } questTopics)
            {
                return;
            }

            nodes = DialoguePickerTreeBuilder.BuildQuestPickerNodes(
                tree, questTopics, searchQuery, _dialogueShowEditorIds ? ResolveEditorId : ResolveFormName);
        }
        else if (_session.TopicsBySpeaker != null)
        {
            nodes = DialoguePickerTreeBuilder.BuildNpcPickerNodes(
                _session.TopicsBySpeaker,
                _dialogueShowEditorIds ? ResolveEditorId : ResolveFormName,
                searchQuery);
        }
        else
        {
            return;
        }

        foreach (var node in nodes)
        {
            DialoguePickerTree.RootNodes.Add(node);
        }
    }

#pragma warning disable CA1822 // XAML event handlers cannot be static
    private void DialoguePickerTree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
#pragma warning restore CA1822
    {
        DialoguePickerTreeBuilder.ExpandCategoryNode(
            args, _dialoguePickerByQuest,
            ResolveFormName, _dialogueShowEditorIds);
    }

    private void DialoguePickerTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not TreeViewNode { Content: EsmBrowserNode browserNode })
        {
            return;
        }

        var (topic, speakerFilter, questFilter) = DialoguePickerTreeBuilder.ExtractTopicFromInvocation(browserNode);
        if (topic == null)
        {
            // Auto-select GREETING topic when an NPC speaker node is clicked
            if (browserNode.DataObject is DialoguePickerTreeBuilder.SpeakerPickerData speakerPicker
                && _session.DialogueTree != null)
            {
                var greeting = DialogueViewerHelper.FindGreetingTopicForSpeaker(
                    _session.DialogueTree, speakerPicker.SpeakerFormId);
                if (greeting != null)
                {
                    _dialogueSpeakerFilter = speakerPicker.SpeakerFormId;
                    _dialogueQuestFilter = null;
                    var filteredChain = DialogueViewerHelper.FilterInfoChain(
                        greeting, null, speakerPicker.SpeakerFormId, DialogueGame);
                    var greetingInfo = filteredChain.FirstOrDefault()?.Info;
                    var greetingText = greetingInfo?.PromptText
                                       ?? DialogueViewerHelper.ResolveTopicDisplayText(greeting);
                    NavigateToDialogueTopic(greeting, pushToStack: false,
                        promptText: greetingText, promptSourceInfo: greetingInfo);
                }
            }

            return;
        }

        _dialogueSpeakerFilter = speakerFilter;
        _dialogueQuestFilter = questFilter;
        var displayText = DialogueViewerHelper.ResolveTopicDisplayText(topic);
        var firstInfo = topic.InfoChain.FirstOrDefault()?.Info;
        NavigateToDialogueTopic(topic, pushToStack: false,
            promptText: displayText, promptSourceInfo: firstInfo);
    }

    #endregion

    #region Dialogue Conversation Navigation

    private void NavigateToDialogueTopic(TopicDialogueNode topic, bool pushToStack,
        string? promptText = null, DialogueRecord? promptSourceInfo = null)
    {
        if (pushToStack && _currentDialogueTopic != null && !_isNavigating)
        {
            PushUnifiedNav();
        }

        _currentDialogueTopic = topic;
        _selectedResponseNode = null;
        _visitedTopicFormIds.Add(topic.TopicFormId);

        var filteredInfoChain = DialogueViewerHelper.FilterInfoChain(
            topic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
            strictQuestFilter: _dialogueQuestFilter != null);

        UpdateDialogueHeader(topic, filteredInfoChain);
        PopulateConversationDisplay(topic, filteredInfoChain, promptText, promptSourceInfo);
        PopulatePlayerChoices(topic, filteredInfoChain);

        DialogueConversationScroller.ChangeView(null, 0, null, disableAnimation: true);
        SyncDialogueTreeSelection(topic);
    }

    private void SyncDialogueTreeSelection(TopicDialogueNode topic)
    {
        foreach (var rootNode in SelectionOrder())
        {
            if (rootNode.Content is not EsmBrowserNode categoryNode)
            {
                continue;
            }

            if (!DialoguePickerTreeBuilder.CategoryContainsTopic(categoryNode, topic.TopicFormId))
            {
                continue;
            }

            if (rootNode.HasUnrealizedChildren)
            {
                rootNode.IsExpanded = true;
            }

            if (TrySelectTopicInChildren(rootNode, topic.TopicFormId))
            {
                return;
            }

            // Search one level deeper (NPC → Category → Topic)
            foreach (var child in rootNode.Children)
            {
                if (child.Content is not EsmBrowserNode childNode ||
                    !DialoguePickerTreeBuilder.CategoryContainsTopic(childNode, topic.TopicFormId))
                {
                    continue;
                }

                if (child.HasUnrealizedChildren)
                {
                    child.IsExpanded = true;
                }

                if (TrySelectTopicInChildren(child, topic.TopicFormId))
                {
                    return;
                }
            }

            return;
        }
    }

    /// <summary>
    ///     The picker's roots with the quest the current topic was opened from first, so a shared topic listed under
    ///     several quests is selected under that quest.
    /// </summary>
    private IEnumerable<TreeViewNode> SelectionOrder()
    {
        var preferred = _dialogueQuestFilter is { } questFilter
            ? DialoguePickerTree.RootNodes.FirstOrDefault(root => root.Content is EsmBrowserNode
            {
                DataObject: DialoguePickerTreeBuilder.QuestPickerData data
            } && data.QuestFormId == questFilter)
            : null;
        return preferred is null ? DialoguePickerTree.RootNodes : DialoguePickerTree.RootNodes.Prepend(preferred);
    }

    private bool TrySelectTopicInChildren(TreeViewNode parentNode, uint topicFormId)
    {
        foreach (var child in parentNode.Children)
        {
            if (child.Content is not EsmBrowserNode topicNode)
            {
                continue;
            }

            if (DialoguePickerTreeBuilder.GetChildTopicFormId(topicNode) == topicFormId)
            {
                DialoguePickerTree.SelectedNode = child;
                var container = DialoguePickerTree.ContainerFromNode(child) as UIElement;
                container?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
                return true;
            }
        }

        return false;
    }

    private void UpdateDialogueHeader(TopicDialogueNode topic, List<InfoDialogueNode> filteredInfoChain)
    {
        var parts = new List<string>();

        if (_session.DialogueTree != null)
        {
            var hasFilter = _dialogueSpeakerFilter != null || _dialogueQuestFilter != null;
            var questFormId = DialogueViewerHelper.ResolveHeaderQuest(
                topic, filteredInfoChain, _session.DialogueTree, hasFilter);

            if (questFormId is > 0)
            {
                parts.Add(_dialogueShowEditorIds
                    ? ResolveEditorId(questFormId.Value)
                    : ResolveFormName(questFormId.Value));
            }
        }

        var topicName = topic.TopicName ?? topic.Topic?.EditorId ?? $"0x{topic.TopicFormId:X8}";
        parts.Add(topicName);

        DialogueHeaderText.Text = string.Join(" \u203A ", parts);
    }

    private void PopulateConversationDisplay(TopicDialogueNode topic,
        List<InfoDialogueNode> filteredInfoChain,
        string? promptText = null, DialogueRecord? promptSourceInfo = null)
    {
        DialogueConversationPanel.Children.Clear();

        // Skyrim's browse label may be an NPC response. Apply authored wording at this shared rendering entry
        // point so initial navigation, response selection and later rerenders cannot present that label as Player.
        if (DialogueGame == BethesdaGame.Skyrim)
            promptText = DialogueViewerHelper.ResolvePlayerPromptText(topic, promptSourceInfo, filteredInfoChain);

        // When no INFO record is available for the prompt detail panel but we have a DIAL record,
        // build a topic-level detail panel instead
        Border? topicDetailPanel = null;
        if (promptSourceInfo == null && topic.Topic != null)
        {
            var topicRows = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(
                topic.Topic, ResolveFormName);
            topicDetailPanel = DialogueTreeRenderer.BuildDetailPanel(
                topicRows,
                gridMargin: new Thickness(22, 4, 0, 0),
                toggleMargin: new Thickness(22, 4, 0, 0),
                borderMargin: new Thickness(0, 2, 0, 0),
                createLink: (text, formId, fontSize, monospace) =>
                    CreateFormIdLink(text, formId, fontSize, monospace));
        }

        // When multiple responses exist, allow clicking to select one for follow-up choices
        Action<InfoDialogueNode>? onResponseSelected = filteredInfoChain.Count > 1
            ? OnResponseSelected
            : null;

        var elements = DialogueConversationBuilder.BuildConversationElements(
            filteredInfoChain, promptText,
            ResolveSpeakerName,
            formId => _session.EffectiveSubtitles?.Lookup(formId),
            BuildRecordDetailPanel,
            promptSourceInfo,
            onResponseSelected,
            _selectedResponseNode,
            topicDetailPanel,
            buildAudioControls: BuildDialogueAudioControls,
            describeWhen: _dialogueWhenContext is { } whenContext
                ? info => DialogueResponseWhen.Describe(info, whenContext)
                : null,
            navigate: NavigateToFormId);

        foreach (var element in elements)
        {
            DialogueConversationPanel.Children.Add(element);
        }
    }

    private void OnResponseSelected(InfoDialogueNode selectedNode)
    {
        // Toggle selection — clicking same response again deselects it
        _selectedResponseNode = _selectedResponseNode == selectedNode ? null : selectedNode;

        if (_currentDialogueTopic == null)
        {
            return;
        }

        var filteredInfoChain = DialogueViewerHelper.FilterInfoChain(
            _currentDialogueTopic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
            strictQuestFilter: _dialogueQuestFilter != null);

        // Re-render conversation to update selection styling
        PopulateConversationDisplay(_currentDialogueTopic, filteredInfoChain, promptSourceInfo: _selectedResponseNode?.Info);
        PopulatePlayerChoices(_currentDialogueTopic, filteredInfoChain);
    }

    private Border BuildRecordDetailPanel(DialogueRecord info)
    {
        var csvSubtitle = _session.EffectiveSubtitles?.Lookup(info.FormId);
        var topicEditorId = info.TopicFormId is > 0
            ? _session.EffectiveResolver?.EditorIds.GetValueOrDefault(info.TopicFormId.Value)
            : null;
        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(
            info, csvSubtitle, ResolveFormName, ResolveSpeakerName, topicEditorId,
            ResolveEditorId, ResolveQuestVariable,
            _session.SemanticResult?.Game ?? Core.Games.GameProfiles.DefaultGame,
            topicQuestFormId: DialogueQuestOwnership.TopicQuestFor(info, _currentDialogueTopic, DialogueGame),
            tes3: _session.DialogueTes3);
        if (_session.EffectiveRecords is { } scriptRecords &&
            RecordScriptData.FindByFormId(scriptRecords.GenericRecords, info.FormId, scriptRecords.Game) is
            { } script)
        {
            IStringCatalog strings = MainWindow.Instance?.DisplayLanguage
                                     ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
            rows.AddRange(PapyrusScriptSections.InfoRows(script.Read, strings)
                .Select(row => new DialogueRecordDetailBuilder.DetailRow(row.Label, row.Value)));
        }

        return DialogueTreeRenderer.BuildDetailPanel(
            rows,
            gridMargin: new Thickness(22, 4, 0, 0),
            toggleMargin: new Thickness(22, 4, 0, 0),
            borderMargin: new Thickness(0, 2, 0, 0),
            createLink: (text, formId, fontSize, monospace) => CreateFormIdLink(text, formId, fontSize, monospace));
    }

    private void PopulatePlayerChoices(TopicDialogueNode topic, List<InfoDialogueNode> filteredInfoChain)
    {
        DialogueChoicesPanel.Children.Clear();

        // Topics with 0 INFOs have no dialogue data — don't show misleading parent choices
        if (filteredInfoChain.Count == 0)
        {
            AddEndOfDialogueLabel("No dialogue data available for this topic");
            AddReturnToPickerLink();
            return;
        }

        // When a specific response is selected and there are multiple responses,
        // only show that response's follow-up choices
        var choiceChain = filteredInfoChain;
        if (_selectedResponseNode != null && filteredInfoChain.Count > 1 &&
            filteredInfoChain.Contains(_selectedResponseNode))
        {
            choiceChain = [_selectedResponseNode];
        }

        // Check Goodbye FIRST for the active branch, so linked choices do not pull in unrelated topics.
        var allGoodbye = choiceChain.Count > 0 && choiceChain.All(i => i.Info.IsGoodbye);

        var choiceTopics = allGoodbye
            ? new Dictionary<uint, (TopicDialogueNode Topic, InfoDialogueNode SourceInfo)>()
            : DialogueViewerHelper.CollectLinkedTopics(choiceChain, topic.TopicFormId);

        // When multiple responses exist and none is selected, show a hint instead of merging all choices
        if (filteredInfoChain.Count > 1 && _selectedResponseNode == null && !allGoodbye)
        {
            // Check if any responses have choice topics at all
            var anyHasChoices = DialogueViewerHelper.CollectLinkedTopics(filteredInfoChain, topic.TopicFormId).Count >
                                0;
            if (anyHasChoices)
            {
                DialogueChoicesHeader.Visibility = Visibility.Visible;
                DialogueChoicesPanel.Children.Add(
                    DialogueTreeRenderer.CreateSecondaryLabel(
                        "Select a response above to see its follow-up choices",
                        new Thickness(0, 4, 0, 4)));
                ShowAddedTopicsInfo(filteredInfoChain);
                return;
            }
        }

        var keywordsShown = false;
        if (choiceTopics.Count > 0)
        {
            DialogueChoicesHeader.Visibility = Visibility.Visible;
            if (_session.DialogueTes3 is not null)
            {
                DialogueChoicesPanel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
                    Strings.Get("Dialogue_Tes3ChoiceRule"), new Thickness(0, 0, 0, 4)));
            }

            foreach (var (_, (linked, sourceInfo)) in choiceTopics
                         .OrderByDescending(kv => kv.Value.Topic.Topic?.Priority ?? 0f))
            {
                DialogueChoicesPanel.Children.Add(CreatePlayerChoiceWithDetails(linked, sourceInfo));
            }

            // Morrowind: the topics the line names follow its own choices directly.
            ShowTes3KeywordTopics(choiceChain);
            keywordsShown = true;
        }
        else
        {
            var hasResultScript = choiceChain.Any(i => i.Info.HasResultScript);

            if (allGoodbye)
            {
                AddEndOfDialogueLabel("End of conversation (Goodbye)");
                AddReturnToPickerLink();
            }
            else if (hasResultScript)
            {
                AddEndOfDialogueLabel("End of dialogue (scripted)");
                AddReturnToPickerLink();
            }
            else if (_session.DialogueTes3 is not null)
            {
                // Morrowind: the topics the line names first, then the return to the topic list (ours; Morrowind.exe
                // not read). The loopback list is every merged topic, so the keywords must not sit below it.
                ShowTes3KeywordTopics(choiceChain);
                keywordsShown = true;
                ShowLoopbackTopicList(topic);
            }
            else
            {
                // In the game, when a dialogue branch ends without goodbye/script,
                // it returns to the parent topic's choices (the previous choice list).
                var parentTopic = _session.DialogueTree != null
                    ? DialogueViewerHelper.FindParentTopic(topic, _session.DialogueTree, _dialogueQuestFilter,
                        _session.DialogueQuestTopics?.TopicsByQuest)
                    : null;

                if (parentTopic != null)
                {
                    var parentFilteredChain = DialogueViewerHelper.FilterInfoChain(
                        parentTopic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame);
                    var parentChoices = DialogueViewerHelper.CollectLinkedTopics(
                        parentFilteredChain, topic.TopicFormId);

                    if (parentChoices.Count > 0)
                    {
                        DialogueChoicesHeader.Visibility = Visibility.Visible;
                        foreach (var (_, (linked, sourceInfo)) in parentChoices
                                     .OrderByDescending(kv => kv.Value.Topic.Topic?.Priority ?? 0f))
                        {
                            DialogueChoicesPanel.Children.Add(
                                CreatePlayerChoiceWithDetails(linked, sourceInfo));
                        }
                    }
                    else
                    {
                        ShowLoopbackTopicList(topic);
                    }
                }
                else
                {
                    ShowLoopbackTopicList(topic);
                }
            }
        }

        ShowAddedTopicsInfo(choiceChain);
        if (!keywordsShown)
        {
            ShowTes3KeywordTopics(choiceChain);
        }
    }

    /// <summary>Morrowind: the topics the shown lines name, as topic buttons (our whole-word match).</summary>
    private void ShowTes3KeywordTopics(List<InfoDialogueNode> chain)
    {
        if (_session.DialogueTes3 is null)
        {
            return;
        }

        var keywords = chain.SelectMany(info => info.KeywordTopics).DistinctBy(topic => topic.TopicFormId).ToList();
        if (keywords.Count == 0)
        {
            return;
        }

        DialogueChoicesPanel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
            Strings.Get("Dialogue_Tes3KeywordTopics"), new Thickness(0, 8, 0, 2)));
        foreach (var keyword in keywords)
        {
            DialogueChoicesPanel.Children.Add(CreateTopicListChoice(keyword));
        }
    }

    private void AddEndOfDialogueLabel(string text)
    {
        DialogueChoicesPanel.Children.Add(DialogueTreeRenderer.CreateEndOfDialogueLabel(text));
    }

    private void ShowAddedTopicsInfo(List<InfoDialogueNode> filteredInfoChain)
    {
        var addedTopics = DialogueConversationBuilder.CollectUnlockedTopics(filteredInfoChain);
        if (addedTopics.Count == 0)
        {
            return;
        }

        DialogueChoicesPanel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
            "Topics unlocked for future conversations:", new Thickness(0, 8, 0, 2)));

        foreach (var (_, addedTopic) in addedTopics)
        {
            var sourceInfo = filteredInfoChain.FirstOrDefault(i =>
                i.AddedTopics.Any(a => a.TopicFormId == addedTopic.TopicFormId));
            if (sourceInfo != null)
            {
                DialogueChoicesPanel.Children.Add(CreatePlayerChoiceWithDetails(addedTopic, sourceInfo));
            }
            else
            {
                var displayText = _dialogueShowEditorIds
                    ? DialogueViewerHelper.ResolveEditorIdDisplay(addedTopic)
                    : DialogueViewerHelper.ResolveTopicDisplayText(addedTopic);
                var targetFirstInfo = addedTopic.InfoChain.FirstOrDefault()?.Info;
                var button = DialogueConversationBuilder.CreateStyledChoiceButton(
                    displayText, addedTopic, _visitedTopicFormIds,
                    (t, prompt) => NavigateToDialogueTopic(t, pushToStack: true, promptText: prompt,
                        promptSourceInfo: targetFirstInfo));
                var container = new StackPanel();
                container.Children.Add(button);
                DialogueChoicesPanel.Children.Add(container);
            }
        }
    }

    private void ShowLoopbackTopicList(TopicDialogueNode currentTopic)
    {
        if (_session.DialogueTree == null)
        {
            AddEndOfDialogueLabel("Conversation returns to topic list");
            AddReturnToPickerLink();
            return;
        }

        var loopbackTopics = DialogueViewerHelper.CollectLoopbackTopicList(
            _session.DialogueTree,
            _session.TopicsBySpeaker,
            currentTopic,
            _dialogueQuestFilter,
            _dialogueSpeakerFilter,
            DialogueGame,
            _session.DialogueQuestTopics?.TopicsByQuest);

        if (loopbackTopics.Count == 0)
        {
            AddEndOfDialogueLabel("Conversation returns to topic list");
            AddReturnToPickerLink();
            return;
        }

        DialogueChoicesHeader.Visibility = Visibility.Visible;
        DialogueChoicesPanel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
            "Conversation returns to topic list:", new Thickness(0, 4, 0, 4)));

        foreach (var loopbackTopic in loopbackTopics)
        {
            DialogueChoicesPanel.Children.Add(CreateTopicListChoice(loopbackTopic));
        }
    }

    private StackPanel CreateTopicListChoice(TopicDialogueNode topic)
    {
        var filteredChain = DialogueViewerHelper.FilterInfoChain(
            topic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
            strictQuestFilter: _dialogueQuestFilter != null);
        var targetFirstInfo = filteredChain.FirstOrDefault()?.Info ?? topic.InfoChain.FirstOrDefault()?.Info;
        var displayText = _dialogueShowEditorIds
            ? DialogueViewerHelper.ResolveEditorIdDisplay(topic)
            : DialogueViewerHelper.ResolveTopicDisplayText(topic);

        var button = DialogueConversationBuilder.CreateStyledChoiceButton(
            displayText, topic, _visitedTopicFormIds,
            (t, prompt) => NavigateToDialogueTopic(t, pushToStack: true, promptText: prompt,
                promptSourceInfo: targetFirstInfo));

        var container = new StackPanel();
        container.Children.Add(button);
        return container;
    }

    private StackPanel CreatePlayerChoiceWithDetails(TopicDialogueNode linkedTopic, InfoDialogueNode sourceInfo)
    {
        var container = new StackPanel();
        var button = DialogueConversationBuilder.CreatePlayerChoiceButton(
            linkedTopic, sourceInfo, _visitedTopicFormIds,
            (t, prompt) => NavigateToDialogueTopic(t, pushToStack: true, promptText: prompt,
                promptSourceInfo: sourceInfo.Info),
            _dialogueShowEditorIds);
        container.Children.Add(button);
        container.Children.Add(BuildTopicDetailPanel(linkedTopic, sourceInfo));
        return container;
    }

    private Border BuildTopicDetailPanel(TopicDialogueNode linkedTopic, InfoDialogueNode sourceInfo)
    {
        var rows = DialogueRecordDetailBuilder.BuildTopicDetailRows(
            linkedTopic, sourceInfo, ResolveFormName, ResolveEditorId,
            _session.SemanticResult?.Game ?? Core.Games.GameProfiles.DefaultGame);

        return DialogueTreeRenderer.BuildDetailPanel(
            rows,
            gridMargin: new Thickness(30, 0, 0, 0),
            toggleMargin: new Thickness(30, 0, 0, 0),
            borderMargin: new Thickness(0, 0, 0, 2),
            createLink: (text, formId, fontSize, monospace) => CreateFormIdLink(text, formId, fontSize, monospace));
    }

    private string ResolveSpeakerName(uint? formId)
    {
        // Morrowind: the name of the record the editor-id index resolved the speaker to.
        if (_session.DialogueTes3 is { } tes3Names && formId is > 0 &&
            tes3Names.Ids.NameOf(formId.Value) is { } tes3Name)
        {
            return tes3Name;
        }

        if (formId is null or 0)
        {
            return "Unknown Speaker";
        }

        return _session.EffectiveResolver?.GetBestNameWithRefChain(formId.Value) ?? $"0x{formId.Value:X8}";
    }

    private void AddReturnToPickerLink()
    {
        var returnButton = new HyperlinkButton
        {
            Content = new TextBlock { Text = "\u2190 Return to topic list", FontSize = 12 },
            Padding = new Thickness(0, 4, 0, 0)
        };
        returnButton.Click += (_, _) =>
        {
            _currentDialogueTopic = null;
            DialogueConversationPanel.Children.Clear();
            DialogueChoicesPanel.Children.Clear();
            DialogueChoicesHeader.Visibility = Visibility.Collapsed;
            RuntimeLocalization.SetText(DialogueHeaderText, "Empty_SelectDialogueTopic");
        };
        DialogueChoicesPanel.Children.Add(returnButton);
    }

    #endregion

    #region Dialogue Events

    private void DialogueBrowseMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_session.DialogueTree == null)
        {
            return;
        }

        // Read the selection from AddedItems rather than SelectedIndex. WinUI 3 1.8
        // raises SelectionChanged before SelectedIndex settles in some interaction
        // paths (the dropdown sometimes commits via a different code path), so reading
        // SelectedIndex here can return the *previous* value and the tree never updates.
        var byQuest = ResolveByQuestFromSelection(e);
        var searchQuery = string.IsNullOrWhiteSpace(DialogueSearchBox.Text) ? null : DialogueSearchBox.Text.Trim();
        BuildDialoguePickerTree(_session.DialogueTree, byQuest, searchQuery);
    }

    private bool ResolveByQuestFromSelection(SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is ComboBoxItem added)
        {
            return string.Equals(added.Content?.ToString(), "Quest", StringComparison.Ordinal);
        }

        return DialogueBrowseMode.SelectedIndex == 0;
    }

    private void DialogueShowEditorIdCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        _dialogueShowEditorIds = DialogueShowEditorIdCheckBox.IsChecked == true;

        if (_session.DialogueTree == null)
        {
            return;
        }

        // Rebuild the picker tree with new display mode
        var byQuest = DialogueBrowseMode.SelectedIndex == 0;
        var searchQuery = string.IsNullOrWhiteSpace(DialogueSearchBox.Text) ? null : DialogueSearchBox.Text.Trim();
        BuildDialoguePickerTree(_session.DialogueTree, byQuest, searchQuery);

        // Re-render current conversation with new display mode and restore selection
        if (_currentDialogueTopic != null)
        {
            var filteredInfoChain = DialogueViewerHelper.FilterInfoChain(
                _currentDialogueTopic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
                strictQuestFilter: _dialogueQuestFilter != null);
            UpdateDialogueHeader(_currentDialogueTopic, filteredInfoChain);
            PopulatePlayerChoices(_currentDialogueTopic, filteredInfoChain);
            SyncDialogueTreeSelection(_currentDialogueTopic);
        }
    }

    private async void DialogueSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_dialogueSearchDebounceToken != null)
        {
            await _dialogueSearchDebounceToken.CancelAsync();
            _dialogueSearchDebounceToken.Dispose();
        }

        _dialogueSearchDebounceToken = new CancellationTokenSource();
        var token = _dialogueSearchDebounceToken.Token;

        try
        {
            await Task.Delay(250, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (_session.DialogueTree == null)
        {
            return;
        }

        var searchQuery = string.IsNullOrWhiteSpace(DialogueSearchBox.Text) ? null : DialogueSearchBox.Text.Trim();
        var byQuest = DialogueBrowseMode.SelectedIndex == 0;
        BuildDialoguePickerTree(_session.DialogueTree, byQuest, searchQuery);
    }

    #endregion
}

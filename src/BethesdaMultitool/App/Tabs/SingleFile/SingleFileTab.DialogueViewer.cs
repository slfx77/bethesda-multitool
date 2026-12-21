using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Dialogue;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Dialogue tab: interactive conversation navigation with quest/NPC picker.
/// </summary>
public sealed partial class SingleFileTab
{
    private DialogueLinesView? _dialogueLines;
    private bool _dialogueHasStoryOrder;

    #region Dialogue Reset

    private void ResetDialogueViewer()
    {
        DialogueViewsSidecar.Reset();
        _preparedDialogueRow = null;
        _starfieldSharedTargets = null;
        DialogueAudioPanel.ResetResponse();
        DialogueViewerPlaceholder.Visibility = Visibility.Visible;
        DialogueViewerContent.Visibility = Visibility.Collapsed;
        ApplyDialoguePaneLayout();
        DialogueViewerProgressBar.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(DialogueViewerStatusText, "Empty_RunAnalysisForDialogues");
        SetDialogueBrowseWord(BethesdaGame.Unknown);
        DialoguePickerTree.RootNodes.Clear();
        // Ctrl+C acts only while the focus is in the response list (its accelerator's scope).
        DialogueCopyAccelerator.ScopeOwner = DialogueConversationList;
        DialogueErrorBar.IsOpen = false;
        _dialogueRowMenu = null;
        _dialogueProvenance?.Reset();
        ClearDialoguePane();
        DialogueBrowseMode.SelectedIndex = 0;
        DialogueSearchBox.Text = "";
        ShowDialogueSearchStatus(null, 0);
        _dialoguePickerByQuest = true;
        _dialogueShowEditorIds = false;
        _visitedTopicFormIds.Clear();
        _currentDialogueTopic = null;
        _currentDialogueStep = null;
        _currentDialogueSource = null;
        _currentDialogueSourceTopic = null;
        _dialogueSpeakerFilter = null;
        _dialogueQuestFilter = null;
        _dialogueSearchDebounceToken?.Dispose();
        _dialogueSearchDebounceToken = null;
        _dialogueWhenContext = null;
        _dialogueRuleSet = null;
        _dialogueAnswer = null;
        _dialogueAnnouncedAnswer = null;
        _dialogueStageScales = QuestStageScales.None;
        _dialogueOrderRead = false;
        _ = RetireClassicSpeakerAsync();
    }

    #endregion

    #region Cross-Tab Dialogue Navigation

    /// <summary>
    ///     Attempts to navigate to a dialogue record (INFO or DIAL) in the Dialogue tab.
    ///     Returns true if the FormID was found and navigation was initiated.
    /// </summary>
    private bool TryNavigateToDialogueRecord(uint formId)
    {
        if (_session.DialogueFormIdIndex == null &&
            (IsUnpopulatedTes3DialogueRecord(formId) || IsUnpopulatedFalloutScriptLink(formId)))
        {
            // Morrowind: a Choice step, DIAL or INFO link invoked before the Dialogue tab was populated; Fallout 1 or
            // 2: a script record's "Open in the Dialogue tab" link, whose step the view registers when it is built.
            // Populate it (single-flight), then route through the index it fills.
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

        // Entry E2: the filters cleared, a linked INFO selected. A link whose origin RecordLinkNavigation recorded
        // (the Records and Dialogue tabs) has pushed it already, so the step pushes nothing more; a link from a tab
        // whose location is not recorded (Dialogue Views, the Actors tab's inventory) pushes the Dialogue step it
        // leaves, as before.
        var originRecorded = CaptureCurrentLocation() is not null;
        TrySelectSubTab(AnalysisSubTab.Dialogue);

        if (!_session.DialogueViewerPopulated && _session.SemanticResult != null)
        {
            _tasks.Post("populate-dialogue", PopulateDialogueViewerAsync);
        }

        // A record link starts a new conversation path (T2), once its step is shown.
        if (NavigateToDialogueStep(DialogueStepRules.RecordLink(topic, formId), pushToStack: !originRecorded, topic))
        {
            Stepper.Start(_currentDialogueStep!, topic);
        }

        return true;
    }

    /// <summary>
    ///     Fallout 1 or 2 before the Dialogue tab was populated: a script record's dialogue link (Core decides:
    ///     FalloutScriptRecordIds.OpensBeforePopulate), which the view registers for the script's first step.
    /// </summary>
    private bool IsUnpopulatedFalloutScriptLink(uint formId)
    {
        return Core.Formats.Classic.FalloutScriptRecordIds.OpensBeforePopulate(_session.SemanticResult?.Game,
            _session.DialogueViewerPopulated, formId);
    }

    /// <summary>
    ///     Morrowind before the Dialogue tab was populated: a Choice step id, or a DIAL or INFO in the active records.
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
        if (_session.LoadOrder.Tes3View is { Records: var merged })
        {
            return merged.DialogTopics.Exists(topic => topic.FormId == formId) ||
                   merged.Dialogues.Exists(info => info.FormId == formId);
        }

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

    /// <summary>The step shown, as Back and Forward record it; null when no topic is shown.</summary>
    private DialogueStep? _currentDialogueStep;

    /// <summary>The Choices region under the responses (CHOICES-STEPPER), made on first use.</summary>
    private DialogueChoicesView? _dialogueChoicesView;

    /// <summary>The conversation path with the header's step buttons and the card's keys, made on first use.</summary>
    private DialogueStepper? _dialogueStepper;

    /// <summary>
    ///     The Choices region over its named elements; a pick is entry E3, a reply from the response that offers it.
    /// </summary>
    private DialogueChoicesView ChoicesView => _dialogueChoicesView ??= new DialogueChoicesView(
        DialogueConversationCard, DialogueChoicesPanel, DialogueChoicesList, DialogueChoicesEndText,
        () => DialogueStrings, TextScaleFactor,
        choice => EnterStepFromButton(DialogueStepEntry.Reply, choice.Target, choice.Text, choice.Source.Info),
        FocusDialogueResponses);

    /// <summary>
    ///     The response list takes the focus after its next layout: the opened row, else the list (as ApplyDialoguePlan
    ///     focuses it). Where a step's asked focus goes when its stop offers no choice.
    /// </summary>
    private void FocusDialogueResponses()
    {
        var generation = _dialoguePlanGeneration;
        AfterDialogueListLayout(() =>
        {
            if (generation != _dialoguePlanGeneration)
            {
                return;
            }

            var focused = DialogueConversationList.SelectedIndex;
            if (focused >= 0 && DialogueConversationList.ContainerFromIndex(focused) is ListViewItem item)
            {
                item.Focus(FocusState.Programmatic);
            }
            else
            {
                DialogueConversationList.Focus(FocusState.Programmatic);
            }
        });
    }

    /// <summary>
    ///     The two-way stepper over the header's Step back and Step forward and the conversation card: it shows a stop
    ///     as a restore does (no window entry), and every change of its path updates the window's Back and Forward.
    ///     While a step's rows are still planned the list holds none, so nothing is on screen to stamp: the stop keeps
    ///     the selection and scroll row stamped on it (a Backspace held down before the plan returns loses neither).
    /// </summary>
    private DialogueStepper Stepper => _dialogueStepper ??= new DialogueStepper(DialogueConversationCard,
        DialogueStepBack, DialogueStepForward, ChoicesView,
        () => _currentDialogueStep is { } step && _dialoguePlanRows.Count > 0
            ? (step, DialogueFirstVisibleRow())
            : null,
        (entry, focus) => NavigateToDialogueStep(entry.Step, pushToStack: false, entry.Node,
            anchorRow: entry.FirstVisibleRow, focusList: focus),
        UpdateUnifiedNavButtons);

    /// <summary>
    ///     The response list's first visible row (the scroll anchor a window entry and a path stop keep); 0 before the
    ///     list's first layout.
    /// </summary>
    private int DialogueFirstVisibleRow() =>
        DialogueConversationList.ItemsPanelRoot is ItemsStackPanel panel ? panel.FirstVisibleIndex : 0;

    /// <summary>The shown step's prompt INFO, resolved (the source of its player line).</summary>
    private DialogueRecord? _currentDialogueSource;

    /// <summary>The topic the shown step's prompt INFO belongs to (a reply's rule reads it).</summary>
    private TopicDialogueNode? _currentDialogueSourceTopic;

    private InfoDialogueNode? _selectedResponseNode;

    /// <summary>The shown step's player line as Draw gave it (the header's, and More's "Prompt" comparison).</summary>
    private PlayerLine? _currentDialoguePlayerLine;

    /// <summary>
    ///     The INFO node of each shown row, in the list's order (the plan's rows are built from them): the rows of the
    ///     step's DialogueStoryChain, the list the ListView's indexes address. Nothing is planned from it (M1).
    /// </summary>
    private List<InfoDialogueNode> _dialogueChain = [];

    /// <summary>
    ///     The step's shown responses in the source's order: every plan arranges from it, and the header and the footer
    ///     read it (DIALOGUE-STORY-ORDER B.5).
    /// </summary>
    private DialogueStoredChain _dialogueStoredChain = DialogueStoredChain.Empty;

    /// <summary>Each quest's stored stages, the story key's scale, read when the tab is populated.</summary>
    private QuestStageScales _dialogueStageScales = QuestStageScales.None;

    /// <summary>
    ///     Whether the loaded set's order is the order the game tests the responses in (StoryOrderRules.OrderIsRead),
    ///     decided when the tab is populated (a load-order change populates it again).
    /// </summary>
    private bool _dialogueOrderRead;

    /// <summary>Bumped by every step and every clear: an older plan's result goes unused.</summary>
    private int _dialoguePlanGeneration;

    /// <summary>The rows the conversation list shows (the plan given to its ItemsSource), for column widths.</summary>
    private IReadOnlyList<ResponseRow> _dialoguePlanRows = [];

    private DialogueRowCallbacks? _dialogueRowCallbacks;
    private MenuFlyout? _dialogueRowMenu;

    /// <summary>The lines every shown row shares (the opened row lists them in its full When block).</summary>
    private IReadOnlyList<ConditionLine> _dialogueSharedLines = [];

    /// <summary>The footer's state as drawn (DialogueSelectionPlan.Footer); null forces the next rebuild.</summary>
    private DialogueFooterState? _dialogueFooterState;

    /// <summary>The shown step's loop-back list, built at most once per step (look 27's L1), or null.</summary>
    private StackPanel? _dialogueLoopbackPanel;

    /// <summary>Per step: whether the chain has replies (null: not read).</summary>
    private bool? _dialogueChainHasReplies;

    /// <summary>
    ///     Timing counters for the Dialogue tab's Debug lines (DialogueTimingLines): plain integers, which hold no
    ///     element (look 27 on build 34t).
    /// </summary>
    private int _dialogueSelectionsHandled;

    private int _dialogueSelectionsSinceReset;
    private int _dialogueFooterDraws;
    private int _dialogueLoopbackButtons;

    /// <summary>The pane columns last applied (DialoguePaneLayout); null before the first layout.</summary>
    private DialoguePaneColumns? _dialogueAppliedColumns;
    private bool _dialogueLinesLayout;
    private double DialogueConversationMinimum => _dialogueLinesLayout
        ? DialoguePaneLayout.LinesConversationMinimum : DialoguePaneLayout.ConversationMinimum;

    /// <summary>
    ///     The picker's and the speech column's wanted and shown widths while the speech panel is beside the
    ///     conversation (DialogueBesideWidths); set on entering the beside mode, refit on each width change there.
    /// </summary>
    private DialogueBesideWidths _dialogueBesideWidths;

    /// <summary>Whether the Explore source was attached to the speech control (AttachDialogueAudioSource).</summary>
    private bool _dialogueHasVoiceSource;

    /// <summary>
    ///     A classic install's speaker box (Battlespire's talk clips and voices since BS-DIALOGUE-SPRITE,
    ///     BattlespireDialogueSpeaker; Fallout Tactics' portraits and voices since TAC-SPEAKER-PICTURE,
    ///     TacticsDialogueSpeaker), made when its conversations are read; null for every other source.
    /// </summary>
    [SuppressMessage("Usage", "CA2213", Justification =
        "RetireClassicSpeakerAsync disposes it on a pool thread; the tab's CreateRetirement awaits it.")]
    private IClassicDialogueSpeaker? _classicSpeaker;

    /// <summary>The view id of the classic row last given to the speaker box, or null.</summary>
    private uint? _classicSpeakerLine;

    /// <summary>
    ///     The opened row's record when that row was given (null when a one-row list's row was shown unopened),
    ///     compared by reference, the identity the common selection hook compares.
    /// </summary>
    private DialogueRecord? _classicSpeakerSelection;

    private bool _dialogueSpeechWatched;

    /// <summary>The display strings (the window's language, else the current UI culture's catalog).</summary>
    private static IStringCatalog DialogueStrings =>
        MainWindow.Instance?.DisplayLanguage ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
    private uint? _dialogueSpeakerFilter;
    private uint? _dialogueQuestFilter;
    private CancellationTokenSource? _dialogueSearchDebounceToken;
    private ResponseWhenContext? _dialogueWhenContext;

    /// <summary>
    ///     New Vegas's dialogue rules for the loaded set (NV-ANSWER, DESIGN-WALK-R3 2.1), made once per populate: null
    ///     for every other game, a memory dump and a load order missing a master.
    /// </summary>
    private DialogueRuleSet? _dialogueRuleSet;

    /// <summary>The shown step's answer when it is a conversation (its sentence, verdicts, walk lines), else
    ///     null.</summary>
    private AnswerPlan? _dialogueAnswer;

    /// <summary>The answer sentence last announced (a live region speaks only a changed sentence), or null.</summary>
    private string? _dialogueAnnouncedAnswer;

    /// <summary>
    ///     A memory dump's "Where this came from in the dump" reads (DUMP-PROVENANCE-GUI), one at a time; made on first
    ///     use.
    /// </summary>
    private DialogueProvenanceReader? _dialogueProvenance;

    private DialogueProvenanceReader DialogueProvenance =>
        _dialogueProvenance ??= new DialogueProvenanceReader(_tasks, () => _session);

    private BethesdaGame DialogueGame => _session.EffectiveRecords?.Game ?? _session.SemanticResult?.Game ?? GameProfiles.DefaultGame;

    /// <summary>The flags a response stores, read for the shown records' game (StoredInfoFlags).</summary>
    private StoredInfoFlags FlagsOf(DialogueRecord info) => StoredInfoFlags.For(info, DialogueGame);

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

            var selectedView = await GetSelectedLoadOrderViewAsync(forDialogue: true);
            cancellationToken.ThrowIfCancellationRequested();
            var result = selectedView?.Records ?? _session.SemanticResult;

            // A Fallout or Fallout 2 install: its conversations, read from its scripts on this first open (the carrier
            // index is never built when the install loads; F12-DIALOGUE-GUI section 4), off the UI thread.
            FalloutDialogueView? fallout = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData &&
                result is { Game: BethesdaGame.Fallout1 or BethesdaGame.Fallout2 } &&
                _session.FilePath is { Length: > 0 } falloutRoot)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingFalloutConversations");
                var falloutGame = result.Game;
                var falloutStrings = DialogueStrings;
                try
                {
                    fallout = await Task.Run(
                        () => FalloutDialogueView.Read(falloutGame, falloutRoot, falloutStrings, cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // A read that fails (fresh I/O over the DATs and every map) states why, instead of leaving the
                    // status on "Reading the conversations..."; the next open of the tab tries again.
                    Core.Diagnostics.Logger.Instance.Warn("[Dialogue] Reading the Fallout conversations failed: {0}",
                        exception);
                    ShowDialogueError(DialogueStrings.Format("Dialogue_Fallout_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (fallout.Counts.Scripts == 0)
                {
                    // No script holds a reached conversation: as a plugin with no dialogue, not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }
            }

            // A Battlespire install: its talkers' conversations as GAME.EXE reads them (BS-TALK-VIEW-2), read from
            // TXT.BSA and BS6.BSA on this first open, off the UI thread.
            Core.Formats.Battlespire.BattlespireDialogueView? battlespire = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData &&
                result is { Game: BethesdaGame.Battlespire } &&
                _session.FilePath is { Length: > 0 } battlespirePath)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingBattlespireConversations");
                var battlespireStrings = DialogueStrings;
                try
                {
                    battlespire = await Task.Run(
                        () => Core.Formats.Battlespire.BattlespireDialogueView.Read(battlespirePath, battlespireStrings,
                            cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // As Fallout's: the failure is stated, the status leaves "Reading...", the next open tries again.
                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading the Battlespire conversations failed: {0}", exception);
                    ShowDialogueError(DialogueStrings.Format("Dialogue_Battlespire_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (battlespire.Counts.Conversations == 0)
                {
                    // No talker opens a talk table: as a plugin with no dialogue, not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                // The speaker box's talk clips and voices (BS-DIALOGUE-SPRITE): its archives open on the first line.
                _ = RetireClassicSpeakerAsync();
                _classicSpeaker = new BattlespireDialogueSpeaker(battlespirePath);
            }

            // A Fallout Tactics install: its missions' speech as BOS.exe plays it (TAC-SPEECH), read from the missions
            // and speech files of the layered mount on this first open, off the UI thread.
            Core.Formats.Tactics.TacticsDialogueView? tactics = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData &&
                result is { Game: BethesdaGame.FalloutTactics } &&
                _session.FilePath is { Length: > 0 } tacticsPath)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingTacticsSpeech");
                var tacticsStrings = DialogueStrings;
                try
                {
                    tactics = await Task.Run(
                        () => Core.Formats.Tactics.TacticsDialogueView.Read(tacticsPath, tacticsStrings,
                            cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // As Battlespire's: the failure is stated, the status leaves "Reading...", the next open tries
                    // again.
                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading the Fallout Tactics speech failed: {0}", exception);
                    ShowDialogueError(DialogueStrings.Format("Dialogue_Tactics_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (tactics.Counts.Missions == 0)
                {
                    // No mission holds speech: as a plugin with no dialogue, not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                // The speaker box's portraits and voices (TAC-SPEAKER-PICTURE): its mount opens on the first line.
                _ = RetireClassicSpeakerAsync();
                _classicSpeaker = TacticsDialogueSpeaker.ForInstall(tacticsPath);
            }

            DaggerfallDialogueView? daggerfall = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.Daggerfall } &&
                _session.FilePath is { Length: > 0 } daggerfallPath)
            {
                var daggerfallStrings = DialogueStrings;
                var daggerfallRecords = result;
                bool SourceChanged() => !ReferenceEquals(daggerfallRecords, _session.SemanticResult) ||
                                        !string.Equals(daggerfallPath, _session.FilePath, StringComparison.Ordinal);

                RuntimeLocalization.SetText(DialogueViewerStatusText, "Dialogue_Daggerfall_Reading");
                try
                {
                    daggerfall = await Task.Run(
                        () => DaggerfallDialogueView.Read(daggerfallPath, daggerfallRecords, daggerfallStrings,
                            cancellationToken), cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (SourceChanged())
                    {
                        return;
                    }

                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading Daggerfall quests failed: {0}", exception);
                    ShowDialogueError(daggerfallStrings.Format("Dialogue_Daggerfall_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (SourceChanged())
                {
                    return;
                }

                if (daggerfall.Tree.QuestTrees.Count == 0)
                {
                    RuntimeLocalization.SetText(DialogueViewerStatusText, daggerfall.EmptyStatusKey);
                    return;
                }
            }

            // A Van Buren install: its conversation scripts as F3.exe runs them (VB-SCRIPTS), read from Scripts.grp
            // on this first open, off the UI thread; the speakers come from the templates the records hold.
            Core.Formats.VanBuren.VanBurenDialogueView? vanBuren = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.VanBuren } &&
                _session.FilePath is { Length: > 0 } vanBurenPath)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingVanBurenConversations");
                var vanBurenStrings = DialogueStrings;
                var vanBurenRecords = result;
                try
                {
                    vanBuren = await Task.Run(
                        () => Core.Formats.VanBuren.VanBurenDialogueView.Read(vanBurenPath, vanBurenRecords,
                            vanBurenStrings, cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // As Battlespire's: the failure is stated, the status leaves "Reading...", the next open tries
                    // again.
                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading the Van Buren conversations failed: {0}", exception);
                    ShowDialogueError(DialogueStrings.Format("Dialogue_VanBuren_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (vanBuren.Counts.Conversations == 0)
                {
                    // No conversation script reads: as a plugin with no dialogue, not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }
            }

            // An Arena install: its four shop tables and two artifact informant tables as ACD.EXE indexes them
            // (AR-HAGGLE-TALK), read on this first open, off the UI thread, from the path as opened (a loose install, a
            // file inside it, the Steam wrapper, the CD image or the v1.04 Disk 1 installer). As Daggerfall's, a read
            // whose source the session no longer shows is dropped, failed or not.
            Core.Formats.Arena.ArenaDialogueView? arena = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.Arena } &&
                _session.FilePath is { Length: > 0 } arenaPath)
            {
                var arenaStrings = DialogueStrings;
                var arenaRecords = result;
                bool ArenaSourceChanged() => !ReferenceEquals(arenaRecords, _session.SemanticResult) ||
                                             !string.Equals(arenaPath, _session.FilePath, StringComparison.Ordinal);

                RuntimeLocalization.SetText(DialogueViewerStatusText, "Dialogue_Arena_Reading");
                try
                {
                    arena = await Task.Run(
                        () => Core.Formats.Arena.ArenaDialogueView.Read(arenaPath, arenaStrings, cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (ArenaSourceChanged())
                    {
                        return;
                    }

                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading Arena shop and informant dialogue failed: {0}", exception);
                    ShowDialogueError(arenaStrings.Format("Dialogue_Arena_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (ArenaSourceChanged())
                {
                    return;
                }

                if (arena.Tree.QuestTrees.Count == 0)
                {
                    // No shop or informant table reads: its own status, not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Dialogue_Arena_NoTables");
                    return;
                }
            }

            // A Redguard install: the conversation menus of its registered maps' scripts as the game runs them
            // (RG-CONVERSATIONS), read on this first open, off the UI thread, from the data root that holds WORLD.INI
            // and the text database SYSTEM.INI names (the Steam folder, Disc 1's tree or the demo's
            // Game\Common_Files). As Daggerfall's and Arena's, a read whose source the session no longer shows is
            // dropped, failed or not; an empty view states the reader's own reason.
            Core.Formats.Redguard.RedguardDialogueView? redguard = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.Redguard } &&
                _session.FilePath is { Length: > 0 } redguardPath)
            {
                var redguardStrings = DialogueStrings;
                var redguardRecords = result;
                bool RedguardSourceChanged() =>
                    !ReferenceEquals(redguardRecords, _session.SemanticResult) ||
                    !string.Equals(redguardPath, _session.FilePath, StringComparison.Ordinal);

                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingRedguardConversations");
                try
                {
                    redguard = await Task.Run(
                        () => Core.Formats.Redguard.RedguardDialogueView.Read(redguardPath, redguardStrings,
                            cancellationToken),
                        cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (RedguardSourceChanged())
                    {
                        return;
                    }

                    Core.Diagnostics.Logger.Instance.Warn(
                        "[Dialogue] Reading the Redguard conversations failed: {0}", exception);
                    ShowDialogueError(redguardStrings.Format("Dialogue_Redguard_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (RedguardSourceChanged())
                {
                    return;
                }

                if (redguard.Tree.QuestTrees.Count == 0)
                {
                    // No recognized menu reads: the reader's reason (no install, text database, definitions, maps,
                    // world registry or menus), not an empty picker.
                    RuntimeLocalization.SetText(DialogueViewerStatusText, redguard.EmptyStatusKey);
                    return;
                }

                // The speaker panel's voices and rest portraits (RG-CONVERSATIONS): the opened edition's PCM, read on
                // the first line.
                _ = RetireClassicSpeakerAsync();
                _classicSpeaker = new RedguardDialogueSpeaker(redguardPath, redguardStrings);
            }

            Core.Formats.Travels.OblivionPsp.OblivionPspDialogueView? psp = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.OblivionPsp } &&
                _session.FilePath is { Length: > 0 } selectedPath)
            {
                var strings = DialogueStrings;
                var pspPath = _session.AnalysisResult?.FilePath ?? selectedPath;
                bool SourceChanged() => !ReferenceEquals(result, _session.SemanticResult) ||
                                        !string.Equals(selectedPath, _session.FilePath, StringComparison.Ordinal);

                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_ReadingPspConversations");
                try
                {
                    psp = await Task.Run(
                        () => Core.Formats.Travels.OblivionPsp.OblivionPspDialogueView.Read(pspPath, strings,
                            cancellationToken), cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (SourceChanged())
                    {
                        return;
                    }

                    Core.Diagnostics.Logger.Instance.Warn("[Dialogue] Reading Oblivion PSP conversations failed: {0}",
                        exception);
                    ShowDialogueError(strings.Format("Dialogue_Psp_ReadFailed", exception.Message));
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (SourceChanged())
                {
                    return;
                }

                if (psp.Tree.QuestTrees.Count == 0)
                {
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Dialogue_Psp_NoConversations");
                    return;
                }
            }

            Core.Formats.Travels.Shadowkey.ShadowkeyDialogueView? shadowkey = null;
            if (_session.FileType == AnalysisFileType.ClassicGameData && result is { Game: BethesdaGame.Shadowkey })
            {
                var strings = DialogueStrings;
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_BuildingDialogueViewer");
                shadowkey = await Task.Run(() => Core.Formats.Travels.Shadowkey.ShadowkeyDialogueView.Build(
                    result.GenericRecords, strings, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(result, _session.SemanticResult))
                {
                    return;
                }

                if (shadowkey.Tree.QuestTrees.Count == 0)
                {
                    RuntimeLocalization.SetText(DialogueViewerStatusText, "Dialogue_Shadowkey_NoMenus");
                    return;
                }
            }

            // The classic install's view the tab shows (one at a time): its rows and topics answer every pane
            // through the classic seam (ClassicDialogueLine, ClassicDialogueTopic).
            IClassicDialogueView? classic =
                (IClassicDialogueView?)fallout ?? (IClassicDialogueView?)battlespire ??
                (IClassicDialogueView?)tactics ?? (IClassicDialogueView?)daggerfall ??
                (IClassicDialogueView?)vanBuren ?? (IClassicDialogueView?)arena ?? (IClassicDialogueView?)redguard ??
                (IClassicDialogueView?)psp ?? shadowkey;
            var shownTree = classic?.Tree ?? result?.DialogueTree;
            if (result is null || shownTree is null)
            {
                RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_NoDialogueData");
                return;
            }

            RuntimeLocalization.SetText(DialogueViewerStatusText, "Status_BuildingDialogueViewer");

            Tes3DialogueContext? tes3 = null;
            IReadOnlyList<string> loadedPlugins = [Path.GetFileName(_session.FilePath ?? "")];
            if (result.IsTes3)
            {
                // Morrowind merges topics by name over the same inputs and stamps as the Records tab.
                var primary = result;
                var tes3Selection = _session.LoadOrder.Tes3View;
                var entries = _session.LoadOrder.Entries.ToList();
                var primaryPath = _session.IsEsmFile ? _session.FilePath : null;
                var primaryMasters = _session.AnalysisResult?.MountedPluginMasters;
                string[] pluginNames = (tes3Selection is { Records: var selectedTes3 }
                    ? Tes3PluginNames.Get(selectedTes3)
                    : null) ??
                [
                    Path.GetFileName(_session.FilePath ?? ""),
                    .. entries.Select(entry => entry.DisplayName)
                ];
                loadedPlugins = pluginNames;
                var generation = _session.DialogueLoadOrderGeneration;
                (result, tes3) = await Task.Run(() =>
                {
                    var merged = tes3Selection?.Records
                        ?? (entries.Count == 0 ? null : LoadOrder.BuildMergedRecordsFrom(entries, primaryPath, primaryMasters))
                            ?.MergeWith(primary) ?? primary;
                    if (tes3Selection == null) Tes3PluginNames.Register(merged, pluginNames);
                    return (merged, Tes3DialogueContext.For(merged));
                }, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (generation != _session.DialogueLoadOrderGeneration)
                {
                    // The load order changed during the merge: drop this result; the tab is not marked populated.
                    return;
                }
            }

            // The browse mode's first word for this game ("Script" for Fallout, "Talker" for Battlespire and Redguard,
            // "Mission" for Fallout Tactics, "Conversation" for Van Buren, "Table" for Arena), set while no tree is
            // shown.
            SetDialogueBrowseWord(result.Game);
            _session.DialogueTes3 = tes3;
            _session.DialogueClassic = classic;
            _session.DialogueResolver = null;
            if (classic is not null)
            {
                var sessionNames = _session.EffectiveResolver ?? Core.Formats.Esm.Export.Support.FormIdResolver.Empty;
                _session.DialogueResolver = classic.Names.MergeWith(sessionNames);
            }

            _session.DialogueTree = tes3?.Dialogue.Tree ?? shownTree;
            _starfieldSharedTargets = StarfieldSharedResponses.Index(result, result.Dialogues);

            var npcsWithFullName = new HashSet<uint>(
                result.Npcs.Where(n => n.FullName != null || result.FormIdToDisplayName.ContainsKey(n.FormId))
                    .Select(n => n.FormId));
            npcsWithFullName.UnionWith(
                result.Creatures.Where(c => c.FullName != null || result.FormIdToDisplayName.ContainsKey(c.FormId))
                    .Select(c => c.FormId));
            _session.TopicsBySpeaker =
                DialogueMetadataBuilder.BuildTopicsBySpeaker(_session.DialogueTree, npcsWithFullName, result.Game);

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

            // A classic view: Back and Forward restore what no list holds (Fallout's Choice steps, options and
            // candidates; Battlespire's replies), as Morrowind's Choice steps.
            classic?.AddTo(_session.DialogueFormIdIndex);

            _session.DialogueQuestTopics = DialogueQuestTopicIndex.Build(_session.DialogueTree, result.Game);

            // Each response's condition lines and, for Oblivion, Fallout 3 and New Vegas, its new-game mark.
            var whenRecords = result;
            var whenResolver = _session.EffectiveResolver ?? result.CreateResolver();
            IStringCatalog whenStrings = MainWindow.Instance?.DisplayLanguage
                                         ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
            _dialogueWhenContext = await Task.Run(
                () => DialogueResponseWhen.CreateContext(whenRecords, whenResolver, whenStrings, tes3),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // New Vegas's chooser (NV-ANSWER, DESIGN-WALK-R3 2.1): a rule set only for plugins with every master
            // loaded, the masters read off the UI thread (the opened file's header when no view is selected).
            var ruleSource = _session.IsEsmFile ? DialogueSourceKind.Plugins : DialogueSourceKind.MemoryDump;
            var missingMasters = selectedView?.Order.MissingMasters.Count;
            var rulesPath = _session.IsEsmFile ? _session.FilePath : null;
            _dialogueRuleSet = whenRecords.Game == BethesdaGame.FalloutNewVegas
                ? await Task.Run(() => DialogueRuleSet.For(whenRecords, ruleSource,
                    DialogueRuleSet.MastersComplete(missingMasters, rulesPath)), cancellationToken)
                : null;
            cancellationToken.ThrowIfCancellationRequested();

            // Each quest's stored stages, the scale of the story order's key (Oblivion's read from the stored QUST
            // records while the plugin is open, as the new-game facts above are).
            var journalTree = tes3?.Dialogue.Tree;
            _dialogueStageScales = await Task.Run(() => QuestStageScales.Read(whenRecords, journalTree),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // Whether this load's order is the order the game tests the responses in (Core decides: Morrowind when
            // every master the opened file names is loaded, its TES3 header read off the UI thread; Skyrim when
            // Skyrim.esm is the opened file with no load-order entry).
            var storyRule = StoryOrderRules.For(whenRecords.Game);
            var openedPath = _session.IsEsmFile ? _session.FilePath : null;
            var masters = storyRule is { ReadsOrder: true, MasterFileName: null }
                ? _session.AnalysisResult?.MountedPluginMasters ??
                  await Task.Run(() => Tes3PluginMasters.TryReadFile(openedPath), cancellationToken)
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            _dialogueOrderRead = StoryOrderRules.OrderIsRead(storyRule, openedPath, _session.LoadOrder.Entries.Count,
                masters, loadedPlugins);

            BuildDialoguePickerTree(_session.DialogueTree, byQuest: true);

            DialogueViewerPlaceholder.Visibility = Visibility.Collapsed;
            DialogueViewerContent.Visibility = Visibility.Visible;
            ApplyDialoguePaneLayout();
            _session.DialogueViewerPopulated = true;
        }
        finally
        {
            DialogueViewerProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private string ResolveFormName(uint formId)
    {
        return DialogueNames?.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}";
    }

    private string ResolveEditorId(uint formId)
    {
        return DialogueNames?.ResolveEditorId(formId) ?? $"0x{formId:X8}";
    }

    /// <summary>
    ///     The names the tab resolves: a classic install's view ids over the session's resolver while its
    ///     conversations are shown, else the session's resolver.
    /// </summary>
    private Core.Formats.Esm.Export.Support.FormIdResolver? DialogueNames =>
        _session.DialogueResolver ?? _session.EffectiveResolver;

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
                ShowDialogueSearchStatus(null, 0);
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
                searchQuery,
                _session.DialogueClassic is { } classic ? classic.SpeakerDetail : null);
        }
        else
        {
            ShowDialogueSearchStatus(null, 0);
            return;
        }

        foreach (var node in nodes)
        {
            DialoguePickerTree.RootNodes.Add(node);
        }

        // The search's status under its own box, from the topic rows the tree now holds (each root counts its topics;
        // a topic under two quests or two speakers is a row of each, as the tree shows it).
        ShowDialogueSearchStatus(searchQuery,
            nodes.Sum(node => (node.Content as EsmBrowserNode)?.Count ?? 0));
    }

    /// <summary>
    ///     Shows the Dialogue search's status (BrowserSearchStatus, P3-2): the topic count under the box, or the
    ///     nothing-found message in the tree's area; both hidden for an empty query. Never the window's status line.
    ///     The tree has no limit, so no "first N" wording. The nothing-found text is shown in the picker's
    ///     PaneContent.NothingFound state (P3-1's PaneState with the picker's own inputs: its data is loaded and
    ///     present, nothing stale or selected).
    /// </summary>
    private void ShowDialogueSearchStatus(string? query, int topics)
    {
        var status = BrowserSearchStatus.For(query, topics, null, BrowserSearchKind.Topics, Strings.Display);
        var nothingFound = PaneState.For(loading: false, hasData: true, stale: false,
            searchFoundNothing: status.InTree is not null, hasSelection: false) == PaneContent.NothingFound;
        SetSearchStatusLine(DialogueSearchStatus, status.UnderBox);
        SetSearchStatusLine(DialogueSearchEmptyText, nothingFound ? status.InTree : null);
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

        // A picker click and the speaker's GREETING start a new conversation path (T2); the conversation left, with
        // its whole path, is one window history entry, so Back reaches it.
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
                    var filteredChain = DialogueViewerHelper.FilterInfoChain(
                        greeting, null, speakerPicker.SpeakerFormId, DialogueGame);
                    if (NavigateToDialogueStep(
                            DialogueStepRules.SpeakerGreeting(greeting, speakerPicker.SpeakerFormId, filteredChain),
                            pushToStack: true, greeting, entering: true))
                    {
                        Stepper.Start(_currentDialogueStep!, greeting);
                    }
                }
            }

            return;
        }

        if (NavigateToDialogueStep(DialogueStepRules.Picker(topic, questFilter, speakerFilter), pushToStack: true,
                topic, entering: true))
        {
            Stepper.Start(_currentDialogueStep!, topic);
        }
    }

    #endregion

    #region Dialogue Conversation Navigation

    /// <summary>
    ///     True while a plan replaces the list's rows: the list raises SelectionChanged when its items go and when the
    ///     restored row is selected, and neither is a person's selection (the P3-1 review's M1).
    /// </summary>
    private bool _replacingDialoguePlan;

    /// <summary>The shown rows' INFOs and their follow-ups by FormID (a row's More and audio look them up).</summary>
    private Dictionary<uint, DialogueRecord> _dialogueInfoById = [];
    private IReadOnlyDictionary<uint, DialogueRecord>? _starfieldSharedTargets;

    /// <summary>
    ///     The header's player line as drawn, or null when none is drawn (hidden when it repeats the title).
    /// </summary>
    private PlayerLine? _drawnPlayerLine;

    /// <summary>
    ///     Shows a step: its topic under its filters, the player's line <see cref="DialogueStepRules.Draw" /> gives
    ///     for it, and its selected response. Pushes the step being left when <paramref name="pushToStack" /> is set.
    ///     An entry point passes the node it clicked or linked as <paramref name="node" /> (a dump's synthetic id-0
    ///     topics share one id); a restore passes the node its entry carried, or none, and resolves by id. A step
    ///     whose topic no longer resolves shows the stale state, never the old topic; with no dialogue index yet
    ///     (a repopulate is running) nothing is drawn or cleared. The rows are planned in the background and
    ///     appear when the plan returns; then the list scrolls to <paramref name="anchorRow" /> (the selected row
    ///     first) and, with <paramref name="focusList" />, takes the focus (design 2.8, M7, S2). Only a step ENTERED
    ///     (<paramref name="entering" />: the picker's click) brings the answer's first named row into view
    ///     (NV-ANSWER); a restore and a re-show do not. Returns whether the step was shown: false with no dialogue
    ///     index yet and for a stale step (the conversation path keeps a stop only when it was shown).
    /// </summary>
    private bool NavigateToDialogueStep(DialogueStep step, bool pushToStack, TopicDialogueNode? node = null,
        int? anchorRow = null, bool focusList = false, bool entering = false)
    {
        var resolution = DialogueStepRules.Resolve(step, _session.DialogueFormIdIndex, node);
        if (!resolution.Ready)
        {
            return false;
        }

        if (resolution.Topic is not { } topic)
        {
            ShowStaleDialogueStep();
            return false;
        }

        if (pushToStack && _currentDialogueStep != null && !_isNavigating)
        {
            PushUnifiedNav();
        }

        _dialogueQuestFilter = step.QuestFilter;
        _dialogueSpeakerFilter = step.SpeakerFilter;
        _currentDialogueStep = step;
        _currentDialogueTopic = topic;
        _currentDialogueSource = resolution.Source;
        _currentDialogueSourceTopic = resolution.SourceTopic;
        _visitedTopicFormIds.Add(topic.TopicFormId);
        DialogueErrorBar.IsOpen = false;

        // The shown responses with each one's place in the topic's whole chain (the Details line counts in it).
        var stored = new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(
                topic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
                strictQuestFilter: _dialogueQuestFilter != null),
            topic, DialogueStoredChain.WholeChainOf(topic, _session.DialogueTes3?.Dialogue));
        _selectedResponseNode = resolution.Selected is { } selected && stored.Contains(selected)
            ? selected
            : null;

        UpdateDialogueHeader(topic, stored);
        ShowDialoguePlan(stored, anchorRow, focusList, entering);
        SyncDialogueTreeSelection(topic);
        return true;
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

    /// <summary>
    ///     The fixed header (2.4): the breadcrumb (the quest, and for a reply step the topic it came from), the title,
    ///     the player's line (drawn only when it differs from the title), its More, and the speech challenge line. The
    ///     count, the legend and the shared lines are drawn when the plan returns. Everything here reads the step's
    ///     responses in the source's order (DialogueHeaderFacts), whatever order the rows stand in (B.5).
    /// </summary>
    private void UpdateDialogueHeader(TopicDialogueNode topic, DialogueStoredChain stored)
    {
        var s = DialogueStrings;
        var crumbs = new List<DialogueCrumb>();
        string? plainQuest = null;
        var facts = DialogueHeaderFacts.For(stored, topic, _session.DialogueTree,
            _dialogueSpeakerFilter != null || _dialogueQuestFilter != null, DialogueGame);
        if (_session.DialogueTree != null)
        {
            var questFormId = facts.Quest;
            if (questFormId is > 0)
            {
                var questName = _dialogueShowEditorIds
                    ? ResolveEditorId(questFormId.Value)
                    : ResolveFormName(questFormId.Value);
                // The quest crumb selects the quest's node in the quest picker; the NPC picker has no quest nodes, so
                // there the quest is plain text (the review's note).
                if (_dialoguePickerByQuest)
                {
                    crumbs.Add(new DialogueCrumb(questName, questFormId.Value, null));
                }
                else
                {
                    plainQuest = questName;
                }
            }
        }

        RuntimeLocalization.SetRaw(DialogueQuestPlain, TextBlock.TextProperty, plainQuest ?? "");
        DialogueQuestPlain.Visibility = plainQuest is null ? Visibility.Collapsed : Visibility.Visible;

        if (_currentDialogueStep is { Entry: DialogueStepEntry.Reply, PromptSourceInfoFormId: { } sourceId } &&
            _session.DialogueFormIdIndex?.TryGetValue(sourceId, out var parent) == true &&
            parent.TopicFormId != topic.TopicFormId)
        {
            crumbs.Add(new DialogueCrumb(TopicTitle(parent), null, parent));
        }

        DialogueBreadcrumb.ItemsSource = crumbs;
        DialogueBreadcrumb.Visibility = crumbs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var title = TopicTitle(topic);
        RuntimeLocalization.SetRaw(DialogueHeaderText, TextBlock.TextProperty, title);

        // The player's line: "You:" for an authored prompt of a topic the player picks, else the topic's label with
        // the tooltip that says so (2.8); hidden when it says the title again (S4).
        _currentDialoguePlayerLine = _currentDialogueStep is { } step
            ? DialogueStepRules.Draw(step, topic, _currentDialogueSource, facts.Visible, DialogueGame,
                _currentDialogueSourceTopic)
            : null;
        DialoguePlayerLine.Inlines.Clear();
        ToolTipService.SetToolTip(DialoguePlayerLine, null);
        var line = _currentDialoguePlayerLine;
        if (line is not null &&
            !string.Equals(line.Text.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            string name;
            if (line.SaidByPlayer)
            {
                DialoguePlayerLine.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = s.GetString("Dialogue_PlayerLine_You"),
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                });
                DialoguePlayerLine.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " " + line.Text });
                name = s.GetString("Dialogue_PlayerLine_You") + " " + line.Text;
            }
            else
            {
                name = s.Format("Dialogue_PlayerLine_Label", line.Text);
                DialoguePlayerLine.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = name });
                ToolTipService.SetToolTip(DialoguePlayerLine, s.GetString("Dialogue_PlayerLine_LabelNote"));
            }

            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(DialoguePlayerLine, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(DialoguePlayerLine,
                line.SaidByPlayer ? "" : s.GetString("Dialogue_PlayerLine_LabelNote"));
            DialoguePlayerLine.Visibility = Visibility.Visible;
            _drawnPlayerLine = line;
        }
        else
        {
            DialoguePlayerLine.Visibility = Visibility.Collapsed;
            _drawnPlayerLine = null;
        }

        // The records behind the step (the source INFO's rows when it is a reply's prompting line or a shown response,
        // else the topic's DIAL rows: StepDetailRows) are the "This step" section of the opened row's Details
        // (P3-MINIMAL A.4 item 5; the footer's for a topic without rows).

        var challenge = facts.Challenge;
        DialogueChallengeHost.Child = challenge is null
            ? null
            : DialogueTreeRenderer.CreateSpeechChallengeBanner(
                s.Format("Dialogue_SpeechChallenge", challenge.Info.DifficultyName));

        RuntimeLocalization.SetRaw(DialogueCountText, TextBlock.TextProperty, "");
        DialogueOrderInfo.Visibility = Visibility.Collapsed;
        DialogueSharedShortHost.Child = null;
        DialogueSharedShortHost.Visibility = Visibility.Collapsed;
        _dialogueSharedLines = [];
        ApplyAnswer(null);
        SetDialoguePaneState(PaneContent.Content);
    }

    /// <summary>The topic's name as the title: its name, else its editor ID, else its FormID.</summary>
    private static string TopicTitle(TopicDialogueNode topic) =>
        topic.TopicName ?? topic.Topic?.EditorId ?? $"0x{topic.TopicFormId:X8}";

    /// <summary>
    ///     Plans the step's rows on a background task (2.9) from inputs captured here on the UI thread, then shows
    ///     them. A newer step makes an older plan's result go unused. The rows stand in story order where the game has
    ///     one (DialogueStoryChain.Arrange, DIALOGUE-STORY-ORDER A.2), arranged in the same background task from
    ///     <paramref name="stored" />, the step's responses in the source's order; a story chain is never arranged
    ///     again (M1). Until the plan returns the list is empty and so is the chain its indexes address. A step from
    ///     the NPC picker under a New Vegas rule set is a conversation (NV-ANSWER): its answer is planned in the same
    ///     task, and only when <paramref name="entering" /> its first named row is brought into view.
    /// </summary>
    private void ShowDialoguePlan(DialogueStoredChain stored, int? anchorRow, bool focusList, bool entering = false)
    {
        var generation = ++_dialoguePlanGeneration;
        _dialogueProvenance?.Cancel();
        _dialogueAnswer = null;
        _dialogueLines?.Clear();

        // The selection to restore is the step's, captured before the list lets go of its rows (M1).
        var selectedInfo = _selectedResponseNode?.Info.FormId;
        _dialogueStoredChain = stored;
        _dialogueChain = [];
        _dialogueRowCallbacks = null;
        _dialogueInfoById = [];
        foreach (var node in DialogueViewerHelper.EnumerateInfoAndFollowUps(stored.Nodes))
        {
            _dialogueInfoById.TryAdd(node.Info.FormId, node.Info);
        }

        _replacingDialoguePlan = true;
        try
        {
            DialogueConversationList.ItemsSource = null;
            _dialoguePlanRows = [];
        }
        finally
        {
            _replacingDialoguePlan = false;
        }

        ResetDialogueFooter();

        // The Choices region is the shown rows' (DialogueChoices.For): empty, as they are, until the plan returns.
        _dialogueChoicesView?.Clear();

        var order = DialogueOrderSource();

        // A conversation's inputs, captured here on the UI thread (DESIGN-WALK-R3 2.1; AnswerPlanner.Start decides).
        var talk = _dialogueRuleSet is { } rules && _currentDialogueStep is { } step &&
                   _currentDialogueTopic is { } topic && _dialogueWhenContext is { } words
            ? new DialogueTalkInputs(rules, topic, step.Entry, step.SpeakerFilter, words)
            : null;
        _ = ApplyDialoguePlanAsync(generation, stored, order, _dialogueStageScales, PlanInputs(), selectedInfo,
            anchorRow, focusList, _dialogueOrderRead, talk, entering);
    }

    /// <summary>
    ///     Where the step's order comes from (M5), read by the rows' plan and by the end line of a step without rows
    ///     (DialogueEmptyStepLine: a dump's says the dump holds none): Morrowind's merged dialogue or one Morrowind
    ///     plugin, else a classic install's conversations (Fallout, Fallout 2, Battlespire, Fallout Tactics,
    ///     Daggerfall, Van Buren, Arena, Redguard), else a dump, else a plugin.
    /// </summary>
    private ResponseOrderSource DialogueOrderSource()
    {
        if (_session.DialogueTes3 is not null)
        {
            // One Morrowind plugin: its PNAM chain ("in the file's order"); more: our merge ("in merged order").
            return _session.LoadOrder.Entries.Count > 0
                ? ResponseOrderSource.MergedLoadOrder
                : ResponseOrderSource.PluginChain;
        }

        if (_session.DialogueClassic is not null)
        {
            // A classic view: its own order and numbers; its count line and note are the view's (ClassicDialogueLine).
            return ResponseOrderSource.ScriptWalk;
        }

        // Only a dump holds the game's memory order; a classic install's records (Stormhold, Dawnstar) keep the
        // order they are stored in, which takes no note.
        return _session.FileType == AnalysisFileType.Minidump
            ? ResponseOrderSource.MemoryDump
            : ResponseOrderSource.StoredPlugin;
    }

    /// <summary>
    ///     What a plan reads, captured on the UI thread: the session's resolver enumerates the load order's
    ///     ObservableCollection, which the UI thread changes, so a background task never evaluates it.
    /// </summary>
    private DialoguePlanInputs PlanInputs()
    {
        var tes3 = _session.DialogueTes3;
        var resolver = DialogueNames;
        var subtitles = _session.EffectiveSubtitles;
        var whenContext = _dialogueWhenContext;
        return new DialoguePlanInputs(
            id => SpeakerNameOf(id, tes3, resolver),
            info => whenContext is null ? ResponseWhen.None : DialogueResponseWhen.Describe(info, whenContext),
            _drawnPlayerLine,
            DialogueStrings,
            subtitles is null ? null : (Func<uint, string?>)(id => subtitles.Lookup(id)?.Text),
            DialogueGame, _starfieldSharedTargets);
    }

    private async Task ApplyDialoguePlanAsync(int generation, DialogueStoredChain stored, ResponseOrderSource order,
        QuestStageScales scales, DialoguePlanInputs inputs, uint? selectedInfo, int? anchorRow, bool focusList,
        bool orderIsRead, DialogueTalkInputs? talk, bool entering)
    {
        DialogueStoryChain story;
        ResponseListPlan plan;
        AnswerPlan? answer;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Story order (ours) is arranged with the plan, off the UI thread; a failure of either reaches the catch.
            (story, plan, answer) = await Task.Run(() =>
            {
                var arranged = DialogueStoryChain.Arrange(stored, scales, inputs.Game,
                    memoryDump: order == ResponseOrderSource.MemoryDump, orderIsRead: orderIsRead);
                var records = arranged.Nodes.Select(node => node.Info).ToList();

                ResponseListPlan Rows(Func<DialogueRecord, ResponseWhen> when) => ResponseRowPlan.Build(records,
                    order, inputs.SpeakerName, when, inputs.Header, inputs.Strings, inputs.Subtitle, inputs.Game,
                    arranged, inputs.SharedTargets);

                // A conversation (NV-ANSWER): its rows judged in its state and its answer planned with them (Core).
                // The answer fails by itself (fix list S5): the rows show as a reading list, the log says why.
                if (talk is not null)
                {
                    try
                    {
                        var start = AnswerPlanner.Start(talk.Rules, talk.Topic, talk.Entry, talk.Speaker,
                            talk.Words.State);
                        if (start is not null)
                        {
                            var (rows, said) = AnswerPlanner.ForStep(start, talk.Words, Rows,
                                inputs.SpeakerName(talk.Speaker));
                            return (arranged, rows, (AnswerPlan?)said);
                        }
                    }
                    catch (Exception exception)
                    {
                        Core.Diagnostics.Logger.Instance.Warn(
                            "[Dialogue] Planning the answer failed; the rows show without it: {0}", exception);
                    }
                }

                return (arranged, Rows(inputs.When), (AnswerPlan?)null);
            });
        }
        catch (Exception exception)
        {
            if (generation == _dialoguePlanGeneration && _currentDialogueTopic is { } failed)
            {
                Core.Diagnostics.Logger.Instance.Warn("[Dialogue] Planning the responses failed: {0}", exception);
                ShowDialogueError(DialogueStrings.Format("Dialogue_NavigationFailed", TopicTitle(failed),
                    exception.Message));
            }

            return;
        }

        if (generation != _dialoguePlanGeneration)
        {
            return;
        }

        // A newer step bumped the generation and its own plan assigns its rows: this result is dropped whole, the
        // rows and the chain together, so the list's indexes and _dialogueChain's are never out of step.
        _dialogueChain = [.. story.Nodes];
        _dialogueHasStoryOrder = story.Arranged;
        Core.Diagnostics.Logger.Instance.Debug(string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Plan shown: {plan.Rows.Count} rows in {clock.ElapsedMilliseconds} ms"));
        _dialogueAnswer = answer;
        ApplyListSummary(plan);
        ApplyAnswer(answer);

        // Which row is selected and which row the list scrolls to: Core's rule (ResponseRowPlan.AfterShown); the
        // list's own SelectionChanged during the replacement is not a person's selection (M1). Entering a
        // conversation brings the answer's first named row into view and selects nothing (NV-ANSWER, M6).
        var (selectedIndex, target) = ResponseRowPlan.AfterShown(plan, selectedInfo, anchorRow,
            entering ? answer?.BringIntoView : null);
        _replacingDialoguePlan = true;
        try
        {
            DialogueConversationList.ItemsSource = plan.Rows;
            _dialoguePlanRows = plan.Rows;
            if (selectedIndex is { } index)
            {
                DialogueConversationList.SelectedIndex = index;
            }
        }
        finally
        {
            _replacingDialoguePlan = false;
        }

        _selectedResponseNode = selectedIndex is { } kept ? _dialogueChain[kept] : null;
        PreviewDialogueSelection(_selectedResponseNode?.Info);
        if (_currentDialogueStep is { } step)
        {
            _currentDialogueStep = DialogueStepRules.WithSelection(step, _selectedResponseNode?.Info.FormId);
        }

        RebuildDialogueFooter();
        ShowDialogueChoices();
        ShowClassicSpeaker();
        RefreshDialogueLines();

        if (target is null && !focusList)
        {
            return;
        }

        // After the list's first layout: no synchronous scroll on rows not yet realized (M7).
        AfterDialogueListLayout(() =>
        {
            if (generation != _dialoguePlanGeneration)
            {
                return;
            }

            if (target is { } row)
            {
                DialogueConversationList.ScrollIntoView(plan.Rows[row], ScrollIntoViewAlignment.Leading);
            }

            if (focusList)
            {
                var focused = DialogueConversationList.SelectedIndex;
                if (focused >= 0 && DialogueConversationList.ContainerFromIndex(focused) is ListViewItem item)
                {
                    item.Focus(FocusState.Programmatic);
                }
                else
                {
                    DialogueConversationList.Focus(FocusState.Programmatic);
                }
            }
        });
    }

    private void AfterDialogueListLayout(Action action)
    {
        void OnLayout(object? sender, object e)
        {
            DialogueConversationList.LayoutUpdated -= OnLayout;
            action();
        }

        DialogueConversationList.LayoutUpdated += OnLayout;
    }

    /// <summary>
    ///     The header's count line, its Info button (every note of ours once: the order where it is ours, the shared
    ///     mark's detail, the short form's rule, and for a Morrowind source its choice rule, which no longer has an
    ///     icon of its own on the Replies line: R2-4, one Info per pane and it is a button) and the short line of what
    ///     every row shares (P3-MINIMAL A.2, B.3). The legend and the full shared lines are drawn in the opened row.
    /// </summary>
    private void ApplyListSummary(ResponseListPlan plan)
    {
        RuntimeLocalization.SetRaw(DialogueCountText, TextBlock.TextProperty, plan.CountText);
        DialogueListSummary.Visibility = plan.Rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        AnnounceLiveChange(DialogueCountText);
        // The source's note: Morrowind's choice rule; New Vegas's answer note, or why no answer is shown (NV-ANSWER).
        var choiceRule = _session.DialogueTes3 is null
            ? AnswerNote()
            : DialogueStrings.GetString("Dialogue_Tes3ChoiceRule");
        var note = DialogueInfoNote.Join(plan.InfoNote, choiceRule);
        ToolTipService.SetToolTip(DialogueCountText, note);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(DialogueCountText, note ?? "");
        DialogueOrderInfo.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(DialogueOrderInfo, note);
        _dialogueSharedLines = plan.SharedLines;
        _dialogueRowCallbacks = null;
        if (plan.SharedShort is { } shared)
        {
            DialogueSharedShortHost.Child = DialogueTreeRenderer.BuildShortWhen(shared, "Dialogue.SharedShortLine");
            DialogueSharedShortHost.Visibility = Visibility.Visible;
        }
        else
        {
            DialogueSharedShortHost.Child = null;
            DialogueSharedShortHost.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    ///     The header's last line (Dialogue.Answer, NV-ANSWER; DESIGN-WALK-R3 2.2): the one sentence of what the
    ///     character says here, plain text, a polite live region named by its words; collapsed when the step is no
    ///     conversation (another game, a dump, a missing master, a topic kind not walked, no speaker, a reply step).
    /// </summary>
    private void ApplyAnswer(AnswerPlan? answer)
    {
        var text = answer?.Text ?? "";
        RuntimeLocalization.SetRaw(DialogueAnswerText, TextBlock.TextProperty, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(DialogueAnswerText, text);
        DialogueAnswerText.Visibility = answer is null ? Visibility.Collapsed : Visibility.Visible;

        // Announced only when the sentence changes: a re-show (a theme change, the editor-ID switch) says it once
        // already (fix list N4); a header cleared for the next step does not reset it.
        if (answer is not null && !string.Equals(text, _dialogueAnnouncedAnswer, StringComparison.Ordinal))
        {
            _dialogueAnnouncedAnswer = text;
            AnnounceLiveChange(DialogueAnswerText);
        }
    }

    /// <summary>
    ///     The count's Info note of New Vegas's chooser: the answer's sentence of rules, else why no answer is shown
    ///     where a person can act on it (AnswerPlanner.Hint); null for every other game.
    /// </summary>
    private string? AnswerNote() =>
        _dialogueAnswer?.Note ?? AnswerPlanner.Hint(DialogueGame, _dialogueRuleSet is not null,
            _currentDialogueStep?.SpeakerFilter is not null, _currentDialogueStep?.Entry == DialogueStepEntry.Picker,
            DialogueStrings);

    /// <summary>Phases 0, 1 and 2 of a realized row; a recycled container is cleared.</summary>
    private void DialogueConversationList_ContainerContentChanging(ListViewBase sender,
        ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer.ContentTemplateRoot is not Grid root)
        {
            return;
        }

        if (args.InRecycleQueue)
        {
            root.Children.Clear();
            root.RowDefinitions.Clear();
            args.ItemContainer.Tag = null;
            root.Tag = null;
            return;
        }

        if (args.Item is not ResponseRow row)
        {
            return;
        }

        // The row menu is the container's: Shift+F10 on a focused row and a click on the row's blank space open it.
        args.ItemContainer.Tag = row;
        args.ItemContainer.ContextFlyout = DialogueRowMenu();
        DialogueConversationBuilder.FillRow(root, row, (int)args.Phase, DialogueRowCallbacksFor());
        if (args.Phase < 2)
        {
            args.RegisterUpdateCallback(DialogueConversationList_ContainerContentChanging);
        }
    }

    /// <summary>
    ///     A selection is not a step (S2): the step records the selected response, and only the row that closes and
    ///     the row that opens are refilled (DialogueSelectionPlan.RowsToRefill: two rows whatever the list's length;
    ///     the closed row's phase 0 clears its root, which releases its opened content and its Details), then the
    ///     footer, which is rebuilt only when its state changes (look 27's L1), and the Choices region, which shows the
    ///     newly opened response's choices (the path keeps its stop: opening another response is no step). The handler
    ///     is attached once, in XAML.
    /// </summary>
    private void DialogueConversationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_currentDialogueStep is null || _replacingDialoguePlan)
        {
            return;
        }

        // The opened row closes: a dump read for its Details stops.
        _dialogueProvenance?.Cancel();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var index = DialogueConversationList.SelectedIndex;
        _selectedResponseNode = index >= 0 && index < _dialogueChain.Count ? _dialogueChain[index] : null;
        PreviewDialogueSelection(_selectedResponseNode?.Info);
        _currentDialogueStep =
            DialogueStepRules.WithSelection(_currentDialogueStep, _selectedResponseNode?.Info.FormId);
        int? closed = e.RemovedItems.Count > 0 && e.RemovedItems[0] is ResponseRow removed ? removed.Number - 1 : null;
        var callbacks = DialogueRowCallbacksFor();
        foreach (var row in DialogueSelectionPlan.RowsToRefill(closed, index >= 0 ? index : null, _dialogueChain.Count))
        {
            if (DialogueConversationList.ContainerFromIndex(row) is ListViewItem { ContentTemplateRoot: Grid root } &&
                DialogueConversationList.Items[row] is ResponseRow item)
            {
                DialogueConversationBuilder.RefillRow(root, item, callbacks);
            }
        }

        RebuildDialogueFooter();
        ShowDialogueChoices();
        ShowClassicSpeaker();
        LogDialogueSelection(closed, index, started);
    }

    /// <summary>
    ///     A classic install's row in the speaker box (Battlespire's talker since BS-DIALOGUE-SPRITE, Fallout Tactics'
    ///     portrait since TAC-SPEAKER-PICTURE): the row the speaker's RowToShow gives for the selection (the opened
    ///     row, else the one row of a one-row list, as each game admits it), its line prepared off the UI thread. The
    ///     box is prepared again whenever the row shown or the opened row changes, since the common selection hook can
    ///     reset the box on such a change (closing an opened row, for every game); a repaint of the same selection
    ///     keeps it. With no row to show the box is emptied (ClearClassicSpeaker). Nothing for another source or with
    ///     no speech column.
    /// </summary>
    private void ShowClassicSpeaker()
    {
        if (!DialogueHasSpeech || _classicSpeaker is not { } speaker)
        {
            return;
        }

        if (speaker.RowToShow(_selectedResponseNode, _dialogueChain) is not { } shown)
        {
            ClearClassicSpeaker();
            return;
        }

        var opened = _selectedResponseNode?.Info;
        if (shown.Row == _classicSpeakerLine && ReferenceEquals(opened, _classicSpeakerSelection))
        {
            return;
        }

        _classicSpeakerLine = shown.Row;
        _classicSpeakerSelection = opened;
        _ = DialogueAudioPanel.ShowPictureLineAsync(shown.PrepareAsync);
    }

    /// <summary>
    ///     The shown classic row went away (no row to show, or the pane cleared): a box that was given a row is
    ///     emptied and its voice stopped (DialogueAudioControl.ResetResponse), since the common selection hook resets
    ///     the box only when the opened row changes, and an unopened step's row opens nothing; then it is forgotten.
    /// </summary>
    private void ClearClassicSpeaker()
    {
        if (_classicSpeakerLine is not null)
        {
            DialogueAudioPanel.ResetResponse();
        }

        ForgetClassicSpeakerLine();
    }

    /// <summary>Nothing given to the speaker box: the next classic row shown is prepared.</summary>
    private void ForgetClassicSpeakerLine()
    {
        _classicSpeakerLine = null;
        _classicSpeakerSelection = null;
    }

    /// <summary>
    ///     Drops the classic speaker; its archives or mount close on a pool thread, after a running load. The tab's
    ///     final retirement (CreateRetirement) awaits the close; a reset or a new read does not.
    /// </summary>
    private Task RetireClassicSpeakerAsync()
    {
        ForgetClassicSpeakerLine();
        if (_classicSpeaker is not { } retired)
        {
            return Task.CompletedTask;
        }

        _classicSpeaker = null;
        return Task.Run(retired.Dispose);
    }

    /// <summary>
    ///     One Debug line per selection (DialogueTimingLines.Selection): the handler's own time, then, from a callback
    ///     queued at low priority (it runs after the layout and input work the two refills caused), the time until
    ///     the UI thread was idle again and the list's realized containers with how many of them hold an opened row
    ///     (read then, after layout; nothing kept). The values are captured in the callback, so a later selection
    ///     never overwrites them; when the queue refuses (it is shutting down) the line is written at once.
    /// </summary>
    private void LogDialogueSelection(int? closed, int opened, long started)
    {
        _dialogueSelectionsHandled++;
        _dialogueSelectionsSinceReset++;
        var handled = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () => WriteDialogueSelectionLine(closed, opened, handled,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds)))
        {
            WriteDialogueSelectionLine(closed, opened, handled, null);
        }
    }

    private void WriteDialogueSelectionLine(int? closed, int opened, double handled, double? idle)
    {
        var realized = 0;
        var openedRealized = 0;
        if (DialogueConversationList.ItemsPanelRoot is { } panel)
        {
            foreach (var child in panel.Children)
            {
                realized++;
                if (child is ListViewItem { ContentTemplateRoot: Grid root } &&
                    DialogueConversationBuilder.IsOpenedFill(root))
                {
                    openedRealized++;
                }
            }
        }

        Core.Diagnostics.Logger.Instance.Debug(
            DialogueTimingLines.Selection(closed, opened, handled, idle, realized, openedRealized));
    }

    /// <summary>Ctrl+C on the list: the selected response's line, exactly as stored.</summary>
    private void DialogueConversationList_CopyInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender,
        Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (DialogueConversationList.SelectedItem is ResponseRow row && ResponseRowPlan.LineCopyText(row) is { } line)
        {
            ClipboardHelper.CopyText(line);
            args.Handled = true;
        }
    }

    /// <summary>
    ///     The quest crumb selects the quest in the picker (no step); the topic crumb opens that topic (entry E4).
    /// </summary>
    private void DialogueBreadcrumb_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is not DialogueCrumb crumb)
        {
            return;
        }

        if (crumb.Topic is { } parent)
        {
            EnterStepFromButton(DialogueStepEntry.TopicButton, parent,
                DialogueViewerHelper.ResolveTopicDisplayText(parent), parent.InfoChain.FirstOrDefault()?.Info);
            return;
        }

        // Today's crumb selects the quest's node without expanding it.
        if (crumb.QuestFormId is { } questFormId)
        {
            SelectDialoguePickerQuest(questFormId, expand: false);
        }
    }

    /// <summary>
    ///     Selects the quest's node among the quest picker's roots and brings it into view; with
    ///     <paramref name="expand" /> also expands it. Returns whether the node was found (false in the NPC grouping,
    ///     whose roots are speakers, or when a search hides the quest). The quest crumb calls it (expand: false); the
    ///     quest view's "Open in the Dialogue tab" calls it through <see cref="ShowDialoguePickerQuestAsync" />.
    /// </summary>
    internal bool SelectDialoguePickerQuest(uint questFormId, bool expand)
    {
        foreach (var root in DialoguePickerTree.RootNodes)
        {
            if (root.Content is EsmBrowserNode
                {
                    DataObject: DialoguePickerTreeBuilder.QuestPickerData data
                } && data.QuestFormId == questFormId)
            {
                if (expand)
                {
                    root.IsExpanded = true;
                }

                DialoguePickerTree.SelectedNode = root;
                (DialoguePickerTree.ContainerFromNode(root) as UIElement)?.StartBringIntoView(
                    new BringIntoViewOptions { AnimationDesired = true });
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Switches the picker to its quest grouping when it is grouped by speaker: the browse-mode box's own
    ///     SelectionChanged rebuilds the tree at once (by quest, with the search text in force).
    /// </summary>
    internal void ShowDialoguePickerByQuest()
    {
        if (DialogueBrowseMode.SelectedIndex != 0)
        {
            DialogueBrowseMode.SelectedIndex = 0;
        }
    }

    /// <summary>
    ///     Empties the picker's search box. Returns true when it held text: the box's TextChanged is raised later and
    ///     its debounced handler rebuilds the picker about 250 ms after it, so a selection made before that rebuild
    ///     is lost (<see cref="ShowDialoguePickerQuestAsync" /> waits for it).
    /// </summary>
    internal bool ClearDialoguePickerSearch()
    {
        if (string.IsNullOrEmpty(DialogueSearchBox.Text))
        {
            return false;
        }

        DialogueSearchBox.Text = "";
        return true;
    }

    /// <summary>
    ///     The quest view's "Open in the Dialogue tab" (QUEST-VIEW ruling S3) in one call: the picker's search
    ///     cleared, the picker by quest (cleared first, so a grouping switch rebuilds with no query and never shows
    ///     the old query's count), a wait of at most one second in 50 ms steps for the search box's debounced
    ///     rebuild (the picker's first root node is a new instance once it ran), then the conversation pane in its
    ///     empty state (<see cref="ClearDialoguePane" />) and the quest's node selected and, with
    ///     <paramref name="expand" />, expanded. When <paramref name="mayContinue" /> is given and returns false after
    ///     the wait (a newer navigation began), nothing is cleared or selected and the method returns false.
    ///     Otherwise it returns whether the node was found.
    /// </summary>
    internal async Task<bool> ShowDialoguePickerQuestAsync(
        uint questFormId,
        bool expand,
        Func<bool>? mayContinue = null)
    {
        var searchCleared = ClearDialoguePickerSearch();
        ShowDialoguePickerByQuest();
        var before = DialoguePickerTree.RootNodes.FirstOrDefault();
        if (searchCleared)
        {
            for (var waited = 0; waited < 1000; waited += 50)
            {
                await Task.Delay(50);
                if (!ReferenceEquals(DialoguePickerTree.RootNodes.FirstOrDefault(), before))
                {
                    break;
                }
            }
        }

        if (mayContinue is not null && !mayContinue())
        {
            return false;
        }

        ClearDialoguePane();
        return SelectDialoguePickerQuest(questFormId, expand);
    }

    /// <summary>The row callbacks of the shown step (strings and state are read when a row is filled).</summary>
    private DialogueRowCallbacks DialogueRowCallbacksFor() => _dialogueRowCallbacks ??= new DialogueRowCallbacks(
        DialogueStrings,
        NavigateToFormId,
        id => _dialogueInfoById.GetValueOrDefault(id),
        (text, formId, fontSize, monospace) => CreateFormIdLink(text, formId, fontSize, monospace),
        // A classic install's row has no Play button: a Battlespire or Fallout Tactics row plays from the speaker box's
        // own transport, its line loaded on selection (ShowClassicSpeaker).
        info => info.Classic is null ? BuildDialoguePlayButton(info) : null,
        BuildSelectedRowBlocks,
        row => _dialogueChain.Count == 1 || _selectedResponseNode?.Info.FormId == row.InfoFormId,
        ResponseRowPlan.ColumnWidths(_dialoguePlanRows, TextScaleFactor()),
        BuildRowDetails);

    /// <summary>
    ///     The system's text scale factor (Settings, Accessibility, Text size); 1 when it cannot be read.
    /// </summary>
    private static double TextScaleFactor()
    {
        try
        {
            return new Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return 1;
        }
    }

    /// <summary>
    ///     Raises a polite live region's change once (the count line, the empty and filter sentences). The element's
    ///     peer: CreatePeerForElement returns the existing one, else creates it, and is never null (build 29t's
    ///     CA1508).
    /// </summary>
    private static void AnnounceLiveChange(FrameworkElement element)
    {
        Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(element)
            .RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    ///     A theme change: the rows and the header are built with the theme's brushes, so the step is shown again,
    ///     its selection kept by the plan's rule (M1).
    /// </summary>
    private void DialogueConversationList_ActualThemeChanged(FrameworkElement sender, object args)
    {
        if (_currentDialogueTopic is not { } topic)
        {
            return;
        }

        UpdateDialogueHeader(topic, _dialogueStoredChain);
        ShowDialoguePlan(_dialogueStoredChain, anchorRow: null, focusList: false);
    }

    /// <summary>The shared row menu (M2): Copy line and Copy response, for the row it opened on.</summary>
    private MenuFlyout DialogueRowMenu()
    {
        if (_dialogueRowMenu is { } existing)
        {
            return existing;
        }

        var s = DialogueStrings;
        var menu = new MenuFlyout();
        var copyLine = new MenuFlyoutItem { Text = s.GetString("Dialogue_Copy_Line") };
        var copyResponse = new MenuFlyoutItem { Text = s.GetString("Dialogue_Copy_Response") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(copyLine, "Dialogue.CopyLine");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(copyResponse, "Dialogue.CopyResponse");

        // The menu is the item container's; its Tag is the row. A row without text copies nothing (S5).
        menu.Opening += (_, _) =>
        {
            var hasText = menu.Target?.Tag is ResponseRow { HasText: true };
            copyLine.IsEnabled = hasText;
            copyResponse.IsEnabled = hasText;
        };
        copyLine.Click += (_, _) =>
        {
            if (menu.Target?.Tag is ResponseRow row && ResponseRowPlan.LineCopyText(row) is { } line)
            {
                ClipboardHelper.CopyText(line);
            }
        };
        copyResponse.Click += (_, _) =>
        {
            if (menu.Target?.Tag is ResponseRow row &&
                ResponseRowPlan.CopyText(row, DialogueStrings, _dialogueSharedLines) is { } text)
            {
                ClipboardHelper.CopyText(text);
            }
        };
        menu.Items.Add(copyLine);
        menu.Items.Add(copyResponse);
        _dialogueRowMenu = menu;
        return menu;
    }

    /// <summary>
    ///     A response's stored rows for Details: its stored records, with a "Prompt" row first when the INFO
    ///     stores its own prompt and it differs from the step's player line (Skyrim RNAM; the P3-0 review's ruling).
    /// </summary>
    private List<DialogueRecordDetailBuilder.DetailRow> BuildResponseMoreRows(DialogueRecord info)
    {
        var rows = BuildRecordDetailRows(info);
        if (!string.IsNullOrWhiteSpace(info.PromptText) &&
            !string.Equals(info.PromptText, _currentDialoguePlayerLine?.Text, StringComparison.Ordinal))
        {
            rows.Insert(0, new DialogueRecordDetailBuilder.DetailRow(
                DialogueStrings.GetString("Dialogue_More_Prompt"), info.PromptText));
        }

        return rows;
    }

    private List<DialogueRecordDetailBuilder.DetailRow> BuildRecordDetailRows(DialogueRecord info)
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
            rows.AddRange(PapyrusScriptSections.InfoRows(script.Read, DialogueStrings)
                .Select(row => new DialogueRecordDetailBuilder.DetailRow(row.Label, row.Value)));
        }

        return rows;
    }

    /// <summary>
    ///     The records behind the step: the source INFO's rows when it is the step's record (a reply's prompting INFO,
    ///     or a shown response: <see cref="DialogueStepRules.StepRecord" />), else the topic's DIAL rows with its Quest
    ///     row by the step's quest filter, else none. A picker's source the filters hide (a shared GREETING's first
    ///     INFO, another quest's) is never shown as the step (look 42).
    /// </summary>
    private List<DialogueRecordDetailBuilder.DetailRow> StepDetailRows()
    {
        if (DialogueStepRules.StepRecord(_currentDialogueSource, _currentDialogueSourceTopic, _currentDialogueTopic,
                _dialogueStoredChain.Nodes) is { } source)
        {
            return BuildRecordDetailRows(source);
        }

        return _currentDialogueTopic?.Topic is { } dial
            ? DialogueRecordDetailBuilder.BuildDialTopicDetailRows(dial, ResolveFormName, _dialogueQuestFilter)
            : [];
    }

    /// <summary>The "This step" section, or null when the step has no record behind it.</summary>
    private DialogueDetailSection? StepSection()
    {
        var rows = StepDetailRows();
        return rows.Count == 0
            ? null
            : new DialogueDetailSection(DialogueStrings.GetString("Dialogue_Details_Step"), [], rows);
    }

    /// <summary>
    ///     The opened row's one Details expander (the main session's R2), built when it first opens, for this row
    ///     alone: the emotion and flag words and "Same words as", the full When list (the shared lines, then this
    ///     response's, each with its state, the legend once), the follow-up responses, then the stored rows: "This
    ///     response" (the speaker with its link, "Lines stored in", then its stored rows), "This step", one section per
    ///     reply the row offers ("Reply: ..."), per topic it unlocks, and per follow-up response ("Follow-up by ...").
    /// </summary>
    private Expander? BuildRowDetails(ResponseRow row)
    {
        if (_dialogueChain.Find(entry => entry.Info.FormId == row.InfoFormId) is not { } node)
        {
            return null;
        }

        var shared = _dialogueSharedLines;
        var answer = _dialogueAnswer;
        return DialogueTreeRenderer.BuildDetails(() => RowDetailsContent(row, node, shared, answer),
            DialogueStrings);
    }

    private StackPanel RowDetailsContent(ResponseRow row, InfoDialogueNode node, IReadOnlyList<ConditionLine> shared,
        AnswerPlan? answer, bool showSelectedLine = false)
    {
        var s = DialogueStrings;
        var panel = new StackPanel { Spacing = 8 };
        if (answer is not null)
        {
            // In a conversation "How the game picks" comes first (NV-ANSWER, DESIGN-WALK-R3 2.6).
            panel.Children.Add(DialogueTreeRenderer.BuildWalkBlock(row.Verdict, answer, s));
        }

        if (DialogueConversationBuilder.DetailsWords(row, s) is { } words)
        {
            panel.Children.Add(words);
        }

        if (DialogueTreeRenderer.BuildFullWhen(row.When, shared, NavigateToFormId, s, answer is not null) is { } when)
        {
            panel.Children.Add(when);
        }

        var inputs = PlanInputs();
        if (DialogueConversationBuilder.BuildFollowUps(node,
                info => ResponseRowPlan.Row(info, 0, inputs.SpeakerName, inputs.When(info), true, s,
                    inputs.Subtitle, game: inputs.Game, sharedTargets: inputs.SharedTargets) with
                { NumberText = "" },
                DialogueRowCallbacksFor()) is { } followUps)
        {
            panel.Children.Add(followUps);
        }

        Func<string, uint, int, bool, FrameworkElement> link =
            (text, formId, fontSize, monospace) => CreateFormIdLink(text, formId, fontSize, monospace);
        var sections = RowSections(row, node);
        if (showSelectedLine)
        {
            PromoteSelectedLine(panel, row.LineText, sections);
        }

        foreach (var section in sections)
        {
            panel.Children.Add(DialogueTreeRenderer.BuildDetailSection(section, link, s,
                insideListRow: !showSelectedLine));
        }

        // A memory dump: where this response and its topic came from in the dump, read only when it is opened.
        var topicFormId = node.Info.TopicFormId is > 0 ? node.Info.TopicFormId : _currentDialogueTopic?.TopicFormId;
        if (DialogueProvenance.Expander(row.InfoFormId, topicFormId, s, link) is { } provenance)
        {
            panel.Children.Add(provenance);
        }

        return panel;
    }

    /// <summary>Places the selected Lines response and its authored code before general record metadata.</summary>
    private static void PromoteSelectedLine(StackPanel panel, string? text, List<DialogueDetailSection> sections)
    {
        var response = sections[0];
        var insertAt = 0;
        if (!string.IsNullOrWhiteSpace(text))
        {
            var line = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };
            AutomationProperties.SetAutomationId(line, "Dialogue.Lines.SelectedResponse");
            panel.Children.Insert(insertAt++, line);
        }

        var scripts = response.Stored.Where(IsScript).ToArray();
        if (scripts.Length > 0)
        {
            var block = DialogueTreeRenderer.BuildDetailGrid(scripts, insideListRow: false);
            AutomationProperties.SetAutomationId(block, "Dialogue.Lines.SelectedResultScripts");
            panel.Children.Insert(insertAt, block);
        }

        sections[0] = response with
        {
            Stored = response.Stored.Where(entry => !IsScript(entry) &&
                (string.IsNullOrWhiteSpace(text) || entry.Label != "Response" ||
                 entry.Value != text || entry.LinkFormId is not null)).ToArray()
        };

        static bool IsScript(DialogueRecordDetailBuilder.DetailRow entry) =>
            entry.Code == CodeRole.Block && !string.IsNullOrWhiteSpace(entry.Value);
    }

    /// <summary>
    ///     The stored rows of an opened row's Details, each fact once (look 27's L4): "This response" (the lead rows
    ///     its stored rows do not already say, then its stored rows), "This step" with only the rows the response's
    ///     do not hold (a reply step's prompting INFO, or the topic's DIAL record; none when the step's source is this
    ///     response), then the replies, unlocked topics and follow-ups.
    /// </summary>
    private List<DialogueDetailSection> RowSections(ResponseRow row, InfoDialogueNode node)
    {
        var s = DialogueStrings;
        var game = _session.SemanticResult?.Game ?? Core.Games.GameProfiles.DefaultGame;
        var stored = BuildResponseMoreRows(node.Info);
        var sections = new List<DialogueDetailSection>
        {
            new(s.GetString("Dialogue_When_This"),
                DialogueRecordDetailBuilder.LeadNotStored(DialogueConversationBuilder.MoreLeadRows(row, s), stored),
                stored)
        };
        var stepRows = DialogueRecordDetailBuilder.NotShown(StepDetailRows(), stored);
        if (stepRows.Count > 0)
        {
            sections.Add(new DialogueDetailSection(s.GetString("Dialogue_Details_Step"), [], stepRows));
        }

        foreach (var (linked, sourceInfo) in RowReplies(node))
        {
            sections.Add(new DialogueDetailSection(s.Format("Dialogue_Details_Reply", ChoiceLabel(linked,
                    sourceInfo)), [],
                DialogueRecordDetailBuilder.BuildTopicDetailRows(linked, sourceInfo, ResolveFormName,
                    ResolveEditorId, game)));
        }

        List<InfoDialogueNode> chain = [node];
        foreach (var (_, added) in DialogueConversationBuilder.CollectUnlockedTopics(chain))
        {
            sections.Add(new DialogueDetailSection(
                s.Format("Dialogue_LineName", s.GetString("Dialogue_UnlockedTopics"),
                    DialogueViewerHelper.ResolveTopicDisplayText(added)), [],
                DialogueRecordDetailBuilder.BuildTopicDetailRows(added, node, ResolveFormName, ResolveEditorId,
                    game)));
        }

        var inputs = PlanInputs();
        foreach (var followUp in DialogueConversationBuilder.FollowUpNodes(node))
        {
            var followRow = ResponseRowPlan.Row(followUp.Info, 0, inputs.SpeakerName, ResponseWhen.None, false, s,
                game: inputs.Game, sharedTargets: inputs.SharedTargets);
            sections.Add(new DialogueDetailSection(s.Format("Dialogue_Details_FollowUp", followRow.Speaker),
                DialogueConversationBuilder.MoreLeadRows(followRow, s), BuildResponseMoreRows(followUp.Info)));
        }

        return sections;
    }

    /// <summary>
    ///     The replies an opened row offers (DialogueChoices.Replies: the topics it stores, in stored order), each with
    ///     the response that offers it; the Choices region lists them in the same order.
    /// </summary>
    private List<(TopicDialogueNode Topic, InfoDialogueNode SourceInfo)> RowReplies(InfoDialogueNode node) =>
        [.. DialogueChoices.Replies(node, DialogueGame)];

    /// <summary>A reply's words as its button shows them (its prompt, or its editor ID when those show).</summary>
    private string ChoiceLabel(TopicDialogueNode linked, InfoDialogueNode sourceInfo)
    {
        var prompt = _dialogueShowEditorIds
            ? DialogueViewerHelper.ResolveEditorIdDisplay(linked)
            : DialogueViewerHelper.ResolvePromptText(sourceInfo, linked);
        _ = DialogueMetadataBuilder.DetectChallengeOutcome(ref prompt);
        return prompt;
    }

    /// <summary>
    ///     The selected (or only) row's own blocks (R2): the topics its line names (Morrowind) and the topics it
    ///     unlocks; null when it has neither. What it offers next is the Choices region under the list
    ///     (ShowDialogueChoices); its follow-up responses are in its Details.
    /// </summary>
    private StackPanel? BuildSelectedRowBlocks(ResponseRow row)
    {
        if (_currentDialogueTopic is null ||
            _dialogueChain.Find(entry => entry.Info.FormId == row.InfoFormId) is not { } node)
        {
            return null;
        }

        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(panel, "Dialogue.RowBlocks");
        List<InfoDialogueNode> chain = [node];
        AddTes3KeywordTopics(panel, chain);
        AddUnlockedTopics(panel, new DialogueStoredChain(chain));
        return panel.Children.Count > 0 ? panel : null;
    }

    /// <summary>
    ///     The Choices region of the shown step (CHOICES-STEPPER, M2): what the opened (or only) response offers, in
    ///     the order its game stores it, else its end text (DialogueChoices.For); empty with no topic shown. Drawn
    ///     after the footer whenever the rows or the opened response change.
    /// </summary>
    private void ShowDialogueChoices()
    {
        ChoicesView.Show(_currentDialogueTopic is null || ReferenceEquals(DialogueReadMode.SelectedItem, DialogueReadLines)
            ? DialogueChoiceList.Empty
            : DialogueChoices.For(_dialogueChain, _selectedResponseNode,
                new DialogueChoiceInputs(DialogueGame, _dialogueShowEditorIds, DialogueStrings)));
    }

    /// <summary>Forgets the footer of the step shown before: the next RebuildDialogueFooter draws it anew.</summary>
    private void ResetDialogueFooter()
    {
        if (DialogueFooterPanel.Children.Count > 0 || _dialogueLoopbackPanel is not null ||
            _dialogueSelectionsSinceReset > 0)
        {
            Core.Diagnostics.Logger.Instance.Debug(DialogueTimingLines.StepReset(
                DialogueFooterPanel.Children.Count, _dialogueLoopbackButtons, _dialogueSelectionsSinceReset,
                _dialogueFooterDraws));
        }

        _dialogueSelectionsSinceReset = 0;
        _dialogueFooterDraws = 0;
        _dialogueLoopbackButtons = 0;
        DialogueFooterPanel.Children.Clear();
        _dialogueFooterState = null;
        _dialogueLoopbackPanel = null;
        _dialogueChainHasReplies = null;
    }

    /// <summary>
    ///     The list's footer, what belongs to the topic (2.5): the unlocked topics of all rows while none is selected,
    ///     then the loop-back list when the active rows end without replies (else the link back to the topic list);
    ///     for a step without responses, the sentence that says why (DialogueEmptyStepLine) and the link. The replies
    ///     are the Choices region's (ShowDialogueChoices). Look 27's L1: it is redrawn only when its state
    ///     (DialogueSelectionPlan.Footer) changes; what does not depend on the selection (the chain's replies, the
    ///     loop-back list with its buttons) is read once per step and kept. A topic list of more than ten topics is one
    ///     collapsed control whose rows are made when it opens (DIALOGUE-FOOTER-LAZY: AddFooterList).
    /// </summary>
    private void RebuildDialogueFooter()
    {
        if (_currentDialogueTopic is not { } topic)
        {
            ResetDialogueFooter();
            return;
        }

        var s = DialogueStrings;
        // The footer reads the step's responses in the source's order (B.5): its unlocked topics and their sources.
        var chain = _dialogueStoredChain.ToList();
        if (chain.Count == 0)
        {
            ResetDialogueFooter();

            // Why nothing is shown (M6; Core decides, DIAL-EMPTY-TOPIC-LINE): the filters left out every response the
            // topic holds, or the topic holds none (in the file, or in the dump), whatever filter is set.
            var empty = DialogueTreeRenderer.CreateEndOfDialogueLabel(
                DialogueEmptyStepLine.Text(topic, DialogueOrderSource(), s));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(empty,
                Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            DialogueFooterPanel.Children.Add(empty);
            AddReturnToPickerLink(DialogueFooterPanel);
            if (StepSection() is { } step)
            {
                Func<string, uint, int, bool, FrameworkElement> link =
                    (text, formId, fontSize, monospace) => CreateFormIdLink(text, formId, fontSize, monospace);
                DialogueFooterPanel.Children.Add(DialogueTreeRenderer.BuildDetails(() =>
                {
                    // "This step", then, for a memory dump, where the topic came from in the dump.
                    var content = new StackPanel { Spacing = 8 };
                    content.Children.Add(DialogueTreeRenderer.BuildDetailSection(step, link, s));
                    if (DialogueProvenance.Expander(null, topic.TopicFormId, s, link) is { } provenance)
                    {
                        content.Children.Add(provenance);
                    }

                    return content;
                }, s));
            }

            AnnounceLiveChange(empty);
            return;
        }

        var selected = _selectedResponseNode;
        bool hasReplies;
        bool endsHere;

        // A classic view's step ends with the return link, never the loop-back list (no reading of those games).
        var classicView = _session.DialogueClassic is not null;
        if (selected is not null)
        {
            var selectedGoodbye = FlagsOf(selected.Info).IsGoodbye;
            hasReplies = DialogueChoices.Replies(selected, DialogueGame).Count > 0;
            endsHere = classicView || selectedGoodbye || selected.Info.HasResultScript;
        }
        else
        {
            hasReplies = ChainHasReplies(chain);
            endsHere = classicView || chain.TrueForAll(i => FlagsOf(i.Info).IsGoodbye) ||
                       chain.Exists(i => i.Info.HasResultScript);
        }

        var state = DialogueSelectionPlan.Footer(chain.Count, selected is not null, hasReplies, endsHere);
        if (_dialogueFooterState == state)
        {
            return;
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        _dialogueFooterState = state;
        _dialogueFooterDraws++;
        DialogueFooterPanel.Children.Clear();
        if (state.PickRow)
        {
            // Every row's unlocked topics: inline up to ten, else one collapsed list (DIALOGUE-FOOTER-LAZY).
            _ = AddFooterList(DialogueFooterPanel, DialogueFooterList.Unlocked(
                DialogueFooterFacts.UnlockedTopics(_dialogueStoredChain), FooterListInputs()));

            // The footer's topics run one under another: banded by visible line, each heading's first unshaded (R2-3).
            DialogueConversationBuilder.BandLines(DialogueFooterPanel);
        }

        if (state.End == DialogueFooterEnd.ReturnLink)
        {
            AddReturnToPickerLink(DialogueFooterPanel);
        }
        else if (state.End == DialogueFooterEnd.Loopback)
        {
            _dialogueLoopbackPanel ??= BuildLoopbackPanel(topic);
            DialogueFooterPanel.Children.Add(_dialogueLoopbackPanel);
        }

        Core.Diagnostics.Logger.Instance.Debug(string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Footer {state.End} (pick row {state.PickRow}) drawn in {clock.ElapsedMilliseconds} ms"));
    }

    /// <summary>
    ///     One Debug line when the tab is torn down (DialogueTimingLines.TornDown): plain counts only, so it is safe on
    ///     any thread and reads no element.
    /// </summary>
    private void LogDialogueTeardown() =>
        Core.Diagnostics.Logger.Instance.Debug(DialogueTimingLines.TornDown(_dialogueChain.Count,
            _dialogueLoopbackButtons, _dialogueSelectionsHandled));

    /// <summary>
    ///     Whether a response of the chain offers a reply (DialogueChoices.Replies: none for a Goodbye response): read
    ///     once per step.
    /// </summary>
    private bool ChainHasReplies(List<InfoDialogueNode> chain) =>
        _dialogueChainHasReplies ??= chain.Exists(i => DialogueChoices.Replies(i, DialogueGame).Count > 0);

    /// <summary>
    ///     Morrowind: the topics the shown lines name, as topic buttons: the names Morrowind.exe marks in them
    ///     (Tes3TopicMarks, Morrowind rule 21) that have a response. The label's tooltip says that the game links
    ///     one only when the speaker has a response to it (rule 22).
    /// </summary>
    private void AddTes3KeywordTopics(StackPanel panel, List<InfoDialogueNode> chain)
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

        var label = DialogueTreeRenderer.CreateSecondaryLabel(
            DialogueStrings.GetString("Dialogue_Tes3KeywordTopics"), new Thickness(0, 8, 0, 2));
        var note = DialogueStrings.GetString("Dialogue_Tes3KeywordTopics_Note");
        ToolTipService.SetToolTip(label, note);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(label, note);
        panel.Children.Add(label);
        foreach (var keyword in keywords)
        {
            panel.Children.Add(CreateTopicListChoice(keyword));
        }
    }

    /// <summary>
    ///     The topics the responses unlock, each from its first STORED source response (DialogueFooterFacts).
    /// </summary>
    private void AddUnlockedTopics(StackPanel panel, DialogueStoredChain stored)
    {
        var addedTopics = DialogueFooterFacts.UnlockedTopics(stored);
        if (addedTopics.Count == 0)
        {
            return;
        }

        panel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
            DialogueStrings.GetString("Dialogue_UnlockedTopics"), new Thickness(0, 8, 0, 2)));

        foreach (var (addedTopic, sourceInfo) in addedTopics)
        {
            if (sourceInfo != null)
            {
                panel.Children.Add(
                    CreatePlayerChoice(addedTopic, sourceInfo, DialogueStepEntry.TopicButton));
            }
            else
            {
                var displayText = _dialogueShowEditorIds
                    ? DialogueViewerHelper.ResolveEditorIdDisplay(addedTopic)
                    : DialogueViewerHelper.ResolveTopicDisplayText(addedTopic);
                var targetFirstInfo = addedTopic.InfoChain.FirstOrDefault()?.Info;
                var button = DialogueConversationBuilder.CreateStyledChoiceButton(
                    displayText, addedTopic, _visitedTopicFormIds,
                    (t, prompt) => EnterStepFromButton(DialogueStepEntry.TopicButton, t, prompt, targetFirstInfo),
                    DialogueStrings);
                var container = new StackPanel();
                container.Children.Add(button);
                panel.Children.Add(container);
            }
        }
    }

    /// <summary>
    ///     The loop-back list (our reading of the topic list): the topics the step's topic list holds (AddFooterList:
    ///     up to ten as a header and one button each, more as one collapsed list), else the link back. Built once per
    ///     step (RebuildDialogueFooter keeps it): a Morrowind greeting's list holds 2,355 topics, and building it on
    ///     every selection was look 27's L1. The loop-back buttons it holds (the step reset's count) are the inline
    ///     buttons, or the rows the opened list holds realized.
    /// </summary>
    private StackPanel BuildLoopbackPanel(TopicDialogueNode currentTopic)
    {
        var panel = new StackPanel { Spacing = 4 };
        var loopbackTopics = new List<TopicDialogueNode>();
        if (_session.DialogueTree is { } tree)
        {
            loopbackTopics = DialogueViewerHelper.CollectLoopbackTopicList(
                tree,
                _session.TopicsBySpeaker,
                currentTopic,
                _dialogueQuestFilter,
                _dialogueSpeakerFilter,
                DialogueGame,
                _session.DialogueQuestTopics?.TopicsByQuest);
        }

        if (loopbackTopics.Count == 0)
        {
            AddReturnToPickerLink(panel);
            return panel;
        }

        var list = DialogueFooterList.Loopback(loopbackTopics, FooterListInputs());
        _dialogueLoopbackButtons = AddFooterList(panel, list, held =>
        {
            // Rows of this step's list only: a list released by a step reset counts no more.
            if (ReferenceEquals(_dialogueLoopbackPanel, panel))
            {
                _dialogueLoopbackButtons += held;
            }
        });
        DialogueConversationBuilder.BandLines(panel);
        return panel;
    }

    /// <summary>What a footer list's rows read: Show Editor ID, the visited topics (the live set), the game.</summary>
    private DialogueFooterListInputs FooterListInputs() =>
        new(_dialogueShowEditorIds, _visitedTopicFormIds, DialogueGame, DialogueStrings);

    /// <summary>
    ///     A footer topic list (DIALOGUE-FOOTER-LAZY; Core's DialogueFooterList decides): nothing when it is empty; up
    ///     to DialogueFooterList.InlineLimit (ten) topics, its heading and one button per topic, as before; a longer
    ///     list, ONE collapsed Expander named by its title and count, its rows made only when it first opens, in a
    ///     virtualized list of bounded height (DialogueFooterListView). One Debug line says which. Returns the buttons
    ///     made now; <paramref name="rowsHeld" /> hears the opened list's rows as they are realized and released.
    /// </summary>
    private int AddFooterList(StackPanel panel, DialogueFooterList list, Action<int>? rowsHeld = null)
    {
        if (list.Count == 0)
        {
            return 0;
        }

        Core.Diagnostics.Logger.Instance.Debug(DialogueTimingLines.FooterList(list.Kind, list.Count, list.Collapsed));
        if (list.Collapsed)
        {
            panel.Children.Add(DialogueFooterListView.Build(list, new DialogueFooterListCallbacks(
                choice => FooterChoiceButton(list.Kind, choice),
                choice => EnterFooterChoice(list.Kind, choice),
                rowsHeld ?? (_ => { }),
                milliseconds => Core.Diagnostics.Logger.Instance.Debug(
                    DialogueTimingLines.FooterListOpened(list.Kind, list.Count, milliseconds)))));
            return 0;
        }

        var margin = list.Kind == DialogueFooterListKind.Loopback
            ? new Thickness(0, 4, 0, 4)
            : new Thickness(0, 8, 0, 2);
        panel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(list.Label, margin));
        foreach (var choice in list.Choices())
        {
            panel.Children.Add(FooterChoiceButton(list.Kind, choice));
        }

        return list.Count;
    }

    /// <summary>
    ///     A footer topic's button: the words a choice button shows (DialogueConversationBuilder.
    ///     CreateStyledChoiceButton, named by the topic's name), its Click the step the topic opens.
    /// </summary>
    private Button FooterChoiceButton(DialogueFooterListKind kind, DialogueFooterChoice choice) =>
        DialogueConversationBuilder.CreateStyledChoiceButton(choice.Name, choice.Topic, _visitedTopicFormIds,
            (_, _) => EnterFooterChoice(kind, choice), DialogueStrings, choice.Outcome, choice.SpeechDifficulty,
            choice.EndsConversation);

    /// <summary>Entry E4 from a footer topic: its name is the step's prompt, its start the response below.</summary>
    private void EnterFooterChoice(DialogueFooterListKind kind, DialogueFooterChoice choice) =>
        EnterStepFromButton(DialogueStepEntry.TopicButton, choice.Topic, choice.Name, FooterChoiceStart(kind, choice));

    /// <summary>
    ///     The response a footer topic's step starts from, as before the package: an unlocked topic's source response,
    ///     else its first response; a loop-back topic's first response under the filters in force, else its first.
    /// </summary>
    private DialogueRecord? FooterChoiceStart(DialogueFooterListKind kind, DialogueFooterChoice choice)
    {
        if (choice.Source is { } source)
        {
            return source.Info;
        }

        if (kind == DialogueFooterListKind.Loopback)
        {
            var filtered = DialogueViewerHelper.FilterInfoChain(choice.Topic, _dialogueQuestFilter,
                _dialogueSpeakerFilter, DialogueGame, strictQuestFilter: _dialogueQuestFilter != null);
            if (filtered.Count > 0)
            {
                return filtered[0].Info;
            }
        }

        return choice.Topic.InfoChain.Count > 0 ? choice.Topic.InfoChain[0].Info : null;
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
            (t, prompt) => EnterStepFromButton(DialogueStepEntry.TopicButton, t, prompt, targetFirstInfo),
            DialogueStrings);

        var container = new StackPanel();
        container.Children.Add(button);
        return container;
    }

    /// <summary>
    ///     Entries E3 (a reply) and E4 (another topic button, the topic crumb): the step takes the button's text as its
    ///     prompt, the given INFO as its source and the filters in force. It is taken on the conversation path (T1,
    ///     DialogueTrail.Take: the stop being left keeps its selection and scroll) and adds no window history entry;
    ///     the list takes the focus once laid out (the clicked control is gone: S2).
    /// </summary>
    private void EnterStepFromButton(DialogueStepEntry entry, TopicDialogueNode target, string prompt,
        DialogueRecord? source)
    {
        var step = entry == DialogueStepEntry.Reply && source is not null
            ? DialogueStepRules.Reply(target, prompt, source, _dialogueQuestFilter, _dialogueSpeakerFilter)
            : DialogueStepRules.TopicButton(target, prompt, source, _dialogueQuestFilter, _dialogueSpeakerFilter);
        _ = Stepper.Take(step, target);
    }

    /// <summary>
    ///     A topic button in the opened row: an unlocked topic, entered from the response that unlocks it with
    ///     <paramref name="entry" /> (AddUnlockedTopics passes TopicButton). The replies are the Choices region's rows
    ///     (DialogueChoicesView), not buttons made here.
    /// </summary>
    private Button CreatePlayerChoice(TopicDialogueNode linkedTopic, InfoDialogueNode sourceInfo,
        DialogueStepEntry entry) =>
        DialogueConversationBuilder.CreatePlayerChoiceButton(
            linkedTopic, sourceInfo, _visitedTopicFormIds,
            (t, prompt) => EnterStepFromButton(entry, t, prompt, sourceInfo.Info),
            DialogueGame, DialogueStrings, _dialogueShowEditorIds,
            ClassicDialogueTopic.ChoiceWordsOf(linkedTopic, sourceInfo, DialogueStrings));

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
            return DialogueStrings.GetString("Dialogue_UnknownSpeaker");
        }

        return DialogueNames?.GetBestNameWithRefChain(formId.Value) ?? $"0x{formId.Value:X8}";
    }

    /// <summary>A speaker's name from inputs captured on the UI thread (a plan runs off it).</summary>
    private static string SpeakerNameOf(uint? formId, Tes3DialogueContext? tes3,
        Core.Formats.Esm.Export.Support.FormIdResolver? resolver)
    {
        if (formId is not { } id || id == 0)
        {
            return "";
        }

        return tes3?.Ids.NameOf(id) ?? resolver?.GetBestNameWithRefChain(id) ?? $"0x{id:X8}";
    }

    /// <summary>The link back to the topic list (Dialogue_BackToPicker): it clears the pane.</summary>
    private void AddReturnToPickerLink(StackPanel panel)
    {
        var returnButton = new HyperlinkButton
        {
            Padding = new Thickness(0, 4, 0, 0)
        };
        RuntimeLocalization.Set(returnButton, ContentControl.ContentProperty, "Dialogue_BackToPicker");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(returnButton, "Dialogue.BackToPicker");
        returnButton.Click += (_, _) => ClearDialoguePane();
        panel.Children.Add(returnButton);
    }

    /// <summary>The pane with nothing selected: no step, the header hidden, the empty state's sentence.</summary>
    private void ClearDialoguePane()
    {
        _dialoguePlanGeneration++;
        _currentDialogueTopic = null;
        _currentDialogueStep = null;
        _currentDialogueSource = null;
        _currentDialogueSourceTopic = null;
        _currentDialoguePlayerLine = null;
        _selectedResponseNode = null;
        PreviewDialogueSelection(null);
        _dialogueChain = [];
        _dialogueStoredChain = DialogueStoredChain.Empty;
        _dialogueAnswer = null;
        _dialogueAnnouncedAnswer = null;
        ApplyAnswer(null);
        DialogueConversationList.ItemsSource = null;
        _dialoguePlanRows = [];
        _dialogueLines?.Clear();
        ClearClassicSpeaker();
        ResetDialogueFooter();
        _dialogueChoicesView?.Clear();
        _dialogueStepper?.Clear();
        RuntimeLocalization.SetText(DialogueHeaderText, "Empty_SelectDialogueTopic");
        SetDialoguePaneState(PaneContent.Empty);
    }

    /// <summary>
    ///     The pane's state (design 5.2, Core's PaneState): the header and the list for content; the empty sentence
    ///     in the list area, the header hidden, for nothing selected and for a stale step.
    /// </summary>
    private void SetDialoguePaneState(PaneContent state)
    {
        var content = state == PaneContent.Content;
        var showsLines = content && ReferenceEquals(DialogueReadMode.SelectedItem, DialogueReadLines);
        DialogueHeaderPanel.Visibility = content ? Visibility.Visible : Visibility.Collapsed;
        DialogueConversationList.Visibility = content && !showsLines ? Visibility.Visible : Visibility.Collapsed;
        DialogueLinesHost.Visibility = showsLines ? Visibility.Visible : Visibility.Collapsed;
        DialogueEmptyText.Visibility = content ? Visibility.Collapsed : Visibility.Visible;
        if (!content)
        {
            RuntimeLocalization.SetText(DialogueEmptyText, "Empty_SelectDialogueTopic");
            AnnounceLiveChange(DialogueEmptyText);
        }
        ApplyDialoguePaneLayout();
    }

    private void DialogueReadMode_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (DialogueLinesHost is null || _currentDialogueTopic is null) return;
        SetDialoguePaneState(PaneContent.Content);
        ShowDialogueChoices();
        if (!ReferenceEquals(sender.SelectedItem, DialogueReadLines))
        {
            _dialogueLines?.Clear();
            PreviewDialogueSelection(_selectedResponseNode?.Info);
            return;
        }

        RefreshDialogueLines();
    }

    private async void RefreshDialogueLines()
    {
        if (!ReferenceEquals(DialogueReadMode.SelectedItem, DialogueReadLines) || _currentDialogueTopic is not { } topic ||
            _dialoguePlanRows.Count == 0 || _dialoguePlanRows.Count != _dialogueChain.Count || MainWindow.Instance is not { } window)
        {
            return;
        }

        var generation = _dialoguePlanGeneration;
        var shared = _dialogueSharedLines;
        var answer = _dialogueAnswer;
        try
        {
            _dialogueLines ??= new DialogueLinesView(window.Localization, UpdateDialogueSpeechHost);
            if (!ReferenceEquals(DialogueLinesHost.Content, _dialogueLines.View)) DialogueLinesHost.Content = _dialogueLines.View;
            UpdateDialogueSpeechHost();
            var title = TopicTitle(topic);
            var sourceName = Path.GetFileName(_session.FilePath);
            var sourceKind = _dialogueChain[0].Info.Classic is not null ? ConversationSourceKind.Install
                : _session.IsEsmFile ? ConversationSourceKind.File : ConversationSourceKind.MemoryDump;
            var source = new ConversationSource(sourceKind, string.IsNullOrWhiteSpace(sourceName) ? title : sourceName);
            await _dialogueLines.ShowAsync(title, source, _dialoguePlanRows, _dialogueChain, _dialogueHasStoryOrder,
                window.Localization, DialogueStrings, (row, node) =>
                {
                    PreviewDialogueSelection(node.Info);
                    var details = RowDetailsContent(row, node, shared, answer, showSelectedLine: true);
                    if (node.Info.Classic is null && node.Info.Responses.Count > 1 &&
                        BuildDialoguePlayButton(node.Info) is { } parts)
                    {
                        details.Children.Insert(0, parts);
                    }
                    if (row.SpeakerFormId is > 0 and var speaker && IsFormIdNavigable(speaker))
                    {
                        var link = CreateFormIdLink(DialogueStrings.Format("Dialogue_Lines_SpeakerRecord", row.Speaker),
                            speaker, 14);
                        AutomationProperties.SetAutomationId(link, "Dialogue.Lines.SpeakerRecord");
                        details.Children.Insert(0, link);
                    }
                    if (MorrowindVoiceLine.StoredPath(node.Info) is { } voice && RecordAssets?.Create(
                            string.Empty, MorrowindVoiceLine.DataFilesPath(voice), DialogueGame) is { } asset)
                    {
                        AutomationProperties.SetAutomationId(asset, "Dialogue.Lines.VoiceAsset");
                        details.Children.Add(asset);
                    }
                    return details;
                });
        }
        catch (Exception failure)
        {
            if (generation != _dialoguePlanGeneration || !ReferenceEquals(DialogueReadMode.SelectedItem, DialogueReadLines)) return;
            ShowDialogueError(DialogueStrings.Format("Dialogue_NavigationFailed", TopicTitle(topic), failure.Message));
            DialogueReadMode.SelectedItem = DialogueReadPlay;
        }
    }

    /// <summary>A non-blocking error in the pane's InfoBar (Dialogue.Error).</summary>
    private void ShowDialogueError(string message)
    {
        DialogueErrorBar.Severity = InfoBarSeverity.Error;
        RuntimeLocalization.SetRaw(DialogueErrorBar, InfoBar.MessageProperty, message);
        DialogueErrorBar.IsOpen = true;
    }

    /// <summary>
    ///     A restored step whose topic no longer resolves (S12): the pane clears, the header hides, and the InfoBar
    ///     says so; the old topic is never drawn.
    /// </summary>
    private void ShowStaleDialogueStep()
    {
        ClearDialoguePane();
        DialogueErrorBar.Severity = InfoBarSeverity.Informational;
        RuntimeLocalization.Set(DialogueErrorBar, InfoBar.MessageProperty, "Dialogue_StaleStep");
        DialogueErrorBar.IsOpen = true;
        SetDialoguePaneState(PaneState.For(loading: false, hasData: true, stale: true, searchFoundNothing: false,
            hasSelection: false));
    }

    /// <summary>Whether the tab has a speech panel and Play buttons (DialoguePaneLayout.HasSpeech).</summary>
    private bool DialogueHasSpeech =>
        DialoguePaneLayout.HasSpeech(_session.EffectiveRecords?.Game, _dialogueHasVoiceSource);

    /// <summary>
    ///     The tab's width changed: the panes follow DialoguePaneLayout (a drag of a splitter does not). The host's
    ///     width is the tab's: the root inside it cannot be laid out narrower than its columns' least widths, so after
    ///     a maximized window was restored it stayed at 1,236 (the 340 picker, its splitter, the 520 conversation, the
    ///     splitter and the 360 panel), the panel's right 50 px fell outside the window, and the root never reported
    ///     the narrower width to refit to (update 141's look, 2026-12-08).
    /// </summary>
    private void DialogueTabHost_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyDialoguePaneLayout();

    /// <summary>
    ///     Fits the picker, conversation and speech or Lines inspector to the available width. Play uses the
    ///     existing voice-source gate. Lines can show record details even when there is no voice. The picker and
    ///     inspector narrow first to keep the conversation's minimum. Speech moves below when the minimums and dividers no longer
    ///     fit, and the conversation can then wrap within the available width. The columns are applied when the mode
    ///     changes (beside, below, absent). Within the
    ///     beside mode a width change refits only the picker's and the speech column's widths
    ///     (FitDialogueBesideColumns), and within the other modes nothing changes, so the widths a person drags are
    ///     kept. While beside, the main column's least width is the picker's width now, its splitter and the
    ///     conversation's minimum, set again on every change of the picker's width (HoldDialogueConversationMinimum), so
    ///     the speech splitter cannot squeeze the conversation. The speech host moves between its column and the row
    ///     under the conversation in one Grid: the D3D12 viewer is never re-parented. Beside the conversation the pane
    ///     bounds the audio surface's height; under it the surface keeps its own 440 DIP
    ///     (DialogueAudioControl.SetHostBoundsHeight).
    /// </summary>
    private void ApplyDialoguePaneLayout()
    {
        if (!_dialogueSpeechWatched)
        {
            _dialogueSpeechWatched = true;
            DialogueAudioPanel.RegisterPropertyChangedCallback(VisibilityProperty,
                (_, _) => UpdateDialogueSpeechHost());
            // The picker's width, fitted or dragged, moves the main column's least width with it.
            DialoguePickerColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty,
                (_, _) => HoldDialogueConversationMinimum());
        }

        _dialogueLinesLayout = DialogueLinesHost.Visibility == Visibility.Visible;
        var hasSpeech = DialogueViewerContent.Visibility == Visibility.Visible &&
                        (DialogueHasSpeech || _dialogueLinesLayout);
        var width = DialogueTabHost.ActualWidth;
        var mode = DialoguePaneLayout.Mode(width, hasSpeech, DialogueConversationMinimum);
        if (_dialogueAppliedColumns?.Mode == mode)
        {
            if (mode == DialogueSpeechMode.Beside)
            {
                DialogueConversationColumn.MinWidth = DialogueConversationMinimum;
                FitDialogueBesideColumns(width);
            }
            UpdateDialogueSpeechHost();
            return;
        }

        var columns = DialoguePaneLayout.For(mode, width, DialogueConversationMinimum);
        _dialogueAppliedColumns = columns;
        if (columns.SpeechBeside)
        {
            _dialogueBesideWidths = DialogueBesideWidths.Start(width, DialogueConversationMinimum);
        }

        DialoguePickerColumn.Width = new GridLength(columns.Picker);
        DialogueMainColumn.MinWidth = columns.MainMinimum;
        var beside = columns.SpeechBeside;
        DialogueConversationColumn.MinWidth = beside ? DialogueConversationMinimum : 0;
        DialogueSpeechSplitterColumn.Width = new GridLength(beside ? DialoguePaneLayout.SplitterWidth : 0);
        DialogueSpeechColumn.MinWidth = beside ? DialoguePaneLayout.SpeechMinimum : 0;
        DialogueSpeechColumn.MaxWidth = beside ? DialoguePaneLayout.SpeechMaximum : double.PositiveInfinity;
        DialogueSpeechColumn.Width = new GridLength(columns.Speech);
        DialogueSpeechSplitter.Visibility = columns.SpeechBeside ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(DialogueSpeechHost, columns.SpeechBeside ? 0 : 1);
        Grid.SetColumn(DialogueSpeechHost, columns.SpeechBeside ? 2 : 0);
        // Beside, the pane's star row bounds the audio surface; under, the Auto row does not (look 90 of November 24).
        DialogueAudioPanel.SetHostBoundsHeight(beside);
        UpdateDialogueSpeechHost();
    }

    /// <summary>
    ///     A width change within the beside mode: the picker and the speech column take the widths DialogueBesideWidths
    ///     gives at the tab's width from the widths they have now (a width a person dragged is kept while the
    ///     conversation keeps its minimum; a column the layout narrowed grows back as the tab widens). A column is set only
    ///     when its width changes by more than DialoguePaneLayout.WidthTolerance (WinUI reads a width back as a 32-bit
    ///     float), and the main column's least width follows the picker.
    /// </summary>
    private void FitDialogueBesideColumns(double width)
    {
        var widths = _dialogueBesideWidths.At(width, DialoguePickerColumn.Width.Value,
            DialogueSpeechColumn.Width.Value, DialogueConversationMinimum);
        _dialogueBesideWidths = widths;
        if (!DialoguePaneLayout.SameWidth(DialoguePickerColumn.Width.Value, widths.Picker))
        {
            DialoguePickerColumn.Width = new GridLength(widths.Picker);
        }

        if (!DialoguePaneLayout.SameWidth(DialogueSpeechColumn.Width.Value, widths.Speech))
        {
            DialogueSpeechColumn.Width = new GridLength(widths.Speech);
        }

        HoldDialogueConversationMinimum();
    }

    /// <summary>
    ///     While beside, the main column's least width is DialoguePaneLayout.MainMinimum of the picker's width now
    ///     (the picker, its splitter and the conversation's minimum), so the speech splitter stops where the conversation
    ///     keeps its minimum, whether the layout fitted the picker or a person dragged it. Set only when it changes; under
    ///     the conversation or absent the mode's own minimum (none) stays.
    /// </summary>
    private void HoldDialogueConversationMinimum()
    {
        if (_dialogueAppliedColumns?.SpeechBeside != true)
        {
            return;
        }

        var minimum = DialoguePaneLayout.MainMinimum(DialoguePickerColumn.Width.Value, DialogueConversationMinimum);
        if (!DialoguePaneLayout.SameWidth(DialogueMainColumn.MinWidth, minimum))
        {
            DialogueMainColumn.MinWidth = minimum;
        }
    }

    /// <summary>
    ///     Shows the original speech surface and moves the retained Lines details beside the table when the panes fit.
    ///     Under the conversation, speech keeps its compact surface and the table keeps its own details.
    /// </summary>
    private void UpdateDialogueSpeechHost()
    {
        var columns = _dialogueAppliedColumns;
        var playing = DialogueAudioPanel.Visibility == Visibility.Visible;
        var beside = columns is { SpeechBeside: true };
        var linesBeside = beside && _dialogueLinesLayout;
        DialogueSpeechHost.Visibility = beside || (columns is { SpeechShown: true } && playing)
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (linesBeside != (DialogueLineDetailsHeading.Visibility == Visibility.Visible))
        {
            RuntimeLocalization.SetText(DialogueSpeechEmptyText,
                linesBeside ? "Dialogue_Lines_Empty" : "Dialogue_Speech_Empty.Text");
        }
        DialogueLineDetailsHeading.Visibility = linesBeside ? Visibility.Visible : Visibility.Collapsed;
        DialogueLineDetailsHost.Visibility = linesBeside ? Visibility.Visible : Visibility.Collapsed;
        DialogueSpeechPlaybackRow.Height = linesBeside && !playing
            ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        DialogueLineDetailsRow.Height = linesBeside && !playing
            ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        _dialogueLines?.SetDetailsHost(linesBeside ? DialogueLineDetailsHost : null, playing);
        DialogueSpeechEmptyText.Visibility = beside && !playing &&
                                             (!linesBeside || _dialogueLines?.HasDetails != true)
            ? Visibility.Visible : Visibility.Collapsed;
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
        // The first item is the quest grouping whatever its word ("Quest", or "Script" for Fallout).
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is ComboBoxItem added)
        {
            return DialogueBrowseMode.Items.IndexOf(added) == 0;
        }

        return DialogueBrowseMode.SelectedIndex == 0;
    }

    /// <summary>
    ///     The browse mode's first word for the shown game (ClassicDialogueTopic.BrowseWord: "Script" for Fallout and
    ///     Fallout 2, "Talker" for Battlespire and Redguard, "Mission" for Fallout Tactics, "Conversation" for Van
    ///     Buren, "Table" for Arena, "Quest" for every other). The retained caption also follows the display
    ///     language without rebuilding the selected dialogue tree.
    /// </summary>
    private void SetDialogueBrowseWord(BethesdaGame game)
    {
        if (DialogueBrowseMode.Items.Count == 0 || DialogueBrowseMode.Items[0] is not ComboBoxItem first)
        {
            return;
        }

        MainWindow.Instance!.Localization.BindChoice(first, strings => ClassicDialogueTopic.BrowseWord(game, strings));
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
            var stored = new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(
                    _currentDialogueTopic, _dialogueQuestFilter, _dialogueSpeakerFilter, DialogueGame,
                    strictQuestFilter: _dialogueQuestFilter != null),
                _currentDialogueTopic,
                DialogueStoredChain.WholeChainOf(_currentDialogueTopic, _session.DialogueTes3?.Dialogue));
            UpdateDialogueHeader(_currentDialogueTopic, stored);
            ShowDialoguePlan(stored, anchorRow: null, focusList: false);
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

/// <summary>A crumb of the Dialogue header's BreadcrumbBar: the quest, or the topic a reply step came from.</summary>
internal sealed record DialogueCrumb(string Label, uint? QuestFormId, TopicDialogueNode? Topic)
{
    /// <summary>The crumb's text, which the BreadcrumbBar shows and names it by.</summary>
    public override string ToString() => Label;
}

/// <summary>
///     What a background plan reads to make a step a conversation (NV-ANSWER), captured on the UI thread: the rule
///     set, the topic, how the step was entered, the speaker filter and the When context the rows are worded in.
/// </summary>
internal sealed record DialogueTalkInputs(
    DialogueRuleSet Rules,
    TopicDialogueNode Topic,
    DialogueStepEntry Entry,
    uint? Speaker,
    ResponseWhenContext Words);

/// <summary>What a background plan of the response rows reads, captured on the UI thread.</summary>
internal sealed record DialoguePlanInputs(
    Func<uint?, string> SpeakerName,
    Func<DialogueRecord, ResponseWhen> When,
    PlayerLine? Header,
    IStringCatalog Strings,
    Func<uint, string?>? Subtitle,
    BethesdaGame Game,
    IReadOnlyDictionary<uint, DialogueRecord>? SharedTargets = null);

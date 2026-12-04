using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool;

/// <summary>
///     Display methods: Update*, Build*, Show*, PopulateTreeView, UI updates
/// </summary>
public sealed partial class SingleFileTab
{
    /// <summary>
    ///     Minimal HyperlinkButton style that strips button chrome for inline-link appearance, based on the app's
    ///     link style (App.xaml's AppLinkButtonStyle), so the link takes the app's link colors in every state.
    /// </summary>
    private static Style? _inlineLinkStyle;

    private static Style InlineLinkStyle => _inlineLinkStyle ??= BuildInlineLinkStyle();

    /// <summary>
    ///     Creates a HyperlinkButton styled as an inline underlined link (no button chrome), in the app's code face
    ///     when <paramref name="monospace" /> (the World map's form IDs), else the body face (R2-1).
    /// </summary>
    private HyperlinkButton CreateFormIdLink(string text, uint formId, int fontSize, bool monospace = false)
    {
        var link = CreateInlineLink(text, fontSize, monospace);
        link.Click += (_, _) => NavigateToFormId(formId);
        return link;
    }

    /// <summary>
    ///     The inline link both link factories build (CreateFormIdLink, CreatePapyrusScriptLink): an underlined,
    ///     wrapping TextBlock in a chromeless HyperlinkButton (InlineLinkStyle), with no Click handler.
    /// </summary>
    private static HyperlinkButton CreateInlineLink(string text, int fontSize, bool monospace)
    {
        // No Foreground on the TextBlock: it inherits the button's, which AppLinkButtonStyle sets and the template's
        // visual states change (App.xaml's app link colors in Dark and Light; the system's Hotlight in High Contrast).
        var textBlock = new TextBlock
        {
            Text = text,
            TextDecorations = TextDecorations.Underline,
            FontSize = fontSize,
            TextWrapping = TextWrapping.Wrap
        };
        if (monospace)
        {
            textBlock.FontFamily = CodeBlockView.CodeFontFamily;
        }

        return new HyperlinkButton
        {
            Content = textBlock,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Style = InlineLinkStyle
        };
    }

    /// <summary>
    ///     The link of a Papyrus script or fragment row of the record panel (VMAD-PAPYRUS-LINK): the inline link, which
    ///     opens the script, and a fragment's function, in the Papyrus view (OpenPapyrusScriptAsync).
    /// </summary>
    private HyperlinkButton CreatePapyrusScriptLink(string text, PapyrusScriptLink scriptLink, int fontSize,
        bool monospace)
    {
        var link = CreateInlineLink(text, fontSize, monospace);
        link.Click += async (_, _) => await OpenPapyrusScriptAsync(scriptLink);
        return link;
    }

    private static Style BuildInlineLinkStyle()
    {
        var style = new Style(typeof(HyperlinkButton))
        {
            BasedOn = (Style)Application.Current.Resources["AppLinkButtonStyle"]
        };
        style.Setters.Add(new Setter(HyperlinkButton.BackgroundProperty,
            new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent)));
        style.Setters.Add(new Setter(HyperlinkButton.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(HyperlinkButton.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(HyperlinkButton.MinWidthProperty, 0.0));
        style.Setters.Add(new Setter(HyperlinkButton.MinHeightProperty, 0.0));
        // Use a ControlTemplate that renders only the ContentPresenter (no BackgroundElement)
        return style;
    }

    #region Coverage Tab

    private void PopulateCoverageTab()
    {
        var coverage = _session.CoverageResult;
        if (coverage == null) return;

        RuntimeLocalization.SetRaw(CoverageSummaryText, TextBlock.TextProperty, ResultsFormatter.BuildCoverageSummaryText(coverage));
        CoverageClassificationText.Text = ResultsFormatter.BuildCoverageClassificationText(coverage);

        // Coverage data is populated — swap empty-state placeholder for content.
        CoveragePlaceholder.Visibility = Visibility.Collapsed;
        CoverageContent.Visibility = Visibility.Visible;

        _session.CoverageGaps = ResultsFormatter.BuildCoverageGapEntries(
            coverage,
            FormatSize,
            _session.AnalysisResult?.RecoverableGapCandidates);

        _coverageGapSortColumn = CoverageGapSortColumn.Index;
        _coverageGapSortAscending = true;
        RefreshCoverageGapList();
        CoverageGapListView.ItemTemplate = CreateCoverageGapItemTemplate();
        _session.CoveragePopulated = true;
    }

    #endregion

    #region File Info Card

    private void UpdateFileInfoCard()
    {
        var display = PipelinePhaseHelper.ComputeFileInfoDisplay(
            _session.AnalysisResult, _session.FileType, FormatSize);
        if (display == null) return;

        InfoFileName.Text = display.FileName;
        InfoFileSize.Text = display.FileSize;
        InfoFormat.Text = display.Format;
        InfoEndianness.Text = display.Endianness;

        // A file is loaded — swap the Summary-tab empty-state placeholder for the content.
        SummaryPlaceholder.Visibility = Visibility.Collapsed;
        SummaryContent.Visibility = Visibility.Visible;

        if (display.ShowBuildPanel)
        {
            InfoModuleName.Text = display.ModuleName ?? "";
            InfoCompileDate.Text = display.CompileDate ?? "";
            InfoBuildPanel.Visibility = Visibility.Visible;
        }
        else
        {
            InfoBuildPanel.Visibility = Visibility.Collapsed;
        }
    }

    #endregion

    #region Record Breakdown

    private void PopulateRecordBreakdown()
    {
        if (_session.SemanticResult == null) return;

        var r = _session.SemanticResult;
        RecordBreakdownPanel.Children.Clear();

        // Totals header
        var totalsText = new TextBlock
        {
            Text = PipelinePhaseHelper.BuildRecordTotalsText(r, _session.FileType),
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        RecordBreakdownPanel.Children.Add(totalsText);

        // Build category data and render 3-column card layout
        var categories = ResultsFormatter.BuildRecordBreakdownCategories(r);
        RecordBreakdownPanel.Children.Add(PropertyPanelBuilder.BuildThreeColumnCardLayout(categories));

        // Unparsed record types
        if (r.UnparsedTypeCounts.Count > 0)
        {
            var otherLabel = _session.IsEsmFile ? "Other (not parsed)" : "Other (not reconstructed)";
            var otherRecords = ResultsFormatter.GetUnparsedRecords(r.UnparsedTypeCounts);
            RecordBreakdownPanel.Children.Add(PropertyPanelBuilder.BuildCategoryCard(otherLabel, otherRecords));
        }

        SummaryRecordPanel.Visibility = Visibility.Visible;
        _session.RecordBreakdownPopulated = true;
    }

    #endregion

    #region Property Panel Building

    /// <summary>
    ///     Lazily-initialized callbacks that connect PropertyPanelBuilder to instance navigation methods.
    /// </summary>
    private PropertyPanelBuilder.Callbacks? _propertyPanelCallbacks;

    private PropertyPanelBuilder.Callbacks GetPropertyPanelCallbacks()
    {
        return _propertyPanelCallbacks ??= new PropertyPanelBuilder.Callbacks
        {
            IsFormIdNavigable = IsFormIdNavigable,
            CreateFormIdLink = CreateFormIdLink,
            CreateScriptLink = CreatePapyrusScriptLink,
            NavigateToCellInWorldMap = async cellFormId =>
            {
                await _tasks.RunExclusiveAsync("populate-worldmap", PopulateWorldMapAsync);
                NavigateToCellInWorldMap(cellFormId);
                TrySelectSubTab(AnalysisSubTab.World);
            },
            // "Open all {0} in the Dialogue tab" goes through the record navigation, which routes a dialogue record to
            // the Dialogue tab and records the origin (P3-0's ruling S1: not TryNavigateToDialogueRecord directly).
            OpenInDialogue = NavigateToFormId,
            GoToRecordOffset = GoToSelectedRecordOffset
        };
    }

    /// <summary>True while the Papyrus view is being prepared or open: one dialog at a time.</summary>
    private bool _papyrusViewOpen;

    /// <summary>
    ///     Opens the Papyrus view for a script or fragment row (VMAD-PAPYRUS design D10): the script read through the
    ///     loaded plugin's own Data folder (the folder that holds it; none for a memory dump or a save) off the UI
    ///     thread (PapyrusScriptViewer), then shown in the Archive Browser's dialog (PapyrusScriptDialog), on the
    ///     fragment's function when the row is a fragment. A second click while the view is open does nothing.
    /// </summary>
    private async Task OpenPapyrusScriptAsync(PapyrusScriptLink scriptLink)
    {
        if (_papyrusViewOpen || XamlRoot is not { } root)
        {
            return;
        }

        _papyrusViewOpen = true;
        try
        {
            var strings = MainWindow.Instance?.DisplayLanguage.Catalog
                          ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
            var plugin = _session.IsEsmFile ? _session.FilePath : null;
            var game = _session.EffectiveRecords?.Game ?? BethesdaGame.Unknown;
            var sourceGeneration = _navAuthority.SourceGeneration;
            var view = await Task.Run(() => PapyrusScriptViewer.OpenForPlugin(plugin, game, scriptLink, strings));
            if (sourceGeneration != _navAuthority.SourceGeneration)
            {
                // Another file was opened while the script was read: the view would show the old file's script.
                return;
            }

            await PapyrusScriptDialog.ShowAsync(root, ActualTheme, view, strings);
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or
                                          InvalidOperationException)
        {
            // Another ContentDialog was already open on this window (WinUI shows one at a time), or the plugin's Data
            // folder could not be released after the read: the view is not shown, and the next click tries again.
            Core.Diagnostics.Logger.Instance.Warn("Papyrus view not shown: {0}", error.Message);
        }
        finally
        {
            _papyrusViewOpen = false;
        }
    }

    private void BuildPropertyPanel(List<EsmPropertyEntry> properties, bool showGoToOffset)
    {
        PropertyPanel.Children.Clear();
        var mainGrid = PropertyPanelBuilder.BuildGrid(properties, GetPropertyPanelCallbacks(), showGoToOffset, _triggerList);
        PropertyPanel.Children.Add(mainGrid);
    }

    /// <summary>
    ///     Nothing (or no record) is selected: the header's title and kind line are hidden and the panel area says
    ///     what to pick (Empty_SelectRecord, design P3 5.2).
    /// </summary>
    private void ShowRecordsEmptyState()
    {
        SelectedRecordTitle.Visibility = Visibility.Collapsed;
        SelectedRecordKind.Visibility = Visibility.Collapsed;
        RecordsEmptyText.Visibility = Visibility.Visible;
    }

    /// <summary>The header shows a title of its own (a choice of occurrences): no kind line, no empty text.</summary>
    private void ShowRecordTitleOnly()
    {
        RecordsEmptyText.Visibility = Visibility.Collapsed;
        SelectedRecordKind.Visibility = Visibility.Collapsed;
        SelectedRecordTitle.Visibility = Visibility.Visible;
    }

    /// <summary>
    ///     A record's header: its name as the title and, under it, "{Kind} &#183; {Editor ID}" (PanelRowRules.KindLine;
    ///     the kind from RecordKindNames, the editor ID left out when it is the title).
    /// </summary>
    private void ShowRecordHeader(EsmBrowserNode record)
    {
        RecordsEmptyText.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(SelectedRecordTitle, TextBlock.TextProperty, record.DisplayName);
        SelectedRecordTitle.Visibility = Visibility.Visible;

        var signature = RecordSignatureOf(record.DataObject);
        // A Morrowind plugin loads with its game Morrowind and IsTes3 set: RecordNamesGame answers Morrowind for it.
        var kind = RecordNamesGame.KindOf(signature, _session.EffectiveRecords);
        var editorId = record.EditorId;
        var title = record.DisplayName;
        var line = PanelRowRules.KindLine(kind, editorId, title, EsmBrowserTreeBuilder.Words());
        SelectedRecordKind.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        RuntimeLocalization.Bind(SelectedRecordKind, TextBlock.TextProperty,
            catalog => PanelRowRules.KindLine(kind, editorId, title, catalog) ?? "");
    }

    /// <summary>The four-letter signature of a record node's data, when the app knows it.</summary>
    private static string? RecordSignatureOf(object? record) => record switch
    {
        null => null,
        GenericEsmRecord generic => generic.RecordType,
        PlacementBrowserEntry placement => placement.RecordType,
        _ => EsmPropertyFormatter.RecordTypeSignatures.GetValueOrDefault(record.GetType())
    };

    /// <summary>
    ///     A record link that found no record in Records says so in the pane's InfoBar (Records.Error,
    ///     Records_NavigationFailed); the record shown stays as it was.
    /// </summary>
    private void ShowRecordLinkUnavailable(uint formId)
    {
        // Closed first, so a second failure while the bar is open is announced again (the bar announces on opening).
        RecordsErrorBar.IsOpen = false;
        RecordsErrorBar.Message = Strings.GetFormat("Records_NavigationFailed",
            "0x" + formId.ToString("X8", CultureInfo.InvariantCulture));
        RecordsErrorBar.IsOpen = true;
    }

    #endregion

    #region Pipeline Phase State

    /// <summary>
    ///     Represents the current phase of the analysis pipeline.
    ///     Used by <see cref="SetPipelinePhase" /> to centralize all UI control state transitions.
    /// </summary>
    internal enum AnalysisPipelinePhase
    {
        Idle,
        Scanning,
        Parsing,
        LoadingMap,
        Coverage,
        Extracting
    }

    /// <summary>
    ///     Centralized UI state transition for the analysis/extraction pipeline.
    ///     Sets all control enabled/disabled/visibility states based on the current phase.
    ///     Dynamic content (progress values, status text) remains in the pipeline callbacks.
    /// </summary>
    private void SetPipelinePhase(AnalysisPipelinePhase phase)
    {
        _pipelinePhase = phase;
        var isBusy = phase != AnalysisPipelinePhase.Idle;

        // Input controls
        MinidumpPathTextBox.IsEnabled = !isBusy;
        OutputPathTextBox.IsEnabled = !isBusy;
        SubTabView.IsEnabled = !isBusy;

        // Progress bar
        var pbState = PipelinePhaseHelper.GetProgressBarState(phase);
        AnalysisProgressBar.Visibility = pbState.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        AnalysisProgressBar.IsIndeterminate = pbState.IsIndeterminate;

        // Buttons (must be last — UpdateButtonStates reads _pipelinePhase)
        UpdateButtonStates();
        BusyChanged?.Invoke(this, isBusy);
    }

    #endregion

    #region Button State Updates

    private void UpdateButtonStates()
    {
        var (analyzeEnabled, extractEnabled) = PipelinePhaseHelper.ComputeButtonStates(
            _pipelinePhase, MinidumpPathTextBox.Text, OutputPathTextBox.Text, _analysisResult != null);
        AnalyzeButton.IsEnabled = analyzeEnabled;
        ExtractButton.IsEnabled = extractEnabled;
        // Load-order selection is allowed BEFORE a file is loaded (staged, applied by the Load run)
        // but not while a pipeline phase is active — mid-run the session is being torn down/reopened.
        LoadOrderButton.IsEnabled = _pipelinePhase == AnalysisPipelinePhase.Idle;
    }

    private void UpdateOutputPathFromInput(string inputPath)
    {
        OutputPathTextBox.Text = PipelinePhaseHelper.ComputeOutputPath(inputPath);
    }

    #endregion

    #region Sort Icons

    private void UpdateSortIcons()
    {
        OffsetSortIcon.Visibility = LengthSortIcon.Visibility =
            TypeSortIcon.Visibility = FilenameSortIcon.Visibility = Visibility.Collapsed;
        var icon = _sorter.CurrentColumn switch
        {
            CarvedFilesSorter.SortColumn.Offset => OffsetSortIcon,
            CarvedFilesSorter.SortColumn.Length => LengthSortIcon,
            CarvedFilesSorter.SortColumn.Type => TypeSortIcon,
            CarvedFilesSorter.SortColumn.Filename => FilenameSortIcon,
            _ => null
        };
        if (icon != null)
        {
            icon.Visibility = Visibility.Visible;
            icon.Glyph = _sorter.IsAscending ? "\uE70E" : "\uE70D";
        }
    }

    private void UpdateCoverageSortIcons()
    {
        CoverageIndexSortIcon.Visibility = CoverageOffsetSortIcon.Visibility =
            CoverageSizeSortIcon.Visibility = CoverageClassSortIcon.Visibility = Visibility.Collapsed;

        var icon = _coverageGapSortColumn switch
        {
            CoverageGapSortColumn.Index => CoverageIndexSortIcon,
            CoverageGapSortColumn.Offset => CoverageOffsetSortIcon,
            CoverageGapSortColumn.Size => CoverageSizeSortIcon,
            CoverageGapSortColumn.Classification => CoverageClassSortIcon,
            _ => null
        };

        if (icon != null)
        {
            icon.Visibility = Visibility.Visible;
            icon.Glyph = _coverageGapSortAscending ? "\uE70E" : "\uE70D";
        }
    }

    #endregion

    #region List Refresh

    private void RefreshSortedList()
    {
        var selectedItem = ResultsListView.SelectedItem as CarvedFileEntry;
        var filtered = ApplyResultsFilter(_allCarvedFiles);
        var sorted = _sorter.Sort(filtered);
        _carvedFiles.ReplaceAll(sorted);
        if (selectedItem != null && _carvedFiles.Contains(selectedItem))
        {
            ResultsListView.SelectedItem = selectedItem;
            // Defer past layout so the scroll runs against the realized viewport rather than forcing a
            // synchronous full measure after ReplaceAll (see ViewNpc_Click for the same pattern).
            var target = selectedItem;
            DispatcherQueue.TryEnqueue(() =>
                ResultsListView.ScrollIntoView(target, ScrollIntoViewAlignment.Leading));
        }
    }

    private void RefreshCoverageGapList()
    {
        var sorted = ResultsFormatter.SortCoverageGaps(
            _session.CoverageGaps, _coverageGapSortColumn, _coverageGapSortAscending);
        CoverageGapListView.ItemsSource = new ObservableCollection<CoverageGapEntry>(sorted);
    }

    #endregion

    #region Coverage Tab Events

    private void CoverageSortByIndex_Click(object sender, RoutedEventArgs e)
    {
        CycleCoverageSort(CoverageGapSortColumn.Index);
    }

    private void CoverageSortByOffset_Click(object sender, RoutedEventArgs e)
    {
        CycleCoverageSort(CoverageGapSortColumn.Offset);
    }

    private void CoverageSortBySize_Click(object sender, RoutedEventArgs e)
    {
        CycleCoverageSort(CoverageGapSortColumn.Size);
    }

    private void CoverageSortByClassification_Click(object sender, RoutedEventArgs e)
    {
        CycleCoverageSort(CoverageGapSortColumn.Classification);
    }

    private void CycleCoverageSort(CoverageGapSortColumn column)
    {
        (_coverageGapSortColumn, _coverageGapSortAscending) =
            ResultsFormatter.CycleCoverageSortState(_coverageGapSortColumn, _coverageGapSortAscending, column);

        UpdateCoverageSortIcons();
        RefreshCoverageGapList();
    }

    private void CoverageGapListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CoverageGapListView.SelectedItem is CoverageGapEntry gap)
        {
            TrySelectSubTab(AnalysisSubTab.RawView);
            HexViewer.NavigateToOffset(gap.RawFileOffset);
        }
    }

    #endregion

    #region Results Type Filter

    private readonly Dictionary<string, CheckBox> _resultsFilterCheckboxes = [];

    private void BuildResultsFilterCheckboxes()
    {
        _resultsFilterCheckboxes.Clear();

        var typeCounts = _allCarvedFiles
            .GroupBy(f => f.DisplayType)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (typeCounts.Count == 0)
        {
            FilterDropDown.Visibility = Visibility.Collapsed;
            return;
        }

        ResultsFilterPanel.Children.Clear();
        foreach (var group in typeCounts)
        {
            var cb = new CheckBox
            {
                Content = $"{group.Key} ({group.Count()})",
                IsChecked = true,
                IsThreeState = false,
                FontSize = 11,
                MinWidth = 0,
                Tag = group.Key
            };
            cb.Checked += ResultsFilterCheckbox_Changed;
            cb.Unchecked += ResultsFilterCheckbox_Changed;
            _resultsFilterCheckboxes[group.Key] = cb;
            ResultsFilterPanel.Children.Add(cb);
        }

        UpdateFilterButtonText();
        FilterDropDown.Visibility = Visibility.Visible;
    }

    private List<CarvedFileEntry> ApplyResultsFilter(List<CarvedFileEntry> source)
    {
        if (_resultsFilterCheckboxes.Count == 0)
        {
            return source;
        }

        return source
            .Where(f => _resultsFilterCheckboxes.TryGetValue(f.DisplayType, out var cb) && cb.IsChecked == true)
            .ToList();
    }

    private void UpdateFilterButtonText()
    {
        var total = _resultsFilterCheckboxes.Count;
        var checkedCount = _resultsFilterCheckboxes.Values.Count(cb => cb.IsChecked == true);
        FilterDropDown.Content = ResultsFormatter.ComputeFilterButtonText(checkedCount, total);
    }

    private void ResultsFilterCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        UpdateFilterButtonText();
        RefreshSortedList();
    }

    private void FilterSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in _resultsFilterCheckboxes.Values)
        {
            cb.IsChecked = true;
        }
    }

    private void FilterSelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in _resultsFilterCheckboxes.Values)
        {
            cb.IsChecked = false;
        }
    }

    #endregion

    #region Reset/Initialize

    /// <summary>
    ///     Resets all sub-tab state when a new file is loaded or analysis restarts.
    ///     Each tab has its own reset method (in the corresponding partial class file)
    ///     so all controls for a given tab are easy to locate and maintain.
    /// </summary>
    private void ResetSubTabs()
    {
        // Invalidate deferred loads and queued offsets before retiring their borrowed mapping.
        _deferredRawFileList = null;
        HexViewer.Clear();
        _session.Dispose();
        _semanticLoadTask = null;
        LoadOrderStatusText.Text = "";

        ResetMemoryMapTab();
        ResetDataBrowser();
        ResetDialogueViewer();
        ResetWorldMap();
        ResetNpcBrowser();
        ResetReportsTab();
        ResetSummaryTab();
        ResetCoverageTab();
        ResetNavigation();
    }

    private void ResetMemoryMapTab()
    {
        _resultsFilterCheckboxes.Clear();
        ResultsFilterPanel.Children.Clear();
        FilterDropDown.Visibility = Visibility.Collapsed;
    }

    private void ResetDataBrowser()
    {
        DataBrowserPlaceholder.Visibility = Visibility.Visible;
        DataBrowserContent.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(ParseStatusText, "Empty_RunAnalysisForEsm");
        ParseProgressBar.Visibility = Visibility.Collapsed;
        ParseProgressBar.IsIndeterminate = false;
        EsmTreeView.RootNodes.Clear();
        _flatListBuilt = false;
        _esmBrowserTree = null;
        // Detach the single-flight handle so the next populate starts fresh instead of returning a
        // build made for the state this reset just tore down.
        _populateDataBrowserTask = null;
        _placementIndex = null;
        _factionMembersIndex = null;
        _raceLookup = null;
        _usageIndex = null;
        _currentSearchQuery = "";
        EsmSearchBox.Text = "";
        EsmSortComboBox.SelectedIndex = 0;
        PropertyPanel.Children.Clear();
        ShowRecordsEmptyState();
        RecordsErrorBar.IsOpen = false;
        ViewWorldspaceButton.Visibility = Visibility.Collapsed;
        ViewNpcButton.Visibility = Visibility.Collapsed;
        _questDetails?.Leave();
        MusicRecordPanel.Leave();
    }

    private void ResetSummaryTab()
    {
        SummaryRecordPanel.Visibility = Visibility.Collapsed;
        RecordBreakdownPanel.Children.Clear();
        SummaryContent.Visibility = Visibility.Collapsed;
        SummaryPlaceholder.Visibility = Visibility.Visible;
    }

    private void ResetCoverageTab()
    {
        RuntimeLocalization.SetRaw(CoverageSummaryText, TextBlock.TextProperty, "Run analysis to see coverage data.");
        CoverageClassificationText.Text = "";
        CoverageGapListView.ItemsSource = null;
        _coverageGapSortColumn = CoverageGapSortColumn.Index;
        _coverageGapSortAscending = true;
        CoverageContent.Visibility = Visibility.Collapsed;
        CoveragePlaceholder.Visibility = Visibility.Visible;
    }

    private void InitializeFileTypeCheckboxes()
    {
        FileTypeCheckboxPanel.Children.Clear();
        _fileTypeCheckboxes.Clear();
        foreach (var fileType in FileTypeMapping.DisplayNames)
        {
            var cb = new CheckBox { Content = fileType, IsChecked = true, Margin = new Thickness(0, 0, 8, 0) };
            _fileTypeCheckboxes[fileType] = cb;
            FileTypeCheckboxPanel.Children.Add(cb);
        }
    }

    private void SetupTextBoxContextMenus()
    {
        TextBoxContextMenuHelper.AttachContextMenu(MinidumpPathTextBox);
        TextBoxContextMenuHelper.AttachContextMenu(OutputPathTextBox);
    }

    #endregion

    #region Browser Node Selection

    private TriggerListExpansion? _triggerList;

    private void SelectBrowserNode(EsmBrowserNode browserNode, TriggerListExpansion? restoredTriggers = null)
    {
        // Push to unified navigation history when user clicks a different record
        if (!_isNavigating && _selectedBrowserNode?.NodeType == "Record" && browserNode.NodeType == "Record"
            && _selectedBrowserNode != browserNode)
        {
            PushUnifiedNav();
        }

        if (!ReferenceEquals(_selectedBrowserNode, browserNode) || restoredTriggers is not null)
        {
            _triggerList = browserNode.DataObject is GenericEsmRecord { RecordType: TacticsRecordSource.MissionRecordType }
                ? restoredTriggers?.Copy() ?? new TriggerListExpansion()
                : null;
        }

        _selectedBrowserNode = browserNode;
        // A failed link's message belongs to the selection it was made from.
        RecordsErrorBar.IsOpen = false;

        if (browserNode.NodeType == "Record")
        {
            ShowRecordHeader(browserNode);
            // Go to Offset sits in the panel's Advanced area, for a record with a file offset (as the header button).
            // Identity rows the header already shows (the name, the editor ID) go to Advanced (PanelRowRules).
            BuildPropertyPanel(
                PanelRowRules.MoveHeaderFacts(browserNode.Properties, browserNode.DisplayName, browserNode.EditorId),
                browserNode.FileOffset is > 0);

            ViewWorldspaceButton.Visibility = browserNode.DataObject is WorldspaceRecord
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Show "View in World" for NPC/Creature records that have world placements
            ViewInWorldButton.Visibility = HasWorldPlacements(browserNode.DataObject)
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Show "View NPC" for NPC_ records when NPC browser is available
            ViewNpcButton.Visibility = browserNode.DataObject is NpcRecord && _session.HasEsmRecords
                ? Visibility.Visible
                : Visibility.Collapsed;

            // A Daggerfall quest record (DQST) offers its quest page beside its fields (QuestRecordDetails).
            _questDetails?.Select(browserNode);

            // A Daggerfall song record (DMUS) plays below its fields (MusicRecordControl).
            MusicRecordPanel.Select(browserNode.DataObject);
            DaggerfallBookRecordControl.Attach(PropertyPanel, _bookRecordSource, browserNode.DataObject);
        }
        else
        {
            // A category or type row is no record: the panel says what to pick (design P3 5.2).
            ShowRecordsEmptyState();
            PropertyPanel.Children.Clear();
            ViewWorldspaceButton.Visibility = Visibility.Collapsed;
            ViewInWorldButton.Visibility = Visibility.Collapsed;
            ViewNpcButton.Visibility = Visibility.Collapsed;
            _questDetails?.Leave();
            MusicRecordPanel.Leave();
        }
    }

    /// <summary>The Advanced area's Go to Offset: the selected record's bytes in the Raw view.</summary>
    private void GoToSelectedRecordOffset()
    {
        if (_selectedBrowserNode?.FileOffset is > 0)
        {
            PushUnifiedNav();
            TrySelectSubTab(AnalysisSubTab.RawView);
            HexViewer.NavigateToOffset(_selectedBrowserNode.FileOffset.Value);
        }
    }

    /// <summary>
    ///     Returns true if the record has world placements in the placement index.
    /// </summary>
    private bool HasWorldPlacements(object? dataObject)
    {
        if (_placementIndex == null || dataObject == null)
        {
            return false;
        }

        var formId = dataObject switch
        {
            NpcRecord npc => npc.FormId,
            CreatureRecord crea => crea.FormId,
            _ => 0u
        };

        return formId != 0 && _placementIndex.ContainsKey(formId);
    }

    #endregion
}

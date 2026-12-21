using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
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
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Presentation.DataTabs;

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

    private void PopulateCoverageTab(List<string[]> summary, List<string[]> classifications, List<CoverageGapEntry> rows)
    {
        FillCoverageTable(CoverageSummaryTable, summary);
        FillCoverageTable(CoverageClassificationTable, classifications);
        CoveragePlaceholder.Visibility = Visibility.Collapsed;
        CoverageContent.Visibility = Visibility.Visible;
        _session.CoverageGaps = rows;
        _coverageGapSortColumn = CoverageGapSortColumn.Index;
        _coverageGapSortAscending = true;
        CoverageGapListView.ItemsSource = rows;
        _session.CoveragePopulated = true;
    }

    private void FillCoverageTable(Grid grid, List<string[]> rows)
    {
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Clear();
        for (var col = 0; col < rows[0].Length; col++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = col == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        for (var row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (row % 2 == 0)
            {
                var band = new Border { Style = (Style)Resources["CoverageBandStyle"] };
                Grid.SetRow(band, row);
                Grid.SetColumnSpan(band, rows[row].Length);
                grid.Children.Add(band);
            }
            for (var col = 0; col < rows[row].Length; col++)
            {
                var cell = new TextBlock
                {
                    Text = rows[row][col],
                    Padding = new Thickness(5, 4, 5, 4),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = col == 0 ? TextAlignment.Left : TextAlignment.Right,
                    IsTextSelectionEnabled = true
                };
                if (row == 0) cell.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, col);
                grid.Children.Add(cell);
            }
        }
    }

    private bool? _coverageStacked;

    private void CoverageContent_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        var stacked = args.NewSize.Width < 750;
        if (_coverageStacked == stacked) return;
        _coverageStacked = stacked;
        CoverageSummaryColumn.Width = new GridLength(stacked ? 0 : 350);
        CoverageDividerColumn.Width = new GridLength(stacked ? 0 : 8);
        CoverageDivider.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(CoverageOverview, stacked ? 3 : 1);
        Grid.SetRow(CoverageDetails, stacked ? 1 : 0);
        Grid.SetColumn(CoverageDetails, stacked ? 0 : 2);
        Grid.SetColumnSpan(CoverageDetails, stacked ? 3 : 1);
        CoverageDetailsRow.Height = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    #endregion

    #region File Info Card

    private void UpdateFileInfoCard()
    {
        var display = PipelinePhaseHelper.ComputeFileInfoDisplay(
            _session.AnalysisResult, _session.FileType, _session.SaveData, FormatSize);
        if (display == null) return;

        // File and Size, then Format and Endianness, then a dump's Module and Compiled: one column each.
        List<OverviewFact> facts =
        [
            new(DocumentText.Resource("SingleFileTab_File.Text"), display.FileName),
            new(DocumentText.Resource("SingleFileTab_Size.Text"), display.FileSize),
            new(DocumentText.Resource("SingleFileTab_Format.Text"), display.Format),
            new(DocumentText.Resource("SingleFileTab_Endianness.Text"), display.Endianness)
        ];
        if (display.ShowBuildPanel)
        {
            facts.Add(new(DocumentText.Resource("SingleFileTab_Module.Text"), display.ModuleName ?? ""));
            facts.Add(new(DocumentText.Resource("SingleFileTab_Compiled.Text"), display.CompileDate ?? ""));
        }

        SummaryOverview.SetFacts(facts);

        // A file is loaded: the Summary-tab empty-state placeholder gives way to the content.
        SummaryPlaceholder.Visibility = Visibility.Collapsed;
        SummaryOverview.Visibility = Visibility.Visible;
    }

    #endregion

    #region Record Breakdown

    private void PopulateRecordBreakdown()
    {
        if (_session.SemanticResult == null) return;

        var r = _session.SemanticResult;

        // One card per category, dealt over the columns (a card whose counts are all zero is left out); the
        // unparsed record types span the columns below them.
        List<OverviewGroup> groups =
        [
            .. ResultsFormatter.BuildRecordBreakdownCategories(r).Select(category => ToOverviewGroup(category.Name, category.Records))
        ];
        if (r.UnparsedTypeCounts.Count > 0)
        {
            var otherLabel = Core.EsmView.RecordBreakdown.UnparsedTitle(_session.IsEsmFile);
            groups.Add(ToOverviewGroup(otherLabel, ResultsFormatter.GetUnparsedRecords(r.UnparsedTypeCounts)) with
            {
                SpansColumns = true
            });
        }

        SummaryOverview.SetGroups(groups,
            DocumentText.Raw(PipelinePhaseHelper.BuildRecordTotalsText(r, _session.FileType)));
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
            CreateAssetLink = (label, value) => RecordAssets?.Create(label, value, _session.SemanticResult?.Game ?? BethesdaGame.Unknown),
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
        if (record.DataObject is ClassicSaveSlotRecord)
        {
            kind = EsmBrowserTreeBuilder.Words().GetString("ClassicSave_BrowserKind");
        }

        var editorId = record.EditorId;
        var title = record.DisplayName;
        var line = PanelRowRules.KindLine(kind, editorId, title, EsmBrowserTreeBuilder.Words());
        SelectedRecordKind.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        RuntimeLocalization.Bind(SelectedRecordKind, TextBlock.TextProperty,
            catalog => PanelRowRules.KindLine(kind, editorId, title, catalog) ?? "");
    }

    /// <summary>The four-letter signature of a record node's data, when the app knows it.</summary>
    private static string? RecordSignatureOf(object? record) => EsmBrowserTreeBuilder.RecordSignatureOf(record);

    /// <summary>
    ///     A record link that found no record in Records says so in the pane's InfoBar (Records.Error,
    ///     Records_NavigationFailed); the record shown stays as it was.
    /// </summary>
    private void ShowRecordLinkUnavailable(uint formId)
    {
        // Closed first, so a second failure while the bar is open is announced again (the bar announces on opening).
        RecordsErrorBar.IsOpen = false;
        RecordsErrorBar.Severity = InfoBarSeverity.Warning;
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
        Coverage
    }

    /// <summary>
    ///     Centralized UI state transition for the analysis pipeline.
    ///     Sets all control enabled/disabled/visibility states based on the current phase.
    ///     Dynamic content (progress values, status text) remains in the pipeline callbacks.
    /// </summary>
    private void SetPipelinePhase(AnalysisPipelinePhase phase)
    {
        _pipelinePhase = phase;
        var isBusy = phase != AnalysisPipelinePhase.Idle;

        // Input controls
        SourceInputPanel.IsEnabled = !isBusy;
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
        AnalyzeButton.IsEnabled = _pipelinePhase == AnalysisPipelinePhase.Idle &&
                                 FileTypeDetector.IsSupportedSource(MinidumpPathTextBox.Text);
        // Load-order selection is allowed BEFORE a file is loaded (staged, applied by the Load run)
        // but not while a pipeline phase is active — mid-run the session is being torn down/reopened.
        LoadOrderButton.IsEnabled = _pipelinePhase == AnalysisPipelinePhase.Idle;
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

        ResultsFilterPanel.Children.Clear();
        if (typeCounts.Count == 0)
        {
            ResultFilterActions.Visibility = Visibility.Collapsed;
            return;
        }

        foreach (var category in typeCounts.GroupBy(group => group.First().Category).OrderBy(group => group.Key))
        {
            var options = new StackPanel();
            var heading = MemoryMapColors.FormatCategoryName(category.Key);
            var expander = new Expander
            {
                Header = heading,
                Content = options,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(expander, heading);
            foreach (var group in category)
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
                options.Children.Add(cb);
            }
            ResultsFilterPanel.Children.Add(expander);
        }

        ResultFilterActions.Visibility = Visibility.Visible;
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

    private bool _changingAllResultTypes;

    private void ResultsFilterCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (!_changingAllResultTypes) RefreshSortedList();
    }

    private void FilterSelectAll_Click(object sender, RoutedEventArgs e) => SetAllResultTypes(true);

    private void FilterSelectNone_Click(object sender, RoutedEventArgs e) => SetAllResultTypes(false);

    private void SetAllResultTypes(bool enabled)
    {
        _changingAllResultTypes = true;
        try
        {
            foreach (var checkBox in _resultsFilterCheckboxes.Values) checkBox.IsChecked = enabled;
        }
        finally { _changingAllResultTypes = false; }

        RefreshSortedList();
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
        _linkedExploreDump = null;
        _dumpRecordOffsets = null;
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
        // The Layouts tab lists nothing until the next records are adopted (RefreshLayouts); it keeps Explore's
        // browse source, which this reset does not replace.
        SetLayoutRecords(null);
        ResetNavigation();
    }

    private void ResetMemoryMapTab()
    {
        _resultsFilterCheckboxes.Clear();
        ResultsFilterPanel.Children.Clear();
        ResultFilterActions.Visibility = Visibility.Collapsed;
    }

    private void ResetDataBrowser()
    {
        CloseRecordsPage();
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
        ViewLayoutButton.Visibility = Visibility.Collapsed;
        _questDetails?.Leave();
        MusicRecordPanel.Leave();
    }

    private void ResetSummaryTab()
    {
        SummaryOverview.Clear();
        SummaryOverview.Visibility = Visibility.Collapsed;
        SummaryPlaceholder.Visibility = Visibility.Visible;
    }

    /// <summary>One Overview card: its title and its record counts, as the analysis names them.</summary>
    private static OverviewGroup ToOverviewGroup(string title, (string Label, int Count)[] records) =>
        new(DocumentText.Raw(title), [.. records.Select(record => new OverviewCount(DocumentText.Raw(record.Label), record.Count))]);

    private void ResetCoverageTab()
    {
        CoverageSummaryTable.Children.Clear();
        CoverageClassificationTable.Children.Clear();
        CoverageGapListView.ItemsSource = null;
        _coverageGapSortColumn = CoverageGapSortColumn.Index;
        _coverageGapSortAscending = true;
        CoverageContent.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(CoveragePlaceholder, "Empty_RunCoverage.Text");
        CoveragePlaceholder.Visibility = Visibility.Visible;
    }

    private void SetupTextBoxContextMenus()
    {
        TextBoxContextMenuHelper.AttachContextMenu(MinidumpPathTextBox);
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
            if (browserNode.DataObject is ClassicSaveSlotRecord slot)
            {
                var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
                RuntimeLocalization.SetText(status, "Status_LoadingFile");
                PropertyPanel.Children.Clear();
                PropertyPanel.Children.Add(status);
                var sourceGeneration = _navAuthority.SourceGeneration;
                _tasks.Post($"read-classic-save:{sourceGeneration}:{slot.Game}:{slot.SavePath}",
                    token => ShowClassicSaveAsync(slot, sourceGeneration, token));
            }
            else
            {
                BuildPropertyPanel(
                    PanelRowRules.MoveHeaderFacts(browserNode.Properties, browserNode.DisplayName, browserNode.EditorId),
                    CanViewDumpOffset(browserNode));
            }

            ViewWorldspaceButton.Visibility = browserNode.DataObject is WorldspaceRecord
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Show "View in World" for NPC/Creature records that have world placements
            ViewInWorldButton.Visibility = HasWorldPlacements(browserNode)
                ? Visibility.Visible
                : Visibility.Collapsed;

            // Offer the actor view for NPC records in the current data source.
            ViewNpcButton.Visibility = browserNode.DataObject is NpcRecord && _session.HasEsmRecords
                ? Visibility.Visible
                : Visibility.Collapsed;

            // A Daggerfall quest record (DQST) offers its quest page beside its fields (QuestRecordDetails).
            _questDetails?.Select(browserNode);

            // A Daggerfall song record (DMUS) plays below its fields (MusicRecordControl).
            MusicRecordPanel.Select(browserNode.DataObject);

            // Show "View in Layouts" for a record the Layouts tab can draw (a Daggerfall book, DBOK): the record
            // keeps its fields here and its pages are drawn there.
            ViewLayoutButton.Visibility = FindRecordLayout(WorldRecordId(browserNode)) is not null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        else
        {
            // A category or type row is no record: the panel says what to pick (design P3 5.2).
            ShowRecordsEmptyState();
            PropertyPanel.Children.Clear();
            ViewWorldspaceButton.Visibility = Visibility.Collapsed;
            ViewInWorldButton.Visibility = Visibility.Collapsed;
            ViewNpcButton.Visibility = Visibility.Collapsed;
            ViewLayoutButton.Visibility = Visibility.Collapsed;
            _questDetails?.Leave();
            MusicRecordPanel.Leave();
        }
    }

    private async Task ShowClassicSaveAsync(ClassicSaveSlotRecord slot, long sourceGeneration, CancellationToken token)
    {
        List<EsmPropertyEntry>? rows = null;
        try
        {
            var catalog = Strings.Display.Catalog;
            rows = await Task.Run(() => slot.ReadRows(catalog.GetString), token);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                                          or ArgumentException or OverflowException or NotSupportedException)
        {
            Core.Diagnostics.Logger.Instance.Warn("Could not read save {0}: {1}", slot.SavePath, error.Message);
        }

        if (token.IsCancellationRequested || _navAuthority.SourceGeneration != sourceGeneration ||
            !slot.MatchesSelection(_selectedBrowserNode?.DataObject as ClassicSaveSlotRecord))
        {
            return;
        }

        if (rows is not null)
        {
            BuildPropertyPanel(rows, false);
            return;
        }

        PropertyPanel.Children.Clear();
        var unavailable = new TextBlock { TextWrapping = TextWrapping.Wrap };
        RuntimeLocalization.SetText(unavailable, "ClassicSave_BrowserUnreadable");
        PropertyPanel.Children.Add(unavailable);
    }

    private HashSet<(Type Type, uint Form, long Offset)>? _dumpRecordOffsets;

    private static HashSet<(Type, uint, long)> IndexDumpOffsets(RecordCollection primary)
    {
        var offsets = new HashSet<(Type, uint, long)>();
        foreach (var accessor in Core.Semantic.LoadOrder.RecordCollectionRecordLists.All)
        {
            if (accessor.List(primary) is not System.Collections.IEnumerable records) continue;
            foreach (var record in records)
            {
                var identity = EsmPropertyFormatter.ExtractRecordIdentity(record);
                if (identity.Offset > 0) offsets.Add((record.GetType(), identity.FormId, identity.Offset));
            }
        }
        return offsets;
    }

    private bool CanViewDumpOffset(EsmBrowserNode node)
    {
        if (ExploreDumpAnalysis is not { } dump || node.FileOffset is not > 0 || node.FileOffset >= dump.FileSize)
            return false;
        if (node.DataObject is PlacementBrowserEntry or Core.Recovery.DmpGapRecoveryCandidate) return true;
        if (_dumpRecordOffsets is null) return true;
        return node.DataObject is { } record && _dumpRecordOffsets.Contains((record.GetType(),
            EsmPropertyFormatter.ExtractRecordIdentity(record).FormId, node.FileOffset.Value));
    }

    /// <summary>Opens the selected record's physical dump offset in File Carver.</summary>
    private void GoToSelectedRecordOffset()
    {
        if (_selectedBrowserNode is { } node && CanViewDumpOffset(node) && ExploreDumpAnalysis is { } dump)
            DumpOffsetRequested?.Invoke(this, (dump.FilePath, node.FileOffset!.Value));
    }

    /// <summary>
    ///     Returns true for a PSP map marker in Explore or a record with indexed plugin placements.
    /// </summary>
    private bool HasWorldPlacements(EsmBrowserNode node) =>
        (RecordAssets is not null && OblivionPspRecordLinks.Of(node.DataObject) is { MapPlacement: not null }) ||
        (_placementIndex is not null && _placementIndex.ContainsKey(WorldRecordId(node)));

    private static uint WorldRecordId(EsmBrowserNode node) => EsmBrowserTreeBuilder.WorldRecordId(node);

    #endregion
}

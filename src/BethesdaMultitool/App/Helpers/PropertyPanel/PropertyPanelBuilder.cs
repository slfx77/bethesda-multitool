using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Builds the property panel Grid for the data browser detail view.
///     All instance-dependent operations (FormID navigation, link creation,
///     cell navigation) are injected via delegates, keeping this class static.
/// </summary>
internal static class PropertyPanelBuilder
{
    /// <summary>
    ///     The left column of an expandable row's inner rows: column 0 (18) plus the 18 the list's container used to
    ///     take as its margin, so the inner rows stay where they were.
    /// </summary>
    private const double InnerIndent = 36;

    /// <summary>The left column of a heading's list: its items align with the section's names (column 1).</summary>
    private const double HeadingIndent = 18;

    /// <summary>The automation id of the panel's code blocks (their Copy buttons add ".Copy").</summary>
    private const string RecordCodeBlockId = "Record.CodeBlock";

    /// <summary>
    ///     The height of the unbanded gap between a line group and the list item before it (AddLineGroup): an estimate,
    ///     not a measurement; the look settles it.
    /// </summary>
    private const double LineGroupGap = 8;

    /// <summary>
    ///     Builds the main property panel Grid from a list of property entries: the sections in their order, then the
    ///     Source section with the stored metadata and, when
    ///     <paramref name="showGoToOffset" />, the Go to Offset button. Values are in the type ramp's Body; only the
    ///     Source values and code blocks use a fixed-width font.
    /// </summary>
    internal static Grid BuildGrid(List<EsmPropertyEntry> properties, Callbacks callbacks, bool showGoToOffset,
        TriggerListExpansion? triggers = null)
    {
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // icon
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // name
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // value col1
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // value col2
        mainGrid.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // value col3

        var currentRow = 0;

        var foregroundBrush = (Microsoft.UI.Xaml.Media.SolidColorBrush)
            Application.Current.Resources["TextFillColorPrimaryBrush"];
        var altRowBrush = CreateAlternatingRowBrush();
        PropertySection? advanced = null;

        foreach (var section in PropertySectionLayout.Build(properties))
        {
            if (section.IsAdvanced)
            {
                // Source metadata is drawn after the authored property sections.
                advanced = section;
                continue;
            }

            var bands = new SectionBands(altRowBrush, triggers);
            if (section.HeadingList is { } headingList)
            {
                AddListSection(mainGrid, section.Title!, headingList, ref currentRow, foregroundBrush, bands,
                    callbacks);
            }
            else if (section.Title != null)
            {
                AddCategoryHeader(mainGrid, section.Title, currentRow, 5, foregroundBrush);
                currentRow++;
            }

            foreach (var prop in section.Rows)
            {
                if (prop.IsExpandable && prop.SubItems?.Count > 0)
                {
                    AddExpandableRow(mainGrid, prop, ref currentRow, bands, callbacks);
                }
                else
                {
                    AddSimpleRow(mainGrid, prop, ref currentRow, bands, callbacks);
                }
            }

            bands.Apply();
        }

        if (advanced is not null || showGoToOffset)
        {
            AddSourceSection(mainGrid, advanced?.Rows ?? Array.Empty<EsmPropertyEntry>(), currentRow,
                showGoToOffset, foregroundBrush, altRowBrush, callbacks);
        }

        return mainGrid;
    }

    /// <summary>
    ///     Shows record metadata and offset navigation under a direct Source heading.
    /// </summary>
    private static void AddSourceSection(
        Grid mainGrid, IReadOnlyList<EsmPropertyEntry> rows, int row, bool showGoToOffset,
        Microsoft.UI.Xaml.Media.SolidColorBrush foregroundBrush,
        Microsoft.UI.Xaml.Media.SolidColorBrush altRowBrush, Callbacks callbacks)
    {
        AddCategoryHeader(mainGrid, Strings.Get("Records_Source"), row, 5, foregroundBrush);
        row++;
        var content = new StackPanel { Spacing = 8 };
        if (rows.Count > 0)
        {
            // Three columns: a spacer sized after layout to the panel's own glyph column, so Source labels line up
            // with every other row's labels; the label column is at least as wide as the panel's name column
            // and never narrower than its own longest label; the value.
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bands = new SectionBands(altRowBrush);
            for (var index = 0; index < rows.Count; index++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bands.Add(AddRowBand(grid, index, 3), false);

                var label = new TextBlock
                {
                    Text = rows[index].Name,
                    Style = TextStyle("AppSecondaryBodyTextStyle"),
                    Padding = new Thickness(0, 3, 16, 2),
                    IsTextSelectionEnabled = true
                };
                Grid.SetRow(label, index);
                Grid.SetColumn(label, 1);
                grid.Children.Add(label);

                if (TryAddRecordAsset(grid, rows[index].Name, rows[index].Value, index, 2, 1, callbacks)) continue;
                var value = new TextBlock
                {
                    Text = rows[index].Value,
                    Style = TextStyle("BodyTextBlockStyle"),
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    TextWrapping = TextWrapping.Wrap,
                    Padding = new Thickness(0, 3, 4, 2),
                    IsTextSelectionEnabled = true
                };
                Grid.SetRow(value, index);
                Grid.SetColumn(value, 2);
                grid.Children.Add(value);
            }

            bands.Apply();
            content.Children.Add(grid);
            grid.SizeChanged += (_, _) => AlignSourceColumns(mainGrid, grid);
            mainGrid.SizeChanged += (_, _) => AlignSourceColumns(mainGrid, grid);
        }

        if (showGoToOffset)
        {
            var goToOffset = new Button { HorizontalAlignment = HorizontalAlignment.Left };
            // The resource the header's Go to Offset button had (Button_GoToOffset.Content), bound live.
            RuntimeLocalization.SetUid(goToOffset, "Button_GoToOffset");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(goToOffset, "Records.GoToOffset");
            goToOffset.Click += (_, _) => callbacks.GoToRecordOffset();
            content.Children.Add(goToOffset);
        }

        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(content, "Records.Source");
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(content, row);
        Grid.SetColumnSpan(content, 5);
        mainGrid.Children.Add(content);
    }

    /// <summary>
    ///     Sizes the Source grid's spacer and label columns after layout so its labels start where the panel's names
    ///     start (after the glyph column 0) and its values where the panel's values start (after the name column 1),
    ///     even when the source rows need a wider label column. Runs while both grids are in the tree. The label column
    ///     stays Auto with the name column's width as its minimum, so a label longer than every name above it ("Record
    ///     Type" under a text record's "Size" and "Note") widens it instead of breaking mid-word (looks 114 and 118,
    ///     tickets B2 and N4: "Reco / rd / Type"); its values then start further right than the panel's.
    /// </summary>
    private static void AlignSourceColumns(Grid mainGrid, Grid advancedGrid)
    {
        if (advancedGrid.XamlRoot is null || mainGrid.ColumnDefinitions.Count < 2 ||
            advancedGrid.ColumnDefinitions.Count < 3)
        {
            return;
        }

        var left = advancedGrid.TransformToVisual(mainGrid).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        var spacer = Math.Max(0, mainGrid.ColumnDefinitions[0].ActualWidth - left);
        var label = mainGrid.ColumnDefinitions[1].ActualWidth;
        if (Math.Abs(advancedGrid.ColumnDefinitions[0].Width.Value - spacer) > 0.5)
        {
            advancedGrid.ColumnDefinitions[0].Width = new GridLength(spacer);
        }

        if (label > 0 && Math.Abs(advancedGrid.ColumnDefinitions[1].MinWidth - label) > 0.5)
        {
            advancedGrid.ColumnDefinitions[1].MinWidth = label;
        }
    }

    /// <summary>
    ///     A section whose list repeated its heading: the heading is the fold control (glyph, title, count), and the
    ///     list's items stand directly under it, indented as the section's names are.
    /// </summary>
    private static void AddListSection(
        Grid mainGrid, string title, EsmPropertyEntry list, ref int currentRow,
        Microsoft.UI.Xaml.Media.SolidColorBrush foregroundBrush, SectionBands bands, Callbacks callbacks)
    {
        var headingRow = currentRow;
        var headingText = AddCategoryHeader(mainGrid, title, headingRow, 5, foregroundBrush);
        // The title starts after the glyph (column 0 is 18 wide); a plain heading keeps its margin of 8.
        headingText.Margin = new Thickness(22, 6, 0, 6);
        headingText.VerticalAlignment = VerticalAlignment.Center;
        var expansion = new PropertyRowExpansion(list.IsExpandedByDefault);
        // The list's stated total when the record states one (Morrowind's 266 responses of which 200 are listed).
        var itemCount = PropertySectionLayout.ListCount(list);
        var count = itemCount.ToString("N0", CultureInfo.CurrentCulture);
        var glyph = ExpandGlyph(expansion, new Thickness(4, 0, 0, 0));
        Grid.SetRow(glyph, headingRow);
        Grid.SetColumn(glyph, 0);
        mainGrid.Children.Add(glyph);
        var countText = new TextBlock
        {
            Text = count,
            Style = TextStyle("AppSecondaryCaptionTextStyle"),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsHitTestVisible = false
        };
        Grid.SetRow(countText, headingRow);
        Grid.SetColumn(countText, 4);
        mainGrid.Children.Add(countText);
        currentRow++;

        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var bandEntry = bands.Add(null, list.IsExpandedByDefault);
        var itemsContainer = new Border
        {
            Margin = new Thickness(0, 0, 0, 4),
            Visibility = list.IsExpandedByDefault ? Visibility.Visible : Visibility.Collapsed,
            Child = list.IsExpandedByDefault
                ? BuildSubItemsGrid(list, callbacks, HeadingIndent, bandEntry.InnerBands, bands)
                : null
        };
        Grid.SetRow(itemsContainer, currentRow);
        Grid.SetColumn(itemsContainer, 0);
        Grid.SetColumnSpan(itemsContainer, 5);
        mainGrid.Children.Add(itemsContainer);
        currentRow++;

        var expander = new PropertyRowExpander(expansion,
            Strings.GetFormat(PropertySectionLayout.HeadingNameKey(itemCount), title, count),
            (expanded, buildContent) =>
            {
                if (buildContent)
                {
                    itemsContainer.Child =
                        BuildSubItemsGrid(list, callbacks, HeadingIndent, bandEntry.InnerBands, bands);
                }

                itemsContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                glyph.Glyph = expansion.Glyph;
                bandEntry.IsExpanded = expanded;
                bands.Apply();
            });
        Grid.SetRow(expander, headingRow);
        Grid.SetColumn(expander, 0);
        Grid.SetColumnSpan(expander, 5);
        // Behind the heading's background and texts (AddCategoryHeader added them, in that order, just before the
        // glyph), so every click on the heading reaches the expander.
        mainGrid.Children.Insert(mainGrid.Children.IndexOf(glyph) - 2, expander);
    }

    /// <summary>
    ///     A row's or a folding heading's expand glyph (R2-4): the trees' own chevrons, Segoe Fluent ChevronRight and
    ///     ChevronDown (PropertyRowExpansion.Glyph) in a FontIcon (its default face, SymbolThemeFontFamily), 12 epx,
    ///     secondary text, in the 18 epx glyph column (the margin's 4 and a width of 14), taking no pointer and raw to
    ///     UI Automation (the expander behind it carries the name and the expand state).
    /// </summary>
    private static FontIcon ExpandGlyph(PropertyRowExpansion expansion, Thickness margin)
    {
        var icon = new FontIcon
        {
            Glyph = expansion.Glyph,
            FontSize = 12,
            Width = 14,
            Margin = margin,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Style = TextStyle("AppSecondaryIconStyle"),
            IsHitTestVisible = false
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon,
            Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return icon;
    }

    private static void AddExpandableRow(
        Grid mainGrid, EsmPropertyEntry prop, ref int currentRow, SectionBands bands, Callbacks callbacks,
        List<Border>? parentBands = null)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var fold = bands.Triggers is null ? null : TriggerListExpansion.Key(prop);
        var openAtStart = fold is { } key
            ? bands.Triggers!.IsOpen(key, prop.IsExpandedByDefault)
            : prop.IsExpandedByDefault;
        var bandEntry = bands.Add(AddRowBand(mainGrid, currentRow, 5), openAtStart, parentBands);
        var headerRow = currentRow;
        var expansion = new PropertyRowExpansion(openAtStart);

        // The three texts take no pointer: the PropertyRowExpander behind them (added below) receives every
        // click on the row, the keyboard focus and the UI Automation expand and collapse.
        var expandIcon = ExpandGlyph(expansion, new Thickness(4, 0, 0, 0));
        if (parentBands is not null)
        {
            expandIcon.HorizontalAlignment = HorizontalAlignment.Right;
        }

        expandIcon.IsHitTestVisible = false;
        Grid.SetRow(expandIcon, currentRow);
        Grid.SetColumn(expandIcon, 0);
        mainGrid.Children.Add(expandIcon);

        var nameText = new TextBlock
        {
            Text = prop.Name,
            Style = TextStyle("AppSecondaryBodyTextStyle"),
            Padding = new Thickness(0, 3, 16, 2),
            IsHitTestVisible = false
        };
        Grid.SetRow(nameText, currentRow);
        Grid.SetColumn(nameText, 1);
        mainGrid.Children.Add(nameText);

        // A row with a value of its own ("12 lines", "40 bytes") shows it; a list whose count the record stated (its
        // name carried it, or a count row folded in: PanelRowRules sets TotalCount) shows that count at the right, as
        // a folding heading does. Any other expandable row (a quest stage "[10]", a struct) shows no count.
        var listCount = PropertySectionLayout.ListCount(prop);
        var showsCount = PropertySectionLayout.ShowsCount(prop);
        var countLabel = listCount.ToString("N0", CultureInfo.CurrentCulture);
        var countText = new TextBlock
        {
            Text = showsCount ? countLabel : prop.Value,
            Style = TextStyle(showsCount ? "AppSecondaryCaptionTextStyle" : "AppSecondaryBodyTextStyle"),
            Padding = new Thickness(0, 3, 4, 2),
            // The count: its right edge 8 px inside the row, where a folding heading's count ends, and 3 px lower
            // than the Body name's top so the two share a baseline (Caption 12/16 beside Body 14/20; an estimate the
            // look settles).
            Margin = showsCount ? new Thickness(0, 3, 4, 0) : new Thickness(0),
            HorizontalAlignment = showsCount ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            IsHitTestVisible = false
        };
        Grid.SetRow(countText, currentRow);
        Grid.SetColumn(countText, showsCount ? 4 : 2);
        Grid.SetColumnSpan(countText, showsCount ? 1 : 3);
        mainGrid.Children.Add(countText);

        currentRow++;

        // Lazy sub-items: build the rows only when the section is first expanded (default-expanded
        // sections build now). A record placed thousands of times (e.g. WastelandShrub01 → 18k REFRs)
        // would otherwise materialize every row on SELECT and hang the UI thread populating a
        // non-virtualized grid; deferring (+ the one page of rows BuildSubItemsGrid draws) keeps selection instant.
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // A list whose first item is code (a script record's Source Text) is that block's label row: its Copy sits
        // at the row's right end while the list is open (R2-1), before the block in the tree's order (Tab reaches the
        // label row, Copy, then the block); a later code item's label is the item before it.
        var headerCopy = AddHeaderCopy(mainGrid, prop, headerRow);
        var contentIndent = parentBands is null ? InnerIndent : InnerIndent + HeadingIndent;
        var subItemsContainer = new Border
        {
            // Bottom margin keeps the last list item from butting against the next category header's
            // colored background — sub-items only contribute 1px bottom padding versus 2px for simple rows.
            // The container spans the whole row so the inner rows' bands do; InnerIndent keeps their texts in place.
            Margin = new Thickness(0, 0, 0, 4),
            Visibility = openAtStart ? Visibility.Visible : Visibility.Collapsed,
            Child = openAtStart
                ? BuildSubItemsGrid(prop, callbacks, contentIndent, bandEntry.InnerBands, bands)
                : null
        };
        // A paged list that turns its page drops this row with the page: its band entry then releases these details.
        bandEntry.Details = subItemsContainer;
        if (fold is > TriggerListExpansion.ListKey && subItemsContainer.Child is Grid initialDetails)
        {
            bands.TriggerColumns!.SetVisible(initialDetails, true);
        }

        Grid.SetRow(subItemsContainer, currentRow);
        Grid.SetColumn(subItemsContainer, 0);
        Grid.SetColumnSpan(subItemsContainer, 5);
        mainGrid.Children.Add(subItemsContainer);
        currentRow++;

        // One expander per row, behind its texts and above its alternating background: the Button's Click (a
        // mouse click anywhere on the row, Enter or Space) and the peer's Expand and Collapse all come here.
        // Sub-items are built on the first expansion of a row that started collapsed.
        var expander = new PropertyRowExpander(expansion,
            showsCount
                ? Strings.GetFormat(PropertySectionLayout.HeadingNameKey(listCount), prop.Name, countLabel)
                : PropertyRowExpansion.AccessibleName(prop.Name, prop.Value),
            (expanded, buildContent) =>
            {
                if (buildContent)
                {
                    subItemsContainer.Child =
                        BuildSubItemsGrid(prop, callbacks, contentIndent, bandEntry.InnerBands, bands);
                }

                subItemsContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                if (fold is { } foldKey)
                {
                    bands.Triggers!.SetOpen(foldKey, expanded);
                    if (foldKey != TriggerListExpansion.ListKey && subItemsContainer.Child is Grid details)
                    {
                        bands.TriggerColumns!.SetVisible(details, expanded);
                    }
                }

                if (headerCopy is not null)
                {
                    headerCopy.Visibility = subItemsContainer.Visibility;
                }

                expandIcon.Glyph = expansion.Glyph;
                bandEntry.IsExpanded = expanded;
                bands.Apply();
            });
        Grid.SetRow(expander, headerRow);
        Grid.SetColumn(expander, 0);
        Grid.SetColumnSpan(expander, 5);
        mainGrid.Children.Insert(mainGrid.Children.IndexOf(expandIcon), expander);
    }

    /// <summary>
    ///     The Copy of a list's first item when that item is code: on the list's own row (its label), at the right end,
    ///     shown while the list is open. Null when the first item is not code.
    /// </summary>
    private static Button? AddHeaderCopy(Grid mainGrid, EsmPropertyEntry prop, int headerRow)
    {
        if (prop.SubItems is not [var first, ..] || !IsValueOnlyCode(first))
        {
            return null;
        }

        var copy = CodeBlockView.BuildCopyButton(CodeBlockPlan.For(first.Value, first.CodeKind), prop.Name,
            RecordCodeBlockId);
        copy.Visibility = prop.IsExpandedByDefault ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(copy, headerRow);
        Grid.SetColumn(copy, 4);
        mainGrid.Children.Add(copy);
        return copy;
    }

    /// <summary>
    ///     A sub-item drawn as a code block: a value only (no name, link or columns) that is code. The rule is
    ///     PropertyListPaging's, which keeps such a block on the row of its label.
    /// </summary>
    private static bool IsValueOnlyCode(EsmPropertyEntry sub) => PropertyListPaging.IsCodeBlock(sub);

    private static void AddSimpleRow(
        Grid mainGrid, EsmPropertyEntry prop, ref int currentRow, SectionBands bands, Callbacks callbacks)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bands.Add(AddRowBand(mainGrid, currentRow, 5), false);

        var spacer = new TextBlock { Width = 18, Padding = new Thickness(4, 3, 0, 2) };
        Grid.SetRow(spacer, currentRow);
        Grid.SetColumn(spacer, 0);
        mainGrid.Children.Add(spacer);

        if (prop is { OpensInDialogue: true, LinkedFormId: { } topicFormId })
        {
            AddOpenInDialogueLink(mainGrid, prop, topicFormId, currentRow, callbacks);
            currentRow++;
            return;
        }

        var nameText = new TextBlock
        {
            Text = prop.Name,
            Style = TextStyle("AppSecondaryBodyTextStyle"),
            Padding = new Thickness(0, 3, 16, 2),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(nameText, currentRow);
        Grid.SetColumn(nameText, 1);
        mainGrid.Children.Add(nameText);

        if (prop.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(prop.LinkedFormId.Value))
        {
            var link = callbacks.CreateFormIdLink(prop.Value, prop.LinkedFormId.Value, 14, false);
            UseBodyText(link, prop.LinkTooltip);
            link.Margin = new Thickness(0, 2, 4, 2);
            Grid.SetRow(link, currentRow);
            Grid.SetColumn(link, 2);
            Grid.SetColumnSpan(link, 3);
            mainGrid.Children.Add(link);
        }
        else if (prop.IsCode && prop.Value.Length > 0)
        {
            // A declared code block (a result script, RecordDetailEntryKind.CodeBlock): the name is its label row,
            // with Copy at the row's right end; the block is a row of its own under it, indented, on its own surface,
            // with no band (the band runs behind the label row only; R2-1).
            var plan = CodeBlockPlan.For(prop.Value, prop.CodeKind);
            var copy = CodeBlockView.BuildCopyButton(plan, prop.Name, RecordCodeBlockId);
            Grid.SetRow(copy, currentRow);
            Grid.SetColumn(copy, 4);
            mainGrid.Children.Add(copy);
            currentRow++;
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var block = CodeBlockView.Build(plan, prop.Name, RecordCodeBlockId, insideListRow: false);
            Grid.SetRow(block, currentRow);
            Grid.SetColumn(block, 1);
            Grid.SetColumnSpan(block, 4);
            mainGrid.Children.Add(block);
        }
        else if (!TryAddRecordAsset(mainGrid, prop.Name, prop.Value, currentRow, 2, 3, callbacks))
        {
            // A link the panel cannot follow here (the navigation index not built yet, a master's record) keeps its
            // stored text with the editor ID and form ID: the label by name belongs only to a drawn link.
            var valueText = new TextBlock
            {
                Text = PanelRowRules.UnlinkedText(prop),
                Style = TextStyle("BodyTextBlockStyle"),
                Padding = new Thickness(0, 3, 4, 2),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(valueText, currentRow);
            Grid.SetColumn(valueText, 2);
            Grid.SetColumnSpan(valueText, 3);
            mainGrid.Children.Add(valueText);
        }

        currentRow++;
    }

    /// <summary>
    ///     Morrowind's topic of more responses than the panel lists: the row "Open all {0} in the Dialogue tab"
    ///     (Records_OpenInDialogue); a row with no total, a Fallout 1 or 2 script's conversation: "Open in the Dialogue
    ///     tab" (Quest_OpenInDialogue). A link across the row that opens the topic through the record navigation
    ///     (Callbacks.OpenInDialogue: its origin is recorded and the history gets one entry).
    /// </summary>
    private static void AddOpenInDialogueLink(
        Grid mainGrid, EsmPropertyEntry prop, uint topicFormId, int row, Callbacks callbacks)
    {
        var text = prop.TotalCount is { } total
            ? Strings.GetFormat("Records_OpenInDialogue", total.ToString("N0", CultureInfo.CurrentCulture))
            : Strings.Get("Quest_OpenInDialogue");
        var link = new HyperlinkButton
        {
            Content = new TextBlock { Text = text, Style = TextStyle("BodyTextBlockStyle") },
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Margin = new Thickness(0, 2, 4, 2)
        };
        StripButtonChrome(link);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(link, "Records.OpenInDialogue");
        link.Click += (_, _) => callbacks.OpenInDialogue(topicFormId);
        Grid.SetRow(link, row);
        Grid.SetColumn(link, 1);
        Grid.SetColumnSpan(link, 4);
        mainGrid.Children.Add(link);
    }

    private static Grid BuildSubItemsGrid(
        EsmPropertyEntry prop, Callbacks callbacks, double indent, List<Border> innerBands, SectionBands bands)
    {
        // Visibility is owned by the wrapping Border (set in AddExpandableRow) — the grid itself is
        // always visible once built. Column 0 is the indent; every row's band spans all five columns.
        var subItemsGrid = new Grid();
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(indent) });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // The grid is not virtualized: a record placed thousands of times would freeze the UI building every row on
        // expand, so a list draws one page of rows (PropertyListPaging.PageSize). A list of one page is drawn whole,
        // with nothing added.
        var paging = PropertyListPaging.For(prop.SubItems!);
        if (!paging.IsPaged)
        {
            AddPage(0);
            return subItemsGrid;
        }

        // A longer list: grid row 0 holds its filter box, Previous, Next and the range line (PropertyListPager). They
        // stay in place, keeping the typed text and the keyboard focus, while the rows under them are drawn again for
        // every page and every change of the filter. The rows that leave take their bands and their nested rows'
        // entries with them, and the section's alternation is planned again.
        subItemsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var pager = new PropertyListPager(paging, prop.Name, () =>
        {
            for (var index = subItemsGrid.Children.Count - 1; index > 0; index--)
            {
                subItemsGrid.Children.RemoveAt(index);
            }

            while (subItemsGrid.RowDefinitions.Count > 1)
            {
                subItemsGrid.RowDefinitions.RemoveAt(subItemsGrid.RowDefinitions.Count - 1);
            }

            bands.Forget(innerBands);
            innerBands.Clear();
            AddPage(1);
            bands.Apply();
        });
        Grid.SetColumn(pager.View, 1);
        Grid.SetColumnSpan(pager.View, 4);
        subItemsGrid.Children.Add(pager.View);
        AddPage(1);
        return subItemsGrid;

        void AddPage(int subRow)
        {
            foreach (var row in paging.PageRows)
            {
                subRow = AddListRow(subItemsGrid, prop, row, subRow, callbacks, innerBands, bands);
            }
        }
    }

    /// <summary>
    ///     Draws one row of a list (PropertyListRow: one item, or a label and the code block under it) from grid row
    ///     <paramref name="subRow" />. Returns the next free grid row.
    /// </summary>
    private static int AddListRow(
        Grid subItemsGrid, EsmPropertyEntry prop, PropertyListRow row, int subRow, Callbacks callbacks,
        List<Border> innerBands, SectionBands bands)
    {
        var items = prop.SubItems!;
        var renderCount = row.FirstItem + row.ItemCount;
        for (var subIndex = row.FirstItem; subIndex < renderCount; subIndex++)
        {
            var sub = items[subIndex];
            // Linked detail items expose their navigation link inside the expanded content.
            if (sub.LinkedFormId is > 0 && sub.IsExpandable && sub.SubItems is { Count: > 0 })
            {
                AddExpandableRow(subItemsGrid, sub, ref subRow, bands, callbacks, innerBands);
                continue;
            }

            subItemsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (sub.HeadingCount is { } headingCount)
            {
                AddLineGroupHeading(subItemsGrid, sub.Name, subRow, innerBands, headingCount);
                subRow++;
                continue;
            }

            if (IsValueOnlyCode(sub))
            {
                // A code surface is not a line of the banding: no band; its label row is the line (R2-1).
                AddCodeSubItem(subItemsGrid, items, subIndex, subRow, prop);
                subRow++;
                continue;
            }

            if (sub.IsLineGroup && sub.SubItems is { Count: > 0 })
            {
                // An item of several lines (a weather color: a line per time of day): its lines are the list's rows.
                subRow = AddLineGroup(subItemsGrid, sub, subRow, innerBands, callbacks);
                continue;
            }

            var rowBand = new Border();
            Grid.SetRow(rowBand, subRow);
            Grid.SetColumnSpan(rowBand, 5);
            subItemsGrid.Children.Add(rowBand);
            innerBands.Add(rowBand);

            if (sub.Col1 != null || sub.Col2 != null || sub.Col3 != null || sub.Col4 != null)
            {
                AddMultiColumnSubItem(subItemsGrid, sub, subRow, callbacks);
            }
            else if (string.IsNullOrEmpty(sub.Name) && sub.LinkedFormId == null)
            {
                if (!TryAddRecordAsset(subItemsGrid, prop.Name, sub.Value, subRow, 1, 4, callbacks))
                    AddValueOnlySubItem(subItemsGrid, sub, subRow, prop);
            }
            else if (sub.ScriptLink is { } scriptLink && callbacks.CreateScriptLink is { } createScriptLink)
            {
                // A Papyrus script or fragment row (VMAD): its text is a link that opens the script, and a fragment's
                // function, in the Papyrus view; laid out as a FormID link without a value.
                var link = createScriptLink(sub.Name, scriptLink, 14, false);
                UseBodyText(link, null);
                link.Margin = new Thickness(0, 0, 4, 0);
                Grid.SetRow(link, subRow);
                Grid.SetColumn(link, 1);
                Grid.SetColumnSpan(link, 4);
                subItemsGrid.Children.Add(link);
            }
            else if (sub.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(sub.LinkedFormId.Value))
            {
                var link = callbacks.CreateFormIdLink(sub.Name ?? "", sub.LinkedFormId.Value, 14, false);
                UseBodyText(link, null);
                Grid.SetRow(link, subRow);
                Grid.SetColumn(link, 1);
                if (LinkedSubItemValueRule.ShowsValue(sub.Name, sub.Value, sub.LinkedFormId.Value))
                {
                    // The link where an unlinked item's name is (its padding as margin), the value beside it in the
                    // value column, so the row lines up with its unlinked neighbors.
                    link.Margin = new Thickness(0, 1, 16, 1);
                    Grid.SetColumnSpan(link, 2);
                    subItemsGrid.Children.Add(link);
                    AddSubItemValue(subItemsGrid, sub.Value, subRow);
                }
                else
                {
                    link.Margin = new Thickness(0, 0, 4, 0);
                    Grid.SetColumnSpan(link, 4);
                    subItemsGrid.Children.Add(link);
                }
            }
            else if (subIndex + 1 < renderCount && IsValueOnlyCode(items[subIndex + 1]))
            {
                // The code item's label row: its summary trims before the Copy button at the row's end (N7).
                AddCodeLabelSubItem(subItemsGrid, sub, items[subIndex + 1], subRow);
            }
            else
            {
                AddNameValueSubItem(subItemsGrid, sub, subRow, callbacks);
            }

            subRow++;
        }

        return subRow;
    }

    private static void AddMultiColumnSubItem(
        Grid grid, EsmPropertyEntry sub, int row, Callbacks callbacks)
    {
        // Col1: cell navigation link, FormID link, or plain text
        if (sub.CellNavigationFormId is > 0)
        {
            var cellLink = new HyperlinkButton
            {
                Content = new TextBlock
                {
                    Text = sub.Col1 ?? "",
                    Style = TextStyle("BodyTextBlockStyle"),
                    TextDecorations = TextDecorations.Underline,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 350
                },
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
                Margin = new Thickness(0, 1, 12, 1)
            };
            StripButtonChrome(cellLink);
            var capturedCellFormId = sub.CellNavigationFormId.Value;
            cellLink.Click += async (_, _) => await callbacks.NavigateToCellInWorldMap(capturedCellFormId);
            Grid.SetRow(cellLink, row);
            Grid.SetColumn(cellLink, 1);
            grid.Children.Add(cellLink);
        }
        else if (sub.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(sub.LinkedFormId.Value))
        {
            var col1Link = callbacks.CreateFormIdLink(sub.Col1 ?? "", sub.LinkedFormId.Value, 14, false);
            UseBodyText(col1Link, null);
            col1Link.Margin = new Thickness(0, 0, 12, 0);
            col1Link.MaxWidth = 350;
            Grid.SetRow(col1Link, row);
            Grid.SetColumn(col1Link, 1);
            grid.Children.Add(col1Link);
        }
        else if (!TryAddRecordAsset(grid, sub.Name, sub.Col1, row, 1, 1, callbacks))
        {
            var col1Text = new TextBlock
            {
                Text = sub.Col1 ?? "",
                Style = TextStyle("BodyTextBlockStyle"),
                Padding = new Thickness(0, 1, 12, 1),
                IsTextSelectionEnabled = true,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 350
            };
            Grid.SetRow(col1Text, row);
            Grid.SetColumn(col1Text, 1);
            grid.Children.Add(col1Text);
        }

        if (!TryAddRecordAsset(grid, sub.Name, sub.Col2, row, 2, 1, callbacks))
        {
            var col2Text = new TextBlock
            {
                Text = sub.Col2 ?? "",
                Style = TextStyle("BodyTextBlockStyle"),
                Padding = new Thickness(0, 1, 12, 1),
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(col2Text, row);
            Grid.SetColumn(col2Text, 2);
            grid.Children.Add(col2Text);
        }

        // Col3
        if (sub.Col3FormId is > 0 && callbacks.IsFormIdNavigable(sub.Col3FormId.Value))
        {
            var col3Link = callbacks.CreateFormIdLink(sub.Col3 ?? "", sub.Col3FormId.Value, 14, false);
            UseBodyText(col3Link, null);
            col3Link.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetRow(col3Link, row);
            Grid.SetColumn(col3Link, 3);
            grid.Children.Add(col3Link);
        }
        else if (!TryAddRecordAsset(grid, sub.Name, sub.Col3, row, 3, 1, callbacks))
        {
            var col3Text = new TextBlock
            {
                Text = sub.Col3 ?? "",
                Style = TextStyle("BodyTextBlockStyle"),
                Padding = new Thickness(0, 1, 12, 1),
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(col3Text, row);
            Grid.SetColumn(col3Text, 3);
            grid.Children.Add(col3Text);
        }

        // Col4
        if (sub.Col4CellNavigationFormId is > 0)
        {
            var cellLink = new HyperlinkButton
            {
                Content = new TextBlock
                {
                    Text = sub.Col4 ?? "",
                    Style = TextStyle("BodyTextBlockStyle"),
                    TextDecorations = TextDecorations.Underline,
                    TextWrapping = TextWrapping.Wrap
                },
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
                Margin = new Thickness(0, 0, 4, 0)
            };
            StripButtonChrome(cellLink);
            var capturedCellFormId = sub.Col4CellNavigationFormId.Value;
            cellLink.Click += async (_, _) => await callbacks.NavigateToCellInWorldMap(capturedCellFormId);
            Grid.SetRow(cellLink, row);
            Grid.SetColumn(cellLink, 4);
            grid.Children.Add(cellLink);
        }
        else if (sub.Col4FormId is > 0 && callbacks.IsFormIdNavigable(sub.Col4FormId.Value))
        {
            var col4Link = callbacks.CreateFormIdLink(sub.Col4 ?? "", sub.Col4FormId.Value, 14, false);
            UseBodyText(col4Link, null);
            col4Link.Margin = new Thickness(0, 0, 4, 0);
            Grid.SetRow(col4Link, row);
            Grid.SetColumn(col4Link, 4);
            grid.Children.Add(col4Link);
        }
        else if (!TryAddRecordAsset(grid, sub.Name, sub.Col4, row, 4, 1, callbacks))
        {
            var col4Text = new TextBlock
            {
                Text = sub.Col4 ?? "",
                Style = TextStyle("BodyTextBlockStyle"),
                Padding = new Thickness(0, 1, 4, 1),
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(col4Text, row);
            Grid.SetColumn(col4Text, 4);
            grid.Children.Add(col4Text);
        }
    }

    /// <summary>
    ///     A sub-item that is only a value and not code, drawn as at HEAD: Body; a value of several lines that no
    ///     producer marked as code (an NPC's FaceGen "Raw Hex", a list item's text) Caption in Consolas: fixed-width
    ///     data, no code block, in a 400 px scroller when its list is not open by default (N1).
    /// </summary>
    private static void AddValueOnlySubItem(Grid grid, EsmPropertyEntry sub, int row, EsmPropertyEntry parentProp)
    {
        var isMultiLine = sub.Value != null && sub.Value.Contains('\n');
        var valText = new TextBlock
        {
            Text = sub.Value,
            Style = TextStyle(isMultiLine ? "CaptionTextBlockStyle" : "BodyTextBlockStyle"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Padding = new Thickness(0, 1, 0, 1)
        };
        if (isMultiLine)
        {
            valText.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas");
        }

        FrameworkElement element = isMultiLine && !parentProp.IsExpandedByDefault
            ? new ScrollViewer
            {
                Content = valText,
                MaxHeight = 400,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            }
            : valText;
        Grid.SetRow(element, row);
        Grid.SetColumn(element, 1);
        Grid.SetColumnSpan(element, 4);
        grid.Children.Add(element);
    }

    /// <summary>
    ///     A sub-item that is code (a stage's result script, a script record's text or hex): a code block
    ///     (CodeBlockView; the plan's one cap: an inline script scrolls past 20 lines, a script record's own source is
    ///     whole) in the value columns, <see cref="CodeBlockPlan.Indent" /> right of its label. Its Copy is on the
    ///     label's row: the item before it when that one is named (AddCodeLabelSubItem), else the list's own row
    ///     (AddHeaderCopy). The block's name is its label ("Result Script", "Source Text").
    /// </summary>
    private static void AddCodeSubItem(
        Grid grid, List<EsmPropertyEntry> items, int index, int row, EsmPropertyEntry parentProp)
    {
        var sub = items[index];
        var plan = CodeBlockPlan.For(sub.Value, sub.CodeKind);
        var labelIndex = CodeBlockPlan.LabelIndex([.. items.Select(item => item.Name)], index);
        var label = labelIndex >= 0 ? items[labelIndex].Name : parentProp.Name;
        var block = CodeBlockView.Build(plan, label, RecordCodeBlockId, insideListRow: false);
        Grid.SetRow(block, row);
        Grid.SetColumn(block, 1);
        Grid.SetColumnSpan(block, 4);
        grid.Children.Add(block);
    }

    /// <summary>
    ///     The label row of a code item (N7): its name, then its summary ("Source (SCTX), 1 line") cut with an ellipsis
    ///     before the Copy button at the row's end; the whole summary is the text's tooltip and accessible name.
    /// </summary>
    private static void AddCodeLabelSubItem(Grid grid, EsmPropertyEntry sub, EsmPropertyEntry code, int row)
    {
        var subNameText = new TextBlock
        {
            Text = sub.Name,
            Style = TextStyle("AppSecondaryBodyTextStyle"),
            Padding = new Thickness(0, 1, 16, 1),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(subNameText, row);
        Grid.SetColumn(subNameText, 1);
        Grid.SetColumnSpan(subNameText, 2);
        grid.Children.Add(subNameText);

        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var summary = new TextBlock
        {
            Text = sub.Value,
            Style = TextStyle("BodyTextBlockStyle"),
            Padding = new Thickness(0, 1, 4, 1),
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(summary, sub.Value);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(summary, sub.Value);
        line.Children.Add(summary);
        var copy = CodeBlockView.BuildCopyButton(CodeBlockPlan.For(code.Value, code.CodeKind), sub.Name,
            RecordCodeBlockId);
        Grid.SetColumn(copy, 1);
        line.Children.Add(copy);
        Grid.SetRow(line, row);
        Grid.SetColumn(line, 3);
        Grid.SetColumnSpan(line, 2);
        grid.Children.Add(line);
    }

    private static void AddNameValueSubItem(Grid grid, EsmPropertyEntry sub, int row, Callbacks callbacks)
    {
        var subNameText = new TextBlock
        {
            Text = sub.Name,
            Style = TextStyle("AppSecondaryBodyTextStyle"),
            Padding = new Thickness(0, 1, 16, 1),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(subNameText, row);
        Grid.SetColumn(subNameText, 1);
        Grid.SetColumnSpan(subNameText, 2);
        grid.Children.Add(subNameText);

        if (sub.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(sub.LinkedFormId.Value))
        {
            var link = callbacks.CreateFormIdLink(sub.Value, sub.LinkedFormId.Value, 14, false);
            UseBodyText(link, sub.LinkTooltip);
            Grid.SetRow(link, row);
            Grid.SetColumn(link, 3);
            Grid.SetColumnSpan(link, 2);
            grid.Children.Add(link);
        }
        else if (sub.Swatch is { } swatch)
        {
            AddSwatchedSubItemValue(grid, sub.Value, swatch, sub.WidestValue, row);
        }
        else if (!TryAddRecordAsset(grid, sub.Name, sub.Value, row, 3, 2, callbacks))
        {
            AddSubItemValue(grid, sub.Value, row);
        }
    }

    /// <summary>A sub-item's value in the value column (columns 3 and 4), for a plain and for a linked item.</summary>
    private static void AddSubItemValue(Grid grid, string value, int row)
    {
        var valText = SubItemValueText(value);
        Grid.SetRow(valText, row);
        Grid.SetColumn(valText, 3);
        Grid.SetColumnSpan(valText, 2);
        grid.Children.Add(valText);
    }

    /// <summary>
    ///     A color value in the value column (WEATHER-PRES-1): its text, then the swatch of its stored red, green and
    ///     blue (EsmPropertyEntry.Swatch) to its right, named for UI Automation by the three numbers
    ///     (RgbSwatch.AccessibleNameKey). Two columns (*, Auto) in a left-aligned grid: the text column is as wide as
    ///     the widest value of the row's kind (<paramref name="widestValue" />, EsmPropertyEntry.WidestValue, held by a
    ///     PropertyWidthStrut beside the text), so every line's swatch sits at one place down the list
    ///     (WEATHER-ALIGN-1); the text still wraps when the panel is narrow (the strut then asks only for the room
    ///     there is), the swatch stays beside it, on the first line. With no widest value the column is the text's own
    ///     width, as before.
    /// </summary>
    private static void AddSwatchedSubItemValue(Grid grid, string value, RgbSwatch swatch, string? widestValue,
        int row)
    {
        var line = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(SubItemValueText(value));
        if (!string.IsNullOrEmpty(widestValue))
        {
            // In the text's column (0), measured in the text's own style and padding: the column is as wide as the
            // wider of the two, so a value wider than the measured widest moves only its own swatch.
            line.Children.Add(new PropertyWidthStrut(SubItemValueText(widestValue)));
        }

        var swatchView = new PropertyColorSwatch(swatch,
            Strings.GetFormat(RgbSwatch.AccessibleNameKey, swatch.R, swatch.G, swatch.B))
        {
            // Centered on the first Body line (20 epx, the text's top padding 1): (22 - 16) / 2 = 3.
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(4, 3, 4, 0)
        };
        Grid.SetColumn(swatchView, 1);
        line.Children.Add(swatchView);
        Grid.SetRow(line, row);
        Grid.SetColumn(line, 3);
        Grid.SetColumnSpan(line, 2);
        grid.Children.Add(line);
    }

    /// <summary>A sub-item's value text: Body, selectable, as every value of the list.</summary>
    private static TextBlock SubItemValueText(string value) => new()
    {
        Text = value,
        Style = TextStyle("BodyTextBlockStyle"),
        Padding = new Thickness(0, 1, 4, 1),
        IsTextSelectionEnabled = true
    };

    /// <summary>
    ///     A line group (EsmPropertyEntry.IsLineGroup; a weather color's times of day, WEATHER-PRES-1): each of its
    ///     lines a row of the list with its own band, by name and value, as a struct row's members are. After the
    ///     list's first item, the row the item took is a gap with no band (<see cref="LineGroupGap" />), so one group
    ///     stands apart from the item before it. A named group (a weather's NAM0 category, "Sky-Upper", "Fog", ...:
    ///     WeatherStructRows.ColorItems, WEATHER-LABELS-1) opens with its name as a heading line
    ///     (<see cref="AddLineGroupHeading" />); an unnamed one starts with its first line, as before. Returns the next
    ///     free row; the grid then has that many rows.
    /// </summary>
    private static int AddLineGroup(Grid grid, EsmPropertyEntry group, int row, List<Border> innerBands, Callbacks callbacks)
    {
        if (row > 0)
        {
            grid.RowDefinitions[row].Height = new GridLength(LineGroupGap);
            row++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        if (!string.IsNullOrEmpty(group.Name))
        {
            AddLineGroupHeading(grid, group.Name, row, innerBands);
            row++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var lines = group.SubItems!;
        for (var index = 0; index < lines.Count; index++)
        {
            if (index > 0)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            if (IsValueOnlyCode(lines[index]))
            {
                AddCodeSubItem(grid, lines, index, row++, group);
                continue;
            }

            if (lines[index].HeadingCount is { } count)
            {
                AddLineGroupHeading(grid, lines[index].Name, row++, innerBands, count);
                continue;
            }

            var band = new Border();
            Grid.SetRow(band, row);
            Grid.SetColumnSpan(band, 5);
            grid.Children.Add(band);
            innerBands.Add(band);
            if (index + 1 < lines.Count && IsValueOnlyCode(lines[index + 1]))
                AddCodeLabelSubItem(grid, lines[index], lines[index + 1], row);
            else
                AddNameValueSubItem(grid, lines[index], row, callbacks);
            row++;
        }

        return row;
    }

    /// <summary>
    ///     A line group's name as its first line (WEATHER-LABELS-1): banded as the group's lines, Body Strong across the
    ///     name and value columns, selectable, and a heading for UI Automation one level under the section headings
    ///     (AddCategoryHeader's Level3), so a screen reader can move from one category to the next.
    /// </summary>
    private static void AddLineGroupHeading(Grid grid, string name, int row, List<Border> innerBands, int? count = null)
    {
        var headingBand = new Border();
        Grid.SetRow(headingBand, row);
        Grid.SetColumnSpan(headingBand, 5);
        grid.Children.Add(headingBand);
        innerBands.Add(headingBand);
        var heading = new TextBlock
        {
            Text = name,
            Style = TextStyle("BodyStrongTextBlockStyle"),
            Padding = new Thickness(0, 1, 4, 1),
            IsTextSelectionEnabled = true
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading,
            Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level4);
        Grid.SetRow(heading, row);
        Grid.SetColumn(heading, 1);
        Grid.SetColumnSpan(heading, count.HasValue ? 3 : 4);
        grid.Children.Add(heading);
        if (count is { } number)
        {
            var countLabel = number.ToString("N0", CultureInfo.CurrentCulture);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(heading,
                Strings.GetFormat(PropertySectionLayout.HeadingNameKey(number), name, countLabel));
            var countText = new TextBlock
            {
                Text = countLabel,
                Style = TextStyle("AppSecondaryCaptionTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 8, 0)
            };
            Grid.SetRow(countText, row);
            Grid.SetColumn(countText, 4);
            grid.Children.Add(countText);
        }
    }

    /// <summary>
    ///     A FormID link of the panel in the type ramp's Body and the app's link color (the link factory draws it
    ///     fixed-width for the other panes that share it), with the link's stored text as its tooltip and HelpText
    ///     when the panel labels it by its target's name.
    /// </summary>
    private static void UseBodyText(HyperlinkButton link, string? tooltip)
    {
        if (link.Content is TextBlock text)
        {
            text.ClearValue(TextBlock.FontFamilyProperty);
            text.ClearValue(TextBlock.FontSizeProperty);
            // The app's link foreground (inherited from the HyperlinkButton, which follows its visual states and
            // High Contrast); the factory sets none, so this only guards against a local color.
            text.ClearValue(TextBlock.ForegroundProperty);
            text.Style = TextStyle("BodyTextBlockStyle");
        }

        if (!string.IsNullOrEmpty(tooltip))
        {
            ToolTipService.SetToolTip(link, tooltip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(link, tooltip);
        }
    }

    /// <summary>
    ///     A text style of the type ramp from the application's resources (BodyTextBlockStyle, ...), or App.xaml's
    ///     AppSecondary* style of a label, a count or an icon: a ThemeResource setter that follows the panel's own
    ///     theme, where a brush read here would be the system's (LIGHT-THEME-FIX).
    /// </summary>
    private static Style TextStyle(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Adds the active Records view's asset field when the stored value names an asset.</summary>
    private static bool TryAddRecordAsset(Grid grid, string? label, string? value, int row, int column, int span, Callbacks callbacks)
    {
        if (string.IsNullOrWhiteSpace(value) || callbacks.CreateAssetLink?.Invoke(label ?? "", value) is not { } link)
            return false;
        Grid.SetRow(link, row);
        Grid.SetColumn(link, column);
        Grid.SetColumnSpan(link, span);
        grid.Children.Add(link);
        return true;
    }

    /// <summary>Connects the property panel to instance-specific navigation and previews.</summary>
    internal sealed class Callbacks
    {
        public Func<string, string, FrameworkElement?>? CreateAssetLink { get; init; }
        /// <summary>Returns true if the given FormID can be navigated to in the browser.</summary>
        public required Func<uint, bool> IsFormIdNavigable { get; init; }

        /// <summary>Creates a HyperlinkButton styled as an underlined FormID link.</summary>
        public required Func<string, uint, int, bool, HyperlinkButton> CreateFormIdLink { get; init; }

        /// <summary>
        ///     Creates the link of a Papyrus script or fragment row (EsmPropertyEntry.ScriptLink), styled as a FormID
        ///     link, which opens the script in the Papyrus view; null where the panel opens none (the row then shows
        ///     its text, as before VMAD-PAPYRUS-LINK).
        /// </summary>
        public Func<string, PapyrusScriptLink, int, bool, HyperlinkButton>? CreateScriptLink { get; init; }

        /// <summary>Navigates to a cell in the world map (populates map, navigates, switches tab).</summary>
        public required Func<uint, Task> NavigateToCellInWorldMap { get; init; }

        /// <summary>
        ///     Opens a dialogue record in the Dialogue tab through the record navigation (NavigateToFormId), which
        ///     records where the link was clicked and pushes one history entry (P3-0's ruling S1).
        /// </summary>
        public required Action<uint> OpenInDialogue { get; init; }

        /// <summary>Shows the selected record's bytes in the Raw view (the Advanced area's Go to Offset).</summary>
        public required Action GoToRecordOffset { get; init; }
    }

    #region Record Breakdown Cards

    /// <summary>
    ///     Builds a themed category card (title + record label/count grid) for the record breakdown panel.
    /// </summary>
    internal static Border BuildCategoryCard(string title, (string Label, int Count)[] records)
    {
        var panel = new StackPanel { Spacing = 2 };

        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        for (var i = 0; i < records.Length; i++)
        {
            var (label, count) = records[i];
            if (count == 0) continue;

            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var row = grid.RowDefinitions.Count - 1;

            var labelText = new TextBlock
            {
                Text = label,
                FontSize = 12,
                Padding = new Thickness(0, 1, 8, 1)
            };
            Grid.SetRow(labelText, row);
            Grid.SetColumn(labelText, 0);
            grid.Children.Add(labelText);

            var countText = new TextBlock
            {
                Text = count.ToString("N0"),
                FontSize = 12,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(0, 1, 0, 1)
            };
            Grid.SetRow(countText, row);
            Grid.SetColumn(countText, 1);
            grid.Children.Add(countText);
        }

        panel.Children.Add(grid);

        return new Border
        {
            Child = panel,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(4),
            Background =
                (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"]
        };
    }

    /// <summary>
    ///     Builds a 3-column flowing grid with category cards distributed round-robin.
    /// </summary>
    internal static Grid BuildThreeColumnCardLayout((string Name, (string Label, int Count)[] Records)[] categories)
    {
        var columnsGrid = new Grid();
        columnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16, GridUnitType.Pixel) });
        columnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16, GridUnitType.Pixel) });
        columnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var columnPanels = new StackPanel[3];
        for (var c = 0; c < 3; c++)
        {
            columnPanels[c] = new StackPanel { Spacing = 12 };
            Grid.SetColumn(columnPanels[c], c * 2);
            columnsGrid.Children.Add(columnPanels[c]);
        }

        // Skip categories whose rows are all zero (BuildCategoryCard hides zero rows, so they would
        // otherwise render as an empty title-only card). Round-robin on rendered cards keeps columns balanced.
        var rendered = 0;
        foreach (var (name, records) in categories)
        {
            if (records.All(rec => rec.Count == 0)) continue;

            var card = BuildCategoryCard(name, records);
            columnPanels[rendered % 3].Children.Add(card);
            rendered++;
        }

        return columnsGrid;
    }

    #endregion

    #region UI Helpers (shared with SingleFileTab.Helpers.cs)

    /// <summary>
    ///     A section heading: its background, then its title in BodyStrong (a level 3 heading; the record title is
    ///     level 2). Both take no pointer, so a heading that folds its list passes every click to its expander. Returns
    ///     the title.
    /// </summary>
    private static TextBlock AddCategoryHeader(
        Grid grid, string category, int row, int columnSpan,
        Microsoft.UI.Xaml.Media.SolidColorBrush foregroundBrush)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var categoryBgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(foregroundBrush.Color)
        {
            Opacity = PropertyRowBanding.SectionHeaderOpacity
        };
        var categoryBg = new Border
        {
            Background = categoryBgBrush,
            IsHitTestVisible = false
        };
        Grid.SetRow(categoryBg, row);
        Grid.SetColumnSpan(categoryBg, columnSpan);
        grid.Children.Add(categoryBg);

        var categoryHeader = new TextBlock
        {
            Text = category,
            Style = TextStyle("BodyStrongTextBlockStyle"),
            Margin = new Thickness(8, 5, 0, 7),
            IsHitTestVisible = false
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(categoryHeader,
            Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        Grid.SetRow(categoryHeader, row);
        Grid.SetColumnSpan(categoryHeader, columnSpan);
        grid.Children.Add(categoryHeader);
        return categoryHeader;
    }

    /// <summary>The band behind one row: a Border whose fill the section's banding sets.</summary>
    private static Border AddRowBand(Grid grid, int row, int columnSpan)
    {
        var band = new Border();
        Grid.SetRow(band, row);
        Grid.SetColumnSpan(band, columnSpan);
        grid.Children.Add(band);
        return band;
    }

    /// <summary>The bands of one section: a row band (null for a heading's list) and its inner rows' bands.</summary>
    private sealed class SectionBands(Microsoft.UI.Xaml.Media.SolidColorBrush brush, TriggerListExpansion? triggers = null)
    {
        internal TriggerListExpansion? Triggers { get; } = triggers;
        internal TriggerLabelColumns? TriggerColumns { get; } = triggers is null ? null : new();

        private readonly List<BandEntry> _entries = [];

        private readonly Dictionary<Border, BandEntry> _nested = [];

        internal BandEntry Add(Border? rowBand, bool expanded, List<Border>? parentBands = null)
        {
            var entry = new BandEntry(rowBand) { IsExpanded = expanded };
            if (parentBands is not null && rowBand is not null)
            {
                parentBands.Add(rowBand);
                _nested.Add(rowBand, entry);
            }
            else
            {
                _entries.Add(entry);
            }

            return entry;
        }

        /// <summary>
        ///     Forgets the nested rows among <paramref name="rows" />, the bands of a page a paged list no longer
        ///     draws, and the rows nested in them in turn: their entries leave the banding, and an open trigger's
        ///     details leave the shared label width.
        /// </summary>
        internal void Forget(List<Border> rows)
        {
            foreach (var row in rows)
            {
                if (!_nested.Remove(row, out var entry))
                {
                    continue;
                }

                if (entry.Details?.Child is Grid details)
                {
                    TriggerColumns?.SetVisible(details, false);
                }

                Forget(entry.InnerBands);
            }
        }

        /// <summary>Applies the section's stripe sequence to the visible rows, including expanded items.</summary>
        internal void Apply()
        {
            var visible = _entries.Select(VisibleRows).ToList();
            var plan = PropertyRowBanding.Plan(_entries
                .Select((entry, i) => new BandItem(entry.RowBand != null, visible[i].Count)).ToList());
            for (var i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].RowBand is { } rowBand)
                {
                    rowBand.Background = plan[i].OwnRowShaded ? brush : null;
                }

                var inner = visible[i];
                for (var k = 0; k < inner.Count; k++)
                {
                    inner[k].Background = PropertyRowBanding.IsShaded(plan[i].FirstInnerOrdinal + k) ? brush : null;
                }
            }
        }

        private List<Border> VisibleRows(BandEntry entry)
        {
            if (!entry.IsExpanded)
            {
                return [];
            }

            if (_nested.Count == 0)
            {
                return entry.InnerBands;
            }

            var visible = new List<Border>();
            foreach (var row in entry.InnerBands)
            {
                visible.Add(row);
                if (_nested.TryGetValue(row, out var nested) && nested.IsExpanded)
                {
                    visible.AddRange(VisibleRows(nested));
                }
            }

            return visible;
        }
    }

    /// <summary>One section item's bands and whether its inner rows show.</summary>
    private sealed class BandEntry(Border? rowBand)
    {
        internal Border? RowBand { get; } = rowBand;
        internal List<Border> InnerBands { get; } = [];
        internal bool IsExpanded { get; set; }

        /// <summary>The container of a nested row's inner rows (AddExpandableRow); null for a heading's list.</summary>
        internal Border? Details { get; set; }
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush CreateAlternatingRowBrush()
    {
        var foregroundBrush = (Microsoft.UI.Xaml.Media.SolidColorBrush)
            Application.Current.Resources["TextFillColorPrimaryBrush"];
        return new Microsoft.UI.Xaml.Media.SolidColorBrush(foregroundBrush.Color)
        {
            Opacity = PropertyRowBanding.RowBandOpacity
        };
    }

    /// <summary>
    ///     Strips button chrome from a HyperlinkButton so it renders as an inline text link.
    /// </summary>
    private static void StripButtonChrome(HyperlinkButton link)
    {
        link.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        link.BorderThickness = new Thickness(0);
        link.MinWidth = 0;
        link.MinHeight = 0;
    }

    #endregion
}

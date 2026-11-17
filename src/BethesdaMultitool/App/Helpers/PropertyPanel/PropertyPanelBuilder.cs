using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.Text;
using BethesdaMultitool.Core.EsmView;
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
    ///     Hard cap on rendered sub-rows. The detail grid is not virtualized, so a record placed
    ///     thousands of times would freeze the UI building every row on expand; we render the first N and
    ///     state the remainder in a footer (no silent truncation).
    /// </summary>
    private const int MaxRenderedSubItems = 1000;

    /// <summary>
    ///     The left column of an expandable row's inner rows: column 0 (18) plus the 18 the list's container used to
    ///     take as its margin, so the inner rows stay where they were.
    /// </summary>
    private const double InnerIndent = 36;

    /// <summary>The left column of a heading's list: its items align with the section's names (column 1).</summary>
    private const double HeadingIndent = 18;

    /// <summary>
    ///     Builds the main property panel Grid from a list of property entries.
    /// </summary>
    internal static Grid BuildGrid(List<EsmPropertyEntry> properties, Callbacks callbacks)
    {
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // icon
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // name
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // value col1
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // value col2
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition
            { Width = new GridLength(1, GridUnitType.Star) }); // value col3

        var currentRow = 0;

        var foregroundBrush = (Microsoft.UI.Xaml.Media.SolidColorBrush)
            Application.Current.Resources["TextFillColorPrimaryBrush"];
        var altRowBrush = CreateAlternatingRowBrush();

        foreach (var section in PropertySectionLayout.Build(properties))
        {
            var bands = new SectionBands(altRowBrush);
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

        return mainGrid;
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
        headingText.Margin = new Thickness(22, 5, 0, 7);
        var expansion = new PropertyRowExpansion(list.IsExpandedByDefault);
        var itemCount = list.SubItems!.Count;
        var count = itemCount.ToString("N0", CultureInfo.CurrentCulture);
        var glyph = new TextBlock
        {
            Text = expansion.Glyph,
            FontSize = 10,
            Width = 18,
            Padding = new Thickness(4, 6, 0, 0),
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            IsHitTestVisible = false
        };
        Grid.SetRow(glyph, headingRow);
        Grid.SetColumn(glyph, 0);
        mainGrid.Children.Add(glyph);
        var countText = new TextBlock
        {
            Text = count,
            FontSize = 12,
            Margin = new Thickness(0, 6, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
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
                ? BuildSubItemsGrid(list, callbacks, HeadingIndent, bandEntry.InnerBands)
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
                    itemsContainer.Child = BuildSubItemsGrid(list, callbacks, HeadingIndent, bandEntry.InnerBands);
                }

                itemsContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                glyph.Text = expansion.Glyph;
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

    private static void AddExpandableRow(
        Grid mainGrid, EsmPropertyEntry prop, ref int currentRow, SectionBands bands, Callbacks callbacks)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var bandEntry = bands.Add(AddRowBand(mainGrid, currentRow, 5), prop.IsExpandedByDefault);
        var headerRow = currentRow;
        var expansion = new PropertyRowExpansion(prop.IsExpandedByDefault);

        // The three texts take no pointer: the PropertyRowExpander behind them (added below) receives every
        // click on the row, the keyboard focus and the UI Automation expand and collapse.
        var expandIcon = new TextBlock
        {
            Text = expansion.Glyph,
            FontSize = 10,
            Width = 18,
            Padding = new Thickness(4, 3, 0, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground =
                (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            IsHitTestVisible = false
        };
        Grid.SetRow(expandIcon, currentRow);
        Grid.SetColumn(expandIcon, 0);
        mainGrid.Children.Add(expandIcon);

        var nameText = new TextBlock
        {
            Text = prop.Name,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(0, 3, 16, 2),
            IsHitTestVisible = false
        };
        Grid.SetRow(nameText, currentRow);
        Grid.SetColumn(nameText, 1);
        mainGrid.Children.Add(nameText);

        var countText = new TextBlock
        {
            Text = prop.Value,
            FontSize = 12,
            Padding = new Thickness(0, 3, 4, 2),
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            Foreground =
                (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            IsHitTestVisible = false
        };
        Grid.SetRow(countText, currentRow);
        Grid.SetColumn(countText, 2);
        Grid.SetColumnSpan(countText, 3);
        mainGrid.Children.Add(countText);

        currentRow++;

        // Lazy sub-items: build the rows only when the section is first expanded (default-expanded
        // sections build now). A record placed thousands of times (e.g. WastelandShrub01 → 18k REFRs)
        // would otherwise materialize every row on SELECT and hang the UI thread populating a
        // non-virtualized grid; deferring (+ the row cap in BuildSubItemsGrid) keeps selection instant.
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var subItemsContainer = new Border
        {
            // Bottom margin keeps the last list item from butting against the next category header's
            // colored background — sub-items only contribute 1px bottom padding versus 2px for simple rows.
            // The container spans the whole row so the inner rows' bands do; InnerIndent keeps their texts in place.
            Margin = new Thickness(0, 0, 0, 4),
            Visibility = prop.IsExpandedByDefault ? Visibility.Visible : Visibility.Collapsed,
            Child = prop.IsExpandedByDefault
                ? BuildSubItemsGrid(prop, callbacks, InnerIndent, bandEntry.InnerBands)
                : null
        };
        Grid.SetRow(subItemsContainer, currentRow);
        Grid.SetColumn(subItemsContainer, 0);
        Grid.SetColumnSpan(subItemsContainer, 5);
        mainGrid.Children.Add(subItemsContainer);
        currentRow++;

        // One expander per row, behind its texts and above its alternating background: the Button's Click (a
        // mouse click anywhere on the row, Enter or Space) and the peer's Expand and Collapse all come here.
        // Sub-items are built on the first expansion of a row that started collapsed.
        var expander = new PropertyRowExpander(expansion,
            PropertyRowExpansion.AccessibleName(prop.Name, prop.Value),
            (expanded, buildContent) =>
            {
                if (buildContent)
                {
                    subItemsContainer.Child = BuildSubItemsGrid(prop, callbacks, InnerIndent, bandEntry.InnerBands);
                }

                subItemsContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
                expandIcon.Text = expansion.Glyph;
                bandEntry.IsExpanded = expanded;
                bands.Apply();
            });
        Grid.SetRow(expander, headerRow);
        Grid.SetColumn(expander, 0);
        Grid.SetColumnSpan(expander, 5);
        mainGrid.Children.Insert(mainGrid.Children.IndexOf(expandIcon), expander);
    }

    private static void AddSimpleRow(
        Grid mainGrid, EsmPropertyEntry prop, ref int currentRow, SectionBands bands, Callbacks callbacks)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bands.Add(AddRowBand(mainGrid, currentRow, 5), false);

        var spacer = new TextBlock { Width = 18, Padding = new Thickness(4, 3, 0, 2) };
        Grid.SetRow(spacer, currentRow);
        Grid.SetColumn(spacer, 0);
        mainGrid.Children.Add(spacer);

        var nameText = new TextBlock
        {
            Text = prop.Name,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(0, 3, 16, 2),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(nameText, currentRow);
        Grid.SetColumn(nameText, 1);
        mainGrid.Children.Add(nameText);

        if (prop.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(prop.LinkedFormId.Value))
        {
            var link = callbacks.CreateFormIdLink(prop.Value, prop.LinkedFormId.Value, 12, true);
            link.Margin = new Thickness(0, 2, 4, 2);
            Grid.SetRow(link, currentRow);
            Grid.SetColumn(link, 2);
            Grid.SetColumnSpan(link, 3);
            mainGrid.Children.Add(link);
        }
        else
        {
            var valueText = new TextBlock
            {
                Text = prop.Value,
                FontSize = 12,
                Padding = new Thickness(0, 3, 4, 2),
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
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

    private static Grid BuildSubItemsGrid(
        EsmPropertyEntry prop, Callbacks callbacks, double indent, List<Border> innerBands)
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

        var items = prop.SubItems!;
        var renderCount = Math.Min(items.Count, MaxRenderedSubItems);
        var subRow = 0;
        for (var subIndex = 0; subIndex < renderCount; subIndex++)
        {
            var sub = items[subIndex];
            subItemsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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
                AddValueOnlySubItem(subItemsGrid, sub, subRow, prop);
            }
            else if (sub.LinkedFormId is > 0 && callbacks.IsFormIdNavigable(sub.LinkedFormId.Value))
            {
                var link = callbacks.CreateFormIdLink(sub.Name ?? "", sub.LinkedFormId.Value, 11, true);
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
            else
            {
                AddNameValueSubItem(subItemsGrid, sub, subRow);
            }

            subRow++;
        }

        if (items.Count > renderCount)
        {
            subItemsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // The footer is a row the reader sees: it takes a band and its place in the section's alternation.
            var footerBand = new Border();
            Grid.SetRow(footerBand, subRow);
            Grid.SetColumnSpan(footerBand, 5);
            subItemsGrid.Children.Add(footerBand);
            innerBands.Add(footerBand);
            var moreText = new TextBlock
            {
                Text = $"… and {items.Count - renderCount:N0} more (showing first {renderCount:N0})",
                FontSize = 11,
                FontStyle = Windows.UI.Text.FontStyle.Italic,
                Padding = new Thickness(0, 2, 4, 1),
                Foreground = (Microsoft.UI.Xaml.Media.Brush)
                    Application.Current.Resources["TextFillColorSecondaryBrush"]
            };
            Grid.SetRow(moreText, subRow);
            Grid.SetColumn(moreText, 1);
            Grid.SetColumnSpan(moreText, 4);
            subItemsGrid.Children.Add(moreText);
        }

        return subItemsGrid;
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
                    FontSize = 11,
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    TextDecorations = TextDecorations.Underline,
                    Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.CornflowerBlue),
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
            var col1Link = callbacks.CreateFormIdLink(sub.Col1 ?? "", sub.LinkedFormId.Value, 11, true);
            col1Link.Margin = new Thickness(0, 0, 12, 0);
            col1Link.MaxWidth = 350;
            Grid.SetRow(col1Link, row);
            Grid.SetColumn(col1Link, 1);
            grid.Children.Add(col1Link);
        }
        else
        {
            var col1Text = new TextBlock
            {
                Text = sub.Col1 ?? "",
                FontSize = 11,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                Padding = new Thickness(0, 1, 12, 1),
                IsTextSelectionEnabled = true,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 350
            };
            Grid.SetRow(col1Text, row);
            Grid.SetColumn(col1Text, 1);
            grid.Children.Add(col1Text);
        }

        var col2Text = new TextBlock
        {
            Text = sub.Col2 ?? "",
            FontSize = 11,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            Padding = new Thickness(0, 1, 12, 1),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(col2Text, row);
        Grid.SetColumn(col2Text, 2);
        grid.Children.Add(col2Text);

        // Col3
        if (sub.Col3FormId is > 0 && callbacks.IsFormIdNavigable(sub.Col3FormId.Value))
        {
            var col3Link = callbacks.CreateFormIdLink(sub.Col3 ?? "", sub.Col3FormId.Value, 11, true);
            col3Link.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetRow(col3Link, row);
            Grid.SetColumn(col3Link, 3);
            grid.Children.Add(col3Link);
        }
        else
        {
            var col3Text = new TextBlock
            {
                Text = sub.Col3 ?? "",
                FontSize = 11,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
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
                    FontSize = 11,
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    TextDecorations = TextDecorations.Underline,
                    Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.CornflowerBlue),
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
            var col4Link = callbacks.CreateFormIdLink(sub.Col4 ?? "", sub.Col4FormId.Value, 11, true);
            col4Link.Margin = new Thickness(0, 0, 4, 0);
            Grid.SetRow(col4Link, row);
            Grid.SetColumn(col4Link, 4);
            grid.Children.Add(col4Link);
        }
        else
        {
            var col4Text = new TextBlock
            {
                Text = sub.Col4 ?? "",
                FontSize = 11,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                Padding = new Thickness(0, 1, 4, 1),
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(col4Text, row);
            Grid.SetColumn(col4Text, 4);
            grid.Children.Add(col4Text);
        }
    }

    private static void AddValueOnlySubItem(
        Grid grid, EsmPropertyEntry sub, int row, EsmPropertyEntry parentProp)
    {
        var valText = new TextBlock
        {
            Text = sub.Value,
            FontSize = 11,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Padding = new Thickness(0, 1, 0, 1)
        };

        FrameworkElement element;
        if (sub.Value != null && sub.Value.Contains('\n') && !parentProp.IsExpandedByDefault)
        {
            element = new ScrollViewer
            {
                Content = valText,
                MaxHeight = 400,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
        }
        else
        {
            element = valText;
        }

        Grid.SetRow(element, row);
        Grid.SetColumn(element, 1);
        Grid.SetColumnSpan(element, 4);
        grid.Children.Add(element);
    }

    private static void AddNameValueSubItem(Grid grid, EsmPropertyEntry sub, int row)
    {
        var subNameText = new TextBlock
        {
            Text = sub.Name,
            FontSize = 11,
            Padding = new Thickness(0, 1, 16, 1),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(subNameText, row);
        Grid.SetColumn(subNameText, 1);
        Grid.SetColumnSpan(subNameText, 2);
        grid.Children.Add(subNameText);

        AddSubItemValue(grid, sub.Value, row);
    }

    /// <summary>A sub-item's value in the value column (columns 3 and 4), for a plain and for a linked item.</summary>
    private static void AddSubItemValue(Grid grid, string value, int row)
    {
        var valText = new TextBlock
        {
            Text = value,
            FontSize = 11,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            Padding = new Thickness(0, 1, 4, 1),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(valText, row);
        Grid.SetColumn(valText, 3);
        Grid.SetColumnSpan(valText, 2);
        grid.Children.Add(valText);
    }

    /// <summary>
    ///     Callbacks that connect the property panel to instance-specific navigation features.
    /// </summary>
    internal sealed class Callbacks
    {
        /// <summary>Returns true if the given FormID can be navigated to in the browser.</summary>
        public required Func<uint, bool> IsFormIdNavigable { get; init; }

        /// <summary>Creates a HyperlinkButton styled as an underlined FormID link.</summary>
        public required Func<string, uint, int, bool, HyperlinkButton> CreateFormIdLink { get; init; }

        /// <summary>Navigates to a cell in the world map (populates map, navigates, switches tab).</summary>
        public required Func<uint, Task> NavigateToCellInWorldMap { get; init; }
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
    ///     A section heading: its background, then its title (a level 3 heading; the record title is level 2). Both
    ///     take no pointer, so a heading that folds its list passes every click to its expander. Returns the title.
    /// </summary>
    private static TextBlock AddCategoryHeader(
        Grid grid, string category, int row, int columnSpan,
        Microsoft.UI.Xaml.Media.SolidColorBrush foregroundBrush)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var categoryBgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(foregroundBrush.Color) { Opacity = 0.12 };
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
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground =
                (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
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
    private sealed class SectionBands(Microsoft.UI.Xaml.Media.SolidColorBrush brush)
    {
        private readonly List<BandEntry> _entries = [];

        internal BandEntry Add(Border? rowBand, bool expanded)
        {
            var entry = new BandEntry(rowBand) { IsExpanded = expanded };
            _entries.Add(entry);
            return entry;
        }

        /// <summary>Fills every band of the section from PropertyRowBanding's plan of what shows now.</summary>
        internal void Apply()
        {
            var plan = PropertyRowBanding.Plan(_entries
                .Select(entry => new BandItem(entry.RowBand != null, entry.VisibleInnerRows)).ToList());
            for (var i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].RowBand is { } rowBand)
                {
                    rowBand.Background = plan[i].OwnRowShaded ? brush : null;
                }

                var inner = _entries[i].InnerBands;
                for (var k = 0; k < inner.Count; k++)
                {
                    inner[k].Background = PropertyRowBanding.IsShaded(plan[i].FirstInnerOrdinal + k) ? brush : null;
                }
            }
        }
    }

    /// <summary>One section item's bands and whether its inner rows show.</summary>
    private sealed class BandEntry(Border? rowBand)
    {
        internal Border? RowBand { get; } = rowBand;
        internal List<Border> InnerBands { get; } = [];
        internal bool IsExpanded { get; set; }
        internal int VisibleInnerRows => IsExpanded ? InnerBands.Count : 0;
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush CreateAlternatingRowBrush()
    {
        var foregroundBrush = (Microsoft.UI.Xaml.Media.SolidColorBrush)
            Application.Current.Resources["TextFillColorPrimaryBrush"];
        return new Microsoft.UI.Xaml.Media.SolidColorBrush(foregroundBrush.Color) { Opacity = 0.05 };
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

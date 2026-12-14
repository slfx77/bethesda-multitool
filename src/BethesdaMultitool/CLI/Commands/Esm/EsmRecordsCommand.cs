using System.Collections.ObjectModel;
using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Recovery;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Esm;

/// <summary>
///     <c>esm records</c>: Explore &gt; Data &gt; Records of one file, built by the app's own code
///     (<see cref="EsmBrowserTreeBuilder" />: the same categories, types and rows in the app's order, with the words
///     each row shows), and for each record asked for its panel (the rows after PanelRowRules.MoveHeaderFacts, in
///     PropertySectionLayout's sections) and which of its buttons show. One file is read: no load order is merged and
///     the Saves category (the app's, from My Games) is not read.
/// </summary>
internal static class EsmRecordsCommand
{
    /// <summary>The value of a button whose rule needs app state the command does not build (View in Layouts).</summary>
    internal const string NotComputed = "not computed";

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Creates the records command, which writes JSON (or plain text) to stdout or a new file.</summary>
    internal static Command Create()
    {
        var command = new Command("records", CliText.Get("Cli_EsmRecordsCommand_Create_command_Help"));
        var input = new Argument<string>("file") { Description = CliText.Get("Cli_EsmRecordsCommand_Create_input_Help") };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_EsmRecordsCommand_Create_json_Help") };
        var output = new Option<string?>("-o", "--output")
        {
            Description = CliText.Get("Cli_EsmRecordsCommand_Create_output_Help")
        };
        var record = new Option<string[]>("--record")
        {
            Description = CliText.Get("Cli_EsmRecordsCommand_Create_record_Help")
        };
        var rows = new Option<int?>("--rows") { Description = CliText.Get("Cli_EsmRecordsCommand_Create_rows_Help") };
        command.Arguments.Add(input);
        command.Options.Add(json);
        command.Options.Add(output);
        command.Options.Add(record);
        command.Options.Add(rows);
        command.SetAction(async (parse, cancellationToken) =>
        {
            Logger.SetOutput(Console.Error);
            try
            {
                var limit = parse.GetValue(rows);
                if (limit < 0)
                {
                    throw new ArgumentException(CliText.Get("Cli_EsmRecords_RowsNegative"));
                }

                var outputPath = parse.GetValue(output);
                if (outputPath != null && File.Exists(outputPath))
                {
                    throw new IOException(CliText.Format("Cli_EsmRecords_OutputExists", outputPath));
                }

                // The resolver's lines (a found install, an error) go to stderr: stdout carries the document only.
                var errors = AnsiConsole.Create(new AnsiConsoleSettings
                {
                    Out = new AnsiConsoleOutput(Console.Error)
                });
                if (CliHelpers.ResolveAnalysisInputOn(parse.GetValue(input)!, out var analysisPath, errors,
                        cancellationToken) is not { } fileType)
                {
                    return 1;
                }

                using var loaded = await SemanticFileLoader.LoadAsync(analysisPath, new SemanticFileLoadOptions
                {
                    FileType = fileType,
                    // A dump's Recoverable Gaps category, found as the app finds it (discovery only).
                    GapRecovery = fileType == AnalysisFileType.Minidump
                        ? DmpGapRecoveryOptions.DiscoverOnly
                        : DmpGapRecoveryOptions.Disabled
                }, cancellationToken);
                var view = RecordsView.Build(loaded, cancellationToken);
                var selected = Select(view, parse.GetValue(record) ?? []);
                using var document = new MemoryStream();
                if (parse.GetValue(json))
                {
                    WriteJson(document, view, selected, limit);
                }
                else
                {
                    WriteText(document, view, selected, limit);
                }

                WriteOutput(document, outputPath);
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception exception)
            {
                await Console.Error.WriteLineAsync(exception.Message);
                return 1;
            }
        });
        return command;
    }

    /// <summary>
    ///     Finds each queried record in the tree: "0x" and hex digits name a FormID; any other text is an editor ID
    ///     (case ignored), else, when it is hex digits, a FormID. Every row that matches is returned (a record can be
    ///     listed under more than one type); a query no row matches is an error.
    /// </summary>
    internal static IReadOnlyList<SelectedRecord> Select(RecordsView view, IReadOnlyList<string> queries)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(queries);
        var selected = new List<SelectedRecord>();
        foreach (var query in queries)
        {
            var text = query.Trim();
            var isFormIdText = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            var formId = TryParseFormId(isFormIdText ? text[2..] : text);
            var matches = isFormIdText
                ? Matches(view, node => formId is { } id && FormIdOf(node) == id)
                : Matches(view, node => string.Equals(node.EditorId, text, StringComparison.OrdinalIgnoreCase));
            if (matches.Count == 0 && !isFormIdText && formId is { } hexId)
            {
                matches = Matches(view, node => FormIdOf(node) == hexId);
            }

            if (matches.Count == 0)
            {
                throw new InvalidOperationException(CliText.Format("Cli_EsmRecords_RecordNotFound", query));
            }

            selected.AddRange(matches.Select(match => match with { Query = query }));
        }

        return selected;
    }

    private static List<SelectedRecord> Matches(RecordsView view, Func<EsmBrowserNode, bool> predicate)
    {
        var matches = new List<SelectedRecord>();
        foreach (var category in view.Tree)
        {
            foreach (var type in category.Children)
            {
                matches.AddRange(type.Children.Where(predicate)
                    .Select(node => new SelectedRecord("", category.DisplayName, type.DisplayName, node)));
            }
        }

        return matches;
    }

    private static uint? FormIdOf(EsmBrowserNode node) => TryParseFormId(
        node.FormIdHex is { } hex && hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hex[2..] : null);

    private static uint? TryParseFormId(string? hex) =>
        hex is { Length: > 0 and <= 8 } &&
        uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    /// <summary>The panel of one record row as the app fills it: header, sections and buttons.</summary>
    internal static RecordPanel Panel(RecordsView view, EsmBrowserNode node)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(node);
        var data = node.DataObject;
        var kind = RecordNamesGame.KindOf(EsmBrowserTreeBuilder.RecordSignatureOf(data), view.Records);
        var kindLine = PanelRowRules.KindLine(kind, node.EditorId, node.DisplayName, view.Words);
        var rows = PanelRowRules.MoveHeaderFacts(node.Properties, node.DisplayName, node.EditorId);
        string? questMode = null;
        if (DaggerfallQuestAssetLocator.QuestNameOf(data) is not null)
        {
            questMode = "daggerfallQuestPage";
        }
        else if (QuestSummaryBuilder.TrySource(data, view.Records.Game, view.Resolver) is { } source &&
                 QuestSummaryBuilder.Offers(source))
        {
            questMode = "questSummary";
        }
        return new RecordPanel(node.DisplayName, kindLine, PropertySectionLayout.Build(rows),
            data is WorldspaceRecord,
            view.Placements.ContainsKey(EsmBrowserTreeBuilder.WorldRecordId(node)),
            data is NpcRecord && view.HasEsmRecords,
            questMode);
    }

    #region JSON

    private static void WriteJson(Stream stream, RecordsView view, IReadOnlyList<SelectedRecord> selected, int? limit)
    {
        using var writer = new Utf8JsonWriter(stream, JsonOptions);
        writer.WriteStartObject();
        writer.WriteString("source", view.SourcePath);
        writer.WriteString("fileType", view.FileType.ToString());
        writer.WriteString("game", view.Records.Game.ToString());
        writer.WriteString("language", view.Words.Culture.Name);
        writer.WriteString("loadOrder", "not merged");
        writer.WriteString("saves", "not read");
        if (limit is { } rowsPerType)
        {
            writer.WriteNumber("rowsPerType", rowsPerType);
        }

        writer.WriteStartArray("tree");
        foreach (var category in view.Tree)
        {
            WriteNode(writer, category, limit);
        }

        writer.WriteEndArray();
        if (selected.Count > 0)
        {
            writer.WriteStartArray("records");
            foreach (var record in selected)
            {
                WriteRecord(writer, record, Panel(view, record.Node));
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static void WriteNode(Utf8JsonWriter writer, EsmBrowserNode node, int? limit)
    {
        writer.WriteStartObject();
        writer.WriteString("type", node.NodeType);
        writer.WriteString("label", node.DisplayName);
        WriteOptional(writer, "detail", node.Detail);
        WriteOptional(writer, "spokenDetail", node.SpokenDetail);
        if (node.Count is { } count)
        {
            writer.WriteNumber("count", count);
        }

        WriteOptional(writer, "countText", node.CountText);
        WriteOptional(writer, "countWords", node.CountWords);
        WriteOptional(writer, "typeTooltip", node.TypeTooltip);
        if (node.IconGlyph is { } glyph)
        {
            // A category's icon is RecordTreeGlyphs' entry for its name; types and records draw none (R2-4).
            writer.WriteStartObject("icon");
            writer.WriteString("key", node.DisplayName);
            writer.WriteString("glyph", CodePoints(glyph));
            writer.WriteEndObject();
        }

        WriteOptional(writer, "formId", node.FormIdHex);
        WriteOptional(writer, "editorId", node.EditorId);
        writer.WriteString("accessibleName", node.ToString());
        var children = node.Children;
        if (children.Count > 0)
        {
            var shown = node.NodeType == "RecordType" && limit is { } rowsPerType
                ? Math.Min(rowsPerType, children.Count)
                : children.Count;
            writer.WriteStartArray("children");
            for (var i = 0; i < shown; i++)
            {
                WriteNode(writer, children[i], limit);
            }

            writer.WriteEndArray();
            if (shown < children.Count)
            {
                writer.WriteNumber("rowsOmitted", children.Count - shown);
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteRecord(Utf8JsonWriter writer, SelectedRecord record, RecordPanel panel)
    {
        writer.WriteStartObject();
        writer.WriteString("query", record.Query);
        writer.WriteStartArray("path");
        writer.WriteStringValue(record.Category);
        writer.WriteStringValue(record.Type);
        writer.WriteEndArray();
        WriteOptional(writer, "formId", record.Node.FormIdHex);
        WriteOptional(writer, "editorId", record.Node.EditorId);
        writer.WriteStartObject("header");
        writer.WriteString("title", panel.Title);
        WriteOptional(writer, "kindLine", panel.KindLine);
        writer.WriteEndObject();
        writer.WriteStartArray("sections");
        foreach (var section in panel.Sections)
        {
            writer.WriteStartObject();
            if (section.Title is { } title)
            {
                writer.WriteString("title", title);
            }
            else
            {
                writer.WriteNull("title");
            }

            writer.WriteBoolean("advanced", section.IsAdvanced);
            if (section.HeadingList is { } heading)
            {
                writer.WritePropertyName("headingList");
                WriteRow(writer, heading, section.Title);
            }

            writer.WriteStartArray("rows");
            foreach (var row in section.Rows)
            {
                WriteRow(writer, row, section.Title);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartObject("buttons");
        writer.WriteBoolean("viewWorldspace", panel.ViewWorldspace);
        writer.WriteBoolean("viewInWorld", panel.ViewInWorld);
        writer.WriteBoolean("viewNpc", panel.ViewNpc);
        writer.WriteString("viewLayout", NotComputed);
        if (panel.QuestMode is { } mode)
        {
            writer.WriteString("questMode", mode);
        }
        else
        {
            writer.WriteNull("questMode");
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteRow(Utf8JsonWriter writer, EsmPropertyEntry row, string? sectionTitle)
    {
        writer.WriteStartObject();
        writer.WriteString("name", row.Name);
        writer.WriteString("value", row.Value);
        WriteOptional(writer, "category", row.Category);
        WriteFlag(writer, "advanced", row.IsAdvanced);
        WriteFlag(writer, "expandable", row.IsExpandable);
        WriteFlag(writer, "expandedByDefault", row.IsExpandedByDefault);
        WriteFlag(writer, "repeatsHeading", PropertySectionLayout.RepeatsHeading(row, sectionTitle));
        WriteFlag(writer, "lineGroup", row.IsLineGroup);
        if (row.TotalCount is { } total)
        {
            writer.WriteNumber("totalCount", total);
        }

        if (row.HeadingCount is { } headingCount)
        {
            writer.WriteNumber("headingCount", headingCount);
        }

        WriteOptional(writer, "col1", row.Col1);
        WriteOptional(writer, "col2", row.Col2);
        WriteOptional(writer, "col3", row.Col3);
        WriteOptional(writer, "col4", row.Col4);
        WriteOptional(writer, "widestValue", row.WidestValue);
        WriteLinks(writer, row);
        if (row.IsCode || row.CodeText is not null)
        {
            writer.WriteStartObject("code");
            WriteOptional(writer, "text", row.CodeText);
            WriteOptional(writer, "meaning", row.CodeMeaning);
            writer.WriteString("kind", row.CodeKind.ToString());
            writer.WriteEndObject();
        }

        if (row.Swatch is { } swatch)
        {
            writer.WriteStartObject("swatch");
            writer.WriteNumber("r", swatch.R);
            writer.WriteNumber("g", swatch.G);
            writer.WriteNumber("b", swatch.B);
            writer.WriteEndObject();
        }

        if (row.SubItems is { Count: > 0 } items)
        {
            writer.WriteStartArray("subItems");
            foreach (var item in items)
            {
                WriteRow(writer, item, null);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Where a row links: the record its value names and each column's own target, as the panel follows them.</summary>
    private static void WriteLinks(Utf8JsonWriter writer, EsmPropertyEntry row)
    {
        if (row.LinkedFormId is null && row.Col3FormId is null && row.Col4FormId is null &&
            row.Col4CellNavigationFormId is null && row.CellNavigationFormId is null &&
            row.PlacedReferenceFormId is null && row.ScriptLink is null && !row.OpensInDialogue &&
            row.LinkTooltip is null)
        {
            return;
        }

        writer.WriteStartObject("link");
        WriteFormId(writer, "formId", row.LinkedFormId);
        WriteFormId(writer, "col3FormId", row.Col3FormId);
        WriteFormId(writer, "col4FormId", row.Col4FormId);
        WriteFormId(writer, "col4Cell", row.Col4CellNavigationFormId);
        WriteFormId(writer, "cell", row.CellNavigationFormId);
        WriteFormId(writer, "placedReference", row.PlacedReferenceFormId);
        if (row.ScriptLink is { } script)
        {
            writer.WriteStartObject("script");
            writer.WriteString("script", script.ScriptName);
            WriteOptional(writer, "function", script.FunctionName);
            writer.WriteEndObject();
        }

        WriteFlag(writer, "opensInDialogue", row.OpensInDialogue);
        WriteOptional(writer, "tooltip", row.LinkTooltip);
        writer.WriteEndObject();
    }

    private static void WriteFormId(Utf8JsonWriter writer, string name, uint? formId)
    {
        if (formId is { } id)
        {
            writer.WriteString(name, FormIdText(id));
        }
    }

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteFlag(Utf8JsonWriter writer, string name, bool value)
    {
        if (value)
        {
            writer.WriteBoolean(name, true);
        }
    }

    #endregion

    #region Text

    private static void WriteText(Stream stream, RecordsView view, IReadOnlyList<SelectedRecord> selected, int? limit)
    {
        using var text = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        text.WriteLine(view.SourcePath);
        foreach (var category in view.Tree)
        {
            WriteTextNode(text, category, 0, limit);
        }

        foreach (var record in selected)
        {
            var panel = Panel(view, record.Node);
            text.WriteLine();
            text.WriteLine(Columns(record.Query, $"{record.Category} > {record.Type}", record.Node.FormIdHex));
            text.WriteLine(panel.Title);
            if (panel.KindLine is { } kindLine)
            {
                text.WriteLine(kindLine);
            }

            foreach (var section in panel.Sections)
            {
                text.WriteLine(section.IsAdvanced ? "[Advanced]" : $"[{section.Title}]");
                if (section.HeadingList is { } heading)
                {
                    WriteTextRow(text, heading, 1);
                }

                foreach (var row in section.Rows)
                {
                    WriteTextRow(text, row, 1);
                }
            }

            var buttons = new List<string>();
            if (panel.ViewWorldspace)
            {
                buttons.Add("viewWorldspace");
            }

            if (panel.ViewInWorld)
            {
                buttons.Add("viewInWorld");
            }

            if (panel.ViewNpc)
            {
                buttons.Add("viewNpc");
            }

            if (panel.QuestMode is { } mode)
            {
                buttons.Add("questMode=" + mode);
            }

            buttons.Add("viewLayout=" + NotComputed);
            text.WriteLine(Columns("Buttons:", string.Join(", ", buttons)));
        }
    }

    private static void WriteTextNode(TextWriter text, EsmBrowserNode node, int depth, int? limit)
    {
        text.WriteLine(new string(' ', depth * 2) +
                       Columns(node.DisplayName, node.Detail, node.CountText, node.FormIdHex));
        var children = node.Children;
        var shown = node.NodeType == "RecordType" && limit is { } rowsPerType
            ? Math.Min(rowsPerType, children.Count)
            : children.Count;
        for (var i = 0; i < shown; i++)
        {
            WriteTextNode(text, children[i], depth + 1, limit);
        }

        if (shown < children.Count)
        {
            text.WriteLine(new string(' ', (depth + 1) * 2) +
                           string.Create(CultureInfo.InvariantCulture, $"(+{children.Count - shown})"));
        }
    }

    private static void WriteTextRow(TextWriter text, EsmPropertyEntry row, int depth)
    {
        var link = row.LinkedFormId is { } id ? "-> " + FormIdText(id) : null;
        text.WriteLine(new string(' ', depth * 2) +
                       Columns(row.Name + ":", row.Value, row.Col1, row.Col2, row.Col3, row.Col4, link));
        foreach (var item in row.SubItems ?? [])
        {
            WriteTextRow(text, item, depth + 1);
        }
    }

    private static string Columns(params string?[] parts) =>
        string.Join("  ", parts.Where(part => !string.IsNullOrEmpty(part)));

    #endregion

    private static string FormIdText(uint formId) =>
        "0x" + formId.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>An icon glyph as its code points ("U+E77B"), since the glyph itself is a private-use character.</summary>
    private static string CodePoints(string glyph) =>
        string.Join(" ", glyph.EnumerateRunes()
            .Select(rune => "U+" + rune.Value.ToString("X4", CultureInfo.InvariantCulture)));

    /// <summary>Copies a finished document to a new output file, or to stdout when no file is named.</summary>
    private static void WriteOutput(MemoryStream document, string? outputPath)
    {
        document.Position = 0;
        using var stream = outputPath is null
            ? Console.OpenStandardOutput()
            : new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
        document.CopyTo(stream);
    }

    /// <summary>One record row a query matched, with the category and type it is listed under.</summary>
    internal sealed record SelectedRecord(string Query, string Category, string Type, EsmBrowserNode Node);

    /// <summary>A record's panel: its header, its sections and which of its buttons show.</summary>
    internal sealed record RecordPanel(
        string Title,
        string? KindLine,
        IReadOnlyList<PropertySection> Sections,
        bool ViewWorldspace,
        bool ViewInWorld,
        bool ViewNpc,
        string? QuestMode);

    /// <summary>
    ///     The Records tree of one loaded file with the indexes its rows and panels read, built as
    ///     SingleFileTab.Analysis builds it for a single file: the tree, its Placed References (the file's own scan)
    ///     and a dump's Recoverable Gaps, then every category and type realized and sorted by name.
    /// </summary>
    internal sealed class RecordsView
    {
        internal required string SourcePath { get; init; }
        internal required AnalysisFileType FileType { get; init; }
        internal required RecordCollection Records { get; init; }
        internal required FormIdResolver Resolver { get; init; }
        internal required bool HasEsmRecords { get; init; }
        internal required ObservableCollection<EsmBrowserNode> Tree { get; init; }
        internal required Dictionary<uint, List<WorldPlacement>> Placements { get; init; }
        internal required IStringCatalog Words { get; init; }

        internal static RecordsView Build(UnifiedAnalysisResult loaded, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(loaded);
            var records = loaded.Records;
            var resolver = loaded.Resolver;
            var words = EsmBrowserTreeBuilder.Words();
            var tree = EsmBrowserTreeBuilder.BuildTree(records, resolver);
            var sources = new List<PlacementBrowserSource>();
            if (loaded.RawResult is { EsmRecords: not null } analysis && loaded.FilePath.Length > 0)
            {
                sources.Add(PlacementBrowserCatalog.FromSnapshot(loaded.FilePath, loaded.FileType, analysis, records,
                    resolver));
            }

            EsmBrowserTreeBuilder.AppendPlacements(tree, PlacementBrowserCatalog.Create(sources),
                loaded.FilePath.Length > 0 ? loaded.FilePath : null);
            EsmBrowserTreeBuilder.AppendRecoverableGapCategory(tree, loaded.RawResult?.RecoverableGapCandidates);
            var placements = records.BuildBaseToPlacementsMap();
            var usage = FormUsageIndex.Build(records);
            var factions = records.BuildFactionMembersIndex();
            var races = records.Races.Count > 0
                ? (IReadOnlyDictionary<uint, RaceRecord>)records.Races
                    .DistinctBy(race => race.FormId)
                    .ToDictionary(race => race.FormId)
                : null;
            foreach (var category in tree)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EsmBrowserTreeBuilder.LoadCategoryChildren(category, words);
                foreach (var type in category.Children)
                {
                    EsmBrowserTreeBuilder.LoadRecordTypeChildren(type, records, resolver, placements, usage, races,
                        factions, words);
                }
            }

            EsmBrowserTreeBuilder.SortRecordChildren(tree, EsmBrowserTreeBuilder.RecordSortMode.Name);
            return new RecordsView
            {
                SourcePath = loaded.FilePath,
                FileType = loaded.FileType,
                Records = records,
                Resolver = resolver,
                HasEsmRecords = loaded.RawResult?.EsmRecords != null,
                Tree = tree,
                Placements = placements,
                Words = words
            };
        }
    }
}

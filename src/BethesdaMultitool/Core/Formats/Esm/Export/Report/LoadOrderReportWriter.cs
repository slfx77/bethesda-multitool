using System.Globalization;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Report;

/// <summary>Documents the namespace and physical evidence behind a merged typed report set.</summary>
internal static class LoadOrderReportWriter
{
    private static readonly string[] Limitations =
    [
        "Static plugin records.",
        "Unique live physical winners. Deleted, conflicting and repeated winners: record_provenance.csv.",
        "Typed views use the selected winner; unmodeled fields have no report column.",
        "Typed FormIDs use load-order IDs; text, bytes, opaque fields and offsets remain source-local.",
        "Quest variables use the winning SCPT; NPC lists use selected INFO speakers; AMMO links use serialized projectiles. Projectile physics: PROJ reports.",
        "CELL/WRLD, LAND and placements are selected independently. LAND uses its physical parent; multiple live LAND identities remain unresolved. See world_components.csv, selected_placements.csv and world_inheritance.csv.",
        "Dialogue uses selected INFO/DIAL records and PNAM display constraints. Edge origins: dialogue_links.csv. Ordering conflicts: dialogue_ordering.csv.",
        "Missing masters retain reserved load-order slots."
    ];

    internal static Dictionary<string, string> Generate(LoadOrderReportView view, string toolVersion)
    {
        var reports = new Dictionary<string, string>();
        WriteReports(view, toolVersion, _ => { }, (name, content) => reports[name] = content);
        return reports;
    }

    internal static void WriteReports(LoadOrderReportView view, string toolVersion, Action<string> starting, Action<string, string> save)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        void Store(string name, string content)
        {
            files.Add(name);
            save(name, content);
        }
        var context = "Load order: explicit FormIDs." + Environment.NewLine +
            "Sources: report_sources.json. Records: record_provenance.csv." + Environment.NewLine + Environment.NewLine;
        GeckReportGenerator.WriteReports(new ReportDataSources(view.Records), starting, (name, content) =>
            Store(name, name.EndsWith(".txt", StringComparison.Ordinal) ? context + content : content));
        SelectedViewReportWriter.WriteReports(view.Selection, starting, Store);
        starting("record_provenance.csv");
        Store("record_provenance.csv", WriteRecords(view));
        starting("report_sources.json");
        save("report_sources.json", WriteManifest(view, toolVersion, files.Append("report_sources.json")));
    }

    internal static Dictionary<string, string> GenerateProvenance(LoadOrderSelectionView selection, string toolVersion)
    {
        var view = new LoadOrderReportView(selection);
        var reports = SelectedViewReportWriter.Generate(selection);
        reports["record_provenance.csv"] = WriteRecords(view);
        reports["report_sources.json"] = WriteManifest(view, toolVersion, reports.Keys.Append("report_sources.json"));
        return reports;
    }

    private static string WriteRecords(LoadOrderReportView view)
    {
        var csv = new StringBuilder("LoadOrderFormID,OwnerPlugin,WinnerPlugin,Status,VersionPlugin,FileLocalFormID,Signature,EditorID,Flags,Offset,IsWinningPlugin,ClampedLocalIndex\n");
        foreach (var identity in view.Index.Records.Values.OrderBy(r => r.LoadOrderFormId))
        {
            foreach (var version in identity.Versions)
            {
                csv.AppendLine(string.Join(",", Fmt.FIdAlways(identity.LoadOrderFormId),
                    Fmt.CsvEscape(identity.OwnerPlugin), Fmt.CsvEscape(identity.Winner.Plugin), view.Status(identity),
                    Fmt.CsvEscape(version.Plugin), Fmt.FIdAlways(version.FileLocalFormId), version.Signature,
                    Fmt.CsvEscape(version.EditorId), $"0x{version.Flags:X8}", version.Offset.ToString(CultureInfo.InvariantCulture),
                    version.Plugin.Equals(identity.Winner.Plugin, StringComparison.OrdinalIgnoreCase) ? "true" : "false",
                    version.WasClamped ? "true" : "false"));
            }
        }
        return csv.ToString();
    }

    private static string WriteManifest(LoadOrderReportView view, string toolVersion, IEnumerable<string> files)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("schema", "bethesda-multitool/load-order-reports");
            json.WriteNumber("schemaVersion", 2);
            json.WriteString("toolVersion", toolVersion);
            json.WriteString("formIdNamespace", "explicit-load-order");
            json.WriteString("recordSelection", "unique-live-physical-winners");
            json.WriteStartArray("loadOrder");
            foreach (var entry in view.Order.Entries)
            {
                json.WriteStartObject();
                json.WriteString("plugin", entry.Name);
                json.WriteString("path", entry.Path);
                json.WriteNumber("index", entry.Index);
                json.WriteStartArray("masters");
                foreach (var master in entry.Masters) { json.WriteStringValue(master); }
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("missingMasters");
            for (var i = 0; i < view.Order.MissingMasters.Count; i++)
            {
                json.WriteStartObject();
                json.WriteString("plugin", view.Order.MissingMasters[i]);
                json.WriteNumber("reservedIndex", view.Order.Entries.Count + i);
                json.WriteBoolean("loaded", false);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartObject("recordCounts");
            json.WriteNumber("physicalVersions", view.Index.Records.Values.Sum(r => r.Versions.Count));
            json.WriteNumber("identities", view.Index.Records.Count);
            foreach (var status in view.Index.Records.Values.GroupBy(view.Status).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                json.WriteNumber(status.Key, status.Count());
            }
            json.WriteEndObject();
            json.WriteStartArray("limitations");
            foreach (var limitation in Limitations) { json.WriteStringValue(limitation); }
            json.WriteEndArray();
            json.WriteStartArray("files");
            foreach (var file in files.Order(StringComparer.Ordinal)) { json.WriteStringValue(file); }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

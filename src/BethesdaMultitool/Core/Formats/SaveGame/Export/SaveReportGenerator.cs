using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

/// <summary>
///     Generates text and CSV reports from save file data.
///     All FormIDs use consistent 0x{X8} format for cross-referencing with ESM/DMP reports.
/// </summary>
public static class SaveReportGenerator
{
    /// <summary>
    ///     Generate all reports from save data. Returns filename → content.
    /// </summary>
    public static Dictionary<string, string> GenerateAllReports(
        SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms,
        FormIdResolver? resolver,
        SaveKind kind = SaveKind.NotStated,
        NpcRecord? masterPlayer = null)
    {
        var files = new Dictionary<string, string>();
        WriteReports(save, decodedForms, resolver, _ => { }, (name, content) => files[name] = content, kind,
            masterPlayer);
        return files;
    }

    internal static void WriteReports(SaveFile save, Dictionary<int, DecodedFormData>? decodedForms,
        FormIdResolver? resolver, Action<string> starting, Action<string, string> store,
        SaveKind kind = SaveKind.NotStated,
        NpcRecord? masterPlayer = null)
    {
        var formIdArray = save.FormIdArray.ToArray();

        Write("save_summary.txt", () => GenerateSummary(save, decodedForms, formIdArray, resolver, kind));
        Write("changed_forms.csv", () => GenerateChangedFormsCsv(save, decodedForms, formIdArray, resolver));
        Write("changed_fields.csv", () => SaveChangedFieldsReport.Generate(save, decodedForms, formIdArray, resolver));
        Write("decode_coverage.txt", () => GenerateDecodeCoverage(save, decodedForms));
        Write("player_data.txt", () => GeneratePlayerData(save, decodedForms, formIdArray, resolver));
        Write("character.csv", () => SavedCharacterReport.Generate(
            SavedCharacter.Read(save, decodedForms, formIdArray, masterPlayer), resolver));
        if (SavedPlayer.Read(save, decodedForms, formIdArray) is { } player)
        {
            foreach (var (name, render) in new SavedPlayerReport(player, formIdArray, resolver).Files())
            {
                Write(name, render);
            }
        }

        Write("gameplay_stats.csv", () => GenerateStatsCsv(save));
        Write("global_variables.csv", () => GenerateGlobalVariablesCsv(save, formIdArray, resolver));
        Write("visited_worldspaces.csv", () => GenerateVisitedWorldspacesCsv(save, resolver));

        void Write(string name, Func<string> render)
        {
            starting(name);
            store(name, render());
        }
    }

    private static string FormatFormId(SaveRefId refId, uint[] formIdArray)
    {
        var resolved = refId.ResolveFormId(formIdArray);
        return resolved != 0 ? $"0x{resolved:X8}" : refId.ToString();
    }

    private static string ResolveName(uint formId, FormIdResolver? resolver)
    {
        return resolver?.GetBestNameWithRefChain(formId) ?? "";
    }

    /// <summary>
    ///     Formats a rotation float, treating float.MaxValue as a sentinel (no rotation set).
    /// </summary>
    private static string FormatRotation(float value)
    {
        return float.IsNaN(value) || float.IsInfinity(value) || MathF.Abs(value) > 1e10f
            ? ""
            : value.ToString("F4");
    }

    private static string GenerateSummary(
        SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms,
        uint[] formIdArray,
        FormIdResolver? resolver,
        SaveKind kind)
    {
        var sb = new StringBuilder();
        var h = save.Header;

        sb.AppendLine(new string('=', 80));
        sb.AppendLine("                         Save File Summary Report");
        sb.AppendLine(new string('=', 80));
        sb.AppendLine();

        // Header info
        sb.AppendLine("Header:");
        sb.AppendLine($"  Game:           {h.Game ?? "(not stated)"}");
        sb.AppendLine($"  Kind:           {(kind == SaveKind.NotStated ? "(not stated)" : kind.ToString())}");
        sb.AppendLine($"  Version:        0x{h.Version:X}");
        sb.AppendLine($"  Save Number:    {h.SaveNumber}");
        sb.AppendLine($"  Player Name:    {(string.IsNullOrEmpty(h.PlayerName) ? "(empty)" : h.PlayerName)}");
        sb.AppendLine($"  Player Level:   {h.PlayerLevel}");
        sb.AppendLine($"  Player Status:  {h.PlayerStatus}");
        sb.AppendLine($"  Current Cell:   {h.PlayerCell}");
        sb.AppendLine($"  Playtime:       {h.SaveDuration}");
        sb.AppendLine($"  Form Version:   {h.FormVersion}");
        sb.AppendLine($"  Screenshot:     {h.ScreenshotWidth}x{h.ScreenshotHeight} ({h.ScreenshotDataSize:N0} bytes)");
        sb.AppendLine();

        if (save.Damage is { } damage)
        {
            sb.AppendLine("Damaged save:");
            sb.AppendLine($"  {damage.Describe()}");
            sb.AppendLine("  Each section is listed up to its first missing byte.");
            sb.AppendLine($"  Changed forms read: {save.ChangedForms.Count} of {save.LocationTable.ChangedFormsCount}");
            sb.AppendLine();
        }

        // Plugins
        sb.AppendLine($"Plugins ({h.Plugins.Count}):");
        for (var i = 0; i < h.Plugins.Count; i++)
        {
            sb.AppendLine($"  [{i:X2}] {h.Plugins[i]}");
        }

        sb.AppendLine();

        // Player location
        if (save.PlayerLocation != null)
        {
            var loc = save.PlayerLocation;
            sb.AppendLine("Player Location:");
            var wsFormId = loc.WorldspaceRefId.ResolveFormId(formIdArray);
            var wsName = ResolveName(wsFormId, resolver);
            if (wsFormId != 0)
                sb.AppendLine($"  Worldspace:  0x{wsFormId:X8}{(wsName != "" ? $" ({wsName})" : "")}");
            else
                sb.AppendLine("  Worldspace:  Interior");
            sb.AppendLine($"  Grid:        ({loc.CoordX}, {loc.CoordY})");
            var cellFormId = loc.CellRefId.ResolveFormId(formIdArray);
            var cellName = ResolveName(cellFormId, resolver);
            sb.AppendLine(
                $"  Cell:        {FormatFormId(loc.CellRefId, formIdArray)}{(cellName != "" ? $" ({cellName})" : "")}");
            sb.AppendLine($"  Position:    ({loc.PosX:F2}, {loc.PosY:F2}, {loc.PosZ:F2})");
            sb.AppendLine();
        }

        // Body summary
        sb.AppendLine("Body Summary:");
        sb.AppendLine($"  Global Data 1:       {save.GlobalData1.Count} entries");
        sb.AppendLine($"  Global Data 2:       {save.GlobalData2.Count} entries");
        sb.AppendLine($"  Changed Forms:       {save.ChangedForms.Count}");
        sb.AppendLine($"  FormID Array:        {save.FormIdArray.Count} entries");
        sb.AppendLine($"  Visited Worldspaces: {save.VisitedWorldspaces.Count}");
        sb.AppendLine($"  Global Variables:    {save.GlobalVariables.Count}");
        sb.AppendLine();

        // Changed form type summary
        var typeCounts = save.ChangedForms
            .GroupBy(f => f.TypeName)
            .OrderByDescending(g => g.Count())
            .ToList();

        sb.AppendLine("Changed Forms by Type:");
        sb.AppendLine($"  {"Type",-12} {"Count",8}  {"With Position",14}");
        sb.AppendLine($"  {new string('-', 12)} {new string('-', 8)}  {new string('-', 14)}");
        foreach (var group in typeCounts)
        {
            var withPos = group.Count(f => f.Initial != null);
            sb.AppendLine($"  {group.Key,-12} {group.Count(),8}  {withPos,14}");
        }

        sb.AppendLine();

        // Decode coverage overview
        if (decodedForms != null)
        {
            var coverage = new SaveDecodeCoverage();
            for (var i = 0; i < save.ChangedForms.Count; i++)
            {
                coverage.Add(save.ChangedForms[i], decodedForms.GetValueOrDefault(i));
            }

            sb.AppendLine("Decode Coverage:");
            sb.AppendLine($"  Changed forms:   {coverage.Total}");
            sb.AppendLine($"  Fully decoded:   {coverage.Full}");
            sb.AppendLine($"  Partial:         {coverage.Partial}");
            sb.AppendLine($"  Failed:          {coverage.Failed}");
            sb.AppendLine($"  No data:         {coverage.NoData}");
            sb.AppendLine($"  No reader:       {coverage.Unsupported}");
            if (coverage.TotalBytes > 0)
            {
                sb.AppendLine(
                    $"  Byte coverage:   {coverage.Percent} ({coverage.DecodedBytes:N0} / {coverage.TotalBytes:N0})");
            }
        }

        return sb.ToString();
    }

    private static string GenerateChangedFormsCsv(
        SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms,
        uint[] formIdArray,
        FormIdResolver? resolver)
    {
        var sb = new StringBuilder();
        sb.AppendLine(
            "FormID,Type,EditorID,DisplayName,Flags,FlagNames,DataSize,DecodeStatus,BytesConsumed,BytesRemaining," +
            "CellFormID,CellName,PosX,PosY,PosZ,RotX,RotY,RotZ,BaseFormID,BaseName," +
            "OriginalCellFormID,OriginalGridX,OriginalGridY");

        for (var i = 0; i < save.ChangedForms.Count; i++)
        {
            var form = save.ChangedForms[i];
            var resolved = form.RefId.ResolveFormId(formIdArray);
            var formIdStr = Fmt.FId(resolved);
            var editorId = resolved != 0 && resolver != null ? resolver.ResolveCsv(resolved) : "";
            var displayName = resolved != 0 && resolver != null ? resolver.ResolveDisplayNameCsv(resolved) : "";
            var flagNames = ChangeFlagRegistry.DescribeFlags(form.ChangeType, form.ChangeFlags);
            var flagStr = flagNames.Count > 0 ? string.Join("|", flagNames) : "";

            var decoded = decodedForms?.GetValueOrDefault(i);
            var status = SaveDecodeCoverage.Status(form, decoded);
            var consumed = decoded?.BytesConsumed ?? 0;
            var remaining = decoded?.UndecodedBytes ?? form.Data.Length;

            // Position/cell data from InitialData (reference types only)
            var init = form.Initial;
            string cellFormId = "", cellName = "", posX = "", posY = "", posZ = "";
            string rotX = "", rotY = "", rotZ = "", baseFormId = "", baseName = "", originalCell = "";
            if (init != null)
            {
                var cellResolved = init.CellRefId.ResolveFormId(formIdArray);
                cellFormId = Fmt.FId(cellResolved);
                cellName = cellResolved != 0 && resolver != null
                    ? Fmt.CsvEscape(resolver.GetBestNameWithRefChain(cellResolved) ?? "")
                    : "";
                posX = init.PosX.ToString("F2");
                posY = init.PosY.ToString("F2");
                posZ = init.PosZ.ToString("F2");
                rotX = FormatRotation(init.RotX);
                rotY = FormatRotation(init.RotY);
                rotZ = FormatRotation(init.RotZ);
                originalCell = init.OriginalCellRefId is { } original
                    ? Fmt.FId(original.ResolveFormId(formIdArray))
                    : "";
                if (init.BaseFormRefId != null)
                {
                    var baseResolved = init.BaseFormRefId.Value.ResolveFormId(formIdArray);
                    baseFormId = Fmt.FId(baseResolved);
                    baseName = baseResolved != 0 && resolver != null
                        ? Fmt.CsvEscape(resolver.GetBestNameWithRefChain(baseResolved) ?? "")
                        : "";
                }
            }

            sb.AppendLine(string.Join(",",
                formIdStr,
                form.TypeName,
                Fmt.CsvEscape(editorId),
                Fmt.CsvEscape(displayName),
                $"0x{form.ChangeFlags:X8}",
                Fmt.CsvEscape(flagStr),
                form.Data.Length,
                status,
                consumed,
                remaining,
                cellFormId,
                cellName,
                posX, posY, posZ,
                rotX, rotY, rotZ,
                baseFormId,
                baseName,
                originalCell,
                init?.OriginalGridX,
                init?.OriginalGridY));
        }

        return sb.ToString();
    }

    private static string GenerateDecodeCoverage(
        SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms)
    {
        var sb = new StringBuilder();
        sb.AppendLine(new string('=', 80));
        sb.AppendLine("                      Decode Coverage Report");
        sb.AppendLine(new string('=', 80));
        sb.AppendLine();

        if (decodedForms == null || decodedForms.Count == 0)
        {
            sb.AppendLine("No decoded form data available.");
            return sb.ToString();
        }

        // Per-type breakdown
        var total = new SaveDecodeCoverage();
        var byType = new Dictionary<string, SaveDecodeCoverage>();
        for (var i = 0; i < save.ChangedForms.Count; i++)
        {
            var form = save.ChangedForms[i];
            var decoded = decodedForms.GetValueOrDefault(i);
            if (!byType.TryGetValue(form.TypeName, out var coverage))
            {
                byType[form.TypeName] = coverage = new SaveDecodeCoverage();
            }

            coverage.Add(form, decoded);
            total.Add(form, decoded);
        }

        var rule = $"  {new string('-', 12)} {new string('-', 6)} {new string('-', 6)} {new string('-', 8)} " +
                   $"{new string('-', 6)} {new string('-', 8)} {new string('-', 10)} {new string('-', 10)}";
        sb.AppendLine(
            $"  {"Type",-12} {"Total",6} {"Full",6} {"Partial",8} {"Fail",6} " +
            $"{"No data",8} {"No reader",10} {"Coverage",10}");
        sb.AppendLine(rule);
        foreach (var (type, coverage) in byType.OrderByDescending(entry => entry.Value.Total))
        {
            sb.AppendLine(Row(type, coverage));
        }

        sb.AppendLine(rule);
        sb.AppendLine(Row("TOTAL", total));

        return sb.ToString();
    }

    private static string Row(string name, SaveDecodeCoverage coverage) =>
        $"  {name,-12} {coverage.Total,6} {coverage.Full,6} {coverage.Partial,8} {coverage.Failed,6} " +
        $"{coverage.NoData,8} {coverage.Unsupported,10} {coverage.Percent,10}";

    private static string GeneratePlayerData(
        SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms,
        uint[] formIdArray,
        FormIdResolver? resolver)
    {
        var sb = new StringBuilder();
        sb.AppendLine(new string('=', 80));
        sb.AppendLine("                           Player Data Report");
        sb.AppendLine(new string('=', 80));
        sb.AppendLine();

        var h = save.Header;
        sb.AppendLine($"  Name:     {(string.IsNullOrEmpty(h.PlayerName) ? "(empty)" : h.PlayerName)}");
        sb.AppendLine($"  Level:    {h.PlayerLevel}");
        sb.AppendLine($"  Status:   {h.PlayerStatus}");
        sb.AppendLine($"  Cell:     {h.PlayerCell}");
        sb.AppendLine($"  Playtime: {h.SaveDuration}");
        sb.AppendLine();

        if (save.PlayerLocation != null)
        {
            var loc = save.PlayerLocation;
            sb.AppendLine("World Position:");
            var wsFormId2 = loc.WorldspaceRefId.ResolveFormId(formIdArray);
            var wsName2 = ResolveName(wsFormId2, resolver);
            if (wsFormId2 != 0)
                sb.AppendLine($"  Worldspace:  0x{wsFormId2:X8}{(wsName2 != "" ? $" ({wsName2})" : "")}");
            else
                sb.AppendLine("  Worldspace:  Interior");
            var cellFormId2 = loc.CellRefId.ResolveFormId(formIdArray);
            var cellName2 = ResolveName(cellFormId2, resolver);
            sb.AppendLine(
                $"  Cell:        {FormatFormId(loc.CellRefId, formIdArray)}{(cellName2 != "" ? $" ({cellName2})" : "")}");
            sb.AppendLine($"  Grid:        ({loc.CoordX}, {loc.CoordY})");
            sb.AppendLine($"  Position:    ({loc.PosX:F2}, {loc.PosY:F2}, {loc.PosZ:F2})");
            sb.AppendLine();
        }

        // Find player form (FormID 0x14) and dump decoded fields
        if (decodedForms != null)
        {
            for (var i = 0; i < save.ChangedForms.Count; i++)
            {
                var form = save.ChangedForms[i];
                var resolved = form.RefId.ResolveFormId(formIdArray);
                if (resolved != 0x14) continue;

                sb.AppendLine($"Player Changed Form (0x00000014, {form.TypeName}):");
                sb.AppendLine($"  Change Flags: 0x{form.ChangeFlags:X8}");
                var flagNames = ChangeFlagRegistry.DescribeFlags(form.ChangeType, form.ChangeFlags);
                if (flagNames.Count > 0)
                {
                    sb.AppendLine($"  Active Flags: {string.Join(" | ", flagNames)}");
                }

                sb.AppendLine($"  Data Size:    {form.Data.Length} bytes");
                sb.AppendLine();

                if (decodedForms.TryGetValue(i, out var decoded))
                {
                    sb.AppendLine(
                        $"  Decoded: {decoded.BytesConsumed}/{decoded.TotalBytes} bytes ({(decoded.FullyDecoded ? "FULL" : "PARTIAL")})");
                    sb.AppendLine();

                    foreach (var field in decoded.Fields)
                    {
                        var displayVal = SaveChangedFieldsReport.Describe(field, formIdArray, resolver);
                        sb.AppendLine($"  {field.Name}: {displayVal}");

                        if (field.Children is { Count: > 0 })
                        {
                            foreach (var child in field.Children)
                            {
                                var childVal = SaveChangedFieldsReport.Describe(child, formIdArray, resolver);
                                sb.AppendLine($"    {child.Name}: {childVal}");
                            }
                        }
                    }
                }

                break;
            }
        }

        return sb.ToString();
    }

    private static string GenerateStatsCsv(SaveFile save)
    {
        var sb = new StringBuilder();
        sb.AppendLine("StatLabel,Value");

        for (var i = 0; i < save.Statistics.Count; i++)
        {
            var label = i < SaveStatistics.Labels.Length
                ? SaveStatistics.Labels[i]
                : $"Unknown Stat {i}";
            sb.AppendLine($"{Fmt.CsvEscape(label)},{save.Statistics.Values[i]}");
        }

        return sb.ToString();
    }

    private static string GenerateGlobalVariablesCsv(
        SaveFile save,
        uint[] formIdArray,
        FormIdResolver? resolver)
    {
        var sb = new StringBuilder();
        sb.AppendLine("FormID,EditorID,DisplayName,Value");

        foreach (var gv in save.GlobalVariables)
        {
            var resolved = gv.RefId.ResolveFormId(formIdArray);
            var formIdStr = Fmt.FId(resolved);
            var editorId = resolved != 0 && resolver != null ? resolver.ResolveCsv(resolved) : "";
            var displayName = resolved != 0 && resolver != null ? resolver.ResolveDisplayNameCsv(resolved) : "";
            sb.AppendLine($"{formIdStr},{Fmt.CsvEscape(editorId)},{Fmt.CsvEscape(displayName)},{gv.Value}");
        }

        return sb.ToString();
    }

    private static string GenerateVisitedWorldspacesCsv(
        SaveFile save,
        FormIdResolver? resolver)
    {
        var sb = new StringBuilder();
        sb.AppendLine("FormID,EditorID,DisplayName");

        foreach (var wsFormId in save.VisitedWorldspaces)
        {
            var formIdStr = Fmt.FId(wsFormId);
            var editorId = resolver != null ? resolver.ResolveCsv(wsFormId) : "";
            var displayName = resolver != null ? resolver.ResolveDisplayNameCsv(wsFormId) : "";
            sb.AppendLine($"{formIdStr},{Fmt.CsvEscape(editorId)},{Fmt.CsvEscape(displayName)}");
        }

        return sb.ToString();
    }
}

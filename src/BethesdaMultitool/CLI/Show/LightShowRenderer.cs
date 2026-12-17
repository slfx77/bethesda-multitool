using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Show;

internal sealed class LightShowRenderer : IRecordDisplayRenderer
{
    public bool TryShow(RecordCollection records, FormIdResolver resolver,
        uint? formId, string? editorId, ShowRenderContext context)
    {
        var light = records.Lights.FirstOrDefault(r =>
            ShowHelpers.Matches(r, formId, editorId, l => l.FormId, l => l.EditorId));
        if (light == null)
        {
            return false;
        }

        context.Console.WriteLine();
        var r8 = (byte)(light.Color & 0xFF);
        var g8 = (byte)((light.Color >> 8) & 0xFF);
        var b8 = (byte)((light.Color >> 16) & 0xFF);
        var colorHex = $"#{r8:X2}{g8:X2}{b8:X2}";

        var lines = new List<string>
        {
            $"[cyan]FormID:[/]      0x{light.FormId:X8}",
            $"[cyan]EditorID:[/]    {Markup.Escape(light.EditorId ?? "(none)")}",
            $"[cyan]Name:[/]        {Markup.Escape(light.FullName ?? "(none)")}",
            $"[cyan]Radius:[/]      {light.Radius}",
            $"[cyan]Color:[/]       {colorHex} ({r8}, {g8}, {b8})",
            $"[cyan]Duration:[/]    {(light.Duration == 0 ? "Infinite" : $"{light.Duration}s")}"
        };

        if (light.FalloffExponent is not 0f)
        {
            lines.Add($"[cyan]Falloff:[/]     {light.FalloffExponent:F2}");
        }

        if (light.Fov is not 0f)
        {
            lines.Add($"[cyan]FOV:[/]         {light.Fov:F1}\u00B0");
        }

        if (light.Flags != 0)
        {
            lines.Add($"[cyan]Flags:[/]       0x{light.Flags:X8}");
        }

        if (light.NearDistance is not 0f)
        {
            lines.Add($"[cyan]Near:[/]        {light.NearDistance:0.##}");
        }

        if (light.FlickerSpeed is not 0f)
        {
            lines.Add($"[cyan]Flicker:[/]     period {1f / light.FlickerSpeed:0.##}, amount {light.FlickerAmount:0.##}, " +
                      $"movement {light.FlickerMovement:0.##}");
        }

        if (light.Value != 0)
        {
            lines.Add($"[cyan]Value:[/]       {light.Value}");
        }

        if (light.Weight is not 0f)
        {
            lines.Add($"[cyan]Weight:[/]      {light.Weight:F1}");
        }

        if (!string.IsNullOrEmpty(light.ModelPath))
        {
            lines.Add($"[cyan]Model:[/]       {Markup.Escape(light.ModelPath)}");
        }

        ShowHelpers.AppendNestedPayloads(lines, records, light.FormId, resolver);

        var panel = new Panel(string.Join("\n", lines))
        {
            Header = new PanelHeader($"[bold]LIGH[/] {Markup.Escape(light.EditorId ?? "")}")
        };
        context.Console.Write(panel);
        return true;
    }
}

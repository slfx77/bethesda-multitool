using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     A monster script's paths as the independent reader prints them
///     (<c>TestOutput/matrix-plan-20261116/DF-MONSTERS/oracle/anc_walk.py --lines</c>): one line per path,
///     "ASCR0000.ANC 8 0: 5.0 5.1 5.2 5.3!1 5.4 5.5 -&gt; state 48" (record base.frame, !flags when set, "-" for no
///     step; the end as "loop N", "hold" or "state N"), each ending in LF.
/// </summary>
internal static class DaggerfallMonsterScriptText
{
    internal static string Lines(DaggerfallMonsterScript script)
    {
        var text = new StringBuilder();
        foreach (var state in script.States)
        {
            for (var path = 0; path < state.Paths.Count; path++)
            {
                var way = state.Paths[path];
                var steps = way.Steps.Count == 0
                    ? "-"
                    : string.Join(' ', way.Steps.Select(static step => step.Flags == 0
                        ? string.Create(CultureInfo.InvariantCulture, $"{step.RecordBase}.{step.Frame}")
                        : string.Create(CultureInfo.InvariantCulture, $"{step.RecordBase}.{step.Frame}!{step.Flags}")));
                var end = way.End switch
                {
                    DaggerfallMonsterPathEnd.Loop => string.Create(CultureInfo.InvariantCulture, $"loop {way.Target}"),
                    DaggerfallMonsterPathEnd.Hold => "hold",
                    _ => string.Create(CultureInfo.InvariantCulture, $"state {way.Target}")
                };
                text.Append(CultureInfo.InvariantCulture, $"{script.Name} {state.Number} {path}: {steps} -> {end}\n");
            }
        }

        return text.ToString();
    }
}

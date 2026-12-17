using System.Globalization;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Redguard scripts written as text for the conversation tests: an instruction a line, its offset the line's
///     place counted from 0, its target after an arrow: <c>if x = 1 -> 4</c> goes to line 4 when x is not 1.
/// </summary>
internal static class RedguardTalkProgram
{
    internal static RedguardScriptInstruction[] Read(string program)
    {
        return [.. program.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(static (line, offset) =>
            {
                var parts = line.Split(" -> ");
                var flow = parts[0].Split(' ')[0] switch
                {
                    "if" => RedguardScriptFlow.If,
                    "goto" => RedguardScriptFlow.Goto,
                    "gosub" => RedguardScriptFlow.Gosub,
                    "return" => RedguardScriptFlow.Return,
                    "end" => RedguardScriptFlow.End,
                    "endint" => RedguardScriptFlow.EndInterrupt,
                    "on" => RedguardScriptFlow.OnResult,
                    _ => RedguardScriptFlow.Next
                };
                return new RedguardScriptInstruction(offset, offset + 1, flow, parts[0], [],
                    parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : null);
            })];
    }
}

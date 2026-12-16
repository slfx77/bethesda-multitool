using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Writes a Redguard object's script as text, one instruction a line. The words are the ones the game's own lister
///     has (RG.EXE 0x9F9B9): <c>if</c>, <c>goto</c>, <c>end</c>, <c>gosub</c>, <c>return</c>, <c>endint</c>, and an
///     <c>@</c> before a call that does not wait. Ours are the blocks (<c>elseif</c>, <c>else</c>, <c>endif</c>, the
///     indents), the labels' names and what follows a semicolon: the line a tag speaks, the name of an item.
///     <para>
///         The part before <c>start:</c> runs every frame, up to <c>endint</c>. The main part begins at
///         <c>start:</c>; its <c>end</c> names where it goes on in the next frame.
///     </para>
/// </summary>
internal static class RedguardScriptListing
{
    /// <summary>The listing of a script that does nothing: 167 objects of the retail game have only this.</summary>
    public const string Idle = "start:\nend start";

    private const string StartLabel = "start";
    private const string Indent = "    ";

    /// <summary>The listing of an object's script.</summary>
    /// <param name="code">The object's script.</param>
    /// <param name="start">Where its main part starts.</param>
    /// <param name="strings">The object's string list.</param>
    /// <param name="names">What its numbers stand for.</param>
    /// <returns>The lines, joined by line feeds.</returns>
    /// <exception cref="InvalidDataException">
    ///     The script does not read (<see cref="RedguardScriptReader" />), or no instruction starts at
    ///     <paramref name="start" />.
    /// </exception>
    public static string Format(ReadOnlySpan<byte> code, int start, IReadOnlyList<string> strings,
        RedguardScriptNames names)
    {
        var instructions = RedguardScriptReader.Read(code, strings, names);
        if (!instructions.Any(instruction => instruction.Offset == start))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The script's main part starts at {start}, where no instruction starts."));
        }

        return Format(instructions, start);
    }

    private static string Format(IReadOnlyList<RedguardScriptInstruction> instructions, int start)
    {
        var length = instructions[^1].NextOffset;
        var (blocks, elses) = FindBlocks(instructions, length);
        var labels = LabelsOf(instructions, blocks, elses, start);
        var lines = new List<string>();
        var open = new Stack<int>();
        int? other = null;
        foreach (var instruction in instructions)
        {
            var word = string.Empty;
            if (other is { } end)
            {
                open.Pop();
                if (blocks.TryGetValue(instruction.Offset, out var last) && last == end &&
                    !labels.ContainsKey(instruction.Offset))
                {
                    word = "else"; // The else holds this one if and nothing else, so the chain goes on: elseif.
                }
                else
                {
                    lines.Add(Pad(open.Count) + "else");
                    open.Push(end);
                }

                other = null;
            }
            else
            {
                Close(open, lines, instruction.Offset);
            }

            if (labels.TryGetValue(instruction.Offset, out var label))
            {
                lines.Add(label + ":");
            }

            if (elses.Contains(instruction.Offset))
            {
                other = instruction.Target;
                continue;
            }

            lines.Add(Pad(open.Count) + word + LineOf(instruction, blocks, labels));
            if (blocks.ContainsKey(instruction.Offset))
            {
                open.Push(instruction.Target.GetValueOrDefault());
            }
        }

        Close(open, lines, length);
        if (labels.TryGetValue(length, out var final))
        {
            lines.Add(final + ":");
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    ///     Which instructions make blocks. An <c>if</c> opens one that runs to its target when the target lies ahead
    ///     and inside the block around it (every one the game ships). The <c>goto</c> that ends an <c>if</c>'s own
    ///     block and leads ahead, not beyond the block around it, is the way past an <c>else</c>.
    /// </summary>
    /// <returns>The ifs that open one, each with the offset after its last arm, and the ways past an else.</returns>
    private static (Dictionary<int, int> Blocks, HashSet<int> Elses) FindBlocks(
        IReadOnlyList<RedguardScriptInstruction> instructions, int length)
    {
        var blocks = new Dictionary<int, int>();
        var elses = new HashSet<int>();
        var open = new Stack<(int End, int? If)>(); // No If for the whole script and for the block of an else.
        open.Push((length, null));
        foreach (var instruction in instructions)
        {
            while (open.Count > 1 && instruction.Offset >= open.Peek().End)
            {
                open.Pop();
            }

            var (end, owner) = open.Peek();
            var target = instruction.Target ?? -1;
            if (instruction.Flow == RedguardScriptFlow.If && target >= instruction.NextOffset && target <= end)
            {
                blocks.Add(instruction.Offset, target);
                open.Push((target, instruction.Offset));
            }
            else if (instruction.Flow == RedguardScriptFlow.Goto && owner is { } start &&
                     end == instruction.NextOffset && target > end)
            {
                open.Pop();
                if (target > open.Peek().End)
                {
                    open.Push((end, owner));
                    continue;
                }

                open.Push((target, null));
                blocks[start] = target;
                elses.Add(instruction.Offset);
            }
        }

        return (blocks, elses);
    }

    /// <summary>A name for every place an instruction leads to, in stored order; the main part's is "start".</summary>
    private static Dictionary<int, string> LabelsOf(IReadOnlyList<RedguardScriptInstruction> instructions,
        Dictionary<int, int> blocks, HashSet<int> elses, int start)
    {
        var labels = new Dictionary<int, string> { [start] = StartLabel };
        var targets = instructions
            .Where(instruction => !blocks.ContainsKey(instruction.Offset) && !elses.Contains(instruction.Offset))
            .Select(static instruction => instruction.Target)
            .OfType<int>()
            .Where(target => target != start)
            .Distinct()
            .Order();
        foreach (var target in targets)
        {
            labels.Add(target, "label" + labels.Count.ToString(CultureInfo.InvariantCulture));
        }

        return labels;
    }

    private static string LineOf(RedguardScriptInstruction instruction, Dictionary<int, int> blocks,
        Dictionary<int, string> labels)
    {
        var line = instruction.Text;
        if (instruction.Target is { } target && !blocks.ContainsKey(instruction.Offset))
        {
            // An if whose target is not the end of a block: none is shipped.
            line += (instruction.Flow == RedguardScriptFlow.If ? " else goto " : " ") + labels[target];
        }

        return instruction.Notes.Count == 0
            ? line
            : line + "  ; " + string.Join(" | ", instruction.Notes.Select(static note =>
                string.Join(' ', note.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
    }

    private static void Close(Stack<int> open, List<string> lines, int offset)
    {
        while (open.Count > 0 && open.Peek() == offset)
        {
            open.Pop();
            lines.Add(Pad(open.Count) + "endif");
        }
    }

    private static string Pad(int depth) => string.Concat(Enumerable.Repeat(Indent, depth));
}

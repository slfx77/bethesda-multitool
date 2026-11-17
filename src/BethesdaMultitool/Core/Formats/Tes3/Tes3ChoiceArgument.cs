using System.Text;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The argument of a Morrowind <c>Choice</c> command read into its answers as Morrowind.exe's dialogue window
///     reads it: Morrowind rule 27 (L2-MW/B-verify/VERIFY.md section 5, read in Morrowind.exe by both readers and
///     confirmed by a second reader). A double quote toggles "inside quotes", and an OPENING quote empties the answer
///     being gathered; outside quotes a comma or a space is dropped; a digit outside quotes whose previous character
///     is a space starts a number, which ends one answer (the text gathered so far with that number) and empties
///     the answer; the character right after the number's digits is skipped unread; every other character is
///     appended. Text left at the end without a number is no answer.
///     <para>
///         A STATED DIFFERENCE: after an opening quote or a number with nothing appended since, the listing shows
///         the program keeping the buffer's previous text (read once, by this package's reviewer, in
///         f_5bff00.txt at 0x5c002c and 0x5c000d; not a checked rule); the app gives the empty answer there. No line
///         of the three masters reaches it (measured: 0).
///     </para>
///     <para>
///         What the game parses is the argument its script COMPILER stored, which is not read (rule 27): this reads
///         the source text as written, so a line is the game's only if the compiler keeps the spelling. The caller
///         (<see cref="Tes3InfoDetailReader.ReadResult" />) still ends a line at a ';' outside quotes (ours: the
///         compiler's handling of a ';' is not read).
///     </para>
///     <para>
///         Not in a verified rule: a digit at the argument's first character (the program reads the byte before its
///         buffer, which is not read) is taken as text; and the answer buffer holds at most
///         <see cref="MaxAnswerLength" /> characters, a further character replacing the last (read in the
///         verifier's listing out/f_5bff00.txt, 0x5c0002 to 0x5c0019, by this package's writer and its reviewer;
///         reader B wrote 199; not a checked rule). No master answer reaches either (the longest is 197 characters,
///         measured).
///     </para>
/// </summary>
internal static class Tes3ChoiceArgument
{
    /// <summary>The most characters one answer keeps (not a checked rule, see the class comment).</summary>
    internal const int MaxAnswerLength = 200;

    /// <summary>The answers of <paramref name="argument" />, the text after the command's own token.</summary>
    internal static IReadOnlyList<Tes3InfoChoice> Parse(string argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        var answers = new List<Tes3InfoChoice>();
        var answer = new StringBuilder();
        var inQuotes = false;
        var i = 0;
        while (i < argument.Length)
        {
            var c = argument[i];
            if (c == '"')
            {
                inQuotes = !inQuotes;
                if (inQuotes)
                {
                    answer.Clear();
                }
            }
            else if (!inQuotes && IsDigit(c) && i > 0 && argument[i - 1] == ' ')
            {
                var number = 0;
                while (i < argument.Length && IsDigit(argument[i]))
                {
                    number = unchecked((number * 10) + (argument[i] - '0'));
                    i++;
                }

                answers.Add(new Tes3InfoChoice { Number = number, Text = answer.ToString() });
                answer.Clear();

                // i is at the character after the digits; the shared step below skips it unread.
            }
            else if (inQuotes || (c != ',' && c != ' '))
            {
                Append(answer, c);
            }

            i++;
        }

        return answers;
    }

    private static void Append(StringBuilder answer, char c)
    {
        if (answer.Length < MaxAnswerLength)
        {
            answer.Append(c);
        }
        else
        {
            answer[MaxAnswerLength - 1] = c;
        }
    }

    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }
}

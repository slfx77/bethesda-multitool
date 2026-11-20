namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>How a line's or an option's text is given (DESIGN-F12 section 3).</summary>
internal enum FalloutMessageRefKind
{
    /// <summary>
    ///     A text: a string literal of the script, or a constant (list, message) pair the list rule finds.
    /// </summary>
    Text,

    /// <summary>A constant pair of a listed script whose message file holds no such number.</summary>
    NoSuchMessage,

    /// <summary>A constant pair of a script SCRIPTS.LST does not name: list and number, NEVER a text.</summary>
    Unlisted,

    /// <summary>A constant <c>random(a, b)</c>: one of the messages a to b.</summary>
    Range,

    /// <summary>A script variable: the constants stored into it on this path, or anywhere in the script.</summary>
    Variable,

    /// <summary>A number plus a condition (<c>615 + (...)</c>): message n or n + 1.</summary>
    Condition,

    /// <summary>A text built of parts (message_str, strings and other values joined with +).</summary>
    Parts,

    /// <summary>Anything else: the expression.</summary>
    Expression
}

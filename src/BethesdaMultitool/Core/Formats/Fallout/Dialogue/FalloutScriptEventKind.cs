namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>What one statement of a procedure is to the dialogue model (<see cref="FalloutScriptEvent" />).</summary>
internal enum FalloutScriptEventKind
{
    /// <summary>
    ///     A line said in the dialogue window: gsay_reply (list, msg) or gsay_message (list, msg, reaction).
    /// </summary>
    Line,

    /// <summary>
    ///     A choice: gsay_option (list, msg, target, reaction) or giq_option (iq, list, msg, target, reaction).
    /// </summary>
    Option,

    /// <summary>A line floated over an object: float_msg (object, text, type).</summary>
    Float,

    /// <summary>A message-window line, display_msg (text): said by no one, never a row of a conversation.</summary>
    MessageWindow,

    /// <summary>
    ///     start_gdialog (list, object, mood, head, background): the procedure holds a conversation's start.
    /// </summary>
    Start,

    /// <summary>A static call of a procedure: the step enters it.</summary>
    Call,

    /// <summary>A call whose procedure is chosen at run time (its index is no constant).</summary>
    RunTimeCall,

    /// <summary>store_global (value, variable) with a constant variable number: a value the script keeps.</summary>
    Store
}

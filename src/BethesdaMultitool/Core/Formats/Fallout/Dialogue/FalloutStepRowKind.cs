namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>What a row of a step is.</summary>
internal enum FalloutStepRowKind
{
    /// <summary>A line said in the dialogue window (gsay_reply, gsay_message).</summary>
    Line,

    /// <summary>A line floated over an object (float_msg).</summary>
    Float,

    /// <summary>A call whose procedure is chosen at run time; its choices are the candidates.</summary>
    RunTimeCall,

    /// <summary>"No new line": options with no line before them on their path.</summary>
    NoNewLine,

    /// <summary>"No reply follows.": the step holds no line, float, option or run-time call.</summary>
    NoReply
}

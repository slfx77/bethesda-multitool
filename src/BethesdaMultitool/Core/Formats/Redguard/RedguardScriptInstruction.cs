namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Where a Redguard script goes after an instruction.</summary>
internal enum RedguardScriptFlow
{
    /// <summary>To the next instruction.</summary>
    Next,

    /// <summary>To the next instruction when the condition holds, else to the target.</summary>
    If,

    /// <summary>To the target.</summary>
    Goto,

    /// <summary>It stops for this frame and goes on at the target in the next.</summary>
    End,

    /// <summary>To the target, and back here at its return.</summary>
    Gosub,

    /// <summary>Back to the instruction after the gosub.</summary>
    Return,

    /// <summary>The part that runs every frame is over; the main part goes on where it stopped.</summary>
    EndInterrupt,

    /// <summary>To the next instruction; the target names the task it stops, pauses or resumes.</summary>
    Task,

    /// <summary>To the target when the last task ended with the named result, else to the next instruction.</summary>
    OnResult
}

/// <summary>One instruction of a Redguard object's script.</summary>
/// <param name="Offset">Its offset in the object's script.</param>
/// <param name="NextOffset">The offset of the instruction stored after it.</param>
/// <param name="Flow">Where the script goes after it.</param>
/// <param name="Text">The instruction in words, without its target.</param>
/// <param name="Notes">The spoken lines and item names its numbers stand for.</param>
/// <param name="Target">The offset it names, or null.</param>
internal sealed record RedguardScriptInstruction(
    int Offset, int NextOffset, RedguardScriptFlow Flow, string Text, IReadOnlyList<string> Notes, int? Target);

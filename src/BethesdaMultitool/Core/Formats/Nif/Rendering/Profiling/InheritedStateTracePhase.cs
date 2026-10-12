namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>Where in a render body an inherited-state snapshot was read.</summary>
internal enum InheritedStateTracePhase
{
    /// <summary>
    ///     Before the body changes anything: the state it inherits from whichever body ran last.
    /// </summary>
    Enter,

    /// <summary>
    ///     After the body's last draw is recorded, before its readback or present: the state it leaves for the next
    ///     body. For a field the body never sets, this is also the value its draws used.
    /// </summary>
    Exit
}

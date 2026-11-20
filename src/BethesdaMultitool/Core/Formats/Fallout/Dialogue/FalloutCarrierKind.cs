namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>How an object carries a script.</summary>
internal enum FalloutCarrierKind
{
    /// <summary>A prototype whose script word names the script (low 24 bits, a 0-based SCRIPTS.LST line).</summary>
    Prototype,

    /// <summary>Objects placed on a map whose script record names the script.</summary>
    Placed
}

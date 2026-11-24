namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// How the first transparent pass after a publication took the static slots of the published list. The values
/// are the codes of the <c>refBlendedStaticCommit</c> trace field, so a value never changes its meaning.
/// </summary>
internal enum BlendedStaticCommitKind
{
    /// <summary>No first pass after a publication took slots in this frame.</summary>
    None = 0,

    /// <summary>The staged build's reservation was committed: the pass only counted it and freed.</summary>
    Reserved = 1,

    /// <summary>The list held no reservation, so the pass assigned every slot itself.</summary>
    Assigned = 2,

    /// <summary>
    /// The list's reservation was void (a clear or another commit since it began, or it did not cover the
    /// whole list), so the pass assigned every slot itself.
    /// </summary>
    Stale = 3
}

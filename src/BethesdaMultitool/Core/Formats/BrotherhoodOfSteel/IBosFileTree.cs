namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The files a Fallout: Brotherhood of Steel disc tree is read from: a loose build directory, an extracted disc,
///     or an in-memory tree in a test. <see cref="BosLevelLocator" /> reads levels through this so it can open a
///     <see cref="BosClumpFile" /> from a stream (a level's <c>_T</c> clump reaches 37 MB and only its header, table
///     and one section are wanted).
///     <para>
///         Paths are <c>/</c>-separated, relative to the tree's root and spelled as the tree spells them; the
///         locator matches them case-insensitively, because the PS2 tree is upper case (<c>DATA/C1/BAR/BAR.DDF</c>)
///         and the Xbox tree lower case with mixed-case level directories (<c>resx/c1/CRB_1a/CRB_1a.ddf</c>).
///     </para>
/// </summary>
internal interface IBosFileTree
{
    /// <summary>A short label for messages, such as the root directory.</summary>
    string Label { get; }

    /// <summary>Every file in the tree, as a <c>/</c>-separated path relative to its root.</summary>
    IEnumerable<string> EnumerateFiles();

    /// <summary>
    ///     Opens one file as a readable, SEEKABLE stream the caller owns and disposes, or returns null when the
    ///     file is absent. <paramref name="path" /> is one <see cref="EnumerateFiles" /> returned.
    /// </summary>
    Stream? OpenRead(string path);
}

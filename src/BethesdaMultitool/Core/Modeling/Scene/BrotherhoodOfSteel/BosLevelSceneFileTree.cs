using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The <see cref="IBosFileTree" /> one level read hands <see cref="BosLevelLocator" />: the level <c>.DDF</c> already
///     read, and the companion clumps the read context's resolver found, laid out where the locator looks for them, so
///     the S1 loader runs unchanged over companions that may come from a loose build directory, a disc image or a test's
///     in-memory source (BoS level plan, slice S4: "reuse them; do not duplicate").
/// </summary>
/// <remarks>
///     Layout: the level's directory is <c>&lt;chapter&gt;/&lt;code&gt;</c> (the chapter from the item's own path when it
///     has one, else <see cref="FallbackChapter" />) holding the <c>.DDF</c> and its sibling clumps; the global clumps sit
///     at the root, the data root the locator searches them in (<see cref="BosLevelDirectory.DataRoot" /> empty). Paths
///     match without regard to case. Every <see cref="OpenRead" /> returns a fresh seekable stream the caller disposes.
/// </remarks>
internal sealed class BosLevelSceneFileTree : IBosFileTree
{
    /// <summary>The chapter directory used when the item's own path names none (a loose level file).</summary>
    public const string FallbackChapter = "LEVEL";

    private readonly Dictionary<string, BosLevelSceneCompanionFile> _companions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _paths = [];

    /// <summary>Creates an empty tree.</summary>
    /// <param name="label">A label for messages (the level occurrence).</param>
    public BosLevelSceneFileTree(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        Label = label;
    }

    /// <inheritdoc />
    public string Label { get; }

    /// <summary>Adds a file held in memory (the level <c>.DDF</c>).</summary>
    /// <param name="path">The tree path.</param>
    /// <param name="bytes">The file's bytes.</param>
    public void AddBytes(string path, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);
        if (_files.TryAdd(path, bytes))
        {
            _paths.Add(path);
        }
    }

    /// <summary>Adds a resolved companion clump.</summary>
    /// <param name="path">The tree path.</param>
    /// <param name="companion">The companion.</param>
    public void AddCompanion(string path, BosLevelSceneCompanionFile companion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(companion);
        if (_companions.TryAdd(path, companion))
        {
            _paths.Add(path);
        }
    }

    /// <summary>The companion a tree path names, or null (the <c>.DDF</c> and absent paths have none).</summary>
    /// <param name="path">The tree path.</param>
    /// <returns>The companion, or null.</returns>
    public BosLevelSceneCompanionFile? Companion(string? path)
    {
        return path is not null && _companions.TryGetValue(path, out var companion) ? companion : null;
    }

    /// <inheritdoc />
    public IEnumerable<string> EnumerateFiles()
    {
        return _paths;
    }

    /// <inheritdoc />
    public Stream? OpenRead(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (_files.TryGetValue(path, out var bytes))
        {
            return new MemoryStream(bytes, false);
        }

        return _companions.TryGetValue(path, out var companion) ? companion.OpenRead() : null;
    }
}

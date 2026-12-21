using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     An <see cref="IBosFileTree" /> over a loose directory: a staged build such as
///     <c>Sample/Builds/Fallout - Brotherhood of Steel (2003-10-1, PS2 - Final)</c> (whose <c>DATA/</c> holds the
///     levels) or the Xbox disc's <c>extracted</c> tree (whose <c>resx/</c> does). Stateless over the file system.
///     A path that is rooted or names a parent segment does not resolve, so nothing outside the root is opened.
/// </summary>
internal sealed class BosDirectoryTree : IBosFileTree
{
    private readonly string _root;

    /// <summary>Creates a tree rooted at <paramref name="root" />.</summary>
    public BosDirectoryTree(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        _root = Path.GetFullPath(root);
    }

    /// <inheritdoc />
    public string Label => _root;

    /// <inheritdoc />
    public IEnumerable<string> EnumerateFiles()
    {
        if (!Directory.Exists(_root))
        {
            yield break;
        }

        foreach (var file in HostPath.EnumerateTree(_root, "*"))
        {
            yield return Path.GetRelativePath(_root, file).Replace('\\', '/');
        }
    }

    /// <inheritdoc />
    public Stream? OpenRead(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var relative = path.Replace('\\', '/');
        if (relative.Length == 0 || Path.IsPathRooted(relative) || relative.StartsWith('/'))
        {
            return null;
        }

        foreach (var segment in relative.Split('/'))
        {
            if (segment is "" or "." or "..")
            {
                return null;
            }
        }

        var full = Path.GetFullPath(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(full))
        {
            return null;
        }

        return new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
    }
}

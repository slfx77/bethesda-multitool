namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     A <c>scene</c> usage error found after parsing, once the input's kind is known (design section 3.3: "A container
///     input requires -e or --all"): a container without <c>--entry</c> (and, for <c>scene convert</c>, without
///     <c>--all</c>), or <c>--entry</c> or <c>--all</c> on an input that is not a container. The shell maps it to the
///     usage exit code, 2, as <c>mesh census</c> maps its own (<c>MeshCensusUsageException</c>).
/// </summary>
internal sealed class SceneUsageException : ArgumentException
{
    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">What the usage got wrong.</param>
    public SceneUsageException(string message)
        : base(message)
    {
    }
}

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     A <c>mesh census</c> usage error found after parsing (plan section 1): an archive input with neither
///     <c>--entry</c> nor <c>--all</c>, <c>--entry</c> beside another number of archive inputs than one, or
///     <c>--entry</c> together with <c>--all</c>. The command maps it to the <c>mesh</c> usage exit code, 2.
/// </summary>
internal sealed class MeshCensusUsageException : ArgumentException
{
    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">What the usage got wrong.</param>
    public MeshCensusUsageException(string message)
        : base(message)
    {
    }
}

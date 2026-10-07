namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>Records synchronous progress and optionally fails or cancels at its exact call site.</summary>
internal sealed class SemanticParseProgressProbe(Action? onReport = null) : IProgress<(int percent, string phase)>
{
    private readonly Action? _onReport = onReport;

    /// <summary>Gets progress in publication order.</summary>
    internal List<(int percent, string phase)> Updates { get; } = [];

    /// <summary>Records the update before invoking the supplied synchronous action.</summary>
    public void Report((int percent, string phase) value)
    {
        Updates.Add(value);
        _onReport?.Invoke();
    }
}

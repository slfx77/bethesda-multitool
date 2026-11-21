namespace BethesdaMultitool.Core.Ui;

/// <summary>What one drawn row is to the banding of a list (<see cref="RowBandPlan.ByVisibleLine" />).</summary>
internal enum BandLineKind
{
    /// <summary>A line of the alternation: it takes the next shade.</summary>
    Line,

    /// <summary>A row of the line before it (a stage's second log entry): the same shade, no new line.</summary>
    SameLine,

    /// <summary>A section header: never shaded; the section's first line after it is unshaded.</summary>
    Header,

    /// <summary>A surface of its own (a code block): never shaded and no line; its label row is the line.</summary>
    Surface
}

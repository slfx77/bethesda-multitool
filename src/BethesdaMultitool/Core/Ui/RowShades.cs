namespace BethesdaMultitool.Core.Ui;

/// <summary>A conversation row's shade and its inner lines', in order (<see cref="RowBandPlan.ByNumber" />).</summary>
internal sealed record RowShades(bool Row, IReadOnlyList<bool> Inner);

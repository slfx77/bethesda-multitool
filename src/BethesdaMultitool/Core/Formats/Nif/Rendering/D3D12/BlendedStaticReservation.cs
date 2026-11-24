namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// What a staged build's static slot reservation was made against: the clear generation of the tables and the
/// number of commits when it began, and the length of the transparent list it covered once it is complete. The
/// default value means "no reservation". Only the commit rule,
/// <see cref="BlendedStaticConstantsPolicy.ResolveCommit" />, reads it.
/// </summary>
/// <param name="Begun">A reservation was begun for the list that holds this ticket.</param>
/// <param name="TableGeneration">The clear generation of the tables when the reservation began.</param>
/// <param name="Commits">The number of commits when the reservation began.</param>
/// <param name="DrawCount">The length of the transparent list the reservation covered; 0 until it is complete.</param>
/// <param name="Complete">The reservation covered the whole list.</param>
internal readonly record struct BlendedStaticReservation(
    bool Begun, ulong TableGeneration, ulong Commits, int DrawCount, bool Complete)
{
    /// <summary>A reservation begun against this clear generation and commit count, covering nothing yet.</summary>
    internal static BlendedStaticReservation Start(ulong tableGeneration, ulong commits) =>
        new(true, tableGeneration, commits, 0, false);

    /// <summary>This reservation, complete over a list of <paramref name="drawCount" /> draws.</summary>
    internal BlendedStaticReservation Completed(int drawCount) =>
        this with { DrawCount = drawCount, Complete = true };
}

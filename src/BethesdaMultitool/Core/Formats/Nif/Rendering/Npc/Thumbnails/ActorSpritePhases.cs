namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The cancellation contract NpcBrowserService.RenderSprite keeps, for a composition that runs as plan, build and
///     rasterize (plan slice A7, creature tiles): the token is observed before the plan (right after the caller entered
///     the service's operation gate), between plan and build, and between build and rasterize. The rasterizer takes no
///     token, so a request made during the last phase is seen only after it completes. A phase that yields nothing ends
///     the composition with nothing.
/// </summary>
internal static class ActorSpritePhases
{
    /// <summary>Runs the three phases, observing the token before each.</summary>
    /// <typeparam name="TPlan">The plan phase's result.</typeparam>
    /// <typeparam name="TModel">The build phase's result.</typeparam>
    /// <typeparam name="TResult">The rasterize phase's result.</typeparam>
    /// <param name="plan">Resolves what to compose, or null when there is nothing.</param>
    /// <param name="build">Builds the model from the plan, or null when it has no geometry.</param>
    /// <param name="render">Rasterizes the model; it takes no token.</param>
    /// <param name="cancellationToken">Observed before each phase.</param>
    /// <returns>The rasterized result, or null when a phase yielded nothing.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled before a phase started.</exception>
    internal static TResult? Run<TPlan, TModel, TResult>(
        Func<TPlan?> plan,
        Func<TPlan, TModel?> build,
        Func<TModel, TResult?> render,
        CancellationToken cancellationToken)
        where TPlan : class
        where TModel : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(render);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan() is not { } planned)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (build(planned) is not { } model)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return render(model);
    }
}

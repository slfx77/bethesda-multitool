using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     BMT's model composition root (design section 2.3; plan section 2): the explicit reader registrations and the app
///     option keys BMT's readers interpret. Writers, cache and memory estimates, and the workflow arrive with the CLI
///     slice (plan section 6, slice 4).
/// </summary>
public static class BethesdaModelRegistration
{
    /// <summary>
    ///     App option naming the game whose units apply (<c>fnv</c>, <c>fo3</c>, a game name, or <c>auto</c> for not
    ///     established). Set by the shell from <c>--game</c> or from the ESM detected under the data root.
    /// </summary>
    public const string GameOption = "bmt.game";

    /// <summary>App option stating how the shell established <see cref="GameOption" /> (quoted in the unit evidence).</summary>
    public const string GameEvidenceOption = "bmt.game-evidence";

    /// <summary>
    ///     App option naming the console a big-endian NIF was shipped for (<c>x360</c> or <c>ps3</c>), set by the shell
    ///     from <c>--platform</c>. It selects the byte order of packed vertex colors, the one measured difference between
    ///     the two consoles; absent, X360 is assumed and the reader says so with a diagnostic on every packed color
    ///     stream it decodes. No BMT format, profile or converter carries a console-platform notion the reader could
    ///     reuse (the converter tells the two byte orders of a NIF apart, not the two consoles), so this is the first.
    /// </summary>
    public const string PlatformOption = "bmt.platform";

    /// <summary>
    ///     App option naming the skeleton a <c>.kf</c> animation stream binds to (cut-1b slice 10, plan section 1.7), set by
    ///     the shell from <c>--skeleton</c>. The value names a file and is handed to the read context's companion resolver
    ///     exactly as given (the shell serves the file it names through that resolver); it wins over the nearest ancestor
    ///     <c>skeleton.nif</c> of the <c>.kf</c>'s virtual path, and when it names nothing the read is not supported rather
    ///     than falling back to the walk-up. It names a file and switches no behavior: a <c>.nif</c> read ignores it.
    /// </summary>
    public const string SkeletonOption = "bmt.skeleton";

    /// <summary>Creates the registry of BMT model readers: the NIF reader.</summary>
    public static ModelSourceRegistry CreateReaders()
    {
        return new ModelSourceRegistry([new NifModelReader()]);
    }

    /// <summary>Creates a fresh per-item cache scope for <see cref="NifModelReader" />.</summary>
    public static IModelReadCacheScope CreateCache()
    {
        return new NifModelReadCache();
    }
}

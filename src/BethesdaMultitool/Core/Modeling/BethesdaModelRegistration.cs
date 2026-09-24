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

    /// <summary>Creates the registry of BMT model readers: the cut-1a NIF reader.</summary>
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

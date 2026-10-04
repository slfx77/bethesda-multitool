using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     A companion source the model shell opens for one input and hands to the Shared operations as their companion
///     resolver (cut-1c plan section 7): <see cref="BethesdaTextureCompanions" /> over a Bethesda data root, or
///     <see cref="ClassicModelCompanions" /> over a classic XnGine install, as
///     <see cref="BethesdaModelWorkflow.OpenTextureCompanions(string, IReadOnlyList{string})" /> chooses. The caller owns
///     the source and keeps it alive until the operation and every returned handle are finished
///     (<see cref="ModelCompanionResolver" />'s contract).
/// </summary>
public interface IModelCompanionSource : IAssetSource
{
    /// <summary>
    ///     Resolves a companion by the name a reader asks for (the <see cref="ModelCompanionResolver" /> contract): empty
    ///     means missing, more than one entry is an ambiguity the reader reports.
    /// </summary>
    /// <param name="owner">The model occurrence whose companion is resolved.</param>
    /// <param name="name">The authored or source-native companion name.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>Every occurrence of this source the name resolves to.</returns>
    ValueTask<IReadOnlyList<ModelSourceItem>> ResolveAsync(ModelSourceItem owner, string name,
        CancellationToken cancellationToken);
}

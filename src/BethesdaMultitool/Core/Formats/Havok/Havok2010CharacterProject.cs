// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>
/// Authored project/character relationships with owned decoded storage and exact source receipts.
/// This is not a selected idle, evaluated behavior state, or qualified layered portrait pose.
/// </summary>
/// <param name="ProjectPath">Selected mesh-root-relative project path.</param>
/// <param name="CharacterPath">Unique character path authored by that project.</param>
/// <param name="RigPath">Authored rig reference; not yet read or bound.</param>
/// <param name="BehaviorPath">Authored entry graph reference; not yet evaluated.</param>
/// <param name="ProjectFile">Owned original project bytes and decoded fields.</param>
/// <param name="CharacterFile">Owned original character bytes and decoded fields.</param>
/// <param name="Animations">Ordered character binding-to-path references, not selected clips.</param>
/// <param name="SourceReceipts">Exact source-plan reads and hashes for the two decoded files.</param>
internal sealed record Havok2010CharacterProject(string ProjectPath, string CharacterPath,
    string RigPath, string BehaviorPath, Havok2010Packfile ProjectFile, Havok2010Packfile CharacterFile,
    ImmutableArray<Havok2010CharacterAnimationReference> Animations,
    ImmutableArray<AssetSelectionReceipt> SourceReceipts)
{
    /// <summary>Resolves a graph clip name through this character's authored binding table, refusing collisions.</summary>
    /// <param name="clipName">Authored hkbClipGenerator animationName; never a search over mounted files.</param>
    /// <returns>The unique selected character asset path.</returns>
    /// <exception cref="InvalidDataException">The name is invalid, absent, or ambiguous in the selected character.</exception>
    internal string ResolveAnimationPath(string clipName)
    {
        var key = Havok2010CharacterProjectResolver.BindingKey(clipName);
        var matches = Animations.Where(animation => string.Equals(
            Havok2010CharacterProjectResolver.BindingKey(animation.BindingName), key,
            StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1)
        {
            throw new InvalidDataException("The authored graph clip has no unique binding in the selected character.");
        }
        return matches[0].AssetPath;
    }
}

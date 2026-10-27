// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored hkbCharacterData identity and nullable string-data relationship.</summary>
/// <param name="Address">Declared virtual object address.</param>
/// <param name="StringData">Exact authored pointer, without choosing a similarly named object.</param>
internal sealed record Havok2010CharacterData(Havok2010Address Address, Havok2010Address? StringData)
{
    /// <summary>Ordered raw property metadata, indexed within this character rather than a referencing graph.</summary>
    public ImmutableArray<Havok2010VariableInfo> CharacterPropertyInfos { get; init; } = [];

    /// <summary>Exact authored value-set reference; no default values are synthesized when absent.</summary>
    public Havok2010Address? CharacterPropertyValues { get; init; }
}

// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Ordered authored bindings and their enable-binding index, without runtime offset caches.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="Bindings">Owned source bindings in their original order.</param>
/// <param name="IndexOfBindingToEnable">Stored enable-binding index, including the minus-one sentinel.</param>
internal sealed record Havok2010VariableBindingSet(
    Havok2010Address Address,
    ImmutableArray<Havok2010VariableBinding> Bindings,
    int IndexOfBindingToEnable);

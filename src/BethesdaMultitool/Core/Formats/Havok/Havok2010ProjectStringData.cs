// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Original project asset lists and path fields, without deriving a behavior state.</summary>
/// <param name="Address">Declared virtual object address.</param>
/// <param name="AnimationFilenames">Authored project animation entries.</param>
/// <param name="BehaviorFilenames">Authored project behavior entries.</param>
/// <param name="CharacterFilenames">Authored character files.</param>
/// <param name="EventNames">Authored event names; no event is selected.</param>
/// <param name="AnimationPath">Stored animation path override.</param>
/// <param name="BehaviorPath">Stored behavior path override.</param>
/// <param name="CharacterPath">Stored character path override.</param>
/// <param name="FullPathToSource">Stored authoring provenance; never opened as a local filesystem path.</param>
/// <param name="RootPath">Stored runtime root field, normally null in the qualified profile.</param>
internal sealed record Havok2010ProjectStringData(Havok2010Address Address,
    ImmutableArray<string?> AnimationFilenames, ImmutableArray<string?> BehaviorFilenames,
    ImmutableArray<string?> CharacterFilenames, ImmutableArray<string?> EventNames,
    string? AnimationPath, string? BehaviorPath, string? CharacterPath, string? FullPathToSource, string? RootPath);

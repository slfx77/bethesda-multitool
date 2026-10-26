// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>An ordered authored character binding name and its project-relative asset resolved in the same source plan.</summary>
/// <param name="Index">Original position in the character binding array.</param>
/// <param name="BindingName">Unmodified authored binding name.</param>
/// <param name="AssetPath">Lexically resolved virtual path beneath the meshes root; not proof of an asset read.</param>
internal sealed record Havok2010CharacterAnimationReference(int Index, string BindingName, string AssetPath);

// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored hkbProjectData identity and nullable string-data relationship.</summary>
/// <param name="Address">Declared virtual object address.</param>
/// <param name="StringData">Exact authored pointer, without choosing a similarly named object.</param>
internal sealed record Havok2010ProjectData(Havok2010Address Address, Havok2010Address? StringData);

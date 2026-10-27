// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Raw fields of one six-byte variable-info entry; unknown kinds remain uninterpreted.</summary>
/// <param name="Role">Stored signed role enumeration.</param>
/// <param name="Flags">Exact role-flag bits.</param>
/// <param name="Type">Stored signed variable-type enumeration.</param>
internal sealed record Havok2010VariableInfo(short Role, ushort Flags, sbyte Type);

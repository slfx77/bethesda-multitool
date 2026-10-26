// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored binding identity without resolving a member or mutating a source object.</summary>
/// <param name="MemberPath">Stored member path, including indexed paths.</param>
/// <param name="VariableIndex">Stored graph variable or character-property index.</param>
/// <param name="BitIndex">Signed bit index, retaining the minus-one sentinel.</param>
/// <param name="BindingType">Uninterpreted signed binding-kind value.</param>
internal sealed record Havok2010VariableBinding(
    string? MemberPath,
    int VariableIndex,
    sbyte BitIndex,
    sbyte BindingType);

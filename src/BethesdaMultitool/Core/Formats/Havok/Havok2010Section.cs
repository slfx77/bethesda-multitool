// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Validated section extents; fixup and end offsets are relative to AbsoluteDataStart.</summary>
/// <param name="Tag">Original section tag.</param>
/// <param name="AbsoluteDataStart">Absolute file offset of the section.</param>
/// <param name="DataLength">Payload extent preceding the local fixup table.</param>
/// <param name="GlobalFixupsOffset">Start of global fixups.</param>
/// <param name="VirtualFixupsOffset">Start of virtual object fixups.</param>
/// <param name="ExportsOffset">Start of export records.</param>
/// <param name="ImportsOffset">Start of import records.</param>
/// <param name="EndOffset">Exclusive section extent including fixup tables.</param>
internal sealed record Havok2010Section(
    string Tag, int AbsoluteDataStart, int DataLength,
    int GlobalFixupsOffset, int VirtualFixupsOffset, int ExportsOffset,
    int ImportsOffset, int EndOffset);

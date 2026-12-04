// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

/// <summary>Original Skyrim Xbox 360's 32-byte, four-influence BSPackedAdditionalGeometryData.</summary>
internal static class NifSkyrimXboxPackedSkin
{
    internal static bool IsOriginalConsole(NifInfo info) =>
        info is { IsBigEndian: true, BinaryVersion: NifVersions.Gamebryo202007, UserVersion: 12, BsVersion: 83 };

    internal static PackedGeometryData Read(ReadOnlySpan<byte> block)
    {
        var layout = NifSkyrimXboxPackedGeometry.Match(block, skinned: true) ??
                     throw new InvalidDataException("Unsupported Skyrim Xbox packed skin channel table.");
        return layout.Read(block);
    }
}

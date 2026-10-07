// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Independent literal compressed bytes and mathematical source declarations for one 4-by-4 BC6H surface.</summary>
/// <param name="Name">Stable fixture identity written into every observation receipt.</param>
/// <param name="Signed">True when the block is read through the BC6H_SF16 view; false selects BC6H_UF16.</param>
/// <param name="BlockHex">The hand-packed 16-byte mode-11 block as 32 hexadecimal digits.</param>
/// <param name="A">Declared first endpoint as red, green and blue ten-bit integers (signed for SF16).</param>
/// <param name="B">Declared second endpoint in the same channel order and range.</param>
/// <param name="Indices">Sixteen raster-order texel indices; texel zero is the three-bit anchor index.</param>
/// <param name="ConstantHalfBits">Literal RGB half bits when every texel shares one index; otherwise null.</param>
internal sealed record Bc6hMode11Vector(
    string Name,
    bool Signed,
    string BlockHex,
    int[] A,
    int[] B,
    int[] Indices,
    ushort[]? ConstantHalfBits);

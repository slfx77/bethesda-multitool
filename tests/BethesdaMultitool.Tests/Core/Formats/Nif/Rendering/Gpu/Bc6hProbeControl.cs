// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Each value names one actual compute-output mutation whose loss the oracle comparison must detect.</summary>
internal enum Bc6hProbeControl
{
    /// <summary>The pristine route: every loaded Float32 bit pattern is stored unchanged.</summary>
    None,

    /// <summary>Clamps every channel to [0, 1], as an LDR or UNORM conversion would.</summary>
    Clamp,

    /// <summary>Exchanges red and blue, as an RGBA/BGRA channel-order error would.</summary>
    SwapRedBlue,

    /// <summary>Reads row three minus y, as a bottom-up versus top-down origin error would.</summary>
    FlipRows,

    /// <summary>Replaces RGB with zero, as an unbound or refused texture would.</summary>
    ZeroRgb,

    /// <summary>Replaces the typed load's alpha of 1.0 with zero.</summary>
    ZeroAlpha
}

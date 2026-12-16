// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, conventions.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Small integer rules that several steps of the format share.</summary>
internal static class Bink2Math
{
    /// <summary>The middle value of three.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Median(int a, int b, int c) =>
        Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));

    /// <summary>
    ///     Continues the line from <paramref name="second" /> to <paramref name="first" /> by one more step,
    ///     limited to the range between the two.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Between(int first, int second) =>
        Math.Clamp((2 * first) - second, Math.Min(first, second), Math.Max(first, second));
}

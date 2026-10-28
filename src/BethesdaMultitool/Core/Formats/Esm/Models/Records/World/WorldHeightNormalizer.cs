namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     Domain-specific normalization for reportable world/cell heights.
/// </summary>
internal static class WorldHeightNormalizer
{
    internal const float MaxReportableAbsHeight = 100_000f;

    // Bethesda's "no explicit water height" marker — written as the IEEE 754 bit pattern
    // 0x7F7FFFFF (float.MaxValue) in XCLW and worldspace DNAM water-height fields. On a CELL it
    // means "use the worldspace default"; on a WRLD it means no default water plane exists.
    // Distinct from "no XCLW present" (null) so authoring intent survives the parse.
    internal const uint NoWaterSentinelBits = 0x7F7FFFFFu;

    // The canonical IEEE-754 value for the no-water sentinel. Any "no explicit water
    // height" marker collapses to this single value so a downstream IsNoWaterSentinel
    // check catches them all.
    internal static float NoWaterSentinel => BitConverter.UInt32BitsToSingle(NoWaterSentinelBits);

    internal static float NormalizeReportableHeight(float value)
    {
        return IsReportableHeight(value) ? value : 0f;
    }

    internal static float? NormalizeReportableHeight(float? value)
    {
        return value.HasValue ? NormalizeReportableHeight(value.Value) : null;
    }

    internal static bool IsReportableHeight(float value)
    {
        return !float.IsNaN(value)
               && !float.IsInfinity(value)
               && MathF.Abs(value) <= MaxReportableAbsHeight;
    }

    internal static bool IsNoWaterSentinel(float value)
    {
        return BitConverter.SingleToUInt32Bits(value) == NoWaterSentinelBits;
    }

    internal static bool IsNoWaterSentinel(float? value)
    {
        return value.HasValue && IsNoWaterSentinel(value.Value);
    }

    // Used from raw-bytes water-height parsers (XCLW / worldspace DNAM water). A real,
    // in-range height passes through unchanged. Everything else — the canonical FLT_MAX
    // sentinel (0x7F7FFFFF), Skyrim's additional "no explicit height" markers (e.g.
    // -2147483648 / ~4.29e9 seen on Tamriel coast cells), and NaN/Inf — collapses to the
    // canonical no-water sentinel. Collapsing rather than clamping to 0 is load-bearing:
    // on a CELL, the water resolver reads the sentinel as "no explicit override — use the
    // worldspace default," whereas a 0 reads as a real sea-level plane and floods the entire
    // cell (the Skyrim "water at the wrong level" bug). On a WRLD, the sentinel instead means
    // no default water plane exists, so the resolver returns null. The exterior water rule does not read the folded
    // value: CellRecord.StoredWaterHeight keeps XCLW's raw float, which EngineCellWater reads as each engine does
    // (Skyrim stores -2147483648 and uses it: the cell is dry).
    internal static float PreserveSentinelOrNormalize(float value)
    {
        return IsReportableHeight(value) ? value : NoWaterSentinel;
    }

    internal static float? PreserveSentinelOrNormalize(float? value)
    {
        return value.HasValue ? PreserveSentinelOrNormalize(value.Value) : null;
    }
}

using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Reads the curve of an NiFloatInterpolator for the material controllers of Fallout 3 and New Vegas (fades and
///     emission multipliers). The retail mesh archives use linear keys, quadratic keys and single values there.
/// </summary>
internal static class NifFloatCurveReader
{
    private const float UnsetMagnitude = 1e30f;

    /// <summary>
    ///     The interpolator's keys, or its single value as a curve without keys; null when neither is usable.
    /// </summary>
    internal static NifMorphScalarCurve? Read(byte[] data, NifInfo nif, BlockInfo interpolator)
    {
        if (interpolator.TypeName != "NiFloatInterpolator" || !IsReadable(data, interpolator, 8))
        {
            return null;
        }

        var dataRef = BinaryUtils.ReadInt32(data, interpolator.DataOffset + 4, nif.IsBigEndian);
        if ((uint)dataRef < (uint)nif.Blocks.Count && nif.Blocks[dataRef] is { TypeName: "NiFloatData" } block)
        {
            if (!NifKeyGroupReader.TryReadDataBlockView(data, nif, block, out var view))
            {
                return null;
            }

            if (view.Count > 0)
            {
                var interpolation = (NifKeyInterpolation)view.KeyType;
                if (!IsSampled(interpolation))
                {
                    return null;
                }

                var quadratic = interpolation == NifKeyInterpolation.Quadratic;
                var keys = new NifMorphScalarKey[view.Count];
                for (var i = 0; i < keys.Length; i++)
                {
                    keys[i] = new NifMorphScalarKey(view.Time(i), view.Value(i, 0),
                        quadratic ? view.Forward(i, 0) : 0f,
                        quadratic ? view.Backward(i, 0) : 0f);
                    if (!IsAuthored(keys[i].Value) || !IsAuthored(keys[i].InTangent) || !IsAuthored(keys[i].OutTangent))
                    {
                        return null;
                    }
                }

                return IsAscending(keys.Select(static key => key.Time))
                    ? new NifMorphScalarCurve(interpolation, 1f, keys)
                    : null;
            }
        }

        var constant = BinaryUtils.ReadFloat(data, interpolator.DataOffset, nif.IsBigEndian);
        return IsAuthored(constant) ? new NifMorphScalarCurve(NifKeyInterpolation.Linear, constant, []) : null;
    }

    /// <summary>The two key types these controllers use in the retail Fallout 3 and New Vegas mesh archives.</summary>
    internal static bool IsSampled(NifKeyInterpolation interpolation) =>
        interpolation is NifKeyInterpolation.Linear or NifKeyInterpolation.Quadratic;

    /// <summary>Whether the key times are finite and never go back.</summary>
    internal static bool IsAscending(IEnumerable<float> times)
    {
        var prior = float.NegativeInfinity;
        foreach (var time in times)
        {
            if (!float.IsFinite(time) || time < prior)
            {
                return false;
            }

            prior = time;
        }

        return true;
    }

    private static bool IsAuthored(float value) => float.IsFinite(value) && MathF.Abs(value) < UnsetMagnitude;

    private static bool IsReadable(byte[] data, BlockInfo block, int size) =>
        block.DataOffset >= 0 && block.Size >= size && (long)block.DataOffset + block.Size <= data.LongLength;
}

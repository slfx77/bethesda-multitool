using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     nif.xml's <c>#RSH#</c>: an unsigned (logical) right shift, as the field values are unsigned bit fields (cut-2
///     package K5: <c>Vertex Desc #RSH# 44</c>, the BSVertexDesc attribute bits). A shift outside 0..63 is an
///     <see cref="ArithmeticException" />, which the strict decoder reports as a data fault.
/// </summary>
internal sealed class ShiftRightNode(IValueNode left, IValueNode right) : IValueNode
{
    public long Eval(IReadOnlyDictionary<string, object> fields)
    {
        var value = left.Eval(fields);
        var count = right.Eval(fields);
        if (count is < 0 or > 63)
        {
            throw new ArithmeticException(string.Create(CultureInfo.InvariantCulture,
                $"a right shift by {count} is outside 0..63"));
        }

        return unchecked((long)((ulong)value >> (int)count));
    }

    public void GatherFields(HashSet<string> fields)
    {
        left.GatherFields(fields);
        right.GatherFields(fields);
    }
}

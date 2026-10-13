using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     nif.xml's '/' and <c>#DIV#</c>: an integer division truncating toward zero (cut-2 package K5:
///     <c>Data Size / Vertex Size</c> of the Skyrim SE NiSkinPartition, <c>Dynamic Data Size / 16</c> of
///     BSDynamicTriShape). A zero divisor is a <see cref="DivideByZeroException" />, which the strict decoder reports as a
///     data fault.
/// </summary>
internal sealed class DivideNode(IValueNode left, IValueNode right) : IValueNode
{
    public long Eval(IReadOnlyDictionary<string, object> fields)
    {
        var dividend = left.Eval(fields);
        var divisor = right.Eval(fields);
        if (divisor == 0)
        {
            throw new DivideByZeroException(string.Create(CultureInfo.InvariantCulture,
                $"{dividend} is divided by 0"));
        }

        return dividend / divisor;
    }

    public void GatherFields(HashSet<string> fields)
    {
        left.GatherFields(fields);
        right.GatherFields(fields);
    }
}

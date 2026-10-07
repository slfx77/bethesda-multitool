using System.Collections;
using System.Globalization;
using System.Reflection;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Compares two model graphs structurally and, when the graph both were derived from is supplied, compares how
///     each of them shares nodes with it. Parity tests use it to hold a rewritten walker to the frozen reflection
///     walker it replaces: same values, same shapes, and the same nodes copied or shared.
///     <para>
///         Structure: both nodes must have the same runtime type. Strings compare ordinally, <see cref="float" /> and
///         <see cref="double" /> bit for bit (so <c>-0.0</c> and <c>0.0</c> differ, and NaN payloads count), other
///         primitives, enums, decimals, dates, time spans and GUIDs with <see cref="object.Equals(object)" />.
///         Dictionaries compare entry by entry in enumeration order, other enumerables item by item by index, and
///         anything else through its public readable properties (through its public fields when it has no such
///         property, as a value tuple or a vector does). A getter that throws compares as the exception's type name.
///     </para>
///     <para>
///         Sharing: at every reference-type node other than a string, whether the expected node is the very object the
///         input graph holds at the same position must equal whether the actual node is. Each pair of nodes is
///         compared once, so cycles terminate.
///     </para>
/// </summary>
internal sealed class ModelGraphEquivalence
{
    private const int MaxDepth = 64;

    private readonly bool _compareSharing;
    private readonly List<string> _differences = [];
    private readonly Dictionary<Type, PropertyInfo[]> _properties = [];
    private readonly Dictionary<object, HashSet<object>> _visited = new(ReferenceEqualityComparer.Instance);

    private ModelGraphEquivalence(bool compareSharing)
    {
        _compareSharing = compareSharing;
    }

    /// <summary>Lists every difference between two graphs; an empty list means they are equivalent.</summary>
    /// <param name="expected">The graph the oracle produced.</param>
    /// <param name="actual">The graph the code under test produced.</param>
    /// <param name="input">The graph both were derived from; when given, sharing is compared too.</param>
    /// <returns>One line per difference, each starting with its path (<c>$</c> is the root).</returns>
    internal static IReadOnlyList<string> Compare(object? expected, object? actual, object? input = null)
    {
        var comparison = new ModelGraphEquivalence(input is not null);
        comparison.Walk(expected, actual, input, "$", 0);
        return comparison._differences;
    }

    private static bool IsLeaf(Type type)
    {
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
               || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan)
               || type == typeof(Guid);
    }

    private static bool LeavesEqual(object expected, object actual)
    {
        return expected switch
        {
            float expectedFloat => BitConverter.SingleToInt32Bits(expectedFloat)
                                   == BitConverter.SingleToInt32Bits((float)actual),
            double expectedDouble => BitConverter.DoubleToInt64Bits(expectedDouble)
                                     == BitConverter.DoubleToInt64Bits((double)actual),
            string expectedText => string.Equals(expectedText, (string)actual, StringComparison.Ordinal),
            _ => expected.Equals(actual)
        };
    }

    private static string Describe(object? value)
    {
        if (value is null)
        {
            return "null";
        }

        return value switch
        {
            string text => $"\"{text}\"",
            float number => string.Create(CultureInfo.InvariantCulture,
                $"{number:R} (bits 0x{BitConverter.SingleToInt32Bits(number):X8})"),
            double number => string.Create(CultureInfo.InvariantCulture,
                $"{number:R} (bits 0x{BitConverter.DoubleToInt64Bits(number):X16})"),
            _ when IsLeaf(value.GetType()) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.GetType().FullName ?? value.GetType().Name
        };
    }

    private static List<object?> Items(IEnumerable sequence)
    {
        var items = new List<object?>();
        foreach (var item in sequence)
        {
            items.Add(item);
        }

        return items;
    }

    private static List<DictionaryEntry> Entries(IDictionary dictionary)
    {
        var entries = new List<DictionaryEntry>();
        foreach (DictionaryEntry entry in dictionary)
        {
            entries.Add(entry);
        }

        return entries;
    }

    private static bool SameShape(Array expected, Array actual)
    {
        if (expected.Rank != actual.Rank)
        {
            return false;
        }

        for (var dimension = 0; dimension < expected.Rank; dimension++)
        {
            if (expected.GetLength(dimension) != actual.GetLength(dimension))
            {
                return false;
            }
        }

        return true;
    }

    private static string SharingWord(bool shares)
    {
        return shares ? "shares" : "copies";
    }

    private static object? Read(PropertyInfo property, object owner)
    {
        try
        {
            return property.GetValue(owner);
        }
        catch (TargetInvocationException exception)
        {
            return $"<getter threw {(exception.InnerException ?? exception).GetType().FullName}>";
        }
    }

    private void Walk(object? expected, object? actual, object? input, string path, int depth)
    {
        if (expected is null || actual is null)
        {
            if (!ReferenceEquals(expected, actual))
            {
                _differences.Add($"{path}: expected {Describe(expected)}, actual {Describe(actual)}");
            }

            return;
        }

        var type = expected.GetType();
        if (type != actual.GetType())
        {
            _differences.Add($"{path}: expected a {type.FullName}, actual a {actual.GetType().FullName}");
            return;
        }

        CompareSharing(expected, actual, input, path);
        if (IsLeaf(type))
        {
            if (!LeavesEqual(expected, actual))
            {
                _differences.Add($"{path}: expected {Describe(expected)}, actual {Describe(actual)}");
            }

            return;
        }

        if (depth > MaxDepth)
        {
            _differences.Add($"{path}: the graph is deeper than {MaxDepth} levels");
            return;
        }

        if (!type.IsValueType && !FirstVisit(expected, actual))
        {
            return;
        }

        CompareStructure(type, expected, actual, input, path, depth);
    }

    private void CompareStructure(Type type, object expected, object actual, object? input, string path, int depth)
    {
        if (expected is IDictionary expectedDictionary)
        {
            CompareDictionaries(expectedDictionary, (IDictionary)actual, input as IDictionary, path, depth);
            return;
        }

        if (expected is IEnumerable expectedSequence)
        {
            CompareSequences(expectedSequence, (IEnumerable)actual, input as IEnumerable, path, depth);
            return;
        }

        var properties = ReadableProperties(type);
        if (properties.Length == 0)
        {
            CompareFields(type, expected, actual, input, path, depth);
            return;
        }

        var inputOwner = input is not null && input.GetType() == type ? input : null;
        foreach (var property in properties)
        {
            var inputValue = inputOwner is null ? null : Read(property, inputOwner);
            Walk(Read(property, expected), Read(property, actual), inputValue, $"{path}.{property.Name}", depth + 1);
        }
    }

    private void CompareFields(Type type, object expected, object actual, object? input, string path, int depth)
    {
        var inputOwner = input is not null && input.GetType() == type ? input : null;
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var inputValue = inputOwner is null ? null : field.GetValue(inputOwner);
            Walk(field.GetValue(expected), field.GetValue(actual), inputValue, $"{path}.{field.Name}", depth + 1);
        }
    }

    private void CompareDictionaries(IDictionary expected, IDictionary actual, IDictionary? input, string path,
        int depth)
    {
        var expectedEntries = Entries(expected);
        var actualEntries = Entries(actual);
        if (expectedEntries.Count != actualEntries.Count)
        {
            _differences.Add($"{path}: expected {expectedEntries.Count} entries, actual {actualEntries.Count}");
            return;
        }

        var inputEntries = input is null ? new List<DictionaryEntry>() : Entries(input);
        for (var index = 0; index < expectedEntries.Count; index++)
        {
            var hasInput = index < inputEntries.Count;
            Walk(expectedEntries[index].Key, actualEntries[index].Key, hasInput ? inputEntries[index].Key : null,
                $"{path}[{index}].Key", depth + 1);
            Walk(expectedEntries[index].Value, actualEntries[index].Value, hasInput ? inputEntries[index].Value : null,
                $"{path}[{index}].Value", depth + 1);
        }
    }

    private void CompareSequences(IEnumerable expected, IEnumerable actual, IEnumerable? input, string path, int depth)
    {
        if (expected is Array expectedArray && actual is Array actualArray && !SameShape(expectedArray, actualArray))
        {
            _differences.Add($"{path}: the arrays have different ranks or lengths");
            return;
        }

        var expectedItems = Items(expected);
        var actualItems = Items(actual);
        if (expectedItems.Count != actualItems.Count)
        {
            _differences.Add($"{path}: expected {expectedItems.Count} items, actual {actualItems.Count}");
            return;
        }

        var inputItems = input is null ? new List<object?>() : Items(input);
        for (var index = 0; index < expectedItems.Count; index++)
        {
            Walk(expectedItems[index], actualItems[index], index < inputItems.Count ? inputItems[index] : null,
                $"{path}[{index}]", depth + 1);
        }
    }

    private void CompareSharing(object expected, object actual, object? input, string path)
    {
        var type = expected.GetType();
        if (!_compareSharing || type.IsValueType || type == typeof(string))
        {
            return;
        }

        var expectedShares = ReferenceEquals(expected, input);
        var actualShares = ReferenceEquals(actual, input);
        if (expectedShares != actualShares)
        {
            _differences.Add($"{path}: sharing differs (expected {SharingWord(expectedShares)} the input node, "
                             + $"actual {SharingWord(actualShares)} it)");
        }
    }

    private bool FirstVisit(object expected, object actual)
    {
        if (!_visited.TryGetValue(expected, out var partners))
        {
            partners = new HashSet<object>(ReferenceEqualityComparer.Instance);
            _visited.Add(expected, partners);
        }

        return partners.Add(actual);
    }

    private PropertyInfo[] ReadableProperties(Type type)
    {
        if (!_properties.TryGetValue(type, out var properties))
        {
            properties = Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
                static property => property.CanRead && property.GetIndexParameters().Length == 0);
            _properties.Add(type, properties);
        }

        return properties;
    }
}

using System.Buffers;
using System.Buffers.Text;
using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Writes one renderer-profiler trace payload as a line of JSON through <see cref="Utf8JsonWriter" />, without
///     reflecting over the values it is handed.
///     <para>
///         The trace used to hand its payload to the reflection serializer, which the trimmed CLI disables, so a trace
///         configured there through <c>FALLOUT_VIEWER_PROFILE_JSONL</c> threw on its first event. This writer accepts
///         the closed set of value shapes the trace producers emit and writes each one with the
///         <see cref="Utf8JsonWriter" /> call the serializer's own converter makes, on a writer with the encoder and
///         indentation the serializer used (the default encoder, no indentation), so every line is byte-identical to
///         the line the serializer wrote:
///     </para>
///     <list type="bullet">
///         <item><description>null, a string, a bool, and a char as a one-character string;</description></item>
///         <item><description>a byte array as a Base64 string;</description></item>
///         <item><description>an enum as its underlying number;</description></item>
///         <item>
///             <description>
///                 every integer type, <see cref="float" />, <see cref="double" /> and <see cref="decimal" /> as a
///                 number (NaN and the infinities throw <see cref="ArgumentException" />, as they did);
///             </description>
///         </item>
///         <item>
///             <description>
///                 <see cref="DateTime" />, <see cref="DateTimeOffset" /> and <see cref="Guid" /> as their round-trip
///                 strings, and <see cref="TimeSpan" /> in its constant ("c") format;
///             </description>
///         </item>
///         <item>
///             <description>
///                 <see cref="Vector2" />, <see cref="Vector3" /> and <see cref="Vector4" /> as <c>{}</c>: their
///                 components are fields, which the serializer does not write;
///             </description>
///         </item>
///         <item><description>a dictionary keyed by strings as an object, in enumeration order;</description></item>
///         <item><description>any other one-dimensional sequence as an array, in its order.</description></item>
///     </list>
///     <para>
///         Anything else throws <see cref="NotSupportedException" /> naming the value's type and its key path, such as
///         <c>actual.Off.Position</c> or <c>expected[2]</c>. An anonymous object, a record or a value tuple is
///         converted where it is built, by <see cref="RendererProfilerTraceObject.From{T}" />. A value the serializer
///         writes through its own properties (a quaternion, a matrix, a URI) or a dictionary keyed by anything but
///         strings needs an arm here that writes exactly what the serializer writes, and a multi-dimensional array is
///         refused because the serializer refuses it too.
///     </para>
///     <para>
///         Depth follows the serializer. Before a value it writes through a converter, the serializer refuses
///         one that sits inside 64 open objects and arrays (its default maximum depth, the root object counted) with a
///         <see cref="JsonException" />, which also stops a payload that contains itself; this writer runs the same
///         check before the same values. The serializer skips the check for an element it writes on its direct path:
///         an element of an array, a <see cref="List{T}" /> or a <see cref="Dictionary{TKey, TValue}" /> (or a type
///         derived from either) whose declared element type is one of the scalar types above, or a nullable one. This
///         writer skips it for the same elements.
///     </para>
/// </summary>
internal static class RendererProfilerTraceJson
{
    /// <summary>The reflection serializer's default <see cref="JsonSerializerOptions.MaxDepth" />.</summary>
    private const int MaxDepth = 64;

    /// <summary>
    ///     The longest constant-format <see cref="TimeSpan" />, <c>-10675199.02:48:05.4775808</c>: the buffer the
    ///     serializer's converter formats into.
    /// </summary>
    private const int MaximumTimeSpanLength = 26;

    /// <summary>
    ///     The element types the serializer writes with one of its own value converters, which is what lets it write
    ///     an array, list or dictionary of them on its direct path. Enums are matched separately.
    /// </summary>
    private static readonly HashSet<Type> DirectlyWrittenTypes =
    [
        typeof(string), typeof(bool), typeof(char), typeof(byte[]),
        typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long),
        typeof(ulong), typeof(float), typeof(double), typeof(decimal),
        typeof(DateTime), typeof(DateTimeOffset), typeof(Guid), typeof(TimeSpan)
    ];

    /// <summary>Writes <paramref name="payload" /> as one JSON object, its fields in enumeration order.</summary>
    /// <param name="payload">The trace event's fields.</param>
    /// <returns>The JSON text: one object, without indentation or a line break.</returns>
    /// <exception cref="NotSupportedException">
    ///     A value, or a dictionary key, is not one of the accepted shapes.
    /// </exception>
    /// <exception cref="JsonException">A value is nested 64 open objects and arrays deep.</exception>
    /// <exception cref="ArgumentException">
    ///     A <see cref="float" /> or <see cref="double" /> value is not finite.
    /// </exception>
    internal static string Serialize(IReadOnlyDictionary<string, object?> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var buffer = new ArrayBufferWriter<byte>();
        var path = new List<(string? Key, int Index)>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        foreach (var field in payload)
        {
            WriteMember(writer, field.Key, field.Value, path, checkDepth: true);
        }

        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes one object member: its name, then its value one path segment deeper.</summary>
    private static void WriteMember(
        Utf8JsonWriter writer,
        string key,
        object? value,
        List<(string? Key, int Index)> path,
        bool checkDepth)
    {
        writer.WritePropertyName(key);
        path.Add((key, -1));
        WriteValue(writer, value, path, checkDepth);
        path.RemoveAt(path.Count - 1);
    }

    /// <summary>
    ///     Writes one value with the <see cref="Utf8JsonWriter" /> call the serializer's converter for its runtime type
    ///     makes, after the serializer's depth check unless the serializer writes the value on its direct path.
    /// </summary>
    private static void WriteValue(
        Utf8JsonWriter writer,
        object? value,
        List<(string? Key, int Index)> path,
        bool checkDepth)
    {
        if (checkDepth && writer.CurrentDepth >= MaxDepth)
        {
            throw new JsonException(
                $"Renderer profiler trace field '{Describe(path)}' is nested deeper than the {MaxDepth}-level limit " +
                "the trace shares with System.Text.Json: a payload that contains itself, or an unbounded structure.");
        }

        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string text:
                writer.WriteStringValue(text.AsSpan());
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case char character:
                writer.WriteStringValue(new ReadOnlySpan<char>(in character));
                break;
            // Exact type only: the runtime lets an sbyte[] or a byte-backed enum array pass `is byte[]`, and the
            // reflection serializer writes those as number arrays, not Base64.
            case byte[] bytes when bytes.GetType() == typeof(byte[]):
                writer.WriteBase64StringValue(bytes);
                break;
            case Enum enumValue:
                WriteEnum(writer, enumValue);
                break;
            case sbyte number:
                writer.WriteNumberValue(number);
                break;
            case byte number:
                writer.WriteNumberValue(number);
                break;
            case short number:
                writer.WriteNumberValue(number);
                break;
            case ushort number:
                writer.WriteNumberValue(number);
                break;
            case int number:
                writer.WriteNumberValue(number);
                break;
            case uint number:
                writer.WriteNumberValue(number);
                break;
            case long number:
                writer.WriteNumberValue(number);
                break;
            case ulong number:
                writer.WriteNumberValue(number);
                break;
            case float number:
                writer.WriteNumberValue(number);
                break;
            case double number:
                writer.WriteNumberValue(number);
                break;
            case decimal number:
                writer.WriteNumberValue(number);
                break;
            case DateTime dateTime:
                writer.WriteStringValue(dateTime);
                break;
            case DateTimeOffset dateTimeOffset:
                writer.WriteStringValue(dateTimeOffset);
                break;
            case Guid guid:
                writer.WriteStringValue(guid);
                break;
            case TimeSpan timeSpan:
                WriteTimeSpan(writer, timeSpan);
                break;
            case Vector2 or Vector3 or Vector4:
                writer.WriteStartObject();
                writer.WriteEndObject();
                break;
            case IDictionary dictionary:
                WriteObject(writer, dictionary, path);
                break;
            case Array { Rank: > 1 } array:
                throw new NotSupportedException(
                    $"Renderer profiler trace field '{Describe(path)}' holds a {TypeName(array)}: a " +
                    "multi-dimensional array, which System.Text.Json refuses too. Write it as an array of arrays " +
                    "where the payload is built.");
            case IEnumerable sequence:
                WriteArray(writer, sequence, path);
                break;
            default:
                throw new NotSupportedException(
                    $"Renderer profiler trace field '{Describe(path)}' holds a {TypeName(value)}, which the trace " +
                    "does not write. Convert an anonymous object, a record or a value tuple where the payload is " +
                    "built (RendererProfilerTraceObject.From), or add an arm to RendererProfilerTraceJson that " +
                    "writes exactly what System.Text.Json writes for the type.");
        }
    }

    /// <summary>
    ///     Writes an enum as its underlying number, as the serializer's default enum converter does: through
    ///     <see cref="long" /> when the underlying type is signed and through <see cref="ulong" /> when it is unsigned,
    ///     so a <see cref="ulong" />-backed value above <see cref="long.MaxValue" /> keeps its value.
    /// </summary>
    private static void WriteEnum(Utf8JsonWriter writer, Enum value)
    {
        if (value.GetTypeCode() is TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64)
        {
            writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNumberValue(Convert.ToUInt64(value, CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    ///     Writes a <see cref="TimeSpan" /> as the serializer's converter does: formatted in the constant ("c") format
    ///     straight to UTF-8, then written as a string.
    /// </summary>
    private static void WriteTimeSpan(Utf8JsonWriter writer, TimeSpan value)
    {
        Span<byte> text = stackalloc byte[MaximumTimeSpanLength];
        _ = Utf8Formatter.TryFormat(value, text, out var written, new StandardFormat('c'));
        writer.WriteStringValue(text[..written]);
    }

    /// <summary>Writes a dictionary keyed by strings as an object, in its enumeration order.</summary>
    private static void WriteObject(Utf8JsonWriter writer, IDictionary dictionary, List<(string? Key, int Index)> path)
    {
        var checkDepth = !WritesElementsDirectly(dictionary);
        writer.WriteStartObject();
        foreach (DictionaryEntry entry in dictionary)
        {
            if (entry.Key is not string key)
            {
                throw new NotSupportedException(
                    $"Renderer profiler trace field '{Describe(path)}' is a dictionary with a {TypeName(entry.Key)} " +
                    "key; the trace writes only dictionaries keyed by strings.");
            }

            WriteMember(writer, key, entry.Value, path, checkDepth);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes a one-dimensional sequence as an array, in its enumeration order.</summary>
    private static void WriteArray(Utf8JsonWriter writer, IEnumerable sequence, List<(string? Key, int Index)> path)
    {
        var checkDepth = !WritesElementsDirectly(sequence);
        writer.WriteStartArray();
        var index = 0;
        foreach (var item in sequence)
        {
            path.Add((null, index));
            WriteValue(writer, item, path, checkDepth);
            path.RemoveAt(path.Count - 1);
            index++;
        }

        writer.WriteEndArray();
    }

    /// <summary>
    ///     Whether the serializer writes the elements of <paramref name="container" /> on its direct path, without the
    ///     depth check: its array, <see cref="List{T}" /> and <see cref="Dictionary{TKey, TValue}" /> converters
    ///     (picked for an array and for any type derived from the two classes) do so when the element type's
    ///     converter is one of its own value converters. Every other sequence and dictionary converter checks each
    ///     element.
    /// </summary>
    private static bool WritesElementsDirectly(object container)
    {
        var type = container.GetType();
        if (type.IsArray)
        {
            return IsDirectlyWritten(type.GetElementType()!);
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (!current.IsGenericType)
            {
                continue;
            }

            var definition = current.GetGenericTypeDefinition();
            if (definition == typeof(List<>))
            {
                return IsDirectlyWritten(current.GetGenericArguments()[0]);
            }

            if (definition == typeof(Dictionary<,>))
            {
                return IsDirectlyWritten(current.GetGenericArguments()[1]);
            }
        }

        return false;
    }

    /// <summary>Whether the serializer writes <paramref name="type" /> with one of its own value converters.</summary>
    private static bool IsDirectlyWritten(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsEnum || DirectlyWrittenTypes.Contains(underlying);
    }

    /// <summary>The full name of <paramref name="value" />'s runtime type, for an error message.</summary>
    private static string TypeName(object? value)
    {
        if (value is null)
        {
            return "null";
        }

        var type = value.GetType();
        return type.FullName ?? type.Name;
    }

    /// <summary>Renders a key path as member names joined by dots, with array indices in brackets.</summary>
    private static string Describe(List<(string? Key, int Index)> path)
    {
        var text = new StringBuilder();
        foreach (var (key, index) in path)
        {
            if (key is null)
            {
                text.Append(CultureInfo.InvariantCulture, $"[{index}]");
                continue;
            }

            if (text.Length > 0)
            {
                text.Append('.');
            }

            text.Append(key);
        }

        return text.ToString();
    }
}

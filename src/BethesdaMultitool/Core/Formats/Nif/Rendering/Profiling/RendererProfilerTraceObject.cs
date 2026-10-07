using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Converts one typed renderer-profiler trace payload (an anonymous object, a record, a record struct or a value
///     tuple) into the ordered field dictionary that <see cref="RendererProfilerTrace.Event" /> writes.
///     <para>
///         The profiler scenario assertions used to hand those objects to the trace as <see cref="object" />, so the
///         writer had to discover their members from the runtime type, which the trimmed CLI cannot prove it keeps.
///         The conversion now happens where the payload is built and its type is known statically: the members come
///         from <c>T</c>, whose public properties the trim analyzer keeps, and the trace receives only plain values,
///         dictionaries and sequences.
///     </para>
///     <para>
///         The dictionary holds exactly the members, in exactly the order, that the reflection serializer writes for
///         the object under the trace's options (no naming policy, no fields): every public instance property with a
///         public getter, indexers excluded, in <see cref="Type.GetProperties(BindingFlags)" /> order. A value tuple
///         has no such property, so it becomes an empty dictionary, written as <c>{}</c> exactly as the tuple was.
///         Member values are kept as they are, so a member that is itself a record or a record struct is converted by
///         its own call.
///     </para>
/// </summary>
internal static class RendererProfilerTraceObject
{
    /// <summary>Returns the public readable properties of <paramref name="value" /> as an ordered dictionary.</summary>
    /// <typeparam name="T">The payload's own type, the type its properties are read from.</typeparam>
    /// <param name="value">The payload, or <see langword="null" />.</param>
    /// <returns>
    ///     <see langword="null" /> for <see langword="null" />; otherwise an ordinal dictionary from property name to
    ///     property value, in declaration order.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     The runtime type of <paramref name="value" /> is not <typeparamref name="T" />: the value was passed as
    ///     <see cref="object" />, as a base or interface type, or as a <see cref="Nullable{T}" />, so
    ///     <typeparamref name="T" /> would not describe the members the reflection serializer writes for it.
    /// </exception>
    [return: NotNullIfNotNull(nameof(value))]
    internal static Dictionary<string, object?>? From<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(T? value)
    {
        if (value is null)
        {
            return null;
        }

        var type = typeof(T);
        var runtimeType = value.GetType();
        if (runtimeType != type)
        {
            throw new ArgumentException(
                $"A trace payload must be converted as its own type: the value is a {runtimeType}, but T is {type}.",
                nameof(value));
        }

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is not { IsPublic: true })
            {
                continue;
            }

            fields.Add(property.Name, property.GetValue(value));
        }

        return fields;
    }
}

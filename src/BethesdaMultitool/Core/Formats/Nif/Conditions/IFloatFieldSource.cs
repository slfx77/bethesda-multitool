namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     A field map that can also resolve a field as a float32, for the strict grammar's float comparisons (cut-2
///     package K6, <see cref="FloatCompareCondNode" />). The NIF block decoder's scope view implements it; the
///     fail-open evaluators never need it.
/// </summary>
internal interface IFloatFieldSource
{
    /// <summary>The field's value as a float32 (0 when declared but absent, as the integer lookup reads it).</summary>
    /// <param name="name">The field name.</param>
    /// <returns>The stored float, or a half float widened exactly.</returns>
    float ResolveFloat(string name);
}

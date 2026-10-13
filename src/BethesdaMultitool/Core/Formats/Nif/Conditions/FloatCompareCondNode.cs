namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     A comparison of one field, read as a float32, with one of nif.xml's float constants (cut-2 package K6): the
///     strict grammar's reading of <c>#FLT_MAX#</c> and <c>#FLT_INF#</c>, as in the BS 130 BSLightingShaderProperty's
///     <c>(Rimlight Power #GTE# #FLT_MAX#) #AND# (Rimlight Power #LT# #FLT_INF#)</c>, which holds exactly when the
///     stored Rimlight Power is float32 max. The comparison is IEEE: a NaN compares false. The field map must resolve
///     floats (<see cref="IFloatFieldSource" />); the integer lookup the other nodes use refuses a float field.
/// </summary>
internal sealed class FloatCompareCondNode(string fieldName, ConditionCompareOp op, float constant) : ICondNode
{
    /// <summary>Compares the field's float32 value with the constant.</summary>
    /// <exception cref="InvalidOperationException">The field map cannot resolve a float.</exception>
    public bool Eval(IReadOnlyDictionary<string, object> fields)
    {
        if (fields is not IFloatFieldSource source)
        {
            throw new InvalidOperationException(
                $"'{fieldName}' is compared with a float constant, which needs a field map that resolves floats.");
        }

        // The constants are never NaN, so CompareTo agrees with IEEE equality here (a NaN value equals neither).
        var value = source.ResolveFloat(fieldName);
        return op switch
        {
            ConditionCompareOp.Gt => value > constant,
            ConditionCompareOp.Gte => value >= constant,
            ConditionCompareOp.Lt => value < constant,
            ConditionCompareOp.Lte => value <= constant,
            ConditionCompareOp.Eq => value.CompareTo(constant) == 0,
            ConditionCompareOp.Neq => value.CompareTo(constant) != 0,
            _ => false
        };
    }

    public void GatherFields(HashSet<string> fields)
    {
        fields.Add(fieldName);
    }
}

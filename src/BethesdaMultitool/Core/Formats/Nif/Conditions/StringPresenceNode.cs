namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     nif.xml's <c>$</c> operand (cut-2 package K7): <c>$Name</c> is 1 when the field <c>Name</c> holds a non-empty
///     string and 0 otherwise, the strict grammar's reading of the BS 155 shaders' <c>cond="!$Name"</c> on their
///     'Shader Property Data' (stored only when the shader names no material file). The reading is measured against
///     "the string index is set", "always" and "never" on every Fallout 76 BSLightingShaderProperty and
///     BSEffectShaderProperty: under it every one of them tiles exactly, an empty Name string storing the data and a
///     non-empty one not, and each alternative mis-tiles a whole category
///     (<c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-census-*.json</c>, control D1). Retail cannot separate
///     it from "the Name names a .bgsm or .bgem file", because every non-empty retail Name does; a Name holding any other
///     text is read as present (nif.xml's token), which is Assumed. The field map must resolve string presence
///     (<see cref="IStringFieldSource" />); the integer lookup the other nodes use refuses a string field.
/// </summary>
internal sealed class StringPresenceNode(string fieldName) : IValueNode
{
    /// <summary>1 when the field holds a non-empty string, else 0.</summary>
    /// <exception cref="InvalidOperationException">The field map cannot resolve string presence.</exception>
    public long Eval(IReadOnlyDictionary<string, object> fields)
    {
        if (fields is not IStringFieldSource source)
        {
            throw new InvalidOperationException(
                $"'${fieldName}' tests a string field, which needs a field map that resolves strings.");
        }

        return source.IsStringPresent(fieldName) ? 1 : 0;
    }

    public void GatherFields(HashSet<string> fields)
    {
        fields.Add(fieldName);
    }
}

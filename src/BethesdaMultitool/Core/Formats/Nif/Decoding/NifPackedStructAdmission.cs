using BethesdaMultitool.Core.Formats.Nif.Conditions;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The struct types whose arrays the block walker keeps packed (<see cref="NifPackedStructArray" />): every element
///     of one array then has the same fields at the same offsets, so the walker decodes element 0 through its generic
///     path, learns the element layout from that decode and takes the remaining elements as one copy of their stored
///     bytes. A candidate is admitted only when the loaded schema proves that shape, the pattern of
///     <see cref="NifBulkElementTable" />; a schema that defines it otherwise silently keeps the element-by-element
///     decode.
/// </summary>
/// <remarks>
///     <para>
///         A struct is admitted when every field it declares (abstract fields excepted: the walker never reads one) has a
///         <c>cond</c> that compiles strictly and names nothing but <c>#ARG#</c>, a <c>length</c> that is a literal (it
///         names nothing), no <c>width</c>, <c>arg</c> or <c>template</c> and no <c>#T#</c> type, and a type that is a
///         basic type of 1, 2, 4 or 8 bytes other than <c>Ref</c>, <c>Ptr</c>, <c>NiFixedString</c>,
///         <c>HeaderString</c> and <c>LineString</c>, an enum stored as such a type, or a struct meeting the same rules
///         with no names at all in its conditions (a nested struct receives no argument) that is none of
///         <c>SizedString</c>, <c>SizedString16</c>, <c>HavokFilter</c>, <c>string</c> and <c>FilePath</c>.
///         <c>since</c>, <c>until</c>, <c>vercond</c>, <c>onlyT</c> and <c>excludeT</c> are allowed: they are constant
///         within one block. The element's argument is evaluated once per array field, so every element sees the same
///         <c>#ARG#</c>.
///     </para>
///     <para>
///         Against the embedded nif.xml the admitted set is exactly <c>BSVertexData</c> and <c>BSVertexDataSSE</c>, the
///         Skyrim SE, Fallout 4 and Fallout 76 vertices (their conditions read the Vertex Desc attributes through
///         <c>#ARG#</c> only). A packed element holds no reference or string, so it can raise no tolerant-mode problem.
///     </para>
/// </remarks>
internal static class NifPackedStructAdmission
{
    private static readonly string[] Candidates =
    [
        "BSVertexData",
        "BSVertexDataSSE"
    ];

    private static readonly HashSet<string> RefusedBasicTypes = new(StringComparer.Ordinal)
    {
        "Ref",
        "Ptr",
        "NiFixedString",
        "HeaderString",
        "LineString"
    };

    private static readonly HashSet<string> RefusedStructs = new(StringComparer.Ordinal)
    {
        "SizedString",
        "SizedString16",
        NifDecodeQuirks.HavokFilterStruct,
        "string",
        "FilePath"
    };

    /// <summary>The empty set: every struct array decodes element by element (the legacy measure walks).</summary>
    public static IReadOnlySet<string> None { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Builds the set of candidate struct types the schema confirms (see the type remarks).</summary>
    /// <param name="schema">The nif.xml definitions.</param>
    public static IReadOnlySet<string> Build(NifSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var admitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in Candidates)
        {
            if (schema.Structs.TryGetValue(candidate, out var structDef) &&
                string.Equals(structDef.Name, candidate, StringComparison.Ordinal) &&
                IsPackable(schema, structDef, true, new HashSet<string>(StringComparer.Ordinal)))
            {
                admitted.Add(candidate);
            }
        }

        return admitted;
    }

    private static bool IsPackable(NifSchema schema, NifStructDef structDef, bool takesArgument,
        HashSet<string> enclosing)
    {
        if (RefusedStructs.Contains(structDef.Name) || !enclosing.Add(structDef.Name))
        {
            return false;
        }

        try
        {
            foreach (var field in structDef.Fields)
            {
                if (!IsPackableField(schema, structDef, field, takesArgument, enclosing))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            enclosing.Remove(structDef.Name);
        }
    }

    private static bool IsPackableField(NifSchema schema, NifStructDef owner, NifFieldDef field, bool takesArgument,
        HashSet<string> enclosing)
    {
        if (field.IsAbstract)
        {
            return true;
        }

        if (field.Width is not null || field.Arg is not null || field.Template is not null ||
            string.Equals(field.Type, "#T#", StringComparison.Ordinal) ||
            NifDecodeQuirks.IsAgdPayload(owner.Name, field.Name))
        {
            return false;
        }

        if (field.Condition is { } condition &&
            !(NifStrictExpressions.TryGetCondition(condition, out var compiledCondition, out _) &&
              NamesOnlyTheArgument(compiledCondition, takesArgument)))
        {
            return false;
        }

        if (field.Length is { } length &&
            !(NifStrictExpressions.TryGetValue(length, out var compiledLength, out _) &&
              compiledLength.ReferencedNames.Count == 0))
        {
            return false;
        }

        return IsPackableType(schema, field.Type, enclosing);
    }

    private static bool NamesOnlyTheArgument(NifStrictExpression expression, bool takesArgument)
    {
        foreach (var name in expression.ReferencedNames)
        {
            if (!takesArgument || !string.Equals(name, NifStrictExpression.ArgumentToken, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The walker's own lookup order (<c>DecodeSingle</c>): basic types, then enums, then structs.</summary>
    private static bool IsPackableType(NifSchema schema, string typeName, HashSet<string> enclosing)
    {
        if (schema.BasicTypes.TryGetValue(typeName, out var basic))
        {
            return IsFixedWidthLeaf(basic);
        }

        if (schema.Enums.TryGetValue(typeName, out var enumDef))
        {
            return schema.BasicTypes.TryGetValue(enumDef.Storage, out var storage) && IsFixedWidthLeaf(storage);
        }

        return schema.Structs.TryGetValue(typeName, out var nested) && IsPackable(schema, nested, false, enclosing);
    }

    private static bool IsFixedWidthLeaf(NifBasicType basic)
    {
        return !RefusedBasicTypes.Contains(basic.Name) && basic.Size is 1 or 2 or 4 or 8;
    }
}

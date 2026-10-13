using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Conditions;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     The additive strict-compile APIs on <see cref="NifConditionExpr" /> and <see cref="NifVersionExpr" />, the
///     version-bound parser, and a pin that the converter's fail-open evaluators are unchanged (cut-2 packages K5 and
///     K6 add the strict grammar's shift, division and float constants).
/// </summary>
public class NifStrictExpressionTests
{
    private static readonly NifVersionContext Fo3 = new() { Version = 0x14020007, UserVersion = 11, BsVersion = 34 };
    private static readonly NifVersionContext Bs26 = new() { Version = 0x14020007, UserVersion = 11, BsVersion = 26 };
    private static readonly NifVersionContext Bs21 = new() { Version = 0x14020007, UserVersion = 11, BsVersion = 21 };
    private static readonly NifVersionContext Oblivion = new() { Version = 0x14000005, UserVersion = 11, BsVersion = 11 };

    /// <summary>The names "Data Size / Vertex Size" references, in order.</summary>
    private static readonly string[] DivisionNames = ["Data Size", "Vertex Size"];

    /// <summary>The one name "Vertex Desc #RSH# 44" references.</summary>
    private static readonly string[] ShiftNames = ["Vertex Desc"];

    /// <summary>The one name the BS 130 backlight condition references.</summary>
    private static readonly string[] BacklightNames = ["Rimlight Power"];

    [Theory]
    [InlineData("Has Normals", "Has Normals")]
    [InlineData("Texture Count #GT# 10", "Texture Count")]
    [InlineData("Use External == 0", "Use External")]
    [InlineData("#ARG# != 0", "#ARG#")]
    [InlineData("(Has Faces) #AND# (Num Strips != 0)", "Has Faces|Num Strips")]
    [InlineData("(Has Normals) #AND# (((Data Flags #BITOR# BS Data Flags) #BITAND# 4096) != 0)",
        "BS Data Flags|Data Flags|Has Normals")]
    public void ConditionForms_CompileStrictlyAndListTheirNames(string expression, string names)
    {
        Assert.True(NifConditionExpr.TryCompileStrict(expression, NifStrictExpressionKind.Condition,
            out var compiled, out var error), error);

        Assert.Equal(names.Split('|'), compiled.ReferencedNames);
    }

    [Theory]
    [InlineData("Num Vertices", "Num Vertices")]
    [InlineData("((Data Flags #BITAND# 63) #BITOR# (BS Data Flags #BITAND# 1))", null)]
    [InlineData("#ARG#", null)]
    [InlineData("1", null)]
    public void ValueForms_CompileStrictly_AndBareNamesAreRecognized(string expression, string? singleField)
    {
        Assert.True(NifConditionExpr.TryCompileStrict(expression, NifStrictExpressionKind.Value,
            out var compiled, out var error), error);

        Assert.Equal(singleField, compiled.SingleFieldName);
    }

    [Fact]
    public void CompiledCondition_EvaluatesTheTangentGate()
    {
        const string gate = "(Has Normals) #AND# (((Data Flags #BITOR# BS Data Flags) #BITAND# 4096) != 0)";
        Assert.True(NifConditionExpr.TryCompileStrict(gate, NifStrictExpressionKind.Condition, out var compiled,
            out _));

        Assert.True(compiled.EvaluateCondition(Fields(("Has Normals", 1), ("Data Flags", 0), ("BS Data Flags", 0x1001))));
        Assert.False(compiled.EvaluateCondition(Fields(("Has Normals", 0), ("Data Flags", 0), ("BS Data Flags", 0x1001))));
        Assert.False(compiled.EvaluateCondition(Fields(("Has Normals", 1), ("Data Flags", 0), ("BS Data Flags", 0x0001))));
    }

    [Theory]
    [InlineData("Count #MUL# 2", "#MUL#")] // unsupported operator: the fail-open parser stops at it
    [InlineData("Num Pixels #MUL# Num Faces", "#MUL#")]
    [InlineData("#FLT_MAX# == 0", "#FLT_MAX#")]
    [InlineData("(Has Normals", null)]
    [InlineData("", null)]
    public void UnsupportedForms_AreRejectedWithAReason(string expression, string? mentioned)
    {
        var kind = expression.Contains("==") || expression.StartsWith('(')
            ? NifStrictExpressionKind.Condition
            : NifStrictExpressionKind.Value;

        var accepted = NifConditionExpr.TryCompileStrict(expression, kind, out _, out var error);

        Assert.False(accepted);
        Assert.False(string.IsNullOrEmpty(error));
        if (mentioned is not null)
        {
            Assert.Contains(mentioned, error);
        }
    }

    /// <summary>
    ///     Cut-2 package K5: the strict grammar divides. "Data Size / Vertex Size" (the Skyrim SE NiSkinPartition length)
    ///     names two fields and evaluates to their integer quotient, and "#DIV#" is the same operator; a zero divisor is an
    ///     arithmetic error, which the decoder reports as a data fault. Control: the converter's fail-open evaluator keeps
    ///     its grammar, reading the whole text as one unknown name worth 0.
    /// </summary>
    [Fact]
    public void SlashDividesInTheStrictGrammarOnly()
    {
        Assert.True(NifConditionExpr.TryCompileStrict("Data Size / Vertex Size", NifStrictExpressionKind.Value,
            out var compiled, out var error), error);

        Assert.Null(compiled.SingleFieldName);
        Assert.Equal(DivisionNames, compiled.ReferencedNames);
        Assert.Equal(3, compiled.EvaluateValue(Fields(("Data Size", 96), ("Vertex Size", 32))));
        Assert.Equal(2, compiled.EvaluateValue(Fields(("Data Size", 95), ("Vertex Size", 32))));
        Assert.Throws<DivideByZeroException>(() => compiled.EvaluateValue(Fields(("Data Size", 96), ("Vertex Size", 0))));

        Assert.True(NifConditionExpr.TryCompileStrict("Num Pivots #DIV# 2", NifStrictExpressionKind.Value,
            out var named, out _));
        Assert.Equal(5, named.EvaluateValue(Fields(("Num Pivots", 10))));

        Assert.Equal(0, NifConditionExpr.EvaluateValue("Data Size / Vertex Size",
            Fields(("Data Size", 96), ("Vertex Size", 32))));
    }

    /// <summary>
    ///     Cut-2 package K5: the strict grammar shifts right, unsigned, binding tighter than #BITAND# (nif.xml's
    ///     <c>arg="Vertex Desc #RSH# 44"</c> selects the BSVertexDesc attribute bits). Control: the fail-open evaluator still
    ///     stops at '#RSH#' and returns the whole descriptor, so the converter is unchanged.
    /// </summary>
    [Fact]
    public void RightShiftIsUnsignedInTheStrictGrammarOnly()
    {
        const long descriptor = 0x0005_B000_7065_040A;
        Assert.True(NifConditionExpr.TryCompileStrict("Vertex Desc #RSH# 44", NifStrictExpressionKind.Value,
            out var compiled, out var error), error);
        Assert.Equal(ShiftNames, compiled.ReferencedNames);
        Assert.Equal(0x5B, compiled.EvaluateValue(Fields(("Vertex Desc", descriptor))));
        Assert.Equal(0x8_0000, compiled.EvaluateValue(Fields(("Vertex Desc", unchecked((long)0x8000_0000_0000_0000)))));

        Assert.True(NifConditionExpr.TryCompileStrict("(#ARG# #BITAND# 0x401) == 0x401",
            NifStrictExpressionKind.Condition, out var condition, out _));
        Assert.True(condition.EvaluateCondition(Fields(("#ARG#", 0x401))));

        Assert.Equal(descriptor, NifConditionExpr.EvaluateValue("Vertex Desc #RSH# 44",
            Fields(("Vertex Desc", descriptor))));
    }

    /// <summary>
    ///     Cut-2 package K6: the strict grammar compares one field with nif.xml's float constants as a float32. The BS 130
    ///     BSLightingShaderProperty stores Backlight Power exactly when Rimlight Power is float32 max, and this condition
    ///     holds for float32 max only: not for the largest float below it, +infinity or NaN. Controls: the fail-open
    ///     evaluator reads both tokens and the float field as 0 and so never holds for float32 max (it would drop
    ///     Backlight Power from every retail block, all of which store it); a float constant on the left, or compared with
    ///     anything but one field name, still does not compile.
    /// </summary>
    [Fact]
    public void FloatConstantsCompareOneFieldAsAFloatInTheStrictGrammarOnly()
    {
        const string backlight = "(Rimlight Power #GTE# #FLT_MAX#) #AND# (Rimlight Power #LT# #FLT_INF#)";
        Assert.True(NifConditionExpr.TryCompileStrict(backlight, NifStrictExpressionKind.Condition, out var compiled,
            out var error), error);
        Assert.Equal(BacklightNames, compiled.ReferencedNames);

        Assert.True(compiled.EvaluateCondition(new FloatFields("Rimlight Power", float.MaxValue)));
        Assert.False(compiled.EvaluateCondition(new FloatFields("Rimlight Power",
            BitConverter.UInt32BitsToSingle(0x7F7FFFFE))));
        Assert.False(compiled.EvaluateCondition(new FloatFields("Rimlight Power", float.PositiveInfinity)));
        Assert.False(compiled.EvaluateCondition(new FloatFields("Rimlight Power", float.NaN)));
        Assert.False(compiled.EvaluateCondition(new FloatFields("Rimlight Power", 2f)));

        var failOpen = new Dictionary<string, object>(StringComparer.Ordinal) { ["Rimlight Power"] = float.MaxValue };
        Assert.False(NifConditionExpr.Evaluate(backlight, failOpen));

        Assert.False(NifConditionExpr.TryCompileStrict("#FLT_MAX# #LTE# Rimlight Power",
            NifStrictExpressionKind.Condition, out _, out var leftError));
        Assert.Contains("#FLT_MAX#", leftError, StringComparison.Ordinal);
        Assert.False(NifConditionExpr.TryCompileStrict("(Rimlight Power #BITAND# 1) #GTE# #FLT_MAX#",
            NifStrictExpressionKind.Condition, out _, out _));
    }

    [Fact]
    public void FailOpenEvaluators_AreUnchanged()
    {
        // The converter's evaluators keep failing open: "#MUL#" and everything after it is dropped, an unknown
        // name reads as 0, and an unknown version macro reads as true. The strict API is additive.
        Assert.Equal(3, NifConditionExpr.EvaluateValue("Count #MUL# 2", Fields(("Count", 3))));
        Assert.False(NifConditionExpr.Evaluate("Missing Field", Fields()));
        Assert.True(NifVersionExpr.Evaluate("#NOT_A_MACRO#", Fo3));
    }

    [Fact]
    public void VersionConditions_CompileStrictlyAndEvaluate()
    {
        Assert.True(NifVersionExpr.TryCompileStrict("#BSVER# #GT# 21", out var emitMult, out _));
        Assert.True(emitMult(Bs26));
        Assert.False(emitMult(Bs21));

        Assert.True(NifVersionExpr.TryCompileStrict("#BS202#", out var bs202, out _));
        Assert.True(bs202(Fo3));
        Assert.False(bs202(Oblivion));

        Assert.True(NifVersionExpr.TryCompileStrict("!#BS202#", out var notBs202, out _));
        Assert.False(notBs202(Fo3));
        Assert.True(notBs202(Oblivion));
    }

    [Theory]
    [InlineData("#BS_NOT_A_MACRO#")]
    [InlineData("#BSVER# #GT# 21 junk")]
    [InlineData("#BSVER# #GT#")]
    [InlineData("")]
    public void VersionConditions_UnknownMacroOrTrailingText_IsRejected(string expression)
    {
        Assert.False(NifVersionExpr.TryCompileStrict(expression, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void KnownMacros_CoverTheCutOneAMacros_AndTokensAreGatheredInOrder()
    {
        foreach (var macro in new[] { "#BS202#", "#NI_BS_LTE_FO3#", "#NI_BS_LT_FO3#", "#NI_BS_LT_FO4#", "#NI_BS_LT_SSE#", "#BS_GTE_FO3#" })
        {
            Assert.True(NifVersionExpr.IsKnownMacro(macro), macro);
            Assert.Contains(macro, NifVersionExpr.KnownMacros);
        }

        Assert.False(NifVersionExpr.IsKnownMacro("#BSVER#"));
        Assert.Equal(new[] { "#VER#", "#AND#", "#NI_BS_LTE_FO3#" },
            NifVersionExpr.GatherTokens("(#VER# == 20.2.0.7) #AND# #NI_BS_LTE_FO3#").ToArray());
    }

    [Theory]
    [InlineData("20.2.0.7", 0x14020007u)]
    [InlineData("10.1.0.106", 0x0A01006Au)]
    [InlineData("3.1", 0x03010000u)]
    [InlineData("3.0", 0x03000000u)]
    [InlineData("3.03", 0x03000300u)]
    [InlineData("V20_5_0_0", 0x14050000u)]
    [InlineData("V3_3_0_13", 0x0303000Du)]
    [InlineData("V20_2_0_7__11_1", 0x14020007u)]
    public void VersionBounds_ParseEveryNifXmlSpelling(string text, uint expected)
    {
        Assert.True(NifStrictExpressions.TryParseVersion(text, out var version));
        Assert.Equal(expected, version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("20.2.0.300")]
    [InlineData("1.2.3.4.5")]
    [InlineData("V20_2_0_7_FO3")]
    public void VersionBounds_RejectMalformedText(string text)
    {
        Assert.False(NifStrictExpressions.TryParseVersion(text, out _));
    }

    /// <summary>
    ///     Why the decoder does not use the converter's version helper: it reads the V-spelling and two-part versions as
    ///     0, which would make <c>since="V20_5_0_0"</c> always true.
    /// </summary>
    [Fact]
    public void ConverterVersionHelper_ReadsShortAndIdSpellingsAsZero()
    {
        Assert.Equal(0u, NifSchemaConverter.ParseVersionString("V20_5_0_0"));
        Assert.Equal(0u, NifSchemaConverter.ParseVersionString("3.1"));
    }

    /// <summary>One float field, resolved as a float (<see cref="IFloatFieldSource" />) and refused as an integer.</summary>
    private sealed class FloatFields(string fieldName, float value)
        : IReadOnlyDictionary<string, object>, IFloatFieldSource
    {
        public object this[string key] => throw new InvalidOperationException($"'{key}' is a float field.");

        public IEnumerable<string> Keys => [fieldName];

        public IEnumerable<object> Values => [value];

        public int Count => 1;

        public float ResolveFloat(string name)
        {
            return string.Equals(name, fieldName, StringComparison.Ordinal)
                ? value
                : throw new InvalidOperationException($"'{name}' is not declared.");
        }

        public bool ContainsKey(string key)
        {
            return string.Equals(key, fieldName, StringComparison.Ordinal);
        }

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out object result)
        {
            throw new InvalidOperationException($"'{key}' is a float field; an integer lookup refuses it.");
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            yield return new KeyValuePair<string, object>(fieldName, value);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    private static Dictionary<string, object> Fields(params (string Name, long Value)[] values)
    {
        return values.ToDictionary(v => v.Name, v => (object)v.Value, StringComparer.Ordinal);
    }
}

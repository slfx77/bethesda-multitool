using BethesdaMultitool.Core.Formats.Nif.Conditions;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifDecodingTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Cut-2 package K7: the nif.xml form the BS 155 shader properties need from the strict block decoder, pinned with a
///     small synthetic definition shaped like BSLightingShaderProperty's: a 'Shader Property Data' stored under
///     <c>cond="!$Name"</c>, which the strict grammar reads as "the Name holds no string" (measured on every Fallout 76
///     shader: TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-census-*.json, control D1).
/// </summary>
public sealed class NifStringPresenceConditionTests
{
    private const string SchemaXml = """
        <niftoolsxml version="0.10.0.0">
          <basic name="uint" integral="true" size="4" />
          <basic name="float" size="4" />
          <basic name="NiFixedString" integral="true" size="4" />
          <niobject name="NiObject" abstract="true" />
          <struct name="TestMaterialFile">
            <field name="Version" type="uint" />
          </struct>
          <struct name="TestShaderData">
            <field name="Alpha" type="float" />
            <field name="Flags" type="uint" />
          </struct>
          <niobject name="TestNamedShader" inherit="NiObject">
            <field name="Name" type="NiFixedString" />
            <field name="Material" type="TestMaterialFile" abstract="true" cond="$Name" />
            <field name="Shader Property Data" type="TestShaderData" cond="!$Name" />
            <field name="Tail" type="uint" />
          </niobject>
          <niobject name="TestCountedShader" inherit="NiObject">
            <field name="Count" type="uint" />
            <field name="Shader Property Data" type="TestShaderData" cond="!$Count" />
            <field name="Tail" type="uint" />
          </niobject>
        </niftoolsxml>
        """;

    private static readonly NifSchema Schema = SchemaFromXml(SchemaXml);

    /// <summary>The one name '!$Name' references in the strict grammar.</summary>
    private static readonly string[] NameOnly = ["Name"];

    /// <summary>
    ///     The data is stored after a Name of index -1 or an empty string, and not after a Name that holds text (a
    ///     material path, or any other text): 16 or 8 bytes tile. Control: each block laid out for the other reading
    ///     is refused by the strict decode's size check, so the Name, not the block size, decides.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(@"materials\k7\shape.bgsm", false)]
    [InlineData("Material0", false)]
    public void ShaderDataIsStoredExactlyWhenTheNameHoldsNoString(string? name, bool stored)
    {
        var block = OneBlock(name, stored).Decode(0, NifDecodeMode.Strict);
        Assert.True(block.IsComplete);
        Assert.Equal(stored ? 16 : 8, block.ConsumedBytes);
        Assert.Equal(stored, block.Root.Contains("Shader Property Data"));
        Assert.False(block.Root.Contains("Material"));
        AssertInteger(block.Root, "Tail", 0xC0FFEE);

        Assert.Throws<NifDecodeException>(() => OneBlock(name, !stored).Decode(0, NifDecodeMode.Strict));
    }

    /// <summary>
    ///     The strict grammar compiles '!$Name' to a presence test of the field Name, which is the only name it
    ///     references. Control: the fail-open evaluator keeps reading '$Name' as a field of that exact spelling, absent
    ///     from the map and so 0, which makes '!$Name' true whatever the Name holds.
    /// </summary>
    [Fact]
    public void DollarNameIsAPresenceTestInTheStrictGrammarOnly()
    {
        Assert.True(NifConditionExpr.TryCompileStrict("!$Name", NifStrictExpressionKind.Condition, out var compiled,
            out var error), error);
        Assert.Equal(NameOnly, compiled.ReferencedNames);
        Assert.Null(compiled.SingleFieldName);

        var withText = new Dictionary<string, object> { ["Name"] = 3 };
        Assert.True(NifConditionExpr.Evaluate("!$Name", withText));
        Assert.Throws<InvalidOperationException>(() => compiled.EvaluateCondition(withText));
    }

    /// <summary>
    ///     A '$' operand names a field that must decode as a string: on an integer field the strict decode faults with a
    ///     Schema failure that names the operand. Control: the same block shape over a Name string decodes (the
    ///     theory above).
    /// </summary>
    [Fact]
    public void ADollarOperandOnANonStringFieldIsASchemaFault()
    {
        var builder = new NifTestFileBuilder(false, 34);
        builder.AddBlock("TestCountedShader", w => w.U32(0).F32(0.5f).U32(7).U32(0xC0FFEE));
        var fault = Assert.Throws<NifDecodeException>(() =>
            Open(builder.Build(), Schema).Decode(0, NifDecodeMode.Strict));
        Assert.Equal(NifDecodeFailureKind.Schema, fault.Failure.Kind);
        Assert.Contains("$Count", fault.Failure.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A TestNamedShader whose Name is <paramref name="name" /> (null: index -1), laid out with the data when
    ///     <paramref name="withData" />: Name, [Alpha 0.5, Flags 7], Tail 0xC0FFEE.
    /// </summary>
    private static NifBlockDecoder OneBlock(string? name, bool withData)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var index = name is null ? -1 : builder.AddString(name);
        builder.AddBlock("TestNamedShader", w =>
        {
            w.StringIndex(index);
            if (withData)
            {
                w.F32(0.5f).U32(7);
            }

            w.U32(0xC0FFEE);
        });
        return Open(builder.Build(), Schema);
    }
}

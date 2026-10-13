using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifDecodingTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Cut-2 package K6: the two nif.xml forms the BS 130 shader properties need from the strict block decoder, pinned
///     with small synthetic definitions shaped like BSLightingShaderProperty's. A field nif.xml marks abstract (the
///     'Material' that stands for the .bgsm or .bgem file, with <c>cond="$Name"</c>) is never stored; and a field whose
///     cond compares a float with <c>#FLT_MAX#</c> and <c>#FLT_INF#</c> (Backlight Power) is stored exactly when that
///     float is float32 max.
/// </summary>
public sealed class NifAbstractFieldAndFloatConditionTests
{
    private const string SchemaXml = """
        <niftoolsxml version="0.10.0.0">
          <basic name="uint" integral="true" size="4" />
          <basic name="float" size="4" />
          <niobject name="NiObject" abstract="true" />
          <struct name="TestMaterialFile">
            <field name="Version" type="uint" />
            <field name="Alpha" type="float" />
          </struct>
          <niobject name="TestAbstractMaterial" inherit="NiObject">
            <field name="Name" type="uint" />
            <field name="Material" type="TestMaterialFile" abstract="true" cond="$Name" />
            <field name="Flags" type="uint" />
          </niobject>
          <niobject name="TestStoredMaterial" inherit="NiObject">
            <field name="Name" type="uint" />
            <field name="Material" type="TestMaterialFile" cond="$Name" />
            <field name="Flags" type="uint" />
          </niobject>
          <niobject name="TestBacklight" inherit="NiObject">
            <field name="Rimlight Power" type="float" />
            <field name="Backlight Power" type="float"
                   cond="(Rimlight Power #GTE# #FLT_MAX#) #AND# (Rimlight Power #LT# #FLT_INF#)" />
            <field name="Tail" type="uint" />
          </niobject>
        </niftoolsxml>
        """;

    private static readonly NifSchema Schema = SchemaFromXml(SchemaXml);

    /// <summary>
    ///     The abstract Material field takes no bytes: Name and Flags tile the 8-byte block exactly and the decoded
    ///     tree holds no Material. Control: the same definition without the abstract attribute evaluates '$Name' (since
    ///     cut-2 package K7 the presence of the Name string, and this Name is an integer), and the strict decode faults
    ///     at Material.
    /// </summary>
    [Fact]
    public void AnAbstractFieldIsNotStored()
    {
        var block = OneBlock("TestAbstractMaterial", w => w.U32(7).U32(0x80400201)).Decode(0, NifDecodeMode.Strict);
        Assert.True(block.IsComplete);
        Assert.Equal(8, block.ConsumedBytes);
        Assert.False(block.Root.Contains("Material"));
        AssertInteger(block.Root, "Flags", 0x80400201);

        var stored = Assert.Throws<NifDecodeException>(() =>
            OneBlock("TestStoredMaterial", w => w.U32(7).U32(0x80400201)).Decode(0, NifDecodeMode.Strict));
        Assert.Equal(NifDecodeFailureKind.Schema, stored.Failure.Kind);
        Assert.Equal("Material", stored.Failure.FieldPath);
        Assert.Contains("$Name", stored.Failure.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Backlight Power is read after a Rimlight Power of float32 max (12 bytes tile) and absent after any other
    ///     value (8 bytes tile), +infinity and NaN included. Control: each block is laid out for the other reading too,
    ///     and the strict decode refuses it on the size check, so the condition, not the block size, decides.
    /// </summary>
    [Theory]
    [InlineData(0x7F7FFFFFu, true)]
    [InlineData(0x7F7FFFFEu, false)]
    [InlineData(0x7F800000u, false)]
    [InlineData(0x7FC00000u, false)]
    [InlineData(0x3F800000u, false)]
    public void BacklightPowerIsStoredExactlyAfterAFloatMaxRimlight(uint rimlightBits, bool stored)
    {
        var block = OneBlock("TestBacklight", w => Backlight(w, rimlightBits, stored)).Decode(0, NifDecodeMode.Strict);
        Assert.True(block.IsComplete);
        Assert.Equal(stored ? 12 : 8, block.ConsumedBytes);
        Assert.Equal(stored, block.Root.Contains("Backlight Power"));
        AssertInteger(block.Root, "Tail", 0xC0FFEE);

        var other = OneBlock("TestBacklight", w => Backlight(w, rimlightBits, !stored));
        Assert.Throws<NifDecodeException>(() => other.Decode(0, NifDecodeMode.Strict));
    }

    private static void Backlight(NifTestBlockWriter w, uint rimlightBits, bool withBacklight)
    {
        w.U32(rimlightBits);
        if (withBacklight)
        {
            w.F32(2f);
        }

        w.U32(0xC0FFEE);
    }

    private static NifBlockDecoder OneBlock(string type, Action<NifTestBlockWriter> write)
    {
        var builder = new NifTestFileBuilder(false, 34);
        builder.AddBlock(type, write);
        return Open(builder.Build(), Schema);
    }
}

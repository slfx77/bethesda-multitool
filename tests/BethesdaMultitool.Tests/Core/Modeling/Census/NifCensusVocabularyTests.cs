using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The NIF name tables the census tags carry (plan section 5.1), pinned against literal values transcribed from the
///     independent probe's enumeration block (<c>tools/scripts/nif_feature_probe.py</c>): the value order of every enum
///     the tags use, the two spellings the probe corrects from nif.xml, and the out-of-range rule (the decimal value).
/// </summary>
/// <remarks>Control: nif.xml's own misspelling <c>Parallax_Occulsion</c> is not in the table.</remarks>
public sealed class NifCensusVocabularyTests
{
    [Fact]
    public void TheEnumOrders_MatchTheProbe()
    {
        Assert.Equal(["ONE", "ZERO", "SRC_COLOR", "INV_SRC_COLOR", "DEST_COLOR", "INV_DEST_COLOR", "SRC_ALPHA",
            "INV_SRC_ALPHA", "DEST_ALPHA", "INV_DEST_ALPHA", "SRC_ALPHA_SATURATE"], NifCensusVocabulary.AlphaFunction);
        Assert.Equal(["ALWAYS", "LESS", "EQUAL", "LESS_EQUAL", "GREATER", "NOT_EQUAL", "GREATER_EQUAL", "NEVER"],
            NifCensusVocabulary.TestFunction);
        Assert.Equal(["NEVER", "LESS", "EQUAL", "LESS_EQUAL", "GREATER", "NOT_EQUAL", "GREATER_EQUAL", "ALWAYS"],
            NifCensusVocabulary.StencilTest);
        Assert.Equal(["CCW_OR_BOTH", "CCW", "CW", "BOTH"], NifCensusVocabulary.StencilDraw);
        Assert.Equal(["CLAMP_S_CLAMP_T", "CLAMP_S_WRAP_T", "WRAP_S_CLAMP_T", "WRAP_S_WRAP_T"],
            NifCensusVocabulary.ClampMode);
        Assert.Equal(["REPLACE", "DECAL", "MODULATE", "HILIGHT", "HILIGHT2"], NifCensusVocabulary.ApplyMode);
        Assert.Equal(["LOOP", "REVERSE", "CLAMP"], NifCensusVocabulary.CycleType);
        Assert.Equal(32, NifCensusVocabulary.ShaderFlags1.Length);
        Assert.Equal(32, NifCensusVocabulary.ShaderFlags2.Length);
        Assert.Equal("ZBuffer_Test", NifCensusVocabulary.ShaderFlags1[31]);
        Assert.Equal("ZBuffer_Write", NifCensusVocabulary.ShaderFlags2[0]);
    }

    [Fact]
    public void TheTwoCorrectedSpellings_AreTheProbes_AndNifXmlsMisspellingIsAbsent()
    {
        Assert.Equal("Parallax_Occlusion", NifCensusVocabulary.ShaderFlags1[28]);
        Assert.Equal("No_Transparency_Multisampling", NifCensusVocabulary.ShaderFlags2[22]);
        Assert.DoesNotContain("Parallax_Occulsion", NifCensusVocabulary.ShaderFlags1);
        Assert.DoesNotContain("No_Transparecny_Multisampling", NifCensusVocabulary.ShaderFlags2);
    }

    [Fact]
    public void AValueOutsideItsTable_IsItsDecimalValue()
    {
        Assert.Equal("SRC_ALPHA", NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, 6));
        Assert.Equal("11", NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, 11));
        Assert.Equal("-1", NifCensusVocabulary.NameOf(NifCensusVocabulary.CycleType, -1));
        Assert.Equal("TBC_KEY", NifCensusVocabulary.KeyTypeName(3));
        Assert.Equal("0", NifCensusVocabulary.KeyTypeName(0));
        Assert.Equal("6", NifCensusVocabulary.KeyTypeName(6));
    }

    [Fact]
    public void TheShaderFamilies_AndTheUnlitShaders_AreTheProbes()
    {
        Assert.Equal("PP", NifCensusVocabulary.ShaderFamily["BSShaderPPLightingProperty"]);
        Assert.Equal("No", NifCensusVocabulary.ShaderFamily["BSShaderNoLightingProperty"]);
        Assert.True(NifCensusVocabulary.UnlitShaders.Contains("TileShaderProperty"));
        Assert.False(NifCensusVocabulary.UnlitShaders.Contains("BSShaderPPLightingProperty"));
    }
}

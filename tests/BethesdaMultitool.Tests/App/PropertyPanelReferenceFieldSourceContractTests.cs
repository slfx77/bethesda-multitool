using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The record panel decides which reflected fields are references through the Core rule
///     ReflectedReferenceFieldRule (tested in the default suite), not through a name list of its own. The panel is App
///     code, compiled by no test, so its call sites are pinned by source.
/// </summary>
public sealed class PropertyPanelReferenceFieldSourceContractTests
{
    [Fact]
    public void Panel_uses_the_core_reference_rule()
    {
        var formatter = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmPropertyFormatter.cs");
        var itemBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmItemPropertyBuilder.cs");

        Assert.DoesNotContain("KnownFormIdFields", formatter, StringComparison.Ordinal);
        Assert.DoesNotContain("KnownFormIdFields", itemBuilder, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ReflectedReferenceFieldRule.IsReferenceField(name, propertyType)", formatter);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ReflectedReferenceFieldRule.IsReferenceField(prop.Name, prop.PropertyType)", formatter);
        SourceContract.AssertContainsIgnoringWhitespace("Category = ReferenceCategory(prop.Name)", formatter);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ReflectedReferenceFieldRule.IsReferenceField(prop.Name, prop.PropertyType)", itemBuilder);
    }
}

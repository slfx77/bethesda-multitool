using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Core decides that a field the stored record does not hold has no value (a projectile's Rotation X/Y/Z and
///     bounce multiplier are null when its DATA is the 68-byte block: ProjectileAbsentFieldsTests, default suite).
///     The record panel shows that decision by listing no row for a null member: the reflection loop of
///     EsmBrowserTreeBuilder hands every remaining member to EsmPropertyFormatter.TryAddCommonProperty, whose
///     FormatPropertyValue returns null for a null value, and a null text adds no row. That loop is App code, compiled
///     by no test, so the three steps are pinned by source; moving the loop to Core is outside this change.
/// </summary>
public sealed class PropertyPanelAbsentValueSourceContractTests
{
    [Fact]
    public void Panel_lists_no_row_for_a_null_member()
    {
        var formatter = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmPropertyFormatter.cs");
        var treeBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserTreeBuilder.cs");

        var formatValue = SourceContract.Extract(formatter, "internal static string? FormatPropertyValue(",
            "if (value is float f)");
        SourceContract.AssertOrderIgnoringWhitespace(formatValue, "if (value == null)", "return null;");

        // TryAddCommonProperty is the formatter's last member: its default branch is the last of these texts.
        SourceContract.AssertOrderIgnoringWhitespace(formatter,
            "internal static bool TryAddCommonProperty(",
            "var valueStr = FormatPropertyValue(prop.Name, value, prop.PropertyType, resolver);",
            "if (valueStr == null)",
            "return true;",
            "Value = valueStr,");

        SourceContract.AssertContainsIgnoringWhitespace(
            "EsmPropertyFormatter.TryAddCommonProperty(properties, prop, value, displayName, type, resolver);",
            treeBuilder);
    }
}

using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     RECORDS-POLISH-1: two App call sites no test compiles, pinned by source; the rules they call are Core and tested
///     in the default suite (RecordsPolishTests). The Records panel's reflection route asks MagicEffectValueRows before
///     it prints a magic effect's Magic School, Resist Value or Actor Value as text, and BuildProperties takes an
///     Oblivion script's view (OblivionScriptFields) with the world objects' view, after the Morrowind route and before
///     the profile, schema-tree and reflection routes. Near miss: HEAD's files, where neither call exists ("-1" and the
///     New Vegas ScriptRecord's rows).
/// </summary>
public sealed class RecordsPolishPanelSourceContractTests
{
    [Fact]
    public void The_panel_asks_the_magic_effect_rows_and_the_Oblivion_script_view()
    {
        var formatter = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmPropertyFormatter.cs");
        var treeBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserTreeBuilder.cs");
        var buildProperties = SourceContract.Extract(treeBuilder,
            "public static List<EsmPropertyEntry> BuildProperties(", "private static void AddCountAndUse(");

        SourceContract.AssertOrderIgnoringWhitespace(formatter,
            "internal static bool TryAddCommonProperty(", "WeatherStructRows.Row(", "MagicEffectValueRows.Row(",
            "FormatPropertyValue(");
        SourceContract.AssertOrderIgnoringWhitespace(buildProperties,
            "if (record is GenericEsmRecord { Tes3: not null } tes3Record && allRecords != null)",
            "OblivionWorldObjectFields.TryBuildForRecord(record, allRecords, resolver, out var oblivionModel)",
            "OblivionScriptFields.TryBuildForRecord(record, allRecords, resolver, out oblivionModel)",
            "var oblivionRows = RecordDetailPropertyAdapter.Convert(oblivionModel);",
            "RecordProfiles.Get(profiled.RecordType, allRecords?.Game ?? BethesdaGame.Unknown) is { } profile",
            "EsmPropertyFormatter.TryAddCommonProperty(properties, prop, value, displayName, type, resolver);");
    }
}

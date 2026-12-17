using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Records panel shows an Oblivion activator, door, furniture, light, static or tree through
///     OblivionWorldObjectFields.TryBuildForRecord (OB-WORLDOBJ-SHOW), whose rows and game gate are tested in Core
///     (OblivionWorldObjectFieldsTests, default suite; OblivionWorldObjectFieldsRetailTests, opt-in). The one call
///     that routes the panel there sits in EsmBrowserTreeBuilder.BuildProperties, App code that no test compiles: its
///     place is pinned by source. It comes after the Morrowind route and before the profile, schema-tree and reflection
///     routes (the reflection route printed the typed record's New Vegas rows); the placements and usage references
///     the typed route added go right after the view's own References rows, so the panel opens one References heading
///     (fix list S1), and Count and Use follow at the end.
/// </summary>
public sealed class OblivionWorldObjectPanelSourceContractTests
{
    [Fact]
    public void Panel_takes_the_Oblivion_world_object_view_before_the_other_routes()
    {
        var treeBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserTreeBuilder.cs");
        var buildProperties = SourceContract.Extract(treeBuilder,
            "public static List<EsmPropertyEntry> BuildProperties(", "private static void AddCountAndUse(");

        SourceContract.AssertOrderIgnoringWhitespace(buildProperties,
            "if (record is GenericEsmRecord { Tes3: not null } tes3Record && allRecords != null)",
            "OblivionWorldObjectFields.TryBuildForRecord(record, allRecords, resolver, out var oblivionModel)",
            "var oblivionRows = RecordDetailPropertyAdapter.Convert(oblivionModel);",
            "EsmWorldPropertyBuilder.AddWorldPlacements(oblivionReferences, record, record.GetType(), placementIndex);",
            "AddUsageReferences(oblivionReferences, oblivionFormId, usageIndex, resolver);",
            "var lastReference = oblivionRows.FindLastIndex(row => row.Category == \"References\");",
            "oblivionRows.InsertRange(lastReference < 0 ? oblivionRows.Count : lastReference + 1, oblivionReferences);",
            "AddCountAndUse(oblivionRows, oblivionFormId, placementIndex, usageIndex);",
            "return PanelRowRules.Apply(oblivionRows);",
            "RecordProfiles.Get(profiled.RecordType, allRecords?.Game ?? BethesdaGame.Unknown) is { } profile",
            "return PanelRowRules.Apply(DecodedTreePropertyAdapter.Convert(schemaGeneric, decodedTree, resolver, " +
            "game: allRecords?.Game ?? BethesdaGame.Unknown));",
            "EsmPropertyFormatter.TryAddCommonProperty(properties, prop, value, displayName, type, resolver);");
    }
}

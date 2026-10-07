using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Pipeline;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin;

/// <summary>
///     Pins <see cref="PipelineModelGroup" />, which replaced the conversion pipeline's runtime-type
///     <c>GetProperty("FormId")</c> and <c>GetProperty("EditorId")</c> lookups (Phase F P76, IL2075) with accessors
///     read from each row's declared model type.
///     <para>
///         The control that matters is <see cref="EveryPipelineRow_IsTypedByItsConcreteModel" />: a row whose model
///         type inferred as <see cref="object" /> or an interface compiles, but every FormID read on it throws, where
///         the runtime-type lookup it replaced worked. Four rows are pinned to the model types the record collection
///         declares, independently of the pipeline.
///     </para>
/// </summary>
public sealed class PipelineModelGroupTests
{
    [Fact]
    public void Accessors_ReadTheModelsFormIdAndEditorId()
    {
        var group = PipelineModelGroup.Of("TEST", new List<NamedModel> { new(0x0001_2345, "MiscFoo") });

        var model = Assert.Single(group.Models);
        Assert.Equal(0x0001_2345u, group.FormIdOf(model));
        Assert.Equal("MiscFoo", group.EditorIdOf(model));
        Assert.Equal(typeof(NamedModel), group.ModelType);
    }

    [Fact]
    public void AModelWithoutEditorIdHasNone_AndAModelWithoutFormIdFailsAsBefore()
    {
        var unnamed = PipelineModelGroup.Of("TEST", new List<UnnamedModel> { new(7) });
        var unnamedModel = Assert.Single(unnamed.Models);
        Assert.Null(unnamed.EditorIdOf(unnamedModel));
        Assert.Equal(7u, unnamed.FormIdOf(unnamedModel));

        var formless = PipelineModelGroup.Of("TEST", new List<FormlessModel> { new("Orphan") });
        var formlessModel = Assert.Single(formless.Models);
        var error = Assert.Throws<InvalidOperationException>(() => formless.FormIdOf(formlessModel));
        Assert.Equal("Model FormlessModel has no FormId property.", error.Message);
    }

    [Fact]
    public void Deconstruction_KeepsTheTupleShapeTheEmissionLoopUses()
    {
        var models = new List<NamedModel> { new(1, "A"), new(2, "B") };

        var (recordType, enumerated) = PipelineModelGroup.Of("LVLI", models);

        Assert.Equal("LVLI", recordType);
        Assert.Same(models, enumerated);
    }

    [Fact]
    public void EveryPipelineRow_IsTypedByItsConcreteModel()
    {
        var rows = PluginConversionPipeline.EnumerateModelsByType(new RecordCollection()).ToList();

        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.False(row.ModelType == typeof(object) || row.ModelType.IsInterface, row.RecordType);
            Assert.Equal(typeof(uint), row.ModelType.GetProperty("FormId")?.PropertyType);
        });

        var byType = rows.ToDictionary(row => row.RecordType, row => row.ModelType, StringComparer.Ordinal);
        Assert.Equal(typeof(GameSettingRecord), byType["GMST"]);
        Assert.Equal(typeof(WeaponRecord), byType["WEAP"]);
        Assert.Equal(typeof(LeveledListRecord), byType["LVLI"]);
        Assert.Equal(typeof(GenericEsmRecord), byType["FLOR"]);
    }

    private sealed record NamedModel(uint FormId, string? EditorId);

    private sealed record UnnamedModel(uint FormId);

    private sealed record FormlessModel(string? EditorId);
}

using System.Reflection;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>Exercises the production RMB diagnostic merge without adding a production test API.</summary>
public sealed class DaggerfallSceneDiagnosticSeverityTests
{
    /// <summary>Overflow aggregation keeps Information-only groups and the highest severity of each mixed group.</summary>
    [Fact]
    public void Merge_OverBound_PreservesEachCodesMaximumSeverity()
    {
        var information = new SceneDiagnostic("facts",
            DocumentText.Raw("source facts"), SceneDiagnosticSeverity.Information);
        var placed = Enumerable.Repeat((Owner: "mesh", Diagnostic: information), ModelDocument.MaximumDiagnostics).ToList();
        placed.Add(("warning-info", new SceneDiagnostic("limitation",
            DocumentText.Raw("facts"), SceneDiagnosticSeverity.Information)));
        placed.Add(("warning", new SceneDiagnostic("limitation", DocumentText.Raw("omitted content"))));
        placed.Add(("error-info", new SceneDiagnostic("failure",
            DocumentText.Raw("facts"), SceneDiagnosticSeverity.Information)));
        placed.Add(("error-warning", new SceneDiagnostic("failure", DocumentText.Raw("fallback"))));
        placed.Add(("error", new SceneDiagnostic("failure",
            DocumentText.Raw("processing failed"), SceneDiagnosticSeverity.Error)));

        var merged = Merge([], placed, []);

        Assert.Equal(4, merged.Count);
        Assert.Equal(SceneDiagnosticSeverity.Information,
            Assert.Single(merged, static diagnostic => diagnostic.Code == "facts").Severity);
        Assert.Equal(SceneDiagnosticSeverity.Warning,
            Assert.Single(merged, static diagnostic => diagnostic.Code == "limitation").Severity);
        Assert.Equal(SceneDiagnosticSeverity.Error,
            Assert.Single(merged, static diagnostic => diagnostic.Code == "failure").Severity);
        Assert.Equal(SceneDiagnosticSeverity.Warning, Assert.Single(merged,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.MeshDiagnosticsAggregated).Severity);
    }

    /// <summary>The under-bound path keeps original instances, including explicit Information and Error.</summary>
    [Fact]
    public void Merge_UnderBound_PreservesDiagnosticInstancesAndSeverity()
    {
        var composed = new SceneDiagnostic("composed", DocumentText.Raw("composed warning"));
        var information = new SceneDiagnostic("facts",
            DocumentText.Raw("source facts"), SceneDiagnosticSeverity.Information);
        var warning = new SceneDiagnostic("omission", DocumentText.Raw("omitted content"));
        var error = new SceneDiagnostic("failure",
            DocumentText.Raw("processing failed"), SceneDiagnosticSeverity.Error);
        var scene = new SceneDiagnostic("scene", DocumentText.Raw("scene facts"), SceneDiagnosticSeverity.Information);

        var merged = Merge([composed], [("mesh-a", information), ("mesh-b", warning), ("mesh-c", error)], [scene]);

        Assert.Collection(merged,
            diagnostic => Assert.Same(composed, diagnostic),
            diagnostic => Assert.Same(information, diagnostic),
            diagnostic => Assert.Same(warning, diagnostic),
            diagnostic => Assert.Same(error, diagnostic),
            diagnostic => Assert.Same(scene, diagnostic));
    }

    /// <summary>Invokes the existing private merge with its exact input types without adding a production test API.</summary>
    private static List<SceneDiagnostic> Merge(IReadOnlyList<SceneDiagnostic> composed,
        List<(string Owner, SceneDiagnostic Diagnostic)> placed, List<SceneDiagnostic> scene)
    {
        var method = typeof(DaggerfallRmbSceneReading).GetMethod("Merge", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return Assert.IsType<List<SceneDiagnostic>>(method.Invoke(null, [composed, placed, scene]));
    }
}

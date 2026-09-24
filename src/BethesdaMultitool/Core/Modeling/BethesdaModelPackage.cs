using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>A Blender package written by <see cref="BethesdaModelWorkflow.PackageAsync" /> without running Blender.</summary>
/// <param name="PackagePath">The fully qualified zip that was published.</param>
/// <param name="Bytes">The published zip's length.</param>
/// <param name="Fidelity">The Blender plan's fidelity report (pure planning; nothing was resolved or run).</param>
/// <param name="BlenderLocated">Whether preflight located a Blender executable (packaging never uses it).</param>
public sealed record BethesdaModelPackage(string PackagePath, long Bytes, ModelFidelityReport Fidelity,
    bool BlenderLocated);

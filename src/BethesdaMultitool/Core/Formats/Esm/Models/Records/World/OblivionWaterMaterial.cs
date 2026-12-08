namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>The material ID and effective optical values of a loaded Oblivion WATR, following the retail PC consumer.</summary>
public sealed record OblivionWaterMaterial(string? MaterialId, IReadOnlyDictionary<string, object?> VisualProperties) : IReflectedEsmModel
{
    /// <summary>TESWaterForm's MNAM comparison at 0x49EE68.</summary>
    public bool IsLava => string.Equals(MaterialId, "lava", StringComparison.OrdinalIgnoreCase);
}

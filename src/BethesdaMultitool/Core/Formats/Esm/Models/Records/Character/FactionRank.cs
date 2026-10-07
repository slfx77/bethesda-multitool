namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;

/// <summary>
///     A faction rank with male/female titles and insignia path.
/// </summary>
public record FactionRank(int RankNumber, string? MaleTitle, string? FemaleTitle, string? Insignia) : IReflectedEsmModel;

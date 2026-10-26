namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;

/// <summary>One authored Fallout BPTD occurrence; PartType addresses the engine's fifteen part slots.</summary>
public sealed record BodyPartDataPart(string? Name, string NodeName, string IkStartNodeName, byte Flags, sbyte PartType) : IReflectedEsmModel;

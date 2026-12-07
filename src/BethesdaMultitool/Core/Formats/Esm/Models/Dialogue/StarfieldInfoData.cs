namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>Starfield INFO's ENAM words, record-header flags and optional GNAM parent INFO group.</summary>
public sealed record StarfieldInfoData(ushort Flags, ushort ResetWord, uint RecordFlags, uint? GroupFormId) : IReflectedEsmModel;

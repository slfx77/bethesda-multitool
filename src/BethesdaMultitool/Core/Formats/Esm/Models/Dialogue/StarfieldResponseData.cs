namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>The three words in a Starfield response's TRDA, including the Wwise media ID.</summary>
public sealed record StarfieldResponseData(uint EmotionKeywordFormId, uint WemFileId, float EmotionOut) : IReflectedEsmModel;

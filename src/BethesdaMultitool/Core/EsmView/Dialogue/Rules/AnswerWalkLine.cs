namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One line of "How the game picks" (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.6): its number from 1 (null for the
///     unnumbered closing note), its words (evidence weaker than read in its own words: " (inferred)", " (our rule)"),
///     and its provenance, the line's tooltip and help text.
/// </summary>
internal sealed record AnswerWalkLine(int? Number, string Text, string Provenance);

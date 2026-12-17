namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One tick of a monster script: which frame of which records it draws.</summary>
/// <param name="RecordBase">The record of view 0; the game draws record base + view (0 to 4).</param>
/// <param name="Frame">The frame of that record.</param>
/// <param name="Flags">The flags set since the step before: 1 the melee strike, 2 the missile; 0 for none.</param>
internal readonly record struct DaggerfallMonsterStep(int RecordBase, int Frame, int Flags);

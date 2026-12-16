namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>A magic effect that acts on an actor at the time of the save.</summary>
/// <param name="Item">The item, spell or enchantment that it comes from.</param>
/// <param name="Effect">The place of the effect in the item's own list.</param>
/// <param name="Magnitude">How strong it is.</param>
/// <param name="Duration">How many seconds it lasts in all, or 0 for an effect without an end.</param>
/// <param name="Elapsed">How many seconds have passed.</param>
public sealed record SavedActiveEffect(SaveRefId Item, int Effect, float Magnitude, float Duration, float Elapsed);

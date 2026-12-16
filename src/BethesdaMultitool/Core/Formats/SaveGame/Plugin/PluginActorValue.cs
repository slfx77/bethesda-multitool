using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>An actor value of the player, such as health: its base and the changes the game keeps beside it.</summary>
/// <param name="Name">The game's own name for it; null for a value a plugin adds.</param>
/// <param name="Record">The value's record; Fallout 4 only.</param>
/// <param name="Base">The base, or null when the save states only changes to the base the game works out.</param>
/// <param name="Changes">X: a permanent change. Y: a temporary one, as by a worn item. Z: damage, below zero.</param>
internal sealed record PluginActorValue(string? Name, SaveRefId? Record, float? Base, Vector3 Changes);

/// <summary>One of Skyrim's 18 skills, in the order of the NPC_ record's DNAM.</summary>
/// <param name="Level">The level training and use have reached.</param>
/// <param name="Experience">The experience toward the next level.</param>
/// <param name="NextLevelExperience">The experience the next level takes.</param>
/// <param name="TimesLegendary">How often the player made the skill legendary.</param>
internal sealed record PluginSkill(float Level, float Experience, float NextLevelExperience, uint TimesLegendary);

/// <summary>A perk the player has.</summary>
internal readonly record struct PluginSavedPerk(SaveRefId Record, byte Rank);

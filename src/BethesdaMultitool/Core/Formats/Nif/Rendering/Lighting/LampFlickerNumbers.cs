namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>
///     The numbers Skyrim and Fallout 4 keep with each lamp (LIGH DATA from offset 28). Oblivion, Fallout 3 and
///     New Vegas have one set for every lamp.
/// </summary>
/// <param name="Speed">One divided by the period the editor shows: a period of 3 is stored as 0.3333.</param>
/// <param name="Amount">The share of the brightness that flickers or pulses, from 0 to 1.</param>
/// <param name="Movement">How far the light moves, in game units.</param>
internal readonly record struct LampFlickerNumbers(float Speed, float Amount, float Movement);

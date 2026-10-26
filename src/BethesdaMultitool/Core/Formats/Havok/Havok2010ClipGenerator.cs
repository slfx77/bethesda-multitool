// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Raw authored clip selection and timing; numeric modes are retained without guessing playback behavior.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="AnimationName">Authored character binding key.</param>
/// <param name="Triggers">Optional declared trigger object.</param>
/// <param name="CropStartAmountLocalTime">Stored beginning crop in local seconds.</param>
/// <param name="CropEndAmountLocalTime">Stored ending crop in local seconds.</param>
/// <param name="StartTime">Stored initial local time.</param>
/// <param name="PlaybackSpeed">Stored playback multiplier.</param>
/// <param name="EnforcedDuration">Stored duration override.</param>
/// <param name="UserControlledTimeFraction">Stored user-controlled fraction.</param>
/// <param name="AnimationBindingIndex">Stored binding index, including its unresolved sentinel.</param>
/// <param name="Mode">Uninterpreted serialized playback mode.</param>
/// <param name="Flags">Uninterpreted serialized clip flags.</param>
internal sealed record Havok2010ClipGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    string? AnimationName,
    Havok2010Address? Triggers,
    float CropStartAmountLocalTime,
    float CropEndAmountLocalTime,
    float StartTime,
    float PlaybackSpeed,
    float EnforcedDuration,
    float UserControlledTimeFraction,
    short AnimationBindingIndex,
    byte Mode,
    byte Flags);


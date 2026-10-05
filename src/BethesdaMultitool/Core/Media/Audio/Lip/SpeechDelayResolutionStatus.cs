namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>Whether an explicitly ordered GMST inventory yields an effective fSpeechDelay setting.</summary>
public enum SpeechDelayResolutionStatus
{
    /// <summary>The last source that defines the setting supplies a finite float; earlier candidates are overridden.</summary>
    Resolved,

    /// <summary>No source defines the setting; no value is substituted, least of all the executable's static zero.</summary>
    Missing,

    /// <summary>The last source defining the setting has multiple definitions, so no winner is unique.</summary>
    Ambiguous,

    /// <summary>The winning definition is not a finite float setting; earlier values are not a fallback.</summary>
    Malformed
}

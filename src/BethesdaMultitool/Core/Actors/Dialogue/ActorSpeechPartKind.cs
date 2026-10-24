namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>The face parts a Fallout 3/New Vegas speech rig binds (Shared docs/m5-lip-clock-binding.md:102-110).</summary>
public enum ActorSpeechPartKind
{
    /// <summary>The race's base head mesh (HeadHuman for the human races).</summary>
    Head,

    /// <summary>The mouth interior (MouthHuman).</summary>
    Mouth,

    /// <summary>The lower teeth (TeethLowerHuman).</summary>
    TeethLower,

    /// <summary>The upper teeth (TeethUpperHuman), which carry no facial channel in the checked human set.</summary>
    TeethUpper,

    /// <summary>The tongue (TongueHuman).</summary>
    Tongue,

    /// <summary>The left eye (EyeLeftHuman).</summary>
    EyeLeft,

    /// <summary>The right eye (EyeRightHuman).</summary>
    EyeRight,

    /// <summary>An original Skyrim HDPT carrier, identified by its exact authored source rather than a Fallout role.</summary>
    AuthoredHeadPart
}

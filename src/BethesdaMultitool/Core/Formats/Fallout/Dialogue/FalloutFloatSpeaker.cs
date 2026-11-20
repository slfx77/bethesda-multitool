namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>Who a float is said by: the object its first argument names (DESIGN-F12 section 4, M7).</summary>
internal enum FalloutFloatSpeaker
{
    /// <summary><c>self_obj</c>: the speaker.</summary>
    Speaker,

    /// <summary><c>dude_obj</c>: the player.</summary>
    Player,

    /// <summary>Any other object (its expression is kept in words).</summary>
    OtherObject
}

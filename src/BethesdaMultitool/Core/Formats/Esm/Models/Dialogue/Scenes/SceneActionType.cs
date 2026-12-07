namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     A Fallout 4 scene action's type, the opening ANAM word of the action (Fallout 4 rule 7: the seven action types;
///     slot +0x40 of each action class's vtable returns 0 to 6, scout-verify E1-9). The names are xEdit's. Not read:
///     the order in which actions that start in the same phase run (rule 7 starts them in the same update).
/// </summary>
public enum SceneActionType : ushort
{
    /// <summary>0: one NPC line from the DATA topic.</summary>
    Dialogue = 0,

    /// <summary>1: the actor runs packages.</summary>
    Package = 1,

    /// <summary>2: a timer.</summary>
    Timer = 2,

    /// <summary>3: the four player options and the NPC's answer to each (Fallout 4 rule 8).</summary>
    PlayerDialogue = 3,

    /// <summary>4: starts the LCEP scenes.</summary>
    StartScene = 4,

    /// <summary>5: the NPC answers the player's last pick (Fallout 4 rule 38).</summary>
    NpcResponse = 5,

    /// <summary>6: a radio line from the DATA topic.</summary>
    Radio = 6,

    // Starfield types are normalized here so that its raw 5 means Radio and 6 means Move.
    Move = 0xFF00,
    Camera,
    Effects,
    Animation,
    Timeline,
    Unknown = ushort.MaxValue
}

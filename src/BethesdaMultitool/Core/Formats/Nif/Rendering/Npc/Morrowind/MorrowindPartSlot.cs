namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Morrowind's biped part slots, numbered as the ARMO and CLOT INDX byte. Morrowind.exe's slot-name array (Steam
///     2026-6-15 executable, VA 0x7895f8, 27 pointers, read as data) lists them in this order; the names here are
///     those names without spaces (measured: ACTORS-MW-BODYPARTS design/scripts/exe_arrays_dump.txt lines 47-73).
/// </summary>
internal enum MorrowindPartSlot
{
    /// <summary>INDX 0, "Head".</summary>
    Head = 0,

    /// <summary>INDX 1, "Hair".</summary>
    Hair = 1,

    /// <summary>INDX 2, "Neck".</summary>
    Neck = 2,

    /// <summary>INDX 3, "Chest" (xEdit's cuirass slot).</summary>
    Chest = 3,

    /// <summary>INDX 4, "Groin".</summary>
    Groin = 4,

    /// <summary>INDX 5, "Skirt".</summary>
    Skirt = 5,

    /// <summary>INDX 6, "Right Hand".</summary>
    RightHand = 6,

    /// <summary>INDX 7, "Left Hand".</summary>
    LeftHand = 7,

    /// <summary>INDX 8, "Right Wrist".</summary>
    RightWrist = 8,

    /// <summary>INDX 9, "Left Wrist".</summary>
    LeftWrist = 9,

    /// <summary>INDX 10, "Shield".</summary>
    Shield = 10,

    /// <summary>INDX 11, "Right Forearm".</summary>
    RightForearm = 11,

    /// <summary>INDX 12, "Left Forearm".</summary>
    LeftForearm = 12,

    /// <summary>INDX 13, "Right Upper Arm".</summary>
    RightUpperArm = 13,

    /// <summary>INDX 14, "Left Upper Arm".</summary>
    LeftUpperArm = 14,

    /// <summary>INDX 15, "Right Foot".</summary>
    RightFoot = 15,

    /// <summary>INDX 16, "Left Foot".</summary>
    LeftFoot = 16,

    /// <summary>INDX 17, "Right Ankle".</summary>
    RightAnkle = 17,

    /// <summary>INDX 18, "Left Ankle".</summary>
    LeftAnkle = 18,

    /// <summary>INDX 19, "Right Knee".</summary>
    RightKnee = 19,

    /// <summary>INDX 20, "Left Knee".</summary>
    LeftKnee = 20,

    /// <summary>INDX 21, "Right Upper Leg".</summary>
    RightUpperLeg = 21,

    /// <summary>INDX 22, "Left Upper Leg".</summary>
    LeftUpperLeg = 22,

    /// <summary>INDX 23, "Right Pauldron".</summary>
    RightPauldron = 23,

    /// <summary>INDX 24, "Left Pauldron".</summary>
    LeftPauldron = 24,

    /// <summary>INDX 25, "Weapon".</summary>
    Weapon = 25,

    /// <summary>INDX 26, "Tail".</summary>
    Tail = 26
}

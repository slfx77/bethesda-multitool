namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Where a part sits on a body, in the order in which creature templates and wearable items list their parts. (The
///     game's own table of equipment slots has another order.)
/// </summary>
internal enum VanBurenBodyPart
{
    /// <summary>A helmet or a hat.</summary>
    Head = 1,

    /// <summary>The hair.</summary>
    Hair,

    /// <summary>A ponytail.</summary>
    Ponytail,

    /// <summary>A mustache.</summary>
    Mustache,

    /// <summary>A beard.</summary>
    Beard,

    /// <summary>Glasses.</summary>
    Eyes,

    /// <summary>The clothes.</summary>
    Body,

    /// <summary>Gloves.</summary>
    Hands,

    /// <summary>Boots.</summary>
    Feet,

    /// <summary>A pack.</summary>
    Back,

    /// <summary>Shoulder pieces.</summary>
    Shoulders,

    /// <summary>The Pip-Boy.</summary>
    Vanity
}

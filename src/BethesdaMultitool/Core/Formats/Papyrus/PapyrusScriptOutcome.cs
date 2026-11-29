namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>
///     How a request for the Papyrus view ended (<see cref="PapyrusScriptViewer" />): each outcome is stated by its
///     view's message; none throws.
/// </summary>
internal enum PapyrusScriptOutcome
{
    /// <summary>The script was read, parsed and decompiled; with a function asked for, that function too.</summary>
    Opened,

    /// <summary>The script opened, but holds no function of the name the record gives.</summary>
    FunctionMissing,

    /// <summary>No loose file and no archive of the Data folder holds the script's path.</summary>
    NotFound,

    /// <summary>
    ///     The script's bytes could not be read (an archive entry that fails to extract, a folder that fails to list).
    /// </summary>
    Unreadable,

    /// <summary>The bytes were read, but the PEX parser or decompiler refused them (Starfield's PEX today).</summary>
    Refused,

    /// <summary>The game has no script folder: it has no Papyrus.</summary>
    NoLocation,

    /// <summary>The session has no Data folder to read from (a memory dump, a save, no file).</summary>
    NoDataFolder
}

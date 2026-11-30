using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     What the conversation reader knows of the install a script came from: its <c>SCRIPTS.LST</c>, its message
///     files by list number, the names from its files, the maps that place each script, and the words' catalog.
/// </summary>
internal sealed record FalloutConversationContext
{
    /// <summary>The install's <c>SCRIPTS.LST</c>, or null: then no script is listed and no text is taken.</summary>
    public FalloutScriptList? List { get; init; }

    /// <summary>The message file of a list number by the list rule, or null when it is not shipped.</summary>
    public Func<int, FalloutMessageFile?> Messages { get; init; } = static _ => null;

    /// <summary>The names from the game's files.</summary>
    public FalloutScriptNames Names { get; init; } = FalloutScriptNames.None;

    /// <summary>
    ///     The maps (stems) that place a script, given its 0-based <c>SCRIPTS.LST</c> lines; null when not known (map
    ///     variables then keep their numbers).
    /// </summary>
    public Func<IReadOnlyList<int>, IReadOnlyList<string>>? MapsOf { get; init; }

    /// <summary>The catalog of the words.</summary>
    public required IStringCatalog Strings { get; init; }

    /// <summary>
    ///     The context of an install's scripts, as <c>dialogue tree</c>, <c>dialogue stats</c> and the Dialogue tab
    ///     read them: its <c>SCRIPTS.LST</c>, its message files by the list rule, the names from its files, and, with a
    ///     carrier index, the maps that place each script (without one, map variables keep their numbers).
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="carriers">The carrier index, or null when it is not built.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <returns>The context.</returns>
    public static FalloutConversationContext Of(
        FalloutScriptInstall install, FalloutCarrierIndex? carriers, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(strings);
        Func<IReadOnlyList<int>, IReadOnlyList<string>>? mapsOf = null;
        if (carriers is not null)
        {
            mapsOf = carriers.MapsOf;
        }

        return new FalloutConversationContext
        {
            List = install.List,
            Messages = install.MessagesFor,
            Names = FalloutScriptNames.Read(install.Read),
            MapsOf = mapsOf,
            Strings = strings
        };
    }
}

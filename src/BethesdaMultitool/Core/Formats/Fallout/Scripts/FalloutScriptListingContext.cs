namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     What a listing knows of the install a script came from: its <c>SCRIPTS.LST</c> and its message files. Without
///     an install (<see cref="None" />) a listing names lists and message numbers but no text.
/// </summary>
internal sealed record FalloutScriptListingContext
{
    /// <summary>No install: no list, no message text.</summary>
    public static FalloutScriptListingContext None { get; } = new();

    /// <summary>The install's <c>SCRIPTS.LST</c>, or null.</summary>
    public FalloutScriptList? List { get; init; }

    /// <summary>The message file of a list number (by the list rule), or null when it is not shipped.</summary>
    public Func<int, FalloutMessageFile?>? Messages { get; init; }
}

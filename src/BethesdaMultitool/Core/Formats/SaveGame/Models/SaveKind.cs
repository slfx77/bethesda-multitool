namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>How a Fallout 3 or New Vegas save came to be.</summary>
public enum SaveKind
{
    /// <summary>The file name does not say it.</summary>
    NotStated,

    /// <summary>Saved by the player in a slot of its own.</summary>
    Manual,

    /// <summary>The quicksave slot.</summary>
    Quick,

    /// <summary>The autosave slot.</summary>
    Automatic
}

/// <summary>
///     Tells the kind of a save by its file name: nothing inside the file holds it. The game writes "autosave",
///     "quicksave" and "Save" with the number (strings of the X360 MemDebug 2010-8-22).
/// </summary>
public static class SaveKinds
{
    /// <summary>Reads the kind from a save's path or file name.</summary>
    public static SaveKind FromFileName(string? path)
    {
        var name = Path.GetFileNameWithoutExtension(path)?.Trim() ?? "";
        if (name.StartsWith("autosave", StringComparison.OrdinalIgnoreCase))
        {
            return SaveKind.Automatic;
        }

        if (name.StartsWith("quicksave", StringComparison.OrdinalIgnoreCase))
        {
            return SaveKind.Quick;
        }

        var numbered = name.StartsWith("save ", StringComparison.OrdinalIgnoreCase) && name.Length > 5 &&
                       char.IsAsciiDigit(name[5]);
        return numbered ? SaveKind.Manual : SaveKind.NotStated;
    }
}

using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     BMT's rule for the script a menu name names (the game's rule is not read): every run of backslashes and slashes
///     becomes one backslash; then <see cref="ShadowkeyScriptFiles.Normalize" /> (slash to backslash, ASCII letters to
///     lower case); then ".s" is appended unless the result ends in ".s"; the key is looked up in the install's script
///     index. Measured with this rule on retail (2026-11-17): 941 of 942 OpenMenu literals name a file; the one that
///     does not is lothcav.s line 88, <c>lothna\\Entrance</c> as read (two backslashes). The scripts are Latin-1 text, one
///     byte one character; the install's binary files are LITTLE-endian (the N-Gage's ARM), which nothing here reads.
///     See docs/formats/reference/shadowkey.md.
/// </summary>
internal static class ShadowkeyMenuNames
{
    /// <summary>The methods whose first argument names a menu, in Basis order: OpenMenu, CreateMenu, SetPrevMenu.</summary>
    public static IReadOnlyList<string> NamingMethods { get; } = ["OpenMenu", "CreateMenu", "SetPrevMenu"];

    /// <summary>The marker calls, in Basis order: MenuBackground, CreatePopupMenu, CreateMenu, SetPrevMenu.</summary>
    public static IReadOnlyList<string> MarkerCalls { get; } =
        ["MenuBackground", "CreatePopupMenu", "CreateMenu", "SetPrevMenu"];

    /// <summary>The key the rule gives, whether or not a file has it.</summary>
    /// <param name="nameAsRead">The name as the reader reads it (escapes taken).</param>
    /// <returns>The key, for example <c>broken1\cagedoor.s</c> for <c>Broken1//CageDoor</c>.</returns>
    public static string KeyOf(string nameAsRead)
    {
        ArgumentNullException.ThrowIfNull(nameAsRead);
        var builder = new StringBuilder(nameAsRead.Length + 2);
        var inSeparators = false;
        foreach (var c in nameAsRead)
        {
            if (c is '\\' or '/')
            {
                if (!inSeparators)
                {
                    builder.Append('\\');
                }

                inSeparators = true;
                continue;
            }

            inSeparators = false;
            builder.Append(c);
        }

        var key = ShadowkeyScriptFiles.Normalize(builder.ToString());
        return key.EndsWith(".s", StringComparison.Ordinal) ? key : key + ".s";
    }

    /// <summary>The key when a script has it, else null.</summary>
    /// <param name="nameAsRead">The name as the reader reads it.</param>
    /// <param name="keys">The keys of the install's script index.</param>
    /// <returns>The key, or null.</returns>
    public static string? Resolve(string nameAsRead, IReadOnlySet<string> keys)
    {
        ArgumentNullException.ThrowIfNull(nameAsRead);
        ArgumentNullException.ThrowIfNull(keys);
        var key = KeyOf(nameAsRead);
        return keys.Contains(key) ? key : null;
    }
}

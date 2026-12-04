using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     BMT's source-reference rule for the script a menu name names: every run of backslashes and slashes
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
        var key = InstallKey(nameAsRead);
        return key.EndsWith(".s", StringComparison.Ordinal) ? key : key + ".s";
    }

    /// <summary>The lookup spelling for this installation, without guessing a loader suffix or a device result.</summary>
    internal static string InstallKey(string nameAsRead)
    {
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

        return ShadowkeyScriptFiles.Normalize(builder.ToString());
    }

    /// <summary>The retail loader appends its extension to the decoded name, including a name already ending in .s.</summary>
    internal static string RequestedPath(string decodedName) => decodedName + ".s";

    /// <summary>The ordinary Back request uses the last backslash, followed by the first dot of the filename.</summary>
    internal static string BackName(string storedPath)
    {
        var stem = storedPath.AsSpan(storedPath.LastIndexOf('\\') + 1);
        var dot = stem.IndexOf('.');
        return string.Concat(dot < 0 ? stem : stem[..dot], "Back");
    }

    /// <summary>Decode one complete quoted source token through the outer member reader, then the method lexer.</summary>
    internal static string? DecodeStoredName(ReadOnlySpan<char> raw)
    {
        if (raw.Length < 2 || raw[0] != '"' || raw[^1] != '"')
        {
            return null;
        }

        var member = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == '\\')
            {
                // The required closing quote guarantees another source character.
                i++;
            }

            member.Append(raw[i]);
        }

        var decoded = new StringBuilder(member.Length);
        for (var i = 1; i < member.Length; i++)
        {
            var c = member[i];
            if (c == '"')
            {
                return i == member.Length - 1 ? decoded.ToString() : null;
            }

            if (c == '\\')
            {
                if (++i >= member.Length)
                {
                    return null;
                }

                c = member[i] switch { 'n' => '\n', 't' => '\t', var escaped => escaped };
            }

            decoded.Append(c);
        }

        return null;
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

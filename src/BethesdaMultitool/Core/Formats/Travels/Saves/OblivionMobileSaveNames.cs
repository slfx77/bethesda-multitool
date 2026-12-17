using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     The game's own names for the numbers an Oblivion mobile save stores, read from the install: the class shown for
///     row r is text id 8 + r (rows 1 to 8, as the stats screen names it), and an item's name is key 1 of its row's
///     block in <c>startup.scr</c> (weapon, armor or potion), both through <c>startup.scr</c>'s own text. The build comes
///     from the text tables the install carries. Nothing here is copied into code: without the install, a save shows
///     numbers.
/// </summary>
/// <param name="Build">The build the install is.</param>
/// <param name="Startup">The parsed <c>startup.scr</c>, or null.</param>
/// <param name="Text">A text id to its text, or null.</param>
internal sealed record OblivionMobileSaveNames(
    OblivionMobileSaveBuild Build,
    OblivionMobileScript? Startup,
    Func<int, string?> Text)
{
    /// <summary>The first class row the stats screen names: row r is text id <see cref="ClassTextBase" /> + r.</summary>
    public const int FirstClassRow = 1;

    /// <summary>The last class row.</summary>
    public const int LastClassRow = 8;

    /// <summary>Row r of the class table is named by text id 8 + r.</summary>
    public const int ClassTextBase = 8;

    /// <summary>No names: every number shows as stored.</summary>
    public static OblivionMobileSaveNames None { get; } = new(OblivionMobileSaveBuild.Unknown, null, static _ => null);

    /// <summary>The class name of a class row, or null.</summary>
    public string? ClassName(int row) =>
        row is >= FirstClassRow and <= LastClassRow ? Text(ClassTextBase + row) : null;

    /// <summary>The name of a row of the weapon (0), armor (1) or potion (2) table, or null.</summary>
    public string? ItemName(int category, int row)
    {
        OblivionMobileBlockKind? kind = category switch
        {
            0 => OblivionMobileBlockKind.Weapon,
            1 => OblivionMobileBlockKind.Armor,
            2 => OblivionMobileBlockKind.Potion,
            _ => null
        };
        return Startup is null || kind is not { } table ? null : OblivionMobileActorTemplates.ItemName(Startup, table, row, Text);
    }

    /// <summary>The names of the install at <paramref name="installRoot" />, or null.</summary>
    /// <param name="installRoot">The JAR, or the folder it was unpacked into.</param>
    /// <returns>Null when the install does not mount or its scripts and tables do not read.</returns>
    public static OblivionMobileSaveNames? TryLoad(string installRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        if (!File.Exists(installRoot) && !Directory.Exists(installRoot))
        {
            return null;
        }

        try
        {
            using var install = TravelsSaveInstall.Mount(BethesdaGame.OblivionMobile, installRoot);
            if (OblivionMobileRecordSource.TryReadStartupContext(install, CancellationToken.None) is not { } context)
            {
                return null;
            }

            var build = context.Interpreter switch
            {
                OblivionMobileInterpreter.English20060714 => OblivionMobileSaveBuild.English,
                OblivionMobileInterpreter.China20070920 or OblivionMobileInterpreter.China20070910 =>
                    OblivionMobileSaveBuild.China,
                _ => OblivionMobileSaveBuild.Unknown
            };
            return new OblivionMobileSaveNames(build, context.Startup, context.StartupText);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

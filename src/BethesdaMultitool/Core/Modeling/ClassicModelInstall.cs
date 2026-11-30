using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     The classic install a model input sits in (cut-1c plan section 7, "Install detection"; section 6.2, step 3),
///     detected once per input path by the model shell: the game, the install root and the markers that identified it.
///     Unless <c>--game</c> was given, the shell turns it into the <see cref="BethesdaModelRegistration.ClassicGameOption" />
///     and <see cref="BethesdaModelRegistration.ClassicGameEvidenceOption" /> app options
///     (<see cref="BethesdaModelWorkflow.CreateAppOptions" />), which the XnGine game identity consults after the
///     container facts and which no NIF read ever sees; whether or not <c>--game</c> was given, the same detection
///     supplies the classic companions' data root (<see cref="BethesdaModelWorkflow.OpenTextureCompanions(string, IReadOnlyList{string})" />).
/// </summary>
/// <remarks>
///     <para>
///         Detection is <see cref="ClassicGameLocator.DetectRootForFile" /> from the input path, which probes the input's
///         folder and at most four of its ancestors for a profile's install markers (Daggerfall: <c>ARENA2\ARCH3D.BSA</c>
///         and <c>ARENA2\MAPS.BSA</c>; Battlespire: <c>GAMEDATA\3D.BS6</c> and <c>GAMEDATA\BSI.BSA</c>; Redguard:
///         <c>WORLD.INI</c> and <c>ENGLISH.RTX</c>, or the 1998 demo's <c>ENGDEMO.RTX</c>). A directory input is first
///         probed as an install root itself (<see cref="ClassicGameLocator.DetectFromDirectory" />), because the
///         walk-up starts at a path's parent and would otherwise miss <c>mesh convert &lt;install root&gt;</c>. Only
///         the marker files' existence is read.
///     </para>
///     <para>
///         Any classic title the locator knows is reported (an Arena or Fallout install too); the XnGine game identity
///         answers nothing for a game it does not serve and says so with a diagnostic, and only an XnGine install
///         (<see cref="IsXnGineGame" />) selects the classic companions.
///     </para>
/// </remarks>
public sealed class ClassicModelInstall
{
    /// <summary>Creates a detection result; see <see cref="Detect" />.</summary>
    private ClassicModelInstall(BethesdaGame game, string root, IReadOnlyList<string> markers)
    {
        Game = game;
        Root = root;
        Markers = markers;
        Evidence = string.Create(CultureInfo.InvariantCulture,
            $"install root {root} (ClassicGameLocator markers {string.Join(", ", markers)})");
    }

    /// <summary>The detected game (a <see cref="BethesdaGame" /> classic title).</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install root: the directory whose markers matched, as a full path.</summary>
    public string Root { get; }

    /// <summary>The profile's install markers that matched, root-relative as the profile spells them.</summary>
    public IReadOnlyList<string> Markers { get; }

    /// <summary>The evidence the shell records beside the game: the root and the markers that identified it.</summary>
    public string Evidence { get; }

    /// <summary>True for an install of a game the XnGine readers serve: Daggerfall, Battlespire or Redguard.</summary>
    public bool IsXnGineGame => Game is BethesdaGame.Daggerfall or BethesdaGame.Battlespire or BethesdaGame.Redguard;

    /// <summary>
    ///     Detects the classic install an input path sits in (see the type remarks), or returns null when no classic
    ///     profile's markers match or the path cannot be resolved.
    /// </summary>
    /// <param name="input">A model file, a directory of models, or an archive.</param>
    /// <returns>The install, or null.</returns>
    public static ClassicModelInstall? Detect(string input)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        string full;
        try
        {
            full = Path.GetFullPath(input);
        }
        catch (Exception error) when (error is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        if (Directory.Exists(full) && ClassicGameLocator.DetectFromDirectory(full) is { } here)
        {
            return new ClassicModelInstall(here.Game, full, here.InstallMarkers);
        }

        return ClassicGameLocator.DetectRootForFile(full) is { } found
            ? new ClassicModelInstall(found.Profile.Game, found.Root, found.Profile.InstallMarkers)
            : null;
    }
}

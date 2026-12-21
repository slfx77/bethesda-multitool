using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Psp;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Formats.SaveGame.Starfield;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>A field the original save reader could decode, grouped for both reports and Explore.</summary>
internal sealed record ClassicSaveField(string Section, string Name, string Value, bool IsSourceName = false);

/// <summary>
///     Fields from one save slot, identified by its primary file or the folder of a numbered J2ME record store.
///     Skyrim and Fallout 4 saves supply header fields and plugin lists (<see cref="PluginSaveHeaderFields" />).
/// </summary>
internal sealed record ClassicSaveDetails(BethesdaGame Game, string SourcePath, IReadOnlyList<ClassicSaveField> Fields)
{
    /// <summary>
    ///     The save's picture as the game shows it, or null when the save holds none or it cannot be drawn (then a
    ///     "Reader" field says why). Arena, Daggerfall, Battlespire, Redguard and Fallout 1 and 2 saves carry one.
    /// </summary>
    public SaveScreenshot? Picture { get; init; }

    /// <summary>
    ///     A second, larger picture beside <see cref="Picture" />: Redguard's <c>SCRN</c>, the 640 x 480 screen the
    ///     game draws back when the save loads. Null for every other game, or when it cannot be drawn.
    /// </summary>
    public SaveScreenshot? Screen { get; init; }

    public static string DisplayFieldName(ClassicSaveField field, Func<string, string> localize) =>
        field.IsSourceName ? field.Name : DisplayLabel(field.Name, localize);

    public static string DisplayLabel(string label, Func<string, string> localize)
    {
        var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
        var display = localize(key);
        return display == key ? label : display;
    }

    /// <summary>The fields of the save at <paramref name="path" />, or null when no classic reader claims it.</summary>
    /// <param name="path">A save file, slot folder or record store.</param>
    /// <param name="installRoot">
    ///     The game's install or null. The J2ME readers use it for names, and Shadowkey uses it to resolve saved templates.
    /// </param>
    public static ClassicSaveDetails? TryRead(string path, string? installRoot = null)
    {
        // A direct file's signature takes precedence over a DOS slot or component name.
        if (File.Exists(path))
        {
            using var input = File.OpenRead(path);
            Span<byte> prefix = stackalloc byte[PluginSaveFile.SignatureLength];
            var count = input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
            var signature = prefix[..count];
            if (PluginSaveFile.HasSignature(signature))
            {
                return PluginSaveHeaderFields.TryRead(path);
            }

            if (signature.StartsWith("BCPS"u8))
            {
                return StarfieldSaveFile.TryRead(path);
            }

            if (OblivionSaveFile.HasSignature(signature))
            {
                return OblivionSaveFile.TryRead(path)?.Describe();
            }

            if (signature.StartsWith("TES3"u8))
            {
                return MorrowindSave.TryRead(path)?.Describe();
            }

            if (signature.StartsWith("EEN2"u8))
            {
                return ClassicVanBurenSaveFields.TryRead(path);
            }

            if (signature.StartsWith("FO3SAVEGAME"u8) || signature.StartsWith("CON "u8) ||
                signature.StartsWith("LIVE"u8) || signature.StartsWith("PIRS"u8))
            {
                return null;
            }
        }

        return OblivionPspSaveFile.TryRead(path) ?? ClassicFalloutSaveFields.TryRead(path) ??
               ClassicRedguardSaveFields.TryRead(path) ??
               ClassicTesSaveFields.TryRead(path) ?? ClassicTravelsSaveFields.TryRead(path, installRoot) ??
               ClassicOblivionMobileSaveFields.TryRead(path, installRoot) ??
               ClassicShadowkeySaveFields.TryRead(path, installRoot);
    }

    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string installRoot) => game switch
    {
        BethesdaGame.Arena or BethesdaGame.Daggerfall or BethesdaGame.Battlespire =>
            ClassicTesSaveFields.EnumeratePaths(game, installRoot),
        BethesdaGame.Fallout1 or BethesdaGame.Fallout2 or BethesdaGame.FalloutTactics =>
            ClassicFalloutSaveFields.EnumeratePaths(game, installRoot),
        BethesdaGame.Redguard => ClassicRedguardSaveFields.EnumeratePaths(installRoot),
        // A plugin game keeps its saves outside the install: the caller passes the Saves folder itself.
        BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Starfield =>
            PluginSaveHeaderFields.EnumeratePaths(game, installRoot),
        BethesdaGame.Stormhold or BethesdaGame.Dawnstar => ClassicTravelsSaveFields.EnumeratePaths(game, installRoot),
        // The Van Buren demo, too, writes outside its install: the caller passes its Characters folder.
        BethesdaGame.VanBuren => ClassicVanBurenSaveFields.EnumeratePaths(installRoot),
        BethesdaGame.OblivionMobile => ClassicOblivionMobileSaveFields.EnumeratePaths(installRoot),
        BethesdaGame.Shadowkey => ClassicShadowkeySaveFields.EnumeratePaths(installRoot),
        _ => []
    };
}

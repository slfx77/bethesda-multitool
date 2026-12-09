using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>A field the original save reader could decode, grouped for both reports and Explore.</summary>
internal sealed record ClassicSaveField(string Section, string Name, string Value, bool IsSourceName = false);

/// <summary>
///     Fields from one save slot, identified by its primary file: a classic game's slot, or the header and plugin
///     lists of a Skyrim or Fallout 4 save (<see cref="PluginSaveHeaderFields" />).
/// </summary>
internal sealed record ClassicSaveDetails(BethesdaGame Game, string SourcePath, IReadOnlyList<ClassicSaveField> Fields)
{
    public static string DisplayFieldName(ClassicSaveField field, Func<string, string> localize) =>
        field.IsSourceName ? field.Name : DisplayLabel(field.Name, localize);

    public static string DisplayLabel(string label, Func<string, string> localize)
    {
        var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
        var display = localize(key);
        return display == key ? label : display;
    }

    public static ClassicSaveDetails? TryRead(string path)
    {
        // A direct file's signature takes precedence over a DOS slot or component name.
        if (File.Exists(path))
        {
            using var input = File.OpenRead(path);
            Span<byte> prefix = stackalloc byte[PluginSaveHeaderFields.SignatureLength];
            var count = input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
            var signature = prefix[..count];
            if (PluginSaveHeaderFields.HasSignature(signature))
            {
                return PluginSaveHeaderFields.TryRead(path);
            }

            if (signature.StartsWith("FO3SAVEGAME"u8) || signature.StartsWith("CON "u8) ||
                signature.StartsWith("LIVE"u8) || signature.StartsWith("PIRS"u8))
            {
                return null;
            }
        }

        return ClassicFalloutSaveFields.TryRead(path) ?? ClassicTesSaveFields.TryRead(path);
    }

    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string installRoot) => game switch
    {
        BethesdaGame.Arena or BethesdaGame.Daggerfall or BethesdaGame.Battlespire =>
            ClassicTesSaveFields.EnumeratePaths(game, installRoot),
        BethesdaGame.Fallout1 or BethesdaGame.Fallout2 or BethesdaGame.FalloutTactics =>
            ClassicFalloutSaveFields.EnumeratePaths(game, installRoot),
        // A plugin game keeps its saves outside the install: the caller passes the Saves folder itself.
        BethesdaGame.Skyrim or BethesdaGame.Fallout4 => PluginSaveHeaderFields.EnumeratePaths(game, installRoot),
        _ => []
    };
}

using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Modeling.Scene;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     Reads the six merchant and informant tables, and TEMPLATE.DAT for the town conversation, through Arena's normal
///     install file access.
/// </summary>
internal static class ArenaDialogueInstall
{
    internal static IReadOnlyList<ArenaHaggleText> Read(string path, CancellationToken cancellationToken = default) =>
        ReadAll(path, cancellationToken).Tables;

    /// <summary>The six tables that read and TEMPLATE.DAT, or null when the install holds none.</summary>
    internal static (IReadOnlyList<ArenaHaggleText> Tables, ArenaTemplateDat? Template) ReadAll(string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var source = Path.GetFullPath(path);
        if (Directory.Exists(source))
        {
            // Explore may supply the Steam wrapper or the ARENA data folder itself.
            if (GameSourceResolver.ResolveFolder(source, cancellationToken) is
                { Game: BethesdaGame.Arena, InstallRoot: { } install })
            {
                source = install;
            }
        }
        else if (!File.Exists(source))
        {
            throw new FileNotFoundException("The Arena dialogue source does not exist.", source);
        }
        else if (!SceneDiscImage.IsDiscImage(source) && !FloppyImage.IsCandidate(source) &&
                 !ArenaInstallerArchive.IsAnchorName(source))
        {
            source = ArenaLevelLibrary.FindDataRoot(source) ?? Path.GetDirectoryName(source)!;
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, source);
        var files = library.ListFiles(".DAT").ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);
        var tables = new List<ArenaHaggleText>();
        foreach (var kind in Enum.GetValues<ArenaHaggleKind>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files.TryGetValue(ArenaHaggleText.FileNameFor(kind), out var file) &&
                library.ReadFile(file.Name, out _) is { } bytes)
            {
                tables.Add(ArenaHaggleText.Parse(kind, bytes));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var template = files.TryGetValue(ArenaTemplateDat.FileName, out var templateFile) &&
                       library.ReadFile(templateFile.Name, out _) is { } templateBytes
            ? ArenaTemplateDat.Parse(templateBytes)
            : null;
        cancellationToken.ThrowIfCancellationRequested();
        return (tables, template);
    }
}

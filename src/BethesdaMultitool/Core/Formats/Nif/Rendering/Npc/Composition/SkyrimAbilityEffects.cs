using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Runs the start of the scripts of a Skyrim person's abilities and says what stays on the person: effect models, such
///     as the smoke around a shade, and clothes, such as the cloud that a storm atronach wears.
/// </summary>
internal static class SkyrimAbilityEffects
{
    /// <summary>The archive with the scripts of the game holds no models, so the open model archives leave it out.</summary>
    private const string ScriptArchive = "*Misc*.bsa";

    private static readonly Logger Log = Logger.Instance;

    /// <summary>Returns the clothes after the scripts have run, and the effect models.</summary>
    /// <param name="person">The person with the scripts of its abilities.</param>
    /// <param name="archives">The open model archives; they also name the game's folder.</param>
    /// <param name="caches">Keeps the scripts that have been read.</param>
    /// <param name="equipment">The clothes before the scripts.</param>
    internal static (IReadOnlyList<EquippedItem> Equipment, IReadOnlyList<string> Models) Start(NpcAppearance person,
        MeshArchiveSet archives, NpcCompositionCaches caches, IReadOnlyList<EquippedItem> equipment)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(archives);
        ArgumentNullException.ThrowIfNull(caches);
        ArgumentNullException.ThrowIfNull(equipment);
        if (person.SkyrimScripts.Count == 0)
        {
            return (equipment, []);
        }

        var worn = equipment.ToList();
        var models = new List<string>();
        foreach (var ability in person.SkyrimScripts)
        {
            if (!caches.Scripts.TryGetValue(ability.Script.Name, out var script))
            {
                script = Read(ability.Script.Name, archives);
                caches.Scripts.Add(ability.Script.Name, script);
            }

            if (script is null)
            {
                continue;
            }

            var outcome = EffectScriptStart.Follow(script, ability.Script.Properties, person.IsFemale);
            models.AddRange(outcome.Played.Where(ability.Models.ContainsKey).Select(effect => ability.Models[effect]));
            foreach (var armor in outcome.Equipped.Where(ability.Clothes.ContainsKey))
            {
                PutOn(worn, ability.Clothes[armor]);
            }
        }

        return (worn, models.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>Putting an item on takes off every earlier one on the same body slots.</summary>
    private static void PutOn(List<EquippedItem> worn, IReadOnlyList<EquippedItem> pieces)
    {
        var slots = pieces.Aggregate(0u, static (mask, piece) => mask | piece.BipedFlags);
        worn.RemoveAll(earlier => (earlier.BipedFlags & slots) != 0);
        worn.AddRange(pieces);
    }

    private static PexFile? Read(string name, MeshArchiveSet archives)
    {
        var path = PapyrusScriptLocator.CandidatePath(BethesdaGame.Skyrim, name)!;
        try
        {
            var bytes = archives.Selection.Probe(path).Selected is not null && archives.TryExtractFile(path, out var changed, out _)
                ? changed
                : ReadFromGame(path, archives);
            return bytes is null ? null : PexParser.Parse(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Warn("Skyrim script {0} cannot be read: {1}", path, error.Message);
            return null;
        }
    }

    private static byte[]? ReadFromGame(string path, MeshArchiveSet archives)
    {
        var folders = archives.ArchivePaths.Select(Path.GetDirectoryName).OfType<string>();
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var files = GameFileSystem.OpenArchiveSubset(folder, [ScriptArchive], registry: ArchiveHandleRegistry.Shared);
            if (files.TryReadAllBytes(path) is { } bytes)
            {
                return bytes;
            }
        }

        return null;
    }
}

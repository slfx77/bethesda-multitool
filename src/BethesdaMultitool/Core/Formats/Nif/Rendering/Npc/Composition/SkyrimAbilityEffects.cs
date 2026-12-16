using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>What the abilities and scripts of a Skyrim person leave on it.</summary>
/// <param name="Equipment">The clothes after the scripts have run.</param>
/// <param name="Models">The effect models, such as the smoke around a shade.</param>
/// <param name="Look">The glow over the body and its opacity; null for a person of flesh and blood.</param>
internal sealed record SkyrimPersonEffects(
    IReadOnlyList<EquippedItem> Equipment,
    IReadOnlyList<string> Models,
    BethesdaGhostLook? Look);

/// <summary>
///     Runs the start of the scripts of a Skyrim person and of its abilities and says what stays on the person: effect
///     models, such as the smoke around a shade, clothes, such as the cloud that a storm atronach wears, and the pale light
///     over the see-through body of a ghost.
/// </summary>
internal static class SkyrimAbilityEffects
{
    /// <summary>The archive with the scripts of the game holds no models, so the open model archives leave it out.</summary>
    private const string ScriptArchive = "*Misc*.bsa";

    private static readonly Logger Log = Logger.Instance;

    /// <summary>Returns the clothes, the effect models and the ghostly look after the scripts have run.</summary>
    /// <param name="person">The person with its scripts and those of its abilities.</param>
    /// <param name="archives">The open model archives; they also name the game's folder.</param>
    /// <param name="caches">Keeps the scripts that have been read.</param>
    /// <param name="equipment">The clothes before the scripts.</param>
    internal static SkyrimPersonEffects Start(NpcAppearance person, MeshArchiveSet archives, NpcCompositionCaches caches,
        IReadOnlyList<EquippedItem> equipment)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(archives);
        ArgumentNullException.ThrowIfNull(caches);
        ArgumentNullException.ThrowIfNull(equipment);
        var worn = equipment.ToList();
        var models = new List<string>();
        var glows = new List<BethesdaBodyGlow>();
        var abilities = new List<SkyrimAbility> { person.SkyrimAbilities };
        float? ownOpacity = null;
        foreach (var script in person.SkyrimScripts)
        {
            if (Find(script.Script.Name, archives, caches) is not { } file)
            {
                continue;
            }

            var outcome = EffectScriptStart.FollowPerson(file, script.Script.Properties, person.IsFemale);
            models.AddRange(outcome.Played.Where(script.Models.ContainsKey).Select(effect => script.Models[effect]));
            glows.AddRange(outcome.Played.Where(script.Glows.ContainsKey).Select(effect => script.Glows[effect]));
            abilities.AddRange(outcome.Learned.Where(script.Abilities.ContainsKey).Select(spell => script.Abilities[spell]));
            ownOpacity = outcome.Opacity ?? ownOpacity;
        }

        float? givenOpacity = null;
        foreach (var ability in abilities)
        {
            glows.AddRange(ability.Glows);
            foreach (var script in ability.Scripts)
            {
                if (Find(script.Script.Name, archives, caches) is not { } file)
                {
                    continue;
                }

                var outcome = EffectScriptStart.Follow(file, script.Script.Properties, person.IsFemale);
                models.AddRange(outcome.Played.Where(script.Models.ContainsKey).Select(effect => script.Models[effect]));
                glows.AddRange(outcome.Played.Where(script.Glows.ContainsKey).Select(effect => script.Glows[effect]));
                foreach (var armor in outcome.Equipped.Where(script.Clothes.ContainsKey))
                {
                    PutOn(worn, script.Clothes[armor]);
                }

                givenOpacity = outcome.Opacity ?? givenOpacity;
            }
        }

        return new SkyrimPersonEffects(worn, models.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Look(ownOpacity ?? givenOpacity, glows));
    }

    /// <summary>A person who is wholly invisible at the start is shown with its body, as it looks once it appears.</summary>
    private static BethesdaGhostLook? Look(float? opacity, List<BethesdaBodyGlow> glows)
    {
        var body = opacity is > 0f and var given ? given : 1f;
        return glows.Count == 0 && body >= 1f ? null : new BethesdaGhostLook(body, glows.Distinct().ToArray());
    }

    private static PexFile? Find(string name, MeshArchiveSet archives, NpcCompositionCaches caches)
    {
        if (!caches.Scripts.TryGetValue(name, out var script))
        {
            script = Read(name, archives);
            caches.Scripts.Add(name, script);
        }

        return script;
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

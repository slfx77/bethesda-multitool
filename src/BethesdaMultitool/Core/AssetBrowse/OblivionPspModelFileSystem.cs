using System.Collections.Frozen;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The models inside the members of an Oblivion PSP pack, listed as files: <c>Models\Weapons\Iron mace.dff</c>. The
///     pack itself lists only its members, each a stream of models, textures, sounds and entities.
/// </summary>
/// <remarks>
///     <para>
///         A model's file is the resource's payload as the pack stores it: a RenderWare clump (<c>.dff</c>), or the
///         authored stream that holds one (<c>.rws</c>). Its name is the one the pack gives it; where that is only a
///         number of the build machine, it is named after the entity that shows it, that entity's class, or the member.
///         Models of one member with the same name are told apart by their place in it.
///     </para>
///     <para>
///         A name is display text. <see cref="GameFileEntry.ModelAddress" /> is what opens a model, in
///         <see cref="BuildModel" /> and in <c>mesh info</c> and <c>mesh convert</c>.
///     </para>
///     <para>
///         The whole list is made when the layer is opened, from an outline of each member
///         (<see cref="OblivionPspMemberOutline" />). A member that does not read lists nothing.
///     </para>
/// </remarks>
internal sealed class OblivionPspModelFileSystem : IGameFileSystem
{
    /// <summary>The folder at the top of the tree that holds one folder for each member with models.</summary>
    internal const string Folder = "Models";

    private readonly FrozenDictionary<string, GameFileEntry> _entries;
    private readonly GameFileEntry[] _listed;
    private readonly OblivionPspMemberSource _source;

    private OblivionPspModelFileSystem(OblivionPspMemberSource source, CancellationToken token)
    {
        _source = source;
        Label = source.Install.HostFilePath;
        var entries = new Dictionary<string, GameFileEntry>(VfsPath.Comparer);
        foreach (var member in source.ListModels(token))
        {
            var names = Names(member.EntryName, member.Models);
            for (var i = 0; i < names.Count; i++)
            {
                var model = member.Models[i];
                var path = Folder + "\\" + FileName(member.EntryName) + "\\" + names[i];

                // Two members of one name have one address between them, the first one's; the six builds have none.
                _ = entries.TryAdd(path, new GameFileEntry(path, model.Wrapper.PayloadLength, Label)
                {
                    ModelAddress = model.Address
                });
            }
        }

        _listed = [.. entries.Values];
        _entries = entries.ToFrozenDictionary(VfsPath.Comparer);
    }

    /// <inheritdoc />
    public string Label { get; }

    /// <summary>
    ///     The file system with the models of its Oblivion PSP pack behind it, or unchanged where the source has none:
    ///     it is no install of that game, no <c>GR.ARC</c> and no image of its disc.
    /// </summary>
    /// <param name="files">The opened source, which the result owns.</param>
    /// <param name="sourcePath">Its full path.</param>
    /// <param name="profile">The game it was recognized as, or null.</param>
    /// <param name="token">Observed for each member.</param>
    /// <returns>The file system to browse.</returns>
    internal static IGameFileSystem AddTo(IGameFileSystem files, string sourcePath, GameProfile? profile,
        CancellationToken token)
    {
        if (profile?.Game != BethesdaGame.OblivionPsp &&
            (profile is not null || !File.Exists(sourcePath) || !OblivionPspArchive.TryProbe(sourcePath)))
        {
            return files;
        }

        if (BethesdaModelWorkflow.TryOpenMembers(sourcePath, string.Empty) is not { } source)
        {
            return files;
        }

        var layers = new List<IGameFileSystem> { files };
        layers.Add(Open(source, token));
        return new LayeredGameFileSystem(layers);
    }

    /// <summary>Lists a pack's models; the source is disposed with the result, or here when listing fails.</summary>
    /// <param name="source">The pack.</param>
    /// <param name="token">Observed for each member.</param>
    /// <returns>The layer.</returns>
    internal static OblivionPspModelFileSystem Open(OblivionPspMemberSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            return new OblivionPspModelFileSystem(source, token);
        }
        catch
        {
            Close(source);
            throw;
        }
    }

    /// <summary>The models behind a session's file system, or null.</summary>
    /// <param name="files">The session's file system.</param>
    internal static OblivionPspModelFileSystem? Of(IGameFileSystem files)
    {
        return (files as LayeredGameFileSystem)?.Layers.OfType<OblivionPspModelFileSystem>().FirstOrDefault();
    }

    /// <summary>The opened archive, also where the models of its pack lie behind it; null for a folder.</summary>
    /// <param name="files">The session's file system.</param>
    internal static ArchiveFileSystem? ArchiveOf(IGameFileSystem files)
    {
        return (Of(files) is null ? files : ((LayeredGameFileSystem)files).Layers[0]) as ArchiveFileSystem;
    }

    /// <summary>Reads one model with the textures its member binds.</summary>
    /// <param name="address">The model's address (<see cref="AssetNode.ModelAddress" />).</param>
    /// <param name="token">Observed between the steps.</param>
    /// <returns>The model.</returns>
    /// <exception cref="InvalidDataException">The model does not read.</exception>
    /// <exception cref="NotSupportedException">The model is over a bound of the reader.</exception>
    internal OblivionPspMemberModelRead BuildModel(string address, CancellationToken token)
    {
        return _source.BuildModel(address, token, searchElsewhere: false);
    }

    /// <inheritdoc />
    public bool Exists(string path) => TryStat(path) is not null;

    /// <inheritdoc />
    public GameFileEntry? TryStat(string path) => _entries.GetValueOrDefault(VfsPath.Normalize(path));

    /// <inheritdoc />
    public byte[]? TryReadAllBytes(string path) => TryReadAllBytesBounded(path, int.MaxValue)?.Data;

    /// <inheritdoc />
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        if (TryStat(path) is not { ModelAddress: { } address } entry || entry.Size > maximumBytes)
        {
            return null;
        }

        try
        {
            return new GameFileReadResult(entry, _source.ReadPayload(address, CancellationToken.None));
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
    {
        var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
        return _listed.Where(entry => VfsPath.MatchesPrefix(entry.Path, normalized));
    }

    /// <inheritdoc />
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        var found = EnumerateFiles(prefix).Take((int)Math.Min(maximumEntries + 1L, int.MaxValue)).ToList();
        return found.Count <= maximumEntries
            ? new GameFileEnumerationPage(found, false)
            : new GameFileEnumerationPage(found[..maximumEntries], true);
    }

    /// <summary>Closes the pack, after a read that still runs.</summary>
    public void Dispose()
    {
        Close(_source);
    }

    /// <summary>The file names of a member's models, in their order.</summary>
    /// <param name="member">The member's name in the pack.</param>
    /// <param name="models">Its models.</param>
    internal static IReadOnlyList<string> Names(string member, IReadOnlyList<OblivionPspMemberResource> models)
    {
        var names = models.Select(model => NameOf(member, model)).ToList();
        var repeated = names.GroupBy(static name => name.Stem, VfsPath.Comparer)
            .Where(static group => group.Count() > 1).Select(static group => group.Key).ToHashSet(VfsPath.Comparer);
        return models.Select((model, i) =>
        {
            var (stem, authored) = names[i];
            var number = model.Ordinal.ToString(CultureInfo.InvariantCulture);
            var place = authored ? $" (resource {number})" : " " + number;
            return stem + (repeated.Contains(stem) ? place : string.Empty) +
                   (model.Role == OblivionPspMemberRole.Clump ? ".dff" : ".rws");
        }).ToList();
    }

    /// <summary>The name of a model without its extension, and whether it is the model's own.</summary>
    private static (string Stem, bool Authored) NameOf(string member, OblivionPspMemberResource model)
    {
        var path = model.Wrapper.AuthoringPath;
        var leaf = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        var name = model.Wrapper.Name;
        if (Path.GetExtension(name).ToLowerInvariant() is ".dff" or ".rws")
        {
            // Some names carry the extension already.
            name = name[..^4];
        }

        foreach (var authored in (string[])[name, Path.GetFileNameWithoutExtension(leaf)])
        {
            if (!string.IsNullOrWhiteSpace(authored) && !Guid.TryParse(authored, out _))
            {
                return (FileName(authored), true);
            }
        }

        if (model.AttachedBy.Count == 0)
        {
            return (FileName(member), false);
        }

        var shown = model.AttachedBy[0];
        if (!string.IsNullOrWhiteSpace(shown.EntityName))
        {
            return (FileName(shown.EntityName), false);
        }

        // "CEnemyBehaviourLoot.Dremora" is the Dremora of that class.
        return (FileName(member.StartsWith(shown.ClassName + ".", StringComparison.OrdinalIgnoreCase)
            ? member[(shown.ClassName.Length + 1)..]
            : Words(shown.ClassName)), false);
    }

    /// <summary>A class name of the game in words: "Scene object" for <c>CSceneObject</c>.</summary>
    internal static string Words(string className)
    {
        var name = className.Length > 1 && className[0] == 'C' && char.IsAsciiLetterUpper(className[1])
            ? className[1..]
            : className;
        var words = string.Concat(name.Select((letter, i) =>
            i > 0 && char.IsAsciiLetterUpper(letter) && !char.IsAsciiLetterUpper(name[i - 1])
                ? " " + letter
                : letter.ToString()));
        return words.Length == 0 ? words : words[..1] + words[1..].ToLowerInvariant();
    }

    /// <summary>A name as a file can carry it on every system.</summary>
    private static string FileName(string name)
    {
        var kept = string.Concat(name.Select(static letter =>
            letter < ' ' || "<>:\"/\\|?*".Contains(letter, StringComparison.Ordinal) ? '_' : letter));
        return kept.TrimEnd(' ', '.') is { Length: > 0 } usable ? usable : "Model";
    }

    /// <summary>Waits for a read in another thread and closes the pack.</summary>
    private static void Close(OblivionPspMemberSource source)
    {
        source.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

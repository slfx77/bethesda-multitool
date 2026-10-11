using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The actors one plugin node lists in the Assets pane (plan slice A9): the rows of the Actors tab's record source for
///     the plugin the Data pane opened, as <see cref="AssetNodeKind.Actor" /> nodes under that plugin's node.
///     <para>
///         An overlay, never a change to the tree. The source's tree, its export checks (<see cref="AssetTreeSelection" />)
///         and every walk over it stay as <see cref="AssetTreeBuilder" /> built them: each actor node names the plugin as
///         its <see cref="AssetNode.Parent" /> but is not among the plugin's children, and the census, the tree's
///         visibility and the gallery take the branch explicitly. A replaced record source (another load order, a reload)
///         makes a new branch, and the nodes of an old one are never current again.
///     </para>
///     <para>
///         Order and names are the Actors tab's: its NPCs tab, then its Creatures tab, each sorted by the name its list
///         shows with Show Editor ID off, ordinal ignoring case, as <see cref="Ui.NpcActorListPolicy" /> sorts (ties keep
///         the record source's order). A node is named as that list names its row; its virtual path is the plugin's, the
///         record type and the FormID (<c>FalloutNV.esm\NPC_\00092BD2</c>), so copying it names the record exactly. Rows
///         are read once, here; the branch never changes after it is made.
///     </para>
/// </summary>
internal sealed class AssetActorBranch
{
    /// <summary>The record type an NPC row comes from.</summary>
    internal const string NpcRecordType = "NPC_";

    /// <summary>The record type a creature row comes from.</summary>
    internal const string CreatureRecordType = "CREA";

    private readonly Dictionary<AssetNode, NpcListItem> _rows;

    private AssetActorBranch(AssetNode plugin, AssetNode[] actors, Dictionary<AssetNode, NpcListItem> rows,
        Func<uint, string?> raceName, int npcCount)
    {
        Plugin = plugin;
        Actors = Array.AsReadOnly(actors);
        _rows = rows;
        RaceName = raceName;
        NpcCount = npcCount;
    }

    /// <summary>The plugin node the actors are listed under.</summary>
    internal AssetNode Plugin { get; }

    /// <summary>The actor nodes in the Actors tab's order: NPCs, then creatures.</summary>
    internal IReadOnlyList<AssetNode> Actors { get; }

    /// <summary>How many of <see cref="Actors" /> are NPCs; they come first.</summary>
    internal int NpcCount { get; }

    /// <summary>How many of <see cref="Actors" /> are creatures; they follow the NPCs.</summary>
    internal int CreatureCount => Actors.Count - NpcCount;

    /// <summary>Resolves a race FormID to its display name for an actor's caption; read on the UI thread.</summary>
    internal Func<uint, string?> RaceName { get; }

    /// <summary>Lists the record source's actors under a plugin node.</summary>
    /// <param name="plugin">The plugin node the Data pane's record source was opened for.</param>
    /// <param name="rows">The Actors tab's rows: every NPC and creature of that record source.</param>
    /// <param name="raceName">Resolves a race FormID to its display name, for the captions.</param>
    /// <returns>The branch.</returns>
    /// <exception cref="ArgumentException">The node is not a plugin, or a row is null.</exception>
    internal static AssetActorBranch Create(AssetNode plugin, IEnumerable<NpcListItem> rows,
        Func<uint, string?> raceName)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(raceName);
        if (plugin.Kind != AssetNodeKind.Plugin)
        {
            throw new ArgumentException("Actors are listed under a plugin node.", nameof(plugin));
        }

        var listed = rows.ToArray();
        if (Array.Exists(listed, static row => row is null))
        {
            throw new ArgumentException("The actor rows cannot contain null.", nameof(rows));
        }

        var npcs = InListOrder(listed.Where(static row => !row.IsCreature));
        var creatures = InListOrder(listed.Where(static row => row.IsCreature));
        var actors = new AssetNode[npcs.Length + creatures.Length];
        var map = new Dictionary<AssetNode, NpcListItem>(actors.Length, ReferenceEqualityComparer.Instance);
        var index = 0;
        foreach (var row in npcs.Concat(creatures))
        {
            var node = AssetNode.CreateActor(plugin, ListName(row), PathOf(plugin, row));
            actors[index++] = node;
            map.Add(node, row);
        }

        return new AssetActorBranch(plugin, actors, map, raceName, npcs.Length);
    }

    /// <summary>
    ///     The plugin node of a tree whose winning copy is the loose file at <paramref name="pluginPath" />: the node an
    ///     opened plugin's actors are listed under. A copy supplied by an archive is not that file and is never matched.
    /// </summary>
    /// <param name="root">The source tree's root.</param>
    /// <param name="pluginPath">The full path of the plugin the Data pane opened.</param>
    /// <returns>The node, or null when the tree lists no plugin at that path or the path is not fully qualified.</returns>
    internal static AssetNode? FindPlugin(AssetNode root, string pluginPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        if (!Path.IsPathFullyQualified(pluginPath))
        {
            return null;
        }

        var wanted = Path.GetFullPath(pluginPath);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (node.Kind == AssetNodeKind.Plugin && LooseFilePath(node) is { } path && comparer.Equals(path, wanted))
            {
                return node;
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return null;
    }

    /// <summary>The name the Actors tab's list shows for a row with Show Editor ID off.</summary>
    /// <param name="actor">The row.</param>
    /// <returns>
    ///     The full name, else the Editor ID, else the FormID as <c>0x</c> and eight hexadecimal digits; a creature's
    ///     name is followed by its type in brackets.
    /// </returns>
    internal static string ListName(NpcListItem actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        string name;
        if (!string.IsNullOrEmpty(actor.FullName))
        {
            name = actor.FullName;
        }
        else if (!string.IsNullOrEmpty(actor.EditorId))
        {
            name = actor.EditorId;
        }
        else
        {
            name = "0x" + actor.FormId.ToString("X8", CultureInfo.InvariantCulture);
        }

        return actor.IsCreature ? name + " [" + actor.CreatureTypeName + "]" : name;
    }

    /// <summary>The record type a row comes from.</summary>
    /// <param name="actor">The row.</param>
    /// <returns><see cref="CreatureRecordType" /> for a creature, else <see cref="NpcRecordType" />.</returns>
    internal static string RecordTypeOf(NpcListItem actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.IsCreature ? CreatureRecordType : NpcRecordType;
    }

    /// <summary>Whether a node is one of this branch's actors (by reference; a node of another branch never is).</summary>
    /// <param name="node">Any node.</param>
    /// <returns>True for this branch's actor nodes only.</returns>
    internal bool Contains(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _rows.ContainsKey(node);
    }

    /// <summary>The Actors tab's row a node of this branch shows.</summary>
    /// <param name="node">Any node.</param>
    /// <param name="actor">The row, or null when the node is not one of this branch's actors.</param>
    /// <returns>Whether the node is one of this branch's actors.</returns>
    internal bool TryGetActor(AssetNode node, [NotNullWhen(true)] out NpcListItem? actor)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _rows.TryGetValue(node, out actor);
    }

    /// <summary>
    ///     The Editor ID a gallery search also matches for an actor node, as the Actors tab's search does; its name and
    ///     its path, which holds the FormID, are matched like any node's.
    /// </summary>
    /// <param name="node">Any node.</param>
    /// <returns>The Editor ID, or null for a node of no branch or an actor without one.</returns>
    internal string? EditorIdOf(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _rows.TryGetValue(node, out var actor) ? actor.EditorId : null;
    }

    /// <summary>The rows of one family in the Actors tab's order: its name, ordinal ignoring case; ties keep the input order.</summary>
    /// <param name="rows">One family's rows.</param>
    /// <returns>The ordered rows.</returns>
    private static NpcListItem[] InListOrder(IEnumerable<NpcListItem> rows)
    {
        return rows.OrderBy(ListName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>The plugin's path, the record type and the FormID, separated as virtual paths are.</summary>
    /// <param name="plugin">The plugin node.</param>
    /// <param name="actor">The row.</param>
    /// <returns>For example <c>FalloutNV.esm\NPC_\00092BD2</c>.</returns>
    private static string PathOf(AssetNode plugin, NpcListItem actor)
    {
        return plugin.VirtualPath + "\\" + RecordTypeOf(actor) + "\\" +
               actor.FormId.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>The physical path of a node's winning copy when a loose directory supplies it, else null.</summary>
    /// <param name="node">A leaf of the source tree.</param>
    /// <returns>The full path, or null for a node whose source label is not a directory path.</returns>
    private static string? LooseFilePath(AssetNode node)
    {
        if (node.Source.Length == 0 || !Path.IsPathFullyQualified(node.Source))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(Path.Combine(node.Source,
                node.VirtualPath.Replace('\\', Path.DirectorySeparatorChar)));
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}

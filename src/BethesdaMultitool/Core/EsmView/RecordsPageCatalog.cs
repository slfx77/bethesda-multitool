namespace BethesdaMultitool.Core.EsmView;

/// <summary>One record type of the Records page: a type node of the Records tree.</summary>
/// <param name="Id">The type's identity on the page: its category's name and its own.</param>
/// <param name="Name">The type's display name.</param>
/// <param name="Count">How many records the type lists.</param>
/// <param name="Hint">The type's tooltip (its record signatures), or null.</param>
/// <param name="Node">The type's node in the Records tree.</param>
internal sealed record RecordsPageType(string Id, string Name, int? Count, string? Hint, EsmBrowserNode Node);

/// <summary>One heading of the Records page's type list: a category of the Records tree.</summary>
/// <param name="Name">The category's display name.</param>
/// <param name="Types">Its types in the tree's order.</param>
internal sealed record RecordsPageFamily(string Name, IReadOnlyList<RecordsPageType> Types);

/// <summary>One record row of a type, with the identity the page knows it by.</summary>
/// <param name="Id">Unique on the page: the row's FormID, numbered from its second listing on ("0x00012345#2").</param>
/// <param name="Node">The row's node in the Records tree.</param>
internal sealed record RecordsPageRow(string Id, EsmBrowserNode Node);

/// <summary>
///     The Records tree as Shared's Records page lists it: a family per category, a type per record type node, a unique
///     identity per record row, and each row found again by its identity or its tree node.
/// </summary>
/// <remarks>
///     The tree's own builders fill it (the window passes EsmBrowserTreeBuilder.LoadCategoryChildren and
///     LoadRecordTypeChildren with its indexes), on a worker: <see cref="Load" /> the categories, <see cref="Read" /> a
///     type's records when the page opens it. A FormID can be listed more than once (a placement under each of its
///     cells), so the page knows a row by an identity of its own, never by the FormID alone.
/// </remarks>
internal sealed class RecordsPageCatalog
{
    private readonly IReadOnlyList<EsmBrowserNode> _tree;
    private readonly Action<EsmBrowserNode> _loadCategory;
    private readonly Action<EsmBrowserNode> _loadType;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, RecordsPageType> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<EsmBrowserNode, RecordsPageType> _typeByNode = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, (RecordsPageType Type, EsmBrowserNode Node)> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<EsmBrowserNode, string> _idByNode = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<RecordsPageType, IReadOnlyList<RecordsPageRow>> _read = [];
    private IReadOnlyList<RecordsPageFamily> _families = [];

    /// <summary>Wraps a Records tree.</summary>
    /// <param name="tree">The tree's category nodes in display order.</param>
    /// <param name="loadCategory">Fills a category node's type nodes.</param>
    /// <param name="loadType">Fills a type node's record nodes.</param>
    internal RecordsPageCatalog(IReadOnlyList<EsmBrowserNode> tree, Action<EsmBrowserNode> loadCategory,
        Action<EsmBrowserNode> loadType)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(loadCategory);
        ArgumentNullException.ThrowIfNull(loadType);
        _tree = tree;
        _loadCategory = loadCategory;
        _loadType = loadType;
    }

    /// <summary>The families after <see cref="Load" />, in the tree's order; categories without a type are left out.</summary>
    internal IReadOnlyList<RecordsPageFamily> Families
    {
        get
        {
            lock (_gate)
            {
                return _families;
            }
        }
    }

    /// <summary>The first type listed, or null when the tree lists none.</summary>
    internal RecordsPageType? First => Families.SelectMany(family => family.Types).FirstOrDefault();

    /// <summary>Fills every category's types; runs on a worker.</summary>
    internal void Load()
    {
        var families = new List<RecordsPageFamily>(_tree.Count);
        foreach (var category in _tree)
        {
            _loadCategory(category);
            List<EsmBrowserNode> nodes;
            lock (category.Children)
            {
                nodes = [.. category.Children];
            }

            var types = new List<RecordsPageType>(nodes.Count);
            lock (_gate)
            {
                foreach (var node in nodes)
                {
                    var id = Unique($"{category.DisplayName}/{node.DisplayName}", _types.ContainsKey);
                    var type = new RecordsPageType(id, node.DisplayName, node.Count, node.TypeTooltip, node);
                    _types.Add(id, type);
                    _typeByNode.Add(node, type);
                    types.Add(type);
                }
            }

            if (types.Count > 0)
            {
                families.Add(new RecordsPageFamily(category.DisplayName, types));
            }
        }

        lock (_gate)
        {
            _families = families;
        }
    }

    /// <summary>A type by its identity, or null.</summary>
    internal RecordsPageType? Type(string id)
    {
        lock (_gate)
        {
            return _types.GetValueOrDefault(id);
        }
    }

    /// <summary>The type a tree's type node stands for, or null when it is not listed.</summary>
    internal RecordsPageType? TypeOfNode(EsmBrowserNode typeNode)
    {
        lock (_gate)
        {
            return _typeByNode.GetValueOrDefault(typeNode);
        }
    }

    /// <summary>A type's records in the tree's order, each with its identity; fills the type on its first read (a worker).</summary>
    /// <param name="type">The type to read.</param>
    /// <returns>The type's rows.</returns>
    internal IReadOnlyList<RecordsPageRow> Read(RecordsPageType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        lock (_gate)
        {
            if (_read.TryGetValue(type, out var done))
            {
                return done;
            }
        }

        _loadType(type.Node);
        List<EsmBrowserNode> nodes;
        lock (type.Node.Children)
        {
            nodes = [.. type.Node.Children];
        }

        lock (_gate)
        {
            // Another read of the same type may have finished first: its identities stand.
            if (_read.TryGetValue(type, out var done))
            {
                return done;
            }

            var rows = new List<RecordsPageRow>(nodes.Count);
            foreach (var node in nodes)
            {
                if (!_idByNode.TryGetValue(node, out var id))
                {
                    id = Unique(node.FormIdHex ?? "row", _rows.ContainsKey);
                    _idByNode.Add(node, id);
                    _rows.Add(id, (type, node));
                }

                rows.Add(new RecordsPageRow(id, node));
            }

            _read.Add(type, rows);
            return rows;
        }
    }

    /// <summary>The type a row identity was read under, or null for an identity not read yet.</summary>
    internal RecordsPageType? TypeOf(string id)
    {
        lock (_gate)
        {
            return _rows.TryGetValue(id, out var row) ? row.Type : null;
        }
    }

    /// <summary>The tree node of a row identity, or null.</summary>
    internal EsmBrowserNode? Node(string id)
    {
        lock (_gate)
        {
            return _rows.TryGetValue(id, out var row) ? row.Node : null;
        }
    }

    /// <summary>
    ///     The type and the identity of a record node under a type node (a FormID link's target, found by the window's
    ///     FormID index); reads the type when it was not read yet (a worker). Null when the type is not listed or the
    ///     record is not under it.
    /// </summary>
    internal (RecordsPageType Type, string Id)? Locate(EsmBrowserNode typeNode, EsmBrowserNode record)
    {
        if (TypeOfNode(typeNode) is not { } type)
        {
            return null;
        }

        var row = Read(type).FirstOrDefault(candidate => ReferenceEquals(candidate.Node, record));
        return row is null ? null : (type, row.Id);
    }

    /// <summary>The name itself when free, else the name numbered from 2.</summary>
    private static string Unique(string name, Func<string, bool> taken)
    {
        if (!taken(name))
        {
            return name;
        }

        for (var number = 2; ; number++)
        {
            var numbered = $"{name}#{number}";
            if (!taken(numbered))
            {
                return numbered;
            }
        }
    }
}

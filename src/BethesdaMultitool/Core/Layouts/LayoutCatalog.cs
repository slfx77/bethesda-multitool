using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Layouts;

/// <summary>
///     What the loaded records offer the Layouts tab: every registered provider's entries in the list's order, the
///     list's search, the entry a record opens, and the route from an entry back to the provider that opens it.
///     <para>
///         The tab is shown only while <see cref="Offers" /> is true, so a source with nothing to lay out has no
///         empty tab. Built once per adopted record collection, on the UI thread, from the collection's lists.
///     </para>
/// </summary>
internal sealed class LayoutCatalog
{
    /// <summary>Every kind the application lays out. A new kind is one more provider here.</summary>
    private static readonly ILayoutProvider[] Registered = [new DaggerfallBookLayouts()];

    private readonly Dictionary<uint, LayoutEntry> _byRecord = [];
    private readonly IReadOnlyList<ILayoutProvider> _providers;

    private LayoutCatalog(RecordCollection? records, IReadOnlyList<ILayoutProvider> providers,
        IReadOnlyList<LayoutEntry> entries)
    {
        Records = records;
        _providers = providers;
        Entries = entries;
        foreach (var entry in entries)
        {
            _byRecord.TryAdd(entry.FormId, entry);
        }
    }

    /// <summary>The catalog of no source: no entries, no tab.</summary>
    internal static LayoutCatalog Empty { get; } = new(null, [], []);

    /// <summary>The records the entries were listed from, or null for <see cref="Empty" />.</summary>
    internal RecordCollection? Records { get; }

    /// <summary>The entries by title, then by FormID; the list a blank search shows.</summary>
    internal IReadOnlyList<LayoutEntry> Entries { get; }

    /// <summary>Whether the records have anything to lay out, which is what shows the Layouts tab.</summary>
    internal bool Offers => Entries.Count > 0;

    /// <summary>The catalog of the loaded records, from the registered providers.</summary>
    /// <param name="records">The loaded records, or null when none are loaded.</param>
    /// <returns>The catalog.</returns>
    internal static LayoutCatalog For(RecordCollection? records) => For(records, Registered);

    /// <summary>The catalog of the loaded records, from the given providers.</summary>
    /// <param name="records">The loaded records, or null when none are loaded.</param>
    /// <param name="providers">The providers to ask.</param>
    /// <returns>The catalog.</returns>
    internal static LayoutCatalog For(RecordCollection? records, IReadOnlyList<ILayoutProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        if (records is null)
        {
            return Empty;
        }

        var entries = providers
            .SelectMany(provider => provider.List(records))
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.FormId)
            .ToArray();
        return new LayoutCatalog(records, providers, entries);
    }

    /// <summary>The entry a record opens, or null when the record has no layout.</summary>
    /// <param name="formId">The record's FormID.</param>
    /// <returns>The record's entry, or null.</returns>
    internal LayoutEntry? Find(uint formId) => _byRecord.GetValueOrDefault(formId);

    /// <summary>
    ///     The entries whose title or detail contains <paramref name="query" />, ignoring case and the spaces around
    ///     it, in the list's order; every entry for a blank query.
    /// </summary>
    /// <param name="query">The search box's text.</param>
    /// <returns>The entries the list shows.</returns>
    internal IReadOnlyList<LayoutEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Entries;
        }

        var text = query.Trim();
        return Entries
            .Where(entry => entry.Title.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            entry.Detail?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
    }

    /// <summary>Reads one entry's document through the provider that listed it. Run on a worker.</summary>
    /// <param name="entry">An entry of this catalog.</param>
    /// <param name="files">The browse source's files.</param>
    /// <param name="token">Cancels the read.</param>
    /// <returns>The entry's document.</returns>
    /// <exception cref="ArgumentException">The entry is not one of this catalog's.</exception>
    internal ILayoutDocument Open(LayoutEntry entry, IGameFileSystem files, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(files);
        if (Records is not { } records || !_byRecord.TryGetValue(entry.FormId, out var listed) || listed != entry)
        {
            throw new ArgumentException("The entry is not one of this catalog's.", nameof(entry));
        }

        var provider = _providers.First(candidate => string.Equals(candidate.Kind, entry.Kind, StringComparison.Ordinal));
        return provider.Open(entry, records, files, token);
    }
}

using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Layouts;

namespace BethesdaMultitool.Core.Layouts;

/// <summary>Lists Daggerfall book records and opens their original pages from the leased browse source.</summary>
internal sealed class DaggerfallBookLayouts : ILayoutProvider
{
    private const string BookKind = "daggerfall-book";
    private readonly Dictionary<string, string> _bookFiles = new(StringComparer.Ordinal);

    internal DaggerfallBookLayouts(RecordCollection records)
    {
        var entries = new List<LayoutEntry>();
        if (records.Game == BethesdaGame.Daggerfall)
        {
            foreach (var record in records.GenericRecords)
            {
                if (DaggerfallBookPreviewSource.NameOf(record) is not { } fileName)
                {
                    continue;
                }

                var id = RecordKey(record.FormId);
                if (!_bookFiles.TryAdd(id, fileName))
                {
                    continue;
                }

                var name = record.FullName?.Trim();
                var editorId = string.IsNullOrWhiteSpace(record.EditorId) ? null : record.EditorId.Trim();
                var hasTitle = !string.IsNullOrEmpty(name);
                entries.Add(new LayoutEntry(BookKind, id, hasTitle ? name! : editorId ?? string.Empty,
                    hasTitle ? editorId : null, id));
            }
        }

        Entries = entries;
    }

    internal static LayoutCatalog CreateCatalog(RecordCollection? records) =>
        records?.Game == BethesdaGame.Daggerfall ? new LayoutCatalog([new DaggerfallBookLayouts(records)]) : LayoutCatalog.Empty;

    internal static string RecordKey(uint formId) => formId.ToString("X8", CultureInfo.InvariantCulture);

    public string Kind => BookKind;
    public IReadOnlyList<LayoutEntry> Entries { get; }

    public ILayoutDocument Open(LayoutEntry entry, IAssetSource source, CancellationToken cancellationToken)
    {
        if (source is not BethesdaBrowseSource browseSource)
        {
            throw new ArgumentException("Daggerfall layouts require a Bethesda browse source.", nameof(source));
        }

        if (entry.Kind != BookKind || !_bookFiles.TryGetValue(entry.Id, out var fileName))
        {
            throw new ArgumentException("The entry does not identify a book listed by this source.", nameof(entry));
        }

        return new BookDocument(DaggerfallBookPreviewSource.Read(browseSource.Session.FileSystem, fileName, cancellationToken));
    }

    private sealed class BookDocument(DaggerfallBookPreviewSource book) : ILayoutDocument
    {
        public int PageCount => book.PageCount;
        public int Width => DaggerfallBookPageRenderer.Width;
        public int Height => DaggerfallBookPageRenderer.Height;

        public byte[] Draw(int pageIndex, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return book.Draw(pageIndex);
        }
    }
}

using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Layouts;

/// <summary>
///     Daggerfall's books for the Layouts tab: one entry per book record (DBOK) of a Daggerfall source, each page
///     drawn as the game draws it (320 by 200: page art, palette, fonts) by <see cref="DaggerfallBookPreviewSource" />,
///     the drawing the Records view of a book used until the tab took it over.
/// </summary>
internal sealed class DaggerfallBookLayouts : ILayoutProvider
{
    /// <summary>The kind every book entry carries.</summary>
    internal const string BookKind = "daggerfall-book";

    /// <inheritdoc />
    public string Kind => BookKind;

    /// <inheritdoc />
    /// <remarks>
    ///     A record is a book when <see cref="DaggerfallBookPreviewSource.NameOf" /> names its BOK file. Another
    ///     game's records are never asked: a record typed DBOK there is no Daggerfall book.
    /// </remarks>
    public IReadOnlyList<LayoutEntry> List(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Game != BethesdaGame.Daggerfall)
        {
            return [];
        }

        var entries = new List<LayoutEntry>();
        foreach (var record in records.GenericRecords)
        {
            if (DaggerfallBookPreviewSource.NameOf(record) is null)
            {
                continue;
            }

            var named = !string.IsNullOrWhiteSpace(record.FullName);
            var editorId = string.IsNullOrWhiteSpace(record.EditorId) ? null : record.EditorId.Trim();
            var title = named ? record.FullName!.Trim() : editorId ?? string.Empty;
            entries.Add(new LayoutEntry(BookKind, record.FormId, title, named ? editorId : null));
        }

        return entries;
    }

    /// <inheritdoc />
    public ILayoutDocument Open(LayoutEntry entry, RecordCollection records, IGameFileSystem files,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(files);
        var record = records.GenericRecords.FirstOrDefault(candidate => candidate.FormId == entry.FormId);
        var name = records.Game == BethesdaGame.Daggerfall ? DaggerfallBookPreviewSource.NameOf(record) : null;
        if (name is null)
        {
            throw new ArgumentException("The entry is not a book of these records.", nameof(entry));
        }

        return new BookDocument(DaggerfallBookPreviewSource.Read(files, name, token));
    }

    /// <summary>One book's pages, drawn by the reader the Records view used.</summary>
    private sealed class BookDocument(DaggerfallBookPreviewSource book) : ILayoutDocument
    {
        /// <inheritdoc />
        public int PageCount => book.PageCount;

        /// <inheritdoc />
        public int Width => DaggerfallBookPageRenderer.Width;

        /// <inheritdoc />
        public int Height => DaggerfallBookPageRenderer.Height;

        /// <inheritdoc />
        public byte[] Draw(int pageIndex) => book.Draw(pageIndex);
    }
}

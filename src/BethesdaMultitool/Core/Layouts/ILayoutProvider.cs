using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Layouts;

/// <summary>
///     One kind of content the Layouts tab draws as its game draws it. A game adds a kind (a Fallout terminal, a
///     Pip-Boy note) by implementing this and adding it to <see cref="LayoutCatalog" />'s registered list; the tab,
///     its list, its search, its pages and the record button need no change.
/// </summary>
internal interface ILayoutProvider
{
    /// <summary>The provider's stable identifier, carried by every entry it lists. Never shown.</summary>
    string Kind { get; }

    /// <summary>
    ///     The entries the loaded records offer, in any order; empty when the records are another game's or hold
    ///     nothing of this kind. Runs on the UI thread when the records are adopted: read the collection's lists, no
    ///     file.
    /// </summary>
    /// <param name="records">The loaded records.</param>
    /// <returns>The provider's entries.</returns>
    IReadOnlyList<LayoutEntry> List(RecordCollection records);

    /// <summary>
    ///     Reads what one entry needs to draw its pages. Runs on a worker under a lease of the browse source.
    /// </summary>
    /// <param name="entry">An entry this provider listed for <paramref name="records" />.</param>
    /// <param name="records">The records the entry was listed from.</param>
    /// <param name="files">The browse source's files.</param>
    /// <param name="token">Cancels the read.</param>
    /// <returns>The entry's document.</returns>
    /// <exception cref="ArgumentException">The entry is not one of this provider's for these records.</exception>
    /// <exception cref="InvalidDataException">A file the layout needs cannot be read from the source.</exception>
    ILayoutDocument Open(LayoutEntry entry, RecordCollection records, IGameFileSystem files, CancellationToken token);
}

/// <summary>The pages of one opened entry. Every page is the same size.</summary>
internal interface ILayoutDocument
{
    /// <summary>The number of pages; zero when the entry holds none.</summary>
    int PageCount { get; }

    /// <summary>A page's width in pixels.</summary>
    int Width { get; }

    /// <summary>A page's height in pixels.</summary>
    int Height { get; }

    /// <summary>Draws one page as premultiplied BGRA, <see cref="Width" /> by <see cref="Height" />. Run on a worker.</summary>
    /// <param name="pageIndex">The page, from zero.</param>
    /// <returns>The page's pixels.</returns>
    byte[] Draw(int pageIndex);
}

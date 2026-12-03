using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The raw files for one Daggerfall book in the current Records source.</summary>
internal sealed class DaggerfallBookPreviewSource
{
    // Bounds automatic preview allocations. A book record has no on-disk size limit of 16 MiB.
    private const int MaximumBookBytes = 16 * 1024 * 1024;
    private const int MaximumFontBytes = 1024 * 1024;
    private readonly byte[] _book;
    private readonly byte[] _background;
    private readonly Dictionary<int, byte[]> _fonts;
    private readonly Palette _palette;

    private DaggerfallBookPreviewSource(byte[] book, byte[] background, Dictionary<int, byte[]> fonts, Palette palette)
    {
        PageCount = DaggerfallBookPageRenderer.GetPageCount(book);
        _book = book;
        _background = background;
        _fonts = fonts;
        _palette = palette;
    }

    public int PageCount { get; }

    public static string? NameOf(object? data)
    {
        if (data is not GenericEsmRecord { RecordType: DaggerfallRecordSource.BookRecordType } record ||
            ClassicFormIdScheme.DomainOf(record.FormId) != DaggerfallRecordSource.BookDomain)
            return null;

        var number = ClassicFormIdScheme.IndexOf(record.FormId);
        return number <= 99999 ? "BOK" + number.ToString("D5", CultureInfo.InvariantCulture) + ".TXT" : null;
    }

    public static DaggerfallBookPreviewSource Read(IGameFileSystem files, string name, CancellationToken token)
    {
        if (!DaggerfallBookFile.IsBookFileName(name))
            throw new ArgumentException("Expected a Daggerfall BOK file name.", nameof(name));

        byte[]? ReadFile(string path, int limit)
        {
            token.ThrowIfCancellationRequested();
            return files.TryReadAllBytesBounded(path, limit)?.Data;
        }

        byte[] Required(string path, int limit) => ReadFile(path, limit)
            ?? throw new InvalidDataException($"Cannot read Daggerfall book preview input {path} within {limit} bytes.");

        var book = Required(@"BOOKS\" + name, MaximumBookBytes);
        var background = Required("BOOK00I0.IMG", DaggerfallBookPageRenderer.Width * DaggerfallBookPageRenderer.Height);
        var palette = DaggerfallPalRaw.Parse(Required(DaggerfallPalRaw.FileName, DaggerfallPalRaw.Length));
        // F9 selects a runtime slot. The drawing routine reports an unavailable font if the page selects it.
        var fonts = new Dictionary<int, byte[]>();
        if (ReadFile("FONT0001.FNT", MaximumFontBytes) is { } font1) fonts.Add(2, font1);
        if (ReadFile("FONT0003.FNT", MaximumFontBytes) is { } font3) fonts.Add(4, font3);
        token.ThrowIfCancellationRequested();
        return new DaggerfallBookPreviewSource(book, background, fonts, palette);
    }

    /// <summary>Returns the page as premultiplied BGRA for AssetBitmapFactory. Run on a worker.</summary>
    public byte[] Draw(int pageIndex)
    {
        var indices = DaggerfallBookPageRenderer.Render(_book, pageIndex, _background, _fonts);
        var screen = new IndexedBitmap(DaggerfallBookPageRenderer.Width, DaggerfallBookPageRenderer.Height, indices);
        return PremultipliedBgra.FromRgba(screen.ToDecodedTexture(_palette).Pixels);
    }
}

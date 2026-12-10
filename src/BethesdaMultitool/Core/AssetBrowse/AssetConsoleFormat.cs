namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the first bytes of a NIF model or a DDX texture say about its form, for the Details view's Format column
///     (<see cref="AssetConsoleFormats" />). A file whose first bytes could not be read has no value: the census leaves
///     it out (<see cref="AssetConsoleFormatCensus" />), so its cell stays blank.
/// </summary>
internal enum AssetConsoleFormat
{
    /// <summary>No value: not a NIF or DDX, or not read.</summary>
    None,

    /// <summary>A big-endian NIF whose source proves no console: Xbox 360 or PlayStation 3.</summary>
    ConsoleBigEndian,

    /// <summary>A big-endian NIF served from the Fallout: New Vegas PlayStation 3 install.</summary>
    PlayStation3,

    /// <summary>A little-endian NIF, including one older than 20.0.0.3, which has no endian byte.</summary>
    PcForm,

    /// <summary>A DDX whose magic is <c>3XDO</c> (Xbox 360, linear layout).</summary>
    Ddx3Xdo,

    /// <summary>A DDX whose magic is <c>3XDR</c> (Xbox 360, engine-tiled layout).</summary>
    Ddx3Xdr,

    /// <summary>A DDX whose magic is <c>3PZO</c> (the New Vegas PlayStation 3 texture container).</summary>
    Ddx3Pzo,

    /// <summary>First bytes were read but are not a NIF or DDX header this rule knows.</summary>
    Unrecognized
}

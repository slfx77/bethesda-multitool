namespace BethesdaMultitool.Core.Formats;

/// <summary>
///     Resolves the format module and the converter a caller has chosen for a file extension, so a format-tier reader
///     can convert a payload without reaching up into the dispatch tier.
///     <para>
///         The BSA extractor converts Xbox 360 payloads (DDX to DDS, the NIF endian swap) mid-extraction. It used to
///         ask the whole-repository format registry for those converters itself, which made a format-tier reader
///         depend on the dispatch tier: the M2.3 layering allowance <c>BsaExtractor</c> to <c>FormatRegistry</c>.
///         The caller now hands it a resolver. The CLI and the GUI pass the registry-backed instance,
///         <c>FormatRegistry.ConverterResolver</c>, so production resolves exactly the format singletons it resolved
///         before; tests pass their own.
///     </para>
/// </summary>
public interface IFileConverterResolver
{
    /// <summary>
    ///     Returns the format module registered for <paramref name="extension" />, or <see langword="null" /> when
    ///     there is none. The BSA extractor parses a NIF with it to decide whether conversion applies (a
    ///     little-endian PC NIF is written unchanged).
    /// </summary>
    /// <param name="extension">A file extension, with or without the leading dot (".nif" or "nif").</param>
    /// <returns>The format module, or <see langword="null" />.</returns>
    IFileFormat? ResolveFormat(string extension);

    /// <summary>
    ///     Returns the converter registered for <paramref name="extension" />, or <see langword="null" /> when the
    ///     extension has none.
    /// </summary>
    /// <param name="extension">A file extension, with or without the leading dot (".ddx" or "ddx").</param>
    /// <returns>The converter, or <see langword="null" />.</returns>
    IFileConverter? ResolveConverter(string extension);
}

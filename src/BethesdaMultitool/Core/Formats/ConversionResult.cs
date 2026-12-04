namespace BethesdaMultitool.Core.Formats;

/// <summary>
///     Result of a file format conversion operation.
/// </summary>
public class ConversionResult
{
    public bool Success { get; init; }
    public byte[]? OutputData { get; init; }
    public byte[]? AtlasData { get; init; }

    /// <summary>
    ///     Set by a converter when its <b>own</b> output is incomplete for a reason the carver
    ///     cannot see from the source bytes — not when the source was gapped, which the carver
    ///     already knows from <c>CarveResidency</c> and ORs in.
    ///     <para>
    ///         The NIF converter sets this when a Skyrim Xbox packed mesh has an unresolved or unrepresentable
    ///         attribute. Its notes name the affected source block and omitted channels.
    ///     </para>
    /// </summary>
    public bool IsPartial { get; init; }

    public string? Notes { get; init; }
    public string? ConsoleOutput { get; init; }

    /// <summary>
    ///     Creates a failed conversion result carrying the given explanatory notes.
    /// </summary>
    public static ConversionResult Failure(string notes)
    {
        return new ConversionResult { Success = false, Notes = notes };
    }
}

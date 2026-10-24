using System.Text.Json.Serialization;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     Source-generated JSON metadata for a render's receipt (<see cref="MusicRenderReceipt" />): indented with line
///     feeds on every platform (so a receipt's bytes do not depend on the machine), camelCase, nulls written. The CLI
///     publishes trimmed, and reflection-based serialization throws there, so the receipt is written only through this
///     context.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, NewLine = "\n", PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MusicRenderReceipt))]
[JsonSerializable(typeof(FmMusicRenderReceipt))]
internal sealed partial class MusicRenderReceiptJsonContext : JsonSerializerContext;

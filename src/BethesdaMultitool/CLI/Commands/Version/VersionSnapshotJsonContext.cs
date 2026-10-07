using System.Text.Json.Serialization;
using BethesdaMultitool.Core.VersionTracking.Models;

namespace BethesdaMultitool.CLI.Commands.Version;

/// <summary>
///     Source-generated JSON metadata for the snapshot <c>version-track extract</c> writes. The options are those of
///     the reflection serializer it replaces (indented, camelCase, nulls written), so the file is unchanged while the
///     trimmed CLI no longer needs reflection-based serialization. It is not the snapshot cache's context: that one
///     omits nulls (<c>WhenWritingNull</c>), and this document never did.
///     <para>
///         Metadata-only generation: the default mode also emits a fast-path serializer, which writes a null byte array
///         as an empty base64 string ("") where the reflection serializer this replaces writes null (measured by
///         VersionSnapshotJsonTests on a null TrackedNpc.Skills). Metadata mode serializes through the same converters as
///         reflection, so the document matches it by construction.
///     </para>
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(VersionSnapshot))]
internal sealed partial class VersionSnapshotJsonContext : JsonSerializerContext;

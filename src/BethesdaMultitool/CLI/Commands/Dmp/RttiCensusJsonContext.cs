using System.Text.Json.Serialization;
using BethesdaMultitool.Core.Minidump;

namespace BethesdaMultitool.CLI.Commands.Dmp;

/// <summary>
///     Source-generated JSON metadata for the <c>rtti --census-all</c> report. The options are those of the
///     reflection serializer it replaces (indented, camelCase, nulls written), so the report file is unchanged while
///     the trimmed CLI no longer needs reflection-based serialization.
///     Metadata-only generation keeps byte parity with that serializer (see VersionSnapshotJsonContext).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AggregatedCensusReport))]
internal sealed partial class RttiCensusJsonContext : JsonSerializerContext;

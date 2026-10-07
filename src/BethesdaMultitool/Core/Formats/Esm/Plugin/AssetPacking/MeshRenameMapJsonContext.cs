using System.Text.Json.Serialization;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Source-generated JSON metadata for the mesh rename-map sidecar (<c>*.assetrenames.json</c>). The options are
///     those of the reflection serializer it replaces (indented, snake_case_lower names), so existing sidecars still
///     load and new ones are written unchanged, without reflection-based serialization.
///     Metadata-only generation keeps byte parity with that serializer (see VersionSnapshotJsonContext).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(MeshRenameMapService.SidecarFile), TypeInfoPropertyName = "SidecarFile")]
internal sealed partial class MeshRenameMapJsonContext : JsonSerializerContext;

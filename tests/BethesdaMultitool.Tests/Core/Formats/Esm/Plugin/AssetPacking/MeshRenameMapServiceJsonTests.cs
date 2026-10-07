using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Pins the mesh rename-map sidecar (<c>*.assetrenames.json</c>) after its move from reflection JSON to
///     source-generated metadata (Phase F P76, the IL2026 pair in <see cref="MeshRenameMapService" />).
///     <para>
///         Two oracles. Writing: the reflection serializer with the options the service used before (indented,
///         snake_case_lower), byte for byte, which fails on a lost explicit <c>donor_data_directories</c> name, a
///         changed naming policy or a changed date format. Reading: a sidecar written by that legacy serializer must
///         load into the same map, and a hand-written literal sidecar must load too, so neither the reader nor the
///         writer can drift without the other noticing.
///     </para>
/// </summary>
public sealed class MeshRenameMapServiceJsonTests : IDisposable
{
    private static readonly JsonSerializerOptions LegacyOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    private readonly string _root;

    public MeshRenameMapServiceJsonTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "mesh-rename-map-json-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; a leaked temp directory is harmless.
        }
    }

    [Fact]
    public void Sidecar_IsByteIdenticalToTheLegacyReflectionDocument()
    {
        var file = Sidecar();

        Assert.Equal(JsonSerializer.Serialize(file, LegacyOptions), MeshRenameMapService.Serialize(file));
    }

    [Fact]
    public void LegacySidecar_LoadsIntoTheSameCaseInsensitiveMap()
    {
        var path = Path.Combine(_root, "legacy.dmp.assetrenames.json");
        File.WriteAllText(path, JsonSerializer.Serialize(Sidecar(), LegacyOptions));

        var renames = MeshRenameMapService.TryLoad(path);

        Assert.NotNull(renames);
        Assert.Equal(2, renames.Count);
        Assert.Equal("meshes\\clutter\\newcan.nif", renames["MESHES\\CLUTTER\\OLDCAN.NIF"]);
        Assert.Equal("meshes\\caf\u00e9\\b.nif", renames["meshes\\caf\u00e9\\a.nif"]);
    }

    [Fact]
    public void LiteralSidecar_Loads()
    {
        var path = Path.Combine(_root, "literal.dmp.assetrenames.json");
        File.WriteAllText(path,
            "{\"version\":1,\"created_utc\":\"2026-10-05T12:00:00Z\"," +
            "\"donor_data_directories\":[\"D:\\\\Data\"],\"renames\":{\"meshes\\\\a.nif\":\"meshes\\\\b.nif\"}}");

        var renames = MeshRenameMapService.TryLoad(path);

        Assert.NotNull(renames);
        Assert.Equal("meshes\\b.nif", Assert.Single(renames).Value);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsTheMap()
    {
        var path = Path.Combine(_root, "roundtrip.dmp.assetrenames.json");
        var renames = new Dictionary<string, string> { ["meshes\\x.nif"] = "meshes\\y.nif" };

        MeshRenameMapService.Save(path, renames, ["D:\\Donor\\Data"]);
        using (var document = JsonDocument.Parse(File.ReadAllText(path)))
        {
            Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
            Assert.Equal("D:\\Donor\\Data",
                document.RootElement.GetProperty("donor_data_directories")[0].GetString());
            Assert.Equal(JsonValueKind.String, document.RootElement.GetProperty("created_utc").ValueKind);
        }

        Assert.Equal("meshes\\y.nif", MeshRenameMapService.TryLoad(path)!["MESHES\\X.NIF"]);
    }

    private static MeshRenameMapService.SidecarFile Sidecar()
    {
        return new MeshRenameMapService.SidecarFile
        {
            Version = 1,
            CreatedUtc = new DateTime(2026, 10, 5, 12, 34, 56, 789, DateTimeKind.Utc),
            DonorDataDirectories = ["D:\\Fallout New Vegas\\Data", "E:\\Proto <July> & \"Aug\"\\Data"],
            Renames = new Dictionary<string, string>
            {
                ["meshes\\caf\u00e9\\a.nif"] = "meshes\\caf\u00e9\\b.nif",
                ["meshes\\clutter\\oldcan.nif"] = "meshes\\clutter\\newcan.nif"
            }
        };
    }
}

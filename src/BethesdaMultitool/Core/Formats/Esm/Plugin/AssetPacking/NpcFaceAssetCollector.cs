using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Constructs per-NPC prebake candidates. A missing candidate does not establish that
///     it is required or generated. Resolved candidates retain the existing output-plugin rebasing policy.
///     Facemod names follow the engine rule of <see cref="FalloutFaceModPathResolver.BuildPath" />, all-races
///     presets included.
/// </summary>
internal static class NpcFaceAssetCollector
{
    /// <summary>
    ///     The plugin whose prebaked sidecars are the packing baseline (the New Vegas Data folder). Packing has no load
    ///     order, so this master stands in for the engine's owning-master lookup.
    /// </summary>
    private const string BaselineMasterFileName = "falloutnv.esm";

    public static Result Collect(
        RecordCollection records,
        IReadOnlyDictionary<uint, uint> sourceToAllocatedFormIds,
        string outputPluginFileName,
        AssetRequestCatalog? requests = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPluginFileName);

        var sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allocatedToSource = BuildReverseAllocationMap(sourceToAllocatedFormIds);
        var outputToken = Path.GetFileName(outputPluginFileName).ToLowerInvariant();

        foreach (var npc in records.Npcs)
        {
            if (npc.FormId == 0)
            {
                continue;
            }

            var sourceFormId = allocatedToSource.TryGetValue(npc.FormId, out var source)
                ? source
                : npc.FormId;
            var sourceHex = sourceFormId.ToString("x8");
            var targetHex = (npc.FormId & 0x00FFFFFFu).ToString("x8");
            var acbsFlags = npc.Stats?.Flags ?? 0u;
            var isFemale = (acbsFlags & 1u) != 0;
            var gender = isFemale
                ? "female"
                : "male";

            // The engine names a facemod after the last master that contains the record, so only a record the
            // baseline master owns (load-order byte 0) can have one under its folder; a record from another file
            // would only match an unrelated actor once its form ID is masked.
            if ((sourceFormId & 0xFF000000u) == 0)
            {
                var isAllRaces = (acbsFlags & FalloutFaceModPathResolver.AllRacesPresetFlag) != 0;
                var targetRace = npc.Race ?? 0u;
                var sourceRace = allocatedToSource.TryGetValue(targetRace, out var mappedRace)
                    ? mappedRace
                    : targetRace;
                Add(
                    FaceModPath(BaselineMasterFileName, sourceFormId, isAllRaces, isFemale, sourceRace),
                    FaceModPath(outputToken, npc.FormId, isAllRaces, isFemale, targetRace), npc.FormId, sourceFormId,
                    "face");
            }

            Add(
                $"textures\\characters\\bodymods\\falloutnv.esm\\{sourceHex}modbody{gender}.dds",
                $"textures\\characters\\bodymods\\{outputToken}\\{targetHex}modbody{gender}.dds", npc.FormId, sourceFormId, "body");
        }

        return new Result(sourcePaths, renames);

        void Add(string sourcePath, string packPath, uint owner, uint sourceOwner, string component)
        {
            sourcePaths.Add(sourcePath);
            requests?.Add(sourcePath, new AssetRequestEvidence("npc-prebake-candidate", owner, "NpcRecord",
                component, SourceOwnerFormId: sourceOwner));
            // FormID allocation is one-to-one. First-wins remains defensive if malformed
            // input presents the same source NPC more than once.
            renames.TryAdd(sourcePath, packPath);
        }
    }

    /// <summary>The engine's facemod name in lower case, the form the archives and the pack index use.</summary>
    private static string FaceModPath(string plugin, uint formId, bool isAllRaces, bool isFemale, uint raceFormId)
    {
        return FalloutFaceModPathResolver.BuildPath(plugin, formId, isAllRaces, isFemale, raceFormId)
            .ToLowerInvariant();
    }

    private static Dictionary<uint, uint> BuildReverseAllocationMap(
        IReadOnlyDictionary<uint, uint> sourceToAllocatedFormIds)
    {
        var result = new Dictionary<uint, uint>();
        foreach (var (source, allocated) in sourceToAllocatedFormIds)
        {
            if (source != 0 && allocated != 0)
            {
                result.TryAdd(allocated, source);
            }
        }

        return result;
    }

    internal sealed record Result(
        IReadOnlySet<string> SourcePaths,
        IReadOnlyDictionary<string, string> PackPathRenames);
}

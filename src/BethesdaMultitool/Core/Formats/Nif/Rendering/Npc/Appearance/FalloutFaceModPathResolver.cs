using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Where a Fallout 3 or New Vegas face takes its FaceGenMap0 delta from.</summary>
internal enum FalloutFaceModOutcome
{
    /// <summary>The engine builds a facemod path and the file is there (or, record-side, is expected there).</summary>
    Authored,

    /// <summary>The engine builds a facemod path, but no file is loaded at it.</summary>
    MissingFile,

    /// <summary>The engine builds no facemod path and generates the delta from the head EGT.</summary>
    Generate
}

/// <summary>The facemod lookup result: the outcome, the path the engine builds (if any) and why.</summary>
/// <param name="Outcome">Whether the face uses a shipped facemod or generates its delta.</param>
/// <param name="Path">The facemod path; null when the engine builds none.</param>
/// <param name="Reason">A short explanation for logs and provenance.</param>
internal readonly record struct FalloutFaceModResolution(FalloutFaceModOutcome Outcome, string? Path, string Reason);

/// <summary>One file that contains a record, in load order, with its TES4 master flag (header flags bit 0x1).</summary>
/// <param name="PluginName">The plugin file name, for example <c>BrokenSteel.esm</c>.</param>
/// <param name="IsMaster">Whether the plugin's TES4 header carries the master flag.</param>
internal readonly record struct FalloutFaceModSourceFile(string PluginName, bool IsMaster);

/// <summary>The record-side inputs of the facemod lookup.</summary>
/// <param name="NpcFormId">The NPC being drawn.</param>
/// <param name="FaceOwnerFormId">The NPC at the end of the face template chain (the NPC itself without one).</param>
/// <param name="FaceOwnerAcbsFlags">The face owner's ACBS flags.</param>
/// <param name="FaceOwnerIsFemale">Whether the face owner is female (ACBS flag 0x1).</param>
/// <param name="FaceOwnerRaceFormId">The face owner's race; only the all-races name uses it.</param>
/// <param name="FaceOwnerFiles">Every file that contains the face owner's record, in load order.</param>
/// <param name="IsRuntimeOnly">True for a form that exists only in a memory dump, with no plugin record.</param>
/// <param name="RenderVariantLabel">A coefficient comparison variant, which always regenerates.</param>
/// <param name="FaceOwnerIssue">Why the face template chain could not be followed to a base NPC, if so.</param>
internal readonly record struct FalloutFaceModRequest(
    uint NpcFormId,
    uint FaceOwnerFormId,
    uint FaceOwnerAcbsFlags,
    bool FaceOwnerIsFemale,
    uint? FaceOwnerRaceFormId,
    IReadOnlyList<FalloutFaceModSourceFile> FaceOwnerFiles,
    bool IsRuntimeOnly = false,
    string? RenderVariantLabel = null,
    string? FaceOwnerIssue = null);

/// <summary>
///     Builds the Fallout 3 and New Vegas facemod path the way the engine does. TESNPC::BuildHeadPartModTexturePath
///     (facegen_textures_decompiled2.txt:2330-2376) follows the NPC's face template pointer (+0x1E0) to the end of its
///     chain, asks func 0x822D5900 for that NPC's owning file and formats
///     <c>textures\characters\facemods\&lt;file&gt;\&lt;formid &amp; 0xFFFFFF:X8&gt;_&lt;part&gt;.dds</c>, or for an
///     all-races preset (ACBS 0x00400000) <c>F</c> or <c>M</c> then
///     <c>&lt;race:X8&gt;_&lt;npc:X8&gt;_&lt;part&gt;.dds</c> (the GECK's <c>F%08X_%08X_%i.dds</c>: race first, NPC
///     second). GetHeadPartModTexture asks only for part 0 and never for the player.
///     <para>
///         The body of 0x822D5900 is not in tools/GhidraProject. Its call site (facegen_textures_decompiled2.txt:2345)
///         shows only that it returns the file whose name heads the path, or zero, in which case no path is built and
///         the engine generates the delta. BMT takes the owner to be the last master-flagged file in the record's file
///         list. That rule is inferred from the call site and from the retail
///         <c>textures\characters\facemods\&lt;plugin&gt;</c> folders; it is not read from the function.
///     </para>
/// </summary>
internal static class FalloutFaceModPathResolver
{
    /// <summary>The player's base NPC_ record, whose face the engine always generates.</summary>
    internal const uint PlayerBaseFormId = 0x00000007;

    /// <summary>ACBS "can be all races" flag: the facemod name carries the sex and the race.</summary>
    internal const uint AllRacesPresetFlag = 0x00400000;

    /// <summary>NPC_ template flag "Use Traits": the template supplies the face.</summary>
    internal const ushort UseTraitsTemplateFlag = 0x0001;

    private const string FaceModRoot = @"textures\characters\facemods\";

    /// <summary>True for the games that read facemods: Fallout 3 and New Vegas.</summary>
    /// <param name="game">The actor's game.</param>
    /// <returns>Whether the facemod lookup applies.</returns>
    internal static bool AppliesTo(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }

    /// <summary>
    ///     Formats the facemod path for part 0: the plugin file name in lower case and the form IDs masked to their low
    ///     24 bits, so the load-order byte is dropped.
    /// </summary>
    /// <param name="ownerPluginName">The owning plugin file name (a path is cut to its file name).</param>
    /// <param name="faceOwnerFormId">The face owner's form ID.</param>
    /// <param name="isAllRacesPreset">Whether the face owner carries the all-races ACBS flag.</param>
    /// <param name="isFemale">Whether the face owner is female; only the all-races name uses it.</param>
    /// <param name="raceFormId">The face owner's race; only the all-races name uses it.</param>
    /// <returns>The facemod path.</returns>
    internal static string BuildPath(
        string ownerPluginName,
        uint faceOwnerFormId,
        bool isAllRacesPreset = false,
        bool isFemale = false,
        uint raceFormId = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginName);
        var plugin = ownerPluginName.Trim().Replace('/', '\\').TrimEnd('\\');
        var separator = plugin.LastIndexOf('\\');
        if (separator >= 0)
        {
            plugin = plugin[(separator + 1)..];
        }

        plugin = plugin.ToLowerInvariant();
        var npc = faceOwnerFormId & 0x00FFFFFF;
        if (!isAllRacesPreset)
        {
            return $"{FaceModRoot}{plugin}\\{npc:X8}_0.dds";
        }

        var sex = isFemale ? 'F' : 'M';
        return $"{FaceModRoot}{plugin}\\{sex}{raceFormId & 0x00FFFFFF:X8}_{npc:X8}_0.dds";
    }

    /// <summary>
    ///     Applies the record-side rules: the player, a runtime-only form, a comparison variant, a face template that
    ///     cannot be followed and a face owner with no master-flagged file all generate; otherwise the outcome is
    ///     <see cref="FalloutFaceModOutcome.Authored" /> with the path the engine would open, not yet checked on disk.
    /// </summary>
    /// <param name="request">The record-side inputs.</param>
    /// <returns>The candidate path, or the reason the engine generates.</returns>
    internal static FalloutFaceModResolution ResolveCandidate(FalloutFaceModRequest request)
    {
        if (request.NpcFormId == PlayerBaseFormId)
        {
            return Generate("player: the engine bakes the player's face at run time");
        }

        if (request.IsRuntimeOnly)
        {
            return Generate("runtime-only form: no plugin record names a facemod");
        }

        if (!string.IsNullOrWhiteSpace(request.RenderVariantLabel))
        {
            return Generate($"comparison variant '{request.RenderVariantLabel}' regenerates from its coefficients");
        }

        if (request.FaceOwnerIssue is { } issue)
        {
            return Generate(issue);
        }

        var owner = request.FaceOwnerFiles?.LastOrDefault(file => file.IsMaster);
        if (owner is not { } ownerFile || string.IsNullOrWhiteSpace(ownerFile.PluginName))
        {
            return Generate("no master owner: no master-flagged file contains the face owner's record");
        }

        var isAllRaces = (request.FaceOwnerAcbsFlags & AllRacesPresetFlag) != 0;
        if (isAllRaces && request.FaceOwnerRaceFormId is not > 0)
        {
            return Generate("all-races preset without a race");
        }

        var path = BuildPath(ownerFile.PluginName, request.FaceOwnerFormId, isAllRaces, request.FaceOwnerIsFemale,
            request.FaceOwnerRaceFormId ?? 0);
        return new FalloutFaceModResolution(FalloutFaceModOutcome.Authored, path,
            $"facemod of {ownerFile.PluginName} for 0x{request.FaceOwnerFormId:X8}");
    }

    /// <summary>
    ///     The full lookup: <see cref="ResolveCandidate" />, then the existence probe. A path whose file is missing
    ///     gives <see cref="FalloutFaceModOutcome.MissingFile" /> with that path.
    /// </summary>
    /// <param name="request">The record-side inputs.</param>
    /// <param name="fileExists">The probe, normally a texture resolver lookup.</param>
    /// <returns>The final outcome.</returns>
    internal static FalloutFaceModResolution Resolve(FalloutFaceModRequest request, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);
        return Confirm(ResolveCandidate(request), fileExists);
    }

    /// <summary>
    ///     Checks a record-side outcome against the archives. An <see cref="FalloutFaceModOutcome.Authored" /> path
    ///     whose file is missing becomes <see cref="FalloutFaceModOutcome.MissingFile" /> with that path; every other
    ///     outcome is returned as it is. The head texture composer calls this with the result of its own facemod load.
    /// </summary>
    /// <param name="candidate">The record-side outcome, from <see cref="ResolveCandidate" />.</param>
    /// <param name="fileExists">The probe, normally a texture resolver lookup.</param>
    /// <returns>The final outcome.</returns>
    internal static FalloutFaceModResolution Confirm(
        FalloutFaceModResolution candidate,
        Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);
        if (candidate is not { Outcome: FalloutFaceModOutcome.Authored, Path: { } path })
        {
            return candidate;
        }

        return fileExists(path)
            ? candidate
            : new FalloutFaceModResolution(FalloutFaceModOutcome.MissingFile, path, $"{path} is not in the archives");
    }

    /// <summary>
    ///     Builds the request for an NPC from the appearance index and returns its record-side outcome. The face owner
    ///     is found by following "Use Traits" templates while each is a base NPC_ record; a leveled or missing
    ///     template, or a loop, generates. A load-order index supplies each record's file list; a single-plugin index
    ///     supplies that plugin and its master flag.
    /// </summary>
    /// <param name="index">The appearance index the NPC was built from.</param>
    /// <param name="formId">The NPC's form ID in that index.</param>
    /// <param name="pluginName">The plugin the NPC was opened from (single-plugin mode).</param>
    /// <param name="isRuntimeOnly">True for a memory-dump form with no plugin record.</param>
    /// <returns>The record-side outcome.</returns>
    internal static FalloutFaceModResolution ResolveForAppearance(
        NpcAppearanceIndex index,
        uint formId,
        string pluginName,
        bool isRuntimeOnly = false)
    {
        ArgumentNullException.ThrowIfNull(index);
        return ResolveCandidate(BuildRequest(index, formId, pluginName, isRuntimeOnly));
    }

    /// <summary>Builds the record-side request for <see cref="ResolveForAppearance" />.</summary>
    /// <param name="index">The appearance index the NPC was built from.</param>
    /// <param name="formId">The NPC's form ID in that index.</param>
    /// <param name="pluginName">The plugin the NPC was opened from (single-plugin mode).</param>
    /// <param name="isRuntimeOnly">True for a memory-dump form with no plugin record.</param>
    /// <returns>The request.</returns>
    internal static FalloutFaceModRequest BuildRequest(
        NpcAppearanceIndex index,
        uint formId,
        string pluginName,
        bool isRuntimeOnly = false)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (isRuntimeOnly || !index.Npcs.TryGetValue(formId, out var npc))
        {
            return new FalloutFaceModRequest(formId, formId, 0, false, null, [], IsRuntimeOnly: true);
        }

        var ownerId = formId;
        var owner = npc;
        string? issue = null;
        var visited = new HashSet<uint> { formId };
        while ((owner.TemplateFlags & UseTraitsTemplateFlag) != 0 &&
               owner.TemplateFormId is { } templateId && templateId > 0)
        {
            if (!visited.Add(templateId))
            {
                issue = $"the Use Traits template chain of 0x{formId:X8} loops";
                break;
            }

            if (!index.Npcs.TryGetValue(templateId, out var template))
            {
                issue = index.LeveledNpcs.ContainsKey(templateId)
                    ? $"Use Traits template 0x{templateId:X8} is a leveled list; the face is chosen at spawn"
                    : $"Use Traits template 0x{templateId:X8} is not a loaded NPC_ record";
                break;
            }

            ownerId = templateId;
            owner = template;
        }

        return new FalloutFaceModRequest(
            formId,
            ownerId,
            owner.AcbsFlags,
            owner.IsFemale,
            owner.RaceFormId,
            SourceFiles(index, ownerId, pluginName),
            FaceOwnerIssue: issue);
    }

    private static IReadOnlyList<FalloutFaceModSourceFile> SourceFiles(
        NpcAppearanceIndex index,
        uint ownerId,
        string pluginName)
    {
        if (index.NpcSourceFiles.TryGetValue(ownerId, out var files))
        {
            return files;
        }

        // A load-order index lists every record it selected; one it does not list has no provable master owner.
        if (index.Sources.Count > 0 || string.IsNullOrWhiteSpace(pluginName))
        {
            return [];
        }

        return [new FalloutFaceModSourceFile(pluginName, index.SourcePluginIsMaster)];
    }

    private static FalloutFaceModResolution Generate(string reason)
    {
        return new FalloutFaceModResolution(FalloutFaceModOutcome.Generate, null, reason);
    }
}

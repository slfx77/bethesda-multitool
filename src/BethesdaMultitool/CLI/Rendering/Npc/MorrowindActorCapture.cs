using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Semantic;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>
///     <c>render npc --gpu</c> for a Morrowind master (MW-ACTORS-VIEW): each named actor's plan
///     (<see cref="MorrowindActorComposer" />) drawn by <see cref="MorrowindActorSceneBuilder" /> through the actor
///     service the Actors tab uses, and captured by the live viewer's native capture, one PNG each. The CPU sprite
///     route and <c>export npc</c> do not draw Morrowind actors: they say so in one sentence.
/// </summary>
internal static class MorrowindActorCapture
{
    private const string CreatureType = "CREA";

    /// <summary>
    ///     Refuses, before any source is opened: the CPU sprite route (one sentence), every option a Morrowind actor
    ///     has no meaning for (it is drawn whole in the skeleton's stored pose), then the native policy's own checks
    ///     (<see cref="NpcNativeCapturePolicy.Validate" />: size, dump appearance, sprite-only overrides), and a
    ///     request naming no actor.
    /// </summary>
    /// <exception cref="NotSupportedException">The request is the CPU route or names an unsupported option.</exception>
    /// <exception cref="ArgumentException">No actor is named.</exception>
    internal static void Validate(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.ForceGpu || settings.ForceCpu)
        {
            throw new NotSupportedException(CliText.Get("Cli_RenderNpc_MorrowindGpuOnly"));
        }

        if (settings.Portrait || settings.HeadOnly || settings.BindPose || settings.NoEquip || settings.NoWeapon ||
            settings.NoEgm || settings.NoEgt || settings.LoadOrder is { Length: > 0 } || settings.AllowMissingMasters ||
            settings.PreviewPlayerLevel is not null || settings.InventorySeed is not null ||
            settings.AnimOverride is not null || settings.AnimationTime is not null ||
            settings.IdleAnimationTime is not null || settings.AnimationSteps is not null || settings.AnimationFrames ||
            settings.HavokAnimation is not null || settings.HavokSkeleton is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_RenderNpc_MorrowindOptionsUnsupported"));
        }

        NpcNativeCapturePolicy.Validate(settings);
        if (settings.NpcFilters is not { Length: > 0 })
        {
            throw new ArgumentException(CliText.Get("Cli_RenderNpc_MorrowindNeedsActors"));
        }
    }

    /// <summary>
    ///     Validates the request; a refused request (the CPU route, an option without meaning, no actor named) prints
    ///     its one sentence and returns 1, as <c>export npc</c> does (<see cref="Refuse" />, MW-ACTORS-VIEW fix B7).
    ///     Then draws each named actor with the native capture (Windows only).
    /// </summary>
    /// <returns>Zero when every named actor was written; one otherwise.</returns>
    internal static int Run(NpcRenderSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            Validate(settings);
        }
        catch (Exception refusal) when (refusal is NotSupportedException or ArgumentException)
        {
            return Refuse(refusal.Message);
        }

#if WINDOWS_GUI
        return Render(settings,
            scene => NpcNativeCapture12.CapturePrepared(scene, settings.SpriteSize, portrait: false, cancellationToken),
            cancellationToken);
#else
        throw new PlatformNotSupportedException(
            "Native actor capture requires the Windows application and Direct3D 12.");
#endif
    }

    /// <summary>
    ///     Loads the master's TES3 records, opens the named archives through the actor service and writes one PNG per
    ///     named actor that draws; a name that resolves to no actor, or an actor that is not drawn, is reported in one
    ///     line and the batch goes on.
    /// </summary>
    /// <param name="settings">An admitted request (<see cref="Validate" />).</param>
    /// <param name="capture">Draws a prepared scene to pixels.</param>
    /// <param name="cancellationToken">Stops before the next actor.</param>
    /// <returns>Zero when every named actor was written; one otherwise.</returns>
    internal static int Render(NpcRenderSettings settings, Func<BethesdaViewerScene, SpriteResult> capture,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capture);
        Directory.CreateDirectory(settings.OutputDir);
        AnsiConsole.MarkupLine("Loading ESM: [cyan]{0}[/]", Markup.Escape(Path.GetFileName(settings.EsmPath)));
        var options = new SemanticFileLoadOptions { Tes3DefinitionTypes = MorrowindActorSource.DefinitionTypes };
        using var loaded = SemanticFileLoader.LoadAsync(settings.EsmPath, options, cancellationToken: cancellationToken)
            .GetAwaiter().GetResult();
        var records = loaded.Records;
        if (!records.IsTes3)
        {
            throw new InvalidDataException(CliText.Get("Cli_RenderNpc_MorrowindNotTes3"));
        }

        string[] meshes = [settings.MeshesBsaPath, .. settings.ExtraMeshesBsaPaths ?? []];
        var textures = settings.ExplicitTexturesBsaPaths is { Length: > 0 } explicitTextures
            ? explicitTextures
            : meshes;
        using var service = NpcBrowserService.TryCreateMorrowind(records, settings.EsmPath,
            new BsaDiscoveryResult(meshes, textures, false), cancellationToken: cancellationToken);
        if (service is null)
        {
            throw new InvalidOperationException(CliText.Get("Cli_RenderNpc_MorrowindNoMeshes"));
        }

        var written = 0;
        foreach (var filter in settings.NpcFilters ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RenderOne(settings, records, service, filter, capture, cancellationToken))
            {
                written++;
            }
        }

        return written == (settings.NpcFilters?.Length ?? 0) ? 0 : 1;
    }

    /// <summary>
    ///     The one path by which <c>render npc</c> and <c>export npc</c> refuse a Morrowind request: the sentence after
    ///     "Error:", and exit code 1.
    /// </summary>
    internal static int Refuse(string sentence)
    {
        AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(sentence));
        return 1;
    }

    /// <summary>
    ///     The "not drawn" line's text in the CLI: each kind's plain phrase from the resources the Actors tab uses
    ///     (MW-ACTORS-VIEW fix B6), joined by "; ".
    /// </summary>
    internal static string NotDrawnText(IReadOnlyList<MorrowindNotDrawnGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return string.Join("; ", groups.Select(static group =>
            CliText.Format(MorrowindNotDrawnLine.ResourceKey(group.Kind), group.NamesText)));
    }

    /// <summary>
    ///     The CLI's one line for an actor with skipped parts (MW-ACTORS-VIEW fix B2): each part's name (an item's
    ///     display name through <paramref name="itemName" />) with what was missing.
    /// </summary>
    internal static string SkipLine(string actor, IReadOnlyList<MorrowindSceneSkip> skips,
        Func<string, string> itemName)
    {
        ArgumentNullException.ThrowIfNull(skips);
        ArgumentNullException.ThrowIfNull(itemName);
        return CliText.Format("Cli_RenderNpc_MorrowindSkipped", actor, string.Join("; ", skips.Select(skip =>
            itemName(skip.Label) + " (" + skip.Subject + ")")));
    }

    /// <summary>
    ///     A file name stem for the --npc text as typed: invalid file name characters and spaces become '_'.
    /// </summary>
    internal static string FileStem(string actorId)
    {
        ArgumentNullException.ThrowIfNull(actorId);
        var invalid = Path.GetInvalidFileNameChars();
        var characters = actorId.Trim().Select(character =>
            character == ' ' || Array.IndexOf(invalid, character) >= 0 ? '_' : character).ToArray();
        return characters.Length == 0 ? "actor" : new string(characters);
    }

    private static bool RenderOne(NpcRenderSettings settings, RecordCollection records, NpcBrowserService service,
        string filter, Func<BethesdaViewerScene, SpriteResult> capture, CancellationToken cancellationToken)
    {
        if (MorrowindActorComposer.ResolveActor(records, filter) is not { } formId)
        {
            AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_RenderNpc_MorrowindActorNotFound", filter)));
            return false;
        }

        var creature = MorrowindRaceSkinIndex.For(records).Record(formId)?.RecordType == CreatureType;
        var scene = creature
            ? service.BuildCreatureViewerScene(formId, new CreatureCompositionOptions(), cancellationToken)
            : service.BuildViewerScene(formId, new NpcCompositionOptions(), cancellationToken: cancellationToken);
        var notDrawn = service.MorrowindNotDrawn(formId);
        if (notDrawn.Count > 0)
        {
            AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_RenderNpc_MorrowindNotDrawn", filter,
                NotDrawnText(notDrawn))));
        }

        var skips = service.MorrowindSkips(formId)
            .Where(static skip => skip.Kind != MorrowindSceneSkipKind.LightNotPlaced).ToArray();
        if (skips.Length > 0)
        {
            AnsiConsole.MarkupLine(Markup.Escape(SkipLine(filter, skips, service.MorrowindItemName)));
        }

        if (scene is null)
        {
            var refusal = service.MorrowindRefusal(formId);
            AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_RenderNpc_MorrowindRefused", filter,
                CliText.Format(MorrowindNotDrawnLine.RefusalResourceKey(refusal?.Kind ?? MorrowindActorRefusal.None),
                    refusal?.Subject ?? ""))));
            return false;
        }

        var sprite = capture(scene);
        var path = Path.Combine(settings.OutputDir, FileStem(filter) + ".png");
        PngWriter.SaveRgba(sprite.Pixels, sprite.Width, sprite.Height, path);
        AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_RenderNpc_MorrowindWritten", filter, path)));
        return true;
    }
}

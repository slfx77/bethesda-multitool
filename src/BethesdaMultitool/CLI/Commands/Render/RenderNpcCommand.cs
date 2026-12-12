using System.CommandLine;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     CLI command for rendering NPC sprites from BSA + ESM data.
///     Argument parsing stays here; the render workflow lives in
///     <see cref="NpcRenderPipeline" />.
/// </summary>
public static class RenderNpcCommand
{
    private static readonly Logger Log = Logger.Instance;

    public static Command Create()
    {
        var command = new Command(
            "npc",
            CliText.Get("Cli_RenderNpcCommand_Create_command_Help"));

        var inputArg = new Argument<string>("meshes-archive")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_inputArg_Help")
        };
        var extraMeshesBsaOption = new Option<string[]?>("--extra-meshes-archive", "--extra-meshes-bsa")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_extraMeshesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var esmOption = new Option<string>("--esm")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_esmOption_Help"),
            Required = true
        };
        var loadOrderOption = LoadOrderOptions.CreateOption();
        var allowMissingOption = LoadOrderOptions.CreateAllowMissingMastersOption();
        var texturesBsaOption = new Option<string[]?>("--textures-archive", "--textures-bsa")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_texturesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var outputOption = new Option<string>("-o", "--output")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_outputOption_Help"),
            Required = true
        };
        var npcOption = new Option<string[]?>("--npc")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_npcOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var npcFileOption = new Option<string?>("--npc-file")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_npcFileOption_Help")
        };
        var levelOption = new Option<ushort?>("--level")
        {
            Description = CliText.Get("Cli_RenderNpcLevelHelp")
        };
        var seedOption = new Option<uint?>("--seed")
        {
            Description = CliText.Get("Cli_RenderNpcSeedHelp")
        };
        var sizeOption = new Option<int>("--size")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_sizeOption_Help"),
            DefaultValueFactory = _ => 512
        };
        var verboseOption = new Option<bool>("-v", "--verbose")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_verboseOption_Help")
        };
        var dmpOption = new Option<string?>("--dmp")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_dmpOption_Help")
        };
        var dmpEquipOption = new Option<bool>("--dmp-equip")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_dmpEquipOption_Help")
        };
        var exportEgtOption = new Option<bool>("--export-egt")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_exportEgtOption_Help")
        };
        var compareRaceTextureFgtsOption = new Option<bool>("--compare-race-fgts")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_compareRaceTextureFgtsOption_Help")
        };
        var noBilinearOption = new Option<bool>("--no-bilinear")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noBilinearOption_Help")
        };
        var noEgmOption = new Option<bool>("--no-egm")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noEgmOption_Help")
        };
        var noEgtOption = new Option<bool>("--no-egt")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noEgtOption_Help")
        };
        var noBumpOption = new Option<bool>("--no-bump")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noBumpOption_Help")
        };
        var noTexOption = new Option<bool>("--no-tex")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noTexOption_Help")
        };
        var bumpStrengthOption = new Option<float?>("--bump-strength")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_bumpStrengthOption_Help")
        };
        var headOnlyOption = new Option<bool>("--head-only")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_headOnlyOption_Help")
        };
        var portraitOption = new Option<bool>("--portrait")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_portraitOption_Help")
        };
        var noEquipOption = new Option<bool>("--no-equip")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noEquipOption_Help")
        };
        var noWeaponOption = new Option<bool>("--no-weapon")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_noWeaponOption_Help")
        };
        var weaponOption = new Option<bool>("--weapon")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_weaponOption_Help")
        };
        var glbOption = new Option<bool>("--glb")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_glbOption_Help")
        };
        var gpuOption = new Option<bool>("--gpu")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_gpuOption_Help")
        };
        var cpuOption = new Option<bool>("--cpu")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_cpuOption_Help")
        };
        var skeletonOption = new Option<bool>("--skeleton")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_skeletonOption_Help")
        };
        var wireframeOption = new Option<bool>("--wireframe")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_wireframeOption_Help")
        };
        var bindPoseOption = new Option<bool>("--bind-pose")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_bindPoseOption_Help")
        };
        var animOption = new Option<string?>("--anim")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_animOption_Help")
        };
        var havokAnimationOption = new Option<string?>("--havok-animation")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_havokAnimationOption_Help")
        };
        var havokSkeletonOption = new Option<string?>("--havok-skeleton")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_havokSkeletonOption_Help")
        };
        var animationTimeOption = new Option<float?>("--animation-time")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_animationTimeOption_Help")
        };
        var animationStepsOption = new Option<float[]?>("--animation-step")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_animationStepsOption_Help"),
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false
        };
        var animationFramesOption = new Option<bool>("--animation-frames")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_animationFramesOption_Help")
        };
        var idleTimeOption = new Option<float?>("--idle-time")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_idleTimeOption_Help")
        };
        animationStepsOption.Validators.Add(result =>
        {
            float[]? steps;
            try { steps = result.GetValueOrDefault<float[]?>(); }
            catch (InvalidOperationException) when (result.Errors.Any()) { return; }
            if (steps is not null && steps.Any(static delta => !float.IsFinite(delta) || delta < 0))
            {
                result.AddError(CliText.Get("Cli_AnimationStepsInvalid"));
            }
        });
        var isoOption = new Option<bool>("--iso")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_isoOption_Help"),
            DefaultValueFactory = _ => false
        };
        var elevationOption = new Option<float>("--elevation")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_elevationOption_Help"),
            DefaultValueFactory = _ => 30f
        };
        var sideOption = new Option<bool>("--side")
        {
            Description =
                CliText.Get("Cli_RenderNpcCommand_Create_sideOption_Help"),
            DefaultValueFactory = _ => false
        };
        var trimetricOption = new Option<bool>("--trimetric")
        {
            Description = CliText.Get("Cli_RenderNpcCommand_Create_trimetricOption_Help"),
            DefaultValueFactory = _ => false
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(extraMeshesBsaOption);
        command.Options.Add(esmOption);
        command.Options.Add(loadOrderOption);
        command.Options.Add(allowMissingOption);
        command.Options.Add(texturesBsaOption);
        command.Options.Add(outputOption);
        command.Options.Add(npcOption);
        command.Options.Add(npcFileOption);
        command.Options.Add(levelOption);
        command.Options.Add(seedOption);
        command.Options.Add(sizeOption);
        command.Options.Add(verboseOption);
        command.Options.Add(dmpOption);
        command.Options.Add(dmpEquipOption);
        command.Options.Add(exportEgtOption);
        command.Options.Add(compareRaceTextureFgtsOption);
        command.Options.Add(noBilinearOption);
        command.Options.Add(noEgmOption);
        command.Options.Add(noEgtOption);
        command.Options.Add(noBumpOption);
        command.Options.Add(noTexOption);
        command.Options.Add(bumpStrengthOption);
        command.Options.Add(headOnlyOption);
        command.Options.Add(portraitOption);
        command.Options.Add(noEquipOption);
        command.Options.Add(noWeaponOption);
        command.Options.Add(weaponOption);
        command.Options.Add(glbOption);
        command.Options.Add(gpuOption);
        command.Options.Add(cpuOption);
        command.Options.Add(skeletonOption);
        command.Options.Add(wireframeOption);
        command.Options.Add(bindPoseOption);
        command.Options.Add(animOption);
        command.Options.Add(havokAnimationOption);
        command.Options.Add(havokSkeletonOption);
        command.Options.Add(animationTimeOption);
        command.Options.Add(animationStepsOption);
        command.Options.Add(animationFramesOption);
        command.Options.Add(idleTimeOption);
        command.Options.Add(isoOption);
        command.Options.Add(elevationOption);
        command.Options.Add(sideOption);
        command.Options.Add(trimetricOption);

        command.Validators.Add(result =>
        {
            ushort? level;
            uint? seed;
            bool exportGlb;
            bool capturedSource;
            bool hasFilter;
            try
            {
                // Command validators run before option conversion. These reads perform that
                // conversion and record any failure on the option before throwing.
                level = result.GetValue(levelOption);
                seed = result.GetValue(seedOption);
                if (level is null && seed is null) { return; }

                exportGlb = result.GetValue(glbOption);
                capturedSource = result.GetValue(dmpOption) is not null || result.GetValue(dmpEquipOption);
                hasFilter = result.GetValue(npcOption) is { Length: > 0 } ||
                    !string.IsNullOrWhiteSpace(result.GetValue(npcFileOption));
            }
            catch (InvalidOperationException) when (
                result.GetResult(levelOption)?.Errors.Any() == true ||
                result.GetResult(seedOption)?.Errors.Any() == true ||
                result.GetResult(glbOption)?.Errors.Any() == true ||
                result.GetResult(dmpOption)?.Errors.Any() == true ||
                result.GetResult(dmpEquipOption)?.Errors.Any() == true ||
                result.GetResult(npcOption)?.Errors.Any() == true ||
                result.GetResult(npcFileOption)?.Errors.Any() == true)
            {
                return;
            }

            var problem = NpcPreviewInventory.ValidateOptions(
                level, seed, exportGlb, capturedSource, hasFilter);
            if (problem is not null) { result.AddError(problem); }
        });

        command.SetAction((parseResult, cancellationToken) =>
        {
            Log.SetVerbose(parseResult.GetValue(verboseOption));

            var isIso = parseResult.GetValue(isoOption);
            var isSide = parseResult.GetValue(sideOption);
            var isTrimetric = parseResult.GetValue(trimetricOption);
            var viewCount = (isIso ? 1 : 0) + (isSide ? 1 : 0) + (isTrimetric ? 1 : 0);
            if (viewCount > 1)
            {
                AnsiConsole.MarkupLine(
                    "[red]Error:[/] --iso, --side, and --trimetric are mutually exclusive");
                return Task.FromResult(1);
            }

            var elevationExplicit = parseResult.GetResult(elevationOption) is { Implicit: false };
            var compareRaceTextureFgts = parseResult.GetValue(compareRaceTextureFgtsOption);
            if (parseResult.GetValue(glbOption))
            {
                if (parseResult.GetResult(animationStepsOption) is { Implicit: false } ||
                    parseResult.GetValue(animationFramesOption))
                {
                    throw new ArgumentException(CliText.Get("Cli_AnimationStepsExportUnsupported"));
                }
                if (parseResult.GetValue(havokAnimationOption) is not null ||
                    parseResult.GetValue(havokSkeletonOption) is not null || parseResult.GetValue(animationTimeOption) is not null)
                {
                    throw new ArgumentException(CliText.Get("Cli_HavokExportUnsupported"));
                }
                if (parseResult.GetValue(idleTimeOption) is not null)
                {
                    throw new ArgumentException(CliText.Get("Cli_IdleTimeExportUnsupported"));
                }
                if (parseResult.GetValue(portraitOption))
                {
                    throw new ArgumentException("--portrait is not supported in GLB export mode.");
                }
                if (parseResult.GetValue(loadOrderOption) is { Length: > 0 })
                {
                    throw new ArgumentException("Explicit load-order appearance currently supports sprite rendering.");
                }
                if (compareRaceTextureFgts)
                {
                    AnsiConsole.MarkupLine(
                        "[red]Error:[/] --compare-race-fgts is not supported in GLB export mode");
                    return Task.FromResult(1);
                }

                if (!NpcExportCommandSupport.TryCreateSettings(
                        parseResult,
                        inputArg,
                        extraMeshesBsaOption,
                        esmOption,
                        texturesBsaOption,
                        outputOption,
                        npcOption,
                        npcFileOption,
                        verboseOption,
                        dmpOption,
                        dmpEquipOption,
                        headOnlyOption,
                        noEquipOption,
                        noEgmOption,
                        noEgtOption,
                        bindPoseOption,
                        animOption,
                        weaponOption,
                        noWeaponOption,
                        sizeOption,
                        exportEgtOption,
                        noBilinearOption,
                        noBumpOption,
                        noTexOption,
                        bumpStrengthOption,
                        gpuOption,
                        cpuOption,
                        skeletonOption,
                        wireframeOption,
                        isoOption,
                        elevationOption,
                        sideOption,
                        trimetricOption,
                        out var exportSettings,
                        out var exportError))
                {
                    AnsiConsole.MarkupLine("[red]Error:[/] {0}",
                        Markup.Escape(exportError ?? "invalid GLB export options"));
                    return Task.FromResult(1);
                }

                return Task.FromResult(NpcExportPipeline.Run(exportSettings!));
            }

            if (!NpcExportCommandSupport.TryLoadNpcFilters(
                    parseResult.GetValue(npcOption),
                    parseResult.GetValue(npcFileOption),
                    out var npcFilters,
                    out var filterError))
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(filterError ?? "invalid NPC filters"));
                return Task.FromResult(1);
            }

            if (parseResult.GetValue(dmpEquipOption) &&
                string.IsNullOrWhiteSpace(parseResult.GetValue(dmpOption)))
            {
                AnsiConsole.MarkupLine("[red]Error:[/] --dmp-equip requires --dmp");
                return Task.FromResult(1);
            }

            if (compareRaceTextureFgts)
            {
                if (parseResult.GetValue(noEgtOption))
                {
                    AnsiConsole.MarkupLine(
                        "[red]Error:[/] --compare-race-fgts cannot be combined with --no-egt");
                    return Task.FromResult(1);
                }

                if (npcFilters is not { Length: > 0 })
                {
                    AnsiConsole.MarkupLine(
                        "[red]Error:[/] --compare-race-fgts requires at least one --npc or --npc-file filter");
                    return Task.FromResult(1);
                }
            }

            var settings = new NpcRenderSettings
            {
                MeshesBsaPath = parseResult.GetValue(inputArg)!,
                ExtraMeshesBsaPaths = parseResult.GetValue(extraMeshesBsaOption),
                EsmPath = parseResult.GetValue(esmOption)!,
                LoadOrder = parseResult.GetValue(loadOrderOption),
                AllowMissingMasters = parseResult.GetValue(allowMissingOption),
                ExplicitTexturesBsaPaths = parseResult.GetValue(texturesBsaOption),
                OutputDir = parseResult.GetValue(outputOption)!,
                NpcFilters = npcFilters,
                PreviewPlayerLevel = parseResult.GetValue(levelOption),
                InventorySeed = parseResult.GetValue(seedOption),
                SpriteSize = parseResult.GetValue(sizeOption),
                DmpPath = parseResult.GetValue(dmpOption),
                DmpEquip = parseResult.GetValue(dmpEquipOption),
                ExportEgt = parseResult.GetValue(exportEgtOption),
                CompareRaceTextureFgts = compareRaceTextureFgts,
                NoBilinear = parseResult.GetValue(noBilinearOption),
                NoEgm = parseResult.GetValue(noEgmOption),
                NoEgt = parseResult.GetValue(noEgtOption),
                NoBump = parseResult.GetValue(noBumpOption),
                NoTex = parseResult.GetValue(noTexOption),
                BumpStrength = parseResult.GetValue(bumpStrengthOption),
                HeadOnly = parseResult.GetValue(headOnlyOption),
                Portrait = parseResult.GetValue(portraitOption),
                NoEquip = parseResult.GetValue(noEquipOption),
                NoWeapon = parseResult.GetValue(noWeaponOption),
                ForceGpu = parseResult.GetValue(gpuOption),
                ForceCpu = parseResult.GetValue(cpuOption),
                Skeleton = parseResult.GetValue(skeletonOption),
                Wireframe = parseResult.GetValue(wireframeOption),
                BindPose = parseResult.GetValue(bindPoseOption),
                AnimOverride = parseResult.GetValue(animOption),
                HavokAnimation = parseResult.GetValue(havokAnimationOption),
                HavokSkeleton = parseResult.GetValue(havokSkeletonOption),
                AnimationTime = parseResult.GetValue(animationTimeOption),
                AnimationSteps = parseResult.GetResult(animationStepsOption) is { Implicit: false }
                    ? parseResult.GetValue(animationStepsOption) : null,
                AnimationFrames = parseResult.GetValue(animationFramesOption),
                IdleAnimationTime = parseResult.GetValue(idleTimeOption),
                Camera = new CameraConfig
                {
                    Isometric = isIso,
                    ElevationDeg = parseResult.GetValue(elevationOption),
                    ElevationOverridden = elevationExplicit,
                    SideProfile = isSide,
                    Trimetric = isTrimetric
                }
            };

            return Task.FromResult(NpcRenderPipeline.Run(settings, cancellationToken));
        });

        return command;
    }
}

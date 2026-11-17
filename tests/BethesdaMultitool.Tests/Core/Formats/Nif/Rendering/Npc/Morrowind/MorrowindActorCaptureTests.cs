using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     <c>render npc</c> on a Morrowind master (MW-ACTORS-VIEW, ruling 5): the native route admits a named actor list
///     with --gpu; the CPU sprite route and every option a Morrowind actor has no meaning for are refused in one
///     sentence each, before any source is opened (no file here exists).
/// </summary>
public sealed class MorrowindActorCaptureTests
{
    /// <summary>
    ///     A named actor with --gpu passes; without --gpu, or with --cpu, the one sentence of the CPU route.
    /// </summary>
    [Fact]
    public void TheCpuRouteIsRefusedInOneSentence()
    {
        MorrowindActorCapture.Validate(Settings());

        var noGpu = Assert.Throws<NotSupportedException>(() =>
            MorrowindActorCapture.Validate(Settings(forceGpu: false)));
        var cpu = Assert.Throws<NotSupportedException>(() =>
            MorrowindActorCapture.Validate(Settings(forceCpu: true)));

        Assert.Equal(CliText.Get("Cli_RenderNpc_MorrowindGpuOnly"), noGpu.Message);
        Assert.Equal(CliText.Get("Cli_RenderNpc_MorrowindGpuOnly"), cpu.Message);
    }

    /// <summary>
    ///     Each option a Morrowind actor has no meaning for is refused with the Morrowind sentence, never silently
    ///     ignored. Near miss: an option passed through to a whole actor drawn as if it were absent.
    /// </summary>
    /// <param name="option">The option set on an otherwise admitted request.</param>
    [Theory]
    [InlineData("portrait")]
    [InlineData("head-only")]
    [InlineData("bind-pose")]
    [InlineData("no-equip")]
    [InlineData("no-weapon")]
    [InlineData("load-order")]
    [InlineData("level")]
    [InlineData("idle-time")]
    [InlineData("anim")]
    public void OptionsWithoutMeaningForMorrowindAreRefused(string option)
    {
        var request = Settings(option: option);

        var failure = Assert.Throws<NotSupportedException>(() => MorrowindActorCapture.Validate(request));

        Assert.Equal(CliText.Get("Cli_RenderNpc_MorrowindOptionsUnsupported"), failure.Message);
    }

    /// <summary>
    ///     The native policy's own refusals stay (a sprite overlay), and a request naming no actor is refused: a whole
    ///     master is not drawn here.
    /// </summary>
    [Fact]
    public void TheNativePolicyAndTheActorListStillApply()
    {
        Assert.Throws<NotSupportedException>(() => MorrowindActorCapture.Validate(Settings(option: "wireframe")));
        var none = Assert.Throws<ArgumentException>(() => MorrowindActorCapture.Validate(Settings(filters: [])));

        Assert.Equal(CliText.Get("Cli_RenderNpc_MorrowindNeedsActors"), none.Message);
    }

    /// <summary>
    ///     Fix B7: `render npc` without --gpu on a Morrowind request prints the one sentence and returns 1 through the
    ///     same path as `export npc` (no exception reaches the command line). Near miss: the exception thrown out.
    /// </summary>
    [Fact]
    public void RunRefusesWithExitCodeOneInsteadOfThrowing()
    {
        Assert.Equal(1, MorrowindActorCapture.Run(Settings(forceGpu: false), TestContext.Current.CancellationToken));
        Assert.Equal(1, MorrowindActorCapture.Run(Settings(option: "portrait"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Fix B6 and B2: the CLI words the "not drawn" kinds and the skips in plain phrases from the resources the
    ///     Actors tab uses, never enum names. Near miss: "WeaponAtRest: ebony mace".
    /// </summary>
    [Fact]
    public void TheCliUsesThePlainPhrases()
    {
        MorrowindNotDrawnGroup[] groups = [new(MorrowindNotDrawnKind.WeaponAtRest, ["Ebony Mace"], false)];
        MorrowindSceneSkip[] skips = [new(MorrowindSceneSkipKind.PartModelMissing, @"meshes\a\p.nif", "pauldron")];

        var notDrawn = MorrowindActorCapture.NotDrawnText(groups);
        var skipped = MorrowindActorCapture.SkipLine("ordinator wander", skips,
            id => id == "pauldron" ? "Pauldron" : id);

        Assert.Equal(CliText.Format("NpcBrowser_MorrowindNotDrawn_WeaponAtRest", "Ebony Mace"), notDrawn);
        Assert.DoesNotContain("WeaponAtRest", notDrawn, StringComparison.Ordinal);
        Assert.Equal(CliText.Format("Cli_RenderNpc_MorrowindSkipped", "ordinator wander", @"Pauldron (meshes\a\p.nif)"),
            skipped);
    }

    /// <summary>
    ///     A PNG name from an actor id: spaces and invalid characters become '_'; an empty id is "actor".
    /// </summary>
    [Fact]
    public void FileStemsAreSafe()
    {
        Assert.Equal("ordinator_wander", MorrowindActorCapture.FileStem("ordinator wander"));
        Assert.Equal("a_b", MorrowindActorCapture.FileStem("a/b"));
        Assert.Equal("actor", MorrowindActorCapture.FileStem("  "));
    }

    private static NpcRenderSettings Settings(bool forceGpu = true, bool forceCpu = false, string? option = null,
        string[]? filters = null)
    {
        return new NpcRenderSettings
        {
            MeshesBsaPath = "Morrowind.bsa",
            EsmPath = "Morrowind.esm",
            OutputDir = "out",
            NpcFilters = filters ?? ["fargoth"],
            ForceGpu = forceGpu,
            ForceCpu = forceCpu,
            Portrait = option == "portrait",
            HeadOnly = option == "head-only",
            BindPose = option == "bind-pose",
            NoEquip = option == "no-equip",
            NoWeapon = option == "no-weapon",
            LoadOrder = option == "load-order" ? ["Tribunal.esm"] : null,
            PreviewPlayerLevel = option == "level" ? (ushort)5 : null,
            IdleAnimationTime = option == "idle-time" ? 0.5f : null,
            AnimOverride = option == "anim" ? "idle.kf" : null,
            Wireframe = option == "wireframe"
        };
    }
}

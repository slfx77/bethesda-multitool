using System.CommandLine;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Sprite;

/// <summary>
///     <c>sprite</c> command group — render/inspect classic-game palettized 2D art (the counterpart
///     of <c>render</c> for NIFs). Arena IMG/MNU/SET/CIF/DFA today; further classic families join as
///     their game verticals land.
/// </summary>
public static class SpriteCommand
{
    public static Command Create()
    {
        var command = new Command("sprite", CliText.Get("Cli_SpriteCommand_Create_command_Help"));
        command.Subcommands.Add(CreateRenderCommand());
        command.Subcommands.Add(CreateInfoCommand());
        return command;
    }

    /// <summary>
    ///     Arena and Daggerfall share the .IMG/.CIF/.RCI extensions with different codecs, so the
    ///     game must be chosen. Auto sniffs the palette file beside the source (ART_PAL.COL means
    ///     Daggerfall); the option overrides it for files sitting somewhere else.
    /// </summary>
    private static Option<string> CreateGameOption()
    {
        return new Option<string>("--game", "-g")
        {
            Description =
                CliText.Get("Cli_SpriteCommand_CreateGameOption_Description_Help"),
            DefaultValueFactory = _ => "auto"
        };
    }

    private static ClassicSpriteGame ParseGame(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "auto" => ClassicSpriteGame.Auto,
            "arena" => ClassicSpriteGame.Arena,
            "daggerfall" or "df" => ClassicSpriteGame.Daggerfall,
            "battlespire" or "bs" => ClassicSpriteGame.Battlespire,
            "redguard" or "rg" => ClassicSpriteGame.Redguard,
            "stormhold" or "sh" => ClassicSpriteGame.Stormhold,
            "shadowkey" or "sk" => ClassicSpriteGame.Shadowkey,
            "fallout" or "fo" => ClassicSpriteGame.Fallout,
            "tactics" or "ft" => ClassicSpriteGame.Tactics,
            "bos" or "brotherhood" => ClassicSpriteGame.BrotherhoodOfSteel,
            _ => throw new NotSupportedException(
                $"Unknown --game '{value}'. Use auto, arena, daggerfall, battlespire, redguard, stormhold, shadowkey, fallout, tactics, or bos.")
        };
    }

    private static Command CreateRenderCommand()
    {
        var command = new Command("render", CliText.Get("Cli_SpriteCommand_CreateRenderCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateRenderCommand_inputArg_Help")
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateRenderCommand_entryOption_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateRenderCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/sprites"
        };
        var paletteOption = new Option<string?>("--palette")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateRenderCommand_paletteOption_Help")
        };
        var animationOption = new Option<string?>("--animation", "-a")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateRenderCommand_animationOption_Help")
        };
        command.Arguments.Add(inputArg);
        var gameOption = CreateGameOption();
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.Options.Add(paletteOption);
        command.Options.Add(gameOption);
        command.Options.Add(animationOption);
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            try
            {
                var result = await SpriteRenderPipeline.RenderAsync(
                    parseResult.GetValue(inputArg)!,
                    parseResult.GetValue(entryOption),
                    parseResult.GetValue(outputOption)!,
                    parseResult.GetValue(paletteOption),
                    ParseGame(parseResult.GetValue(gameOption)!),
                    parseResult.GetValue(animationOption), cancellationToken).ConfigureAwait(false);

                AnsiConsole.MarkupLine(
                    "[green]Wrote {0} frame(s)[/] ({1}; palette: {2})",
                    result.Frames.Count,
                    result.Game,
                    Markup.Escape(result.PaletteSource));
                foreach (var frame in result.Frames)
                {
                    AnsiConsole.MarkupLine(
                        "  {0}  [grey]{1}x{2} @ ({3},{4})[/]",
                        Markup.Escape(frame.Path),
                        frame.Width,
                        frame.Height,
                        frame.XOffset,
                        frame.YOffset);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
                return 1;
            }

            return 0;
        });
        return command;
    }

    private static Command CreateInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_SpriteCommand_CreateInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_SpriteCommand_CreateInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_SpriteCommand_CreateInfoCommand_entryOption_Help")
        };
        command.Arguments.Add(inputArg);
        var gameOption = CreateGameOption();
        command.Options.Add(entryOption);
        command.Options.Add(gameOption);
        command.SetAction((parseResult, _) =>
        {
            try
            {
                var frames = SpriteRenderPipeline.Describe(
                    parseResult.GetValue(inputArg)!,
                    parseResult.GetValue(entryOption),
                    ParseGame(parseResult.GetValue(gameOption)!),
                    out var logicalName,
                    out var resolvedGame,
                    out var summary);

                var table = new Table { Border = TableBorder.Rounded };
                table.AddColumn("Frame");
                table.AddColumn("Size");
                table.AddColumn("Offset");
                table.AddColumn("Detail");
                foreach (var frame in frames)
                {
                    table.AddRow(
                        Markup.Escape(frame.Label),
                        $"{frame.Width}x{frame.Height}",
                        $"({frame.XOffset},{frame.YOffset})",
                        Markup.Escape(frame.Detail));
                }

                AnsiConsole.MarkupLine(
                    "[bold cyan]{0}[/] — {1} frame(s) [grey]({2})[/]",
                    Markup.Escape(logicalName),
                    frames.Count,
                    resolvedGame);
                if (summary.Length > 0)
                {
                    AnsiConsole.MarkupLine("[grey]{0}[/]", Markup.Escape(summary));
                }

                AnsiConsole.Write(table);
                if (DescribePlayback(parseResult.GetValue(inputArg)!, parseResult.GetValue(entryOption),
                        ParseGame(parseResult.GetValue(gameOption)!)) is { } playback)
                {
                    foreach (var line in playback)
                    {
                        AnsiConsole.MarkupLine("[grey]{0}[/]", Markup.Escape(line));
                    }
                }

                if (DescribeIndexZero(parseResult.GetValue(inputArg)!, parseResult.GetValue(entryOption),
                        ParseGame(parseResult.GetValue(gameOption)!)) is { } indexZero)
                {
                    foreach (var line in indexZero)
                    {
                        AnsiConsole.MarkupLine("[grey]{0}[/]", Markup.Escape(line));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
                return Task.FromResult(1);
            }

            return Task.FromResult(0);
        });
        return command;
    }

    /// <summary>
    ///     What Explore &gt; Assets plays for this sprite, through the decode (palette included) `sprite render` takes:
    ///     a summary line, then one indented line per distinct rate in sequence order (a TEXTURE.nnn's records or a
    ///     BSI's images can store different periods); null when that decode fails (a missing palette), so the frame
    ///     table above still stands.
    /// </summary>
    /// <param name="input">The loose file or the archive.</param>
    /// <param name="entry">The entry inside the archive, or null for a loose file.</param>
    /// <param name="game">The game the decoders apply.</param>
    /// <returns>The playback lines, or null.</returns>
    internal static string[]? DescribePlayback(string input, string? entry, ClassicSpriteGame game)
    {
        if (OblivionPspDictionarySprites.IsDictionary(input, entry))
            return null;

        SpriteAnimation? animation;
        try
        {
            animation = SpriteRenderPipeline.Decode(input, entry, null, game).Animation;
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException)
        {
            return null;
        }

        if (animation is null)
        {
            return [CliText.Get("Cli_SpriteInfo_NoPlayback")];
        }

        return PlaybackLines(animation);
    }

    /// <summary>
    ///     What index 0 is for a Daggerfall TEXTURE.nnn, through the decode `sprite render` takes: one line per
    ///     distinct draw of its frames in first-appearance order (the frame count, then the words of the preview's
    ///     line, <see cref="SpriteIndexZeroText" />); null for any other file (decided by its name, before any decode,
    ///     so `sprite info` decodes no other file a third time), or when that decode fails.
    /// </summary>
    /// <param name="input">The loose file or the archive.</param>
    /// <param name="entry">The entry inside the archive, or null for a loose file.</param>
    /// <param name="game">The game the decoders apply.</param>
    /// <returns>The lines, or null.</returns>
    internal static string[]? DescribeIndexZero(string input, string? entry, ClassicSpriteGame game)
    {
        if (!NamesATextureSet(input, entry))
        {
            return null;
        }

        IReadOnlyList<DaggerfallTextureDraw>? draws;
        try
        {
            draws = SpriteRenderPipeline.Decode(input, entry, null, game).TextureDraws;
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException)
        {
            return null;
        }

        if (draws is null)
        {
            return null;
        }

        var order = new List<DaggerfallTextureDraw>();
        var counts = new Dictionary<DaggerfallTextureDraw, int>();
        foreach (var draw in draws)
        {
            if (counts.TryGetValue(draw, out var count))
            {
                counts[draw] = count + 1;
            }
            else
            {
                counts[draw] = 1;
                order.Add(draw);
            }
        }

        return
        [
            .. order.Select(draw => CliText.Format("Cli_SpriteInfo_IndexZero", counts[draw],
                CliText.Get(SpriteIndexZeroText.Key(draw))))
        ];
    }

    /// <summary>
    ///     Whether the file `sprite info` describes is named TEXTURE.nnn: the entry's own name inside an archive, else
    ///     the loose file's name. <see cref="DescribeIndexZero" /> decodes nothing for any other name.
    /// </summary>
    /// <param name="input">The loose file or the archive.</param>
    /// <param name="entry">The entry inside the archive, or null for a loose file.</param>
    /// <returns>Whether the described file is a TEXTURE.nnn by name.</returns>
    internal static bool NamesATextureSet(string input, string? entry)
    {
        var name = Path.GetFileName((entry ?? input).Replace('\\', '/'));
        return DaggerfallTextureFile.IsTextureFileName(name);
    }

    /// <summary>The summary line and one line per distinct rate, in first-appearance order.</summary>
    /// <param name="animation">The decode's animation.</param>
    /// <returns>The lines.</returns>
    private static string[] PlaybackLines(SpriteAnimation animation)
    {
        var playable = Enumerable.Range(0, animation.Sequences.Count)
            .Where(sequence => animation.Sequences[sequence].Frames.Count > 1)
            .ToArray();
        var lines = new List<string>
        {
            CliText.Format("Cli_SpriteInfo_Playback", playable.Length,
                CliText.Get(SpritePlaybackText.PlacementKey(animation.Placement)))
        };
        foreach (var rate in playable.Select(animation.RateOf).Distinct())
        {
            lines.Add("  " + CliText.Format("Cli_SpriteInfo_PlaybackRate",
                playable.Count(sequence => animation.RateOf(sequence) == rate),
                SpritePlaybackText.RateWords(CliText.Catalog, rate)));
        }

        return [.. lines];
    }
}

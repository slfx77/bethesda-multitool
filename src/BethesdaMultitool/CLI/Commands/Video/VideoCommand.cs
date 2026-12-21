using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Avi;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Mp4;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Video;

/// <summary>
///     <c>video</c> command group — decodes the classic games' animation containers: Autodesk FLIC
///     (<c>.FLC</c> / <c>.CEL</c>) for the Arena-era cutscenes and Daggerfall's <c>.VID</c> movies,
///     whose interleaved audio exports beside the frames. The Fallout <c>.MVE</c> identification
///     path joins with that vertical.
///     <para>
///         A FLIC draws as the player of the game its input belongs to (<c>--player auto</c>, the default; see
///         <see cref="ResolveFlicPlayback" />): Arena's own FLICs take Arena's repeat-pair fill, as the browser's
///         player and the gallery's poster do. <c>--player format</c> or <c>arena</c> forces one.
///     </para>
///     <para>
///         A Smacker movie is shown as the player of the install its input leads to shows it (<c>--player auto</c>; see
///         <see cref="ResolveSmackerPlayback" />): Redguard's RG.EXE by that install's SYSTEM.INI SMK_interlace,
///         Battlespire's GAME.EXE by its own rule, RAD's header meaning otherwise, exactly as the browser's player and the
///         gallery's poster show it. <c>--player format</c>, <c>redguard</c> or <c>battlespire</c> forces one. <c>video
///         export</c> writes the frames the player shows (<c>--layout display</c>, the default) or the stored rows
///         (<c>--layout stored</c>, what an ffmpeg comparison reads); <c>video info</c> states the stored and displayed
///         sizes, the mode and what decided it.
///     </para>
/// </summary>
public static class VideoCommand
{
    /// <summary>
    ///     The <c>--player</c> values: <c>auto</c> follows the input's game, the others force a playback. <c>arena</c> is a
    ///     FLIC player, <c>redguard</c> and <c>battlespire</c> Smacker players, <c>format</c> either format's own reading.
    /// </summary>
    private static readonly string[] PlayerValues = ["auto", "format", "arena", "redguard", "battlespire"];

    /// <summary>The <c>--layout</c> values of <c>video export</c>.</summary>
    private static readonly string[] LayoutValues = ["display", "stored"];

    public static Command Create()
    {
        var command = new Command("video", CliText.Get("Cli_VideoCommand_Create_command_Help"));
        command.Subcommands.Add(CreateInfoCommand());
        command.Subcommands.Add(CreateExportCommand());
        return command;
    }

    private static Command CreateInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_VideoCommand_CreateInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_VideoCommand_CreateInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateInfoCommand_entryOption_Help")
        };
        var playerOption = CreatePlayerOption();
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(playerOption);
        command.SetAction((parseResult, _) => Guarded(() => RunInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            parseResult.GetValue(playerOption)!)));
        return command;
    }

    /// <summary>The <c>--player</c> option both subcommands take; a FLIC and a Smacker movie read it.</summary>
    private static Option<string> CreatePlayerOption()
    {
        var option = new Option<string>("--player")
        {
            Description = CliText.Get("Cli_VideoCommand_CreatePlayerOption_option_Help"),
            DefaultValueFactory = _ => "auto"
        };
        option.AcceptOnlyFromAmong(PlayerValues);
        return option;
    }

    /// <summary>The <c>--layout</c> option of <c>video export</c>; only a Smacker movie reads it.</summary>
    private static Option<string> CreateLayoutOption()
    {
        var option = new Option<string>("--layout")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateLayoutOption_option_Help"),
            DefaultValueFactory = _ => "display"
        };
        option.AcceptOnlyFromAmong(LayoutValues);
        return option;
    }

    private static Command CreateExportCommand()
    {
        var command = new Command("export", CliText.Get("Cli_VideoCommand_CreateExportCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_entryOption_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-video"
        };
        var everyOption = new Option<int>("--every")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_everyOption_Help"),
            DefaultValueFactory = _ => 1
        };
        var startOption = new Option<int>("--start")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_startOption_Help"),
            DefaultValueFactory = _ => 0
        };
        var endOption = new Option<int>("--end")
        {
            Description = CliText.Get("Cli_VideoCommand_CreateExportCommand_endOption_Help"),
            DefaultValueFactory = _ => -1
        };
        var playerOption = CreatePlayerOption();
        var layoutOption = CreateLayoutOption();
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.Options.Add(everyOption);
        command.Options.Add(startOption);
        command.Options.Add(endOption);
        command.Options.Add(playerOption);
        command.Options.Add(layoutOption);
        command.SetAction((parseResult, _) => Guarded(() => RunExport(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            new ExportRange(parseResult.GetValue(outputOption)!, parseResult.GetValue(everyOption),
                parseResult.GetValue(startOption), parseResult.GetValue(endOption)),
            parseResult.GetValue(playerOption)!,
            parseResult.GetValue(layoutOption)!)));
        return command;
    }

    private static Task<int> Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException
                                       or InvalidOperationException)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
            return Task.FromResult(1);
        }

        return Task.FromResult(0);
    }

    private static (byte[] Bytes, string Name) Load(string input, string? entryName)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        if (entryName is null)
        {
            return (File.ReadAllBytes(input), Path.GetFileName(input));
        }

        using var archive = ArchiveReader.Open(input);
        var bytes = archive.ReadFile(entryName)
                    ?? throw new FileNotFoundException(
                        $"Entry '{entryName}' not found in {Path.GetFileName(input)} " +
                        $"({archive.FormatName}, {archive.TotalFiles} files).");
        return (bytes, Path.GetFileName(entryName.Replace('\\', '/')));
    }

    /// <summary>
    ///     The playback a FLIC input takes: forced by <c>--player format</c> or <c>arena</c>, or with <c>auto</c> chosen by
    ///     <see cref="FlicPlaybackRouting" /> from the game the input belongs to. A loose file belongs to the install whose
    ///     root is its own directory, never an ancestor's: the Arena CD's <c>DEMOS\NCAA2</c> movies sit below Arena's root
    ///     but another game's player shows them. An archive entry belongs to the install the archive is (a disc image, a
    ///     JAR), or else to the install whose root holds the archive (Arena's <c>GLOBAL.BSA</c>), with the entry's own path
    ///     as its place in it.
    /// </summary>
    /// <param name="input">The input file as given on the command line.</param>
    /// <param name="entryName">The archive entry, or null for a loose file.</param>
    /// <param name="player">The <c>--player</c> value: <c>auto</c>, <c>format</c> or <c>arena</c>.</param>
    /// <returns>The playback to decode the FLIC with.</returns>
    internal static FlicPlayback ResolveFlicPlayback(string input, string? entryName, string player)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(player);
        if (player.Equals("format", StringComparison.OrdinalIgnoreCase))
        {
            return FlicPlayback.Format;
        }

        if (player.Equals("arena", StringComparison.OrdinalIgnoreCase))
        {
            return FlicPlayback.ArenaAcd;
        }

        if (player.Equals("redguard", StringComparison.OrdinalIgnoreCase) ||
            player.Equals("battlespire", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                $"--player {player} chooses a Smacker movie's player; a FLIC takes auto, format or arena.");
        }

        if (!player.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentOutOfRangeException(nameof(player), player, "Expected auto, format or arena.");
        }

        var path = Path.GetFullPath(input);
        var directory = Path.GetDirectoryName(path);
        var rootGame = directory is null ? null : ClassicGameLocator.DetectFromDirectory(directory)?.Game;
        if (entryName is null)
        {
            return FlicPlaybackRouting.Select(rootGame, Path.GetFileName(path));
        }

        var archiveProfile = ClassicGameLocator.DetectFromArchive(path) ?? ClassicSourceProbe.TryDetectDiscImage(path);
        return FlicPlaybackRouting.Select(archiveProfile?.Game ?? rootGame, entryName);
    }

    /// <summary>
    ///     The player a Smacker input is shown with: forced by <c>--player format</c>, <c>redguard</c> or
    ///     <c>battlespire</c>, or with <c>auto</c> chosen by <see cref="SmackerPlaybackRouting" /> from the install the
    ///     input leads to: the loose movie's own place (the install that holds it, its folder as Redguard's Play disc,
    ///     else the nearest install beside it), or, for an entry, the archive or image it comes from (the install that
    ///     holds that file, what the image's own entries name, else the nearest install beside it). A forced Redguard
    ///     player reads the SYSTEM.INI of a Redguard install found that way, else takes RG.EXE's missing-key default.
    /// </summary>
    /// <param name="input">The input file as given on the command line: the movie, or the archive holding it.</param>
    /// <param name="entryName">The archive entry, or null for a loose movie.</param>
    /// <param name="player">The <c>--player</c> value: <c>auto</c>, <c>format</c>, <c>redguard</c> or <c>battlespire</c>.</param>
    /// <returns>The playback to show the movie with.</returns>
    /// <exception cref="NotSupportedException"><paramref name="player" /> is <c>arena</c>, a FLIC player.</exception>
    internal static SmackerPlayback ResolveSmackerPlayback(string input, string? entryName, string player)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(player);
        if (player.Equals("arena", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                "--player arena chooses Arena's FLIC fill; a Smacker movie takes auto, format, redguard or battlespire.");
        }

        if (player.Equals("format", StringComparison.OrdinalIgnoreCase))
        {
            return SmackerPlaybackRouting.Force(SmackerPlayer.Format, null);
        }

        if (player.Equals("battlespire", StringComparison.OrdinalIgnoreCase))
        {
            return SmackerPlaybackRouting.Force(SmackerPlayer.Battlespire, null);
        }

        var redguard = player.Equals("redguard", StringComparison.OrdinalIgnoreCase);
        if (!redguard && !player.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentOutOfRangeException(nameof(player), player,
                "Expected auto, format, redguard or battlespire.");
        }

        var install = entryName is null
            ? SmackerPlaybackRouting.FindInstallForFile(input)
            : SmackerPlaybackRouting.FindInstallForContainer(input);
        return redguard
            ? SmackerPlaybackRouting.Force(SmackerPlayer.Redguard, install)
            : SmackerPlaybackRouting.ForInstall(install);
    }

    /// <summary>What the info table and the export summary say about the playback a FLIC was drawn with.</summary>
    private static string PlayerLabel(FlicPlayback playback, string player)
    {
        var label = playback == FlicPlayback.ArenaAcd
            ? "Arena's ACD.EXE (repeat pairs through its doubleword fill)"
            : "FLC format";
        var chosen = player.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "from the input's game" : "forced";
        return $"{label}, {chosen}";
    }

    private static void RunInfo(string input, string? entryName, string player)
    {
        using var loose = entryName is null ? Bink2Input.TryOpen(input) : null;
        if (loose is not null)
        {
            Bink2MovieOutput.Show(loose.Movie);
            return;
        }

        var (bytes, name) = Load(input, entryName);
        if (Bink2Input.HasSignature(bytes))
        {
            Bink2MovieOutput.Show(Bink2File.Parse(bytes, name));
            return;
        }

        if (BinkFile.IsBink(bytes))
        {
            ShowBink(BinkFile.Parse(bytes, name));
            return;
        }

        if (SmackerFile.IsSmacker(bytes))
        {
            var smk = SmackerFile.Parse(bytes, name);
            ShowSmacker(smk, SmackerPresentation.Resolve(ResolveSmackerPlayback(input, entryName, player), smk.Flags));
            return;
        }

        if (InterplayMveFile.IsMveFile(bytes))
        {
            ShowMve(new InterplayMveDecoder(bytes, name));
            return;
        }

        if (DaggerfallVidFile.IsVid(bytes))
        {
            ShowVid(DaggerfallVidFile.Parse(bytes, name));
            return;
        }

        if (AviFile.IsAvi(bytes))
        {
            AviMovieOutput.Show(AviFile.Parse(bytes, name));
            return;
        }

        if (Mp4File.IsMp4(bytes))
        {
            Mp4MovieOutput.Show(Mp4File.Parse(bytes, name));
            return;
        }

        if (Mpeg2VideoFile.IsMpeg2Video(bytes))
        {
            ShowMpeg2(Mpeg2VideoFile.Parse(bytes, name), LoadMpeg2Sound(input, entryName));
            return;
        }

        var playback = ResolveFlicPlayback(input, entryName, player);
        var flic = FlicFile.Parse(bytes, name, playback);

        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(flic.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Size", $"{flic.Width}x{flic.Height}");
        table.AddRow("Frames", flic.Frames.Count.ToString());
        table.AddRow("Player", Markup.Escape(PlayerLabel(playback, player)));
        table.AddRow("Frame time", $"{flic.SecondsPerFrame * 1000:F0} ms");
        table.AddRow("Duration", $"{flic.DurationSeconds:F2} s");
        table.AddRow("Frame rate", $"{(flic.SecondsPerFrame > 0 ? 1 / flic.SecondsPerFrame : 0):F1} fps");

        // A palette change mid-animation is how these cutscenes fade and flash.
        var paletteChanges = 0;
        for (var i = 1; i < flic.Frames.Count; i++)
        {
            if (!ReferenceEquals(flic.Frames[i].Palette, flic.Frames[i - 1].Palette))
            {
                paletteChanges++;
            }
        }

        table.AddRow("Palette switches", paletteChanges.ToString());
        if (flic.SkippedChunkTypes.Count > 0)
        {
            table.AddRow("Skipped chunks", Markup.Escape(DescribeSkippedChunks(flic)));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     The chunk types a FLIC decode passed over, as "type 31 x2, type 99 x1 (no picture data the FLC format
    ///     defines; passed over)".
    /// </summary>
    private static string DescribeSkippedChunks(FlicFile flic)
    {
        var culture = CultureInfo.InvariantCulture;
        var types = string.Join(", ", flic.SkippedChunkTypes.Select(pair =>
            string.Create(culture, $"type {pair.Key} x{pair.Value}")));
        return $"{types} (no picture data the FLC format defines; passed over)";
    }

    private static void ShowBink(BinkFile bink)
    {
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(bink.Name));

        var keyFrames = 0;
        for (var i = 0; i < bink.FrameCount; i++)
        {
            if (bink.IsKeyFrame(i))
            {
                keyFrames++;
            }
        }

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", $"{bink.Magic} (flags 0x{bink.Flags:X8})");
        table.AddRow("Size", $"{bink.Width}x{bink.Height}");
        table.AddRow("Frames", $"{bink.FrameCount:N0} ({keyFrames:N0} keyframe(s))");
        table.AddRow("Frame rate",
            $"{bink.FramesPerSecond:F3} fps ({bink.FrameRateDividend}/{bink.FrameRateDivisor})");
        table.AddRow("Duration", $"{bink.DurationSeconds:F2} s");
        table.AddRow("Largest frame", $"{bink.LargestFrameSize:N0} bytes");
        table.AddRow("Video decode", bink.IsDecodableVideo ? "supported" : "not implemented for this variant");

        if (bink.AudioTracks.Count == 0)
        {
            table.AddRow("Audio", "none");
        }
        else
        {
            for (var t = 0; t < bink.AudioTracks.Count; t++)
            {
                var audioStatus = BinkSoundtrack.IsSupported(bink, t) ? "decoded" : "not decoded";
                var track = bink.AudioTracks[t];
                table.AddRow($"Audio track {t}",
                    $"{track.SampleRate} Hz, {(track.Channels == 2 ? "stereo" : "mono")}, " +
                    $"{track.BitsPerSample}-bit, id {track.Id} (descriptor 0x{track.Descriptor:X8}) — {audioStatus}");
            }
        }

        AnsiConsole.Write(table);
    }

    private static void ExportBink(
        BinkFile bink, string outputDir, int every, int start, int end)
    {
        if (!bink.IsDecodableVideo)
        {
            AnsiConsole.MarkupLine(
                "[yellow]{0} is {1} with flags 0x{2:X8}; only BIKi video without the alpha or " +
                "grayscale flags is implemented.[/]",
                Markup.Escape(bink.Name), bink.Magic, bink.Flags);
            return;
        }

        Directory.CreateDirectory(outputDir);
        var decoder = new BinkVideoDecoder(bink);
        var baseName = Path.GetFileNameWithoutExtension(bink.Name);
        var written = 0;
        var last = end < 0 ? bink.FrameCount - 1 : Math.Min(end, bink.FrameCount - 1);

        // ⚠ Decoding is sequential — every frame is coded against its predecessor, and all 59
        // retail movies carry exactly ONE keyframe (frame 0) — so reaching frame N costs N decodes
        // however few frames are written. What --end buys is the tail: the loop STOPS there rather
        // than running to the end of the movie, which is the difference between
        // `--start 100 --end 100` costing 101 decodes and costing 8,864.
        for (var i = start; i <= last; i++)
        {
            var rgba = decoder.DecodeFrameRgba(i);
            if ((i - start) % every != 0)
            {
                continue;
            }

            PngWriter.SaveRgba(rgba, bink.Width, bink.Height, Path.Combine(outputDir, $"{baseName}_f{i:D5}.png"));
            written++;
        }

        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s total, decoded 0-{6}[/]",
            written, bink.FrameCount, Markup.Escape(outputDir), bink.Width, bink.Height,
            bink.DurationSeconds, Math.Max(last, 0));
    }

    private static void ShowSmacker(SmackerFile smk, SmackerPresentation presentation)
    {
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(smk.Name));

        var keyFrames = 0;
        var paletteChunks = 0;
        for (var i = 0; i < smk.FrameCount; i++)
        {
            if (smk.IsKeyFrame(i))
            {
                keyFrames++;
            }

            if (smk.HasPalette(i))
            {
                paletteChunks++;
            }
        }

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", $"{smk.Magic} (flags 0x{smk.Flags:X8}{(smk.HasRingFrame ? ", ring frame" : string.Empty)})");
        table.AddRow("Stored size", $"{smk.Width}x{smk.Height}");
        table.AddRow("Header Y flag", Markup.Escape(SmackerPresentation.DescribeHeaderYFlags(smk.Flags)));
        table.AddRow("Displayed size", $"{smk.Width}x{presentation.DisplayHeight(smk.Height)}");
        table.AddRow("Display mode", Markup.Escape(presentation.ModeLabel));
        table.AddRow("Player", Markup.Escape(presentation.Playback.Describe()));
        if (presentation.Playback.Player == SmackerPlayer.Redguard)
        {
            table.AddRow("SYSTEM.INI", Markup.Escape(presentation.Playback.SystemIniLabel));
        }

        table.AddRow("Decided by", Markup.Escape(presentation.Reason));
        table.AddRow("Frames", $"{smk.FrameCount:N0} ({keyFrames:N0} keyframe flag(s), {paletteChunks:N0} palette chunk(s))");
        table.AddRow("Frame rate", $"{smk.FramesPerSecond:F3} fps (field {smk.FrameRateField})");
        table.AddRow("Duration", $"{smk.DurationSeconds:F2} s");
        table.AddRow("Largest frame", $"{smk.RawFrameSizes.Max(s => s & ~3u):N0} bytes");
        table.AddRow("Tree data", $"{smk.TreesSize:N0} bytes ({smk.TreeBitsUsed:N0} bits used)");

        var anyAudio = false;
        for (var t = 0; t < SmackerFile.TrackCount; t++)
        {
            var track = smk.AudioTracks[t];
            if (!track.IsPresent)
            {
                continue;
            }

            anyAudio = true;
            var chunks = 0;
            for (var i = 0; i < smk.FrameCount; i++)
            {
                if (smk.HasAudio(i, t))
                {
                    chunks++;
                }
            }

            table.AddRow($"Audio track {t}",
                $"{track.SampleRate} Hz, {(track.IsStereo ? "stereo" : "mono")}, {track.BitsPerSample}-bit, " +
                $"{(track.IsCompressed ? "compressed" : "raw PCM")}, {chunks:N0} chunk(s), " +
                $"largest {track.LargestUnpackedChunk:N0} bytes unpacked (descriptor 0x{track.Descriptor:X8})");
        }

        if (!anyAudio)
        {
            table.AddRow("Audio", "none");
        }

        AnsiConsole.Write(table);
    }

    private static void ExportSmacker(SmackerFile smk, ExportRange range, SmackerPresentation presentation, bool stored)
    {
        var outputDir = range.OutputDirectory;
        Directory.CreateDirectory(outputDir);
        var decoder = new SmackerVideoDecoder(smk);
        var baseName = Path.GetFileNameWithoutExtension(smk.Name);
        var written = 0;
        var last = range.End < 0 ? smk.FrameCount - 1 : Math.Min(range.End, smk.FrameCount - 1);
        var mode = stored ? SmackerDisplayMode.AsStored : presentation.Mode;
        var height = stored ? smk.Height : presentation.DisplayHeight(smk.Height);

        // Sequential like Bink, and for the same reason: every frame is coded against the canvas
        // the frames before it left behind (void runs keep pixels, a missing palette chunk keeps
        // the palette), and no retail frame carries the keyframe flag. The PNGs are the frames the
        // movie's player shows, expanded exactly as the browser's player and the poster expand
        // them; --layout stored keeps the stored rows, which is what the ffmpeg oracle matched.
        for (var i = range.Start; i <= last; i++)
        {
            decoder.DecodeFrame(i);
            if ((i - range.Start) % range.Every != 0)
            {
                continue;
            }

            var indices = SmackerPresentation.ExpandRows(decoder.GetFrameIndices(), smk.Width, smk.Height, mode);
            var bitmap = new IndexedBitmap(smk.Width, height, indices);
            var texture = bitmap.ToDecodedTexture(Palette.FromRgb8(decoder.PaletteRgb));
            PngWriter.SaveRgba(texture.Pixels, texture.Width, texture.Height,
                Path.Combine(outputDir, $"{baseName}_f{i:D5}.png"));
            written++;
        }

        var wrote = new List<string>();
        for (var t = 0; t < SmackerFile.TrackCount; t++)
        {
            if (!smk.AudioTracks[t].IsPresent)
            {
                continue;
            }

            var pcm = SmackerAudioDecoder.DecodeTrack(smk, t);
            if (pcm.Pcm.Length == 0)
            {
                continue;
            }

            var audioPath = Path.Combine(outputDir, t == 0 ? baseName + ".wav" : $"{baseName}_track{t}.wav");
            File.WriteAllBytes(audioPath, WavWriter.BuildPcm(pcm.Pcm, pcm.SampleRate, pcm.BitsPerSample, pcm.Channels));
            wrote.Add(Markup.Escape($"{Path.GetFileName(audioPath)} ({pcm.Seconds:F2}s, {pcm.SampleRate} Hz {(pcm.Channels == 2 ? "stereo" : "mono")} {pcm.BitsPerSample}-bit)"));
        }

        var layout = stored ? "stored rows" : presentation.ModeName;
        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]stored {3}x{4}, displayed {3}x{5}, written {3}x{6} ({7}), " +
            "{8:F2}s total, decoded 0-{9}, player: {10}[/]{11}",
            written, smk.FrameCount, Markup.Escape(outputDir), smk.Width, smk.Height,
            presentation.DisplayHeight(smk.Height), height, Markup.Escape(layout), smk.DurationSeconds,
            Math.Max(last, 0), Markup.Escape(presentation.Playback.Describe()),
            wrote.Count > 0 ? $" [grey]+ {string.Join(", ", wrote)}[/]" : string.Empty);
        AnsiConsole.MarkupLine("  [grey]{0}: {1}[/]", Markup.Escape(presentation.ModeName),
            Markup.Escape(presentation.Reason));
    }

    private static void ShowMve(InterplayMveDecoder mve)
    {
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(mve.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format", "Interplay MVE (8-bit, block-coded)");
        table.AddRow("Size", $"{mve.Width}x{mve.Height}");
        table.AddRow("Decoded frames", mve.DecodedFrameCount.ToString(CultureInfo.InvariantCulture));
        table.AddRow("Display ticks", mve.DisplayTicks.Count.ToString(CultureInfo.InvariantCulture));
        table.AddRow("Tick", $"{mve.SecondsPerFrame * 1000:F3} ms");
        table.AddRow("Frame rate", $"{(mve.SecondsPerFrame > 0 ? 1 / mve.SecondsPerFrame : 0):F3} fps");
        table.AddRow("Duration", $"{mve.DisplayTicks.Count * mve.SecondsPerFrame:F2} s");
        table.AddRow("Chunks", mve.File.Chunks.Count.ToString(CultureInfo.InvariantCulture));
        table.AddRow("Palette opcodes", mve.File.PaletteChunks.ToString(CultureInfo.InvariantCulture));
        if (mve.Audio is { } audio)
        {
            table.AddRow("Audio",
                $"{audio.SampleRate} Hz, {audio.Channels} ch, {audio.BitsPerSample}-bit, " +
                (audio.Compressed ? "DPCM" : "PCM"));
        }
        else
        {
            table.AddRow("Audio", "none");
        }

        AnsiConsole.Write(table);
    }

    private static void ExportMve(
        InterplayMveDecoder mve, string outputDir, int every, int start, int end)
    {
        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(mve.Name);
        var written = 0;
        var last = end < 0 ? mve.DecodedFrameCount - 1 : Math.Min(end, mve.DecodedFrameCount - 1);

        // Frames here are DECODES (video-data opcodes), numbered as ffmpeg numbers them, so a
        // frame can be checked against the oracle by index; display ticks repeat frames and are
        // what the GUI clip steps through. Decoding is sequential with no keyframes, so --end
        // bounds the work exactly as it does for Bink.
        for (var i = start; i <= last; i++)
        {
            mve.SeekToFrame(i);
            if ((i - start) % every != 0)
            {
                continue;
            }

            var rgba = mve.CurrentFrameRgba();
            PngWriter.SaveRgba(rgba, mve.Width, mve.Height,
                Path.Combine(outputDir, $"{baseName}_f{i:D5}.png"));
            written++;
        }

        var wrote = new List<string>();
        if (mve.Audio is { } audio)
        {
            var pcm = mve.DecodeAudioPcm();
            if (pcm.Length > 0)
            {
                var audioPath = Path.Combine(outputDir, baseName + ".wav");
                File.WriteAllBytes(audioPath,
                    WavWriter.BuildPcm(pcm, audio.SampleRate, audio.BitsPerSample, audio.Channels));
                wrote.Add(Markup.Escape(Path.GetFileName(audioPath)));
            }
        }

        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5} display ticks, {6:F2}s, decoded 0-{7}[/]{8}",
            written, mve.DecodedFrameCount, Markup.Escape(outputDir), mve.Width, mve.Height,
            mve.DisplayTicks.Count, mve.DisplayTicks.Count * mve.SecondsPerFrame, Math.Max(last, 0),
            wrote.Count > 0 ? $" [grey]+ {string.Join(", ", wrote)}[/]" : string.Empty);
    }

    /// <summary>The sound that plays with a movie the input names, read from beside it, or null.</summary>
    private static Mpeg2MovieSound? LoadMpeg2Sound(string input, string? entryName)
    {
        var path = Path.GetFullPath(input);
        using var files = entryName is null
            ? new LooseFileSystem(Path.GetDirectoryName(path)!)
            : GameFileSystem.OpenArchive(path);
        return BosMovieSoundSource.TryLoad(files, entryName ?? Path.GetFileName(path), CancellationToken.None);
    }

    private static string DescribeMpeg2Sound(Mpeg2MovieSound? sound, Mpeg2VideoFile movie)
    {
        return sound switch
        {
            null => "none in this stream",
            { UnavailableReason: { } reason } => $"none in this stream; {reason}",
            _ => $"{sound.Name}, {(sound.Channels == 2 ? "stereo" : "mono")}, {sound.SampleRate} Hz, " +
                 $"{(double)sound.PcmFor(movie).Length / (2 * sound.Channels * sound.SampleRate):F2} s of it from " +
                 $"{sound.StartSeconds:F2} s on"
        };
    }

    private static void ShowMpeg2(Mpeg2VideoFile movie, Mpeg2MovieSound? sound)
    {
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(movie.Name));
        var (displayWidth, displayHeight) = Mpeg2DecodedMediaDecoder.DisplaySize(movie);
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Container", "none (MPEG-2 video elementary stream)");
        table.AddRow("Size", $"{movie.Width}x{movie.Height}");
        table.AddRow("Displayed size", $"{displayWidth}x{displayHeight}");
        table.AddRow("Frames", $"{movie.FrameCount:N0} in {movie.Segments.Count:N0} sequence(s)");
        var rate = (double)movie.FrameRateNumerator / movie.FrameRateDenominator;
        table.AddRow("Frame rate",
            $"{rate:F3} fps ({movie.FrameRateNumerator}/{movie.FrameRateDenominator})");
        table.AddRow("Duration", $"{movie.DurationSeconds:F2} s");
        table.AddRow("Audio", Markup.Escape(DescribeMpeg2Sound(sound, movie)));
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Writes the stored pictures, as every other format's export does, and the movie's sound when it has one; a
    ///     4:3 movie shows the pictures wider or taller.
    /// </summary>
    private static void ExportMpeg2(Mpeg2VideoFile movie, Mpeg2MovieSound? sound, ExportRange range)
    {
        using var decoder = new Mpeg2VideoDecoder(movie);
        Directory.CreateDirectory(range.OutputDirectory);
        var baseName = Path.GetFileNameWithoutExtension(movie.Name);
        var written = 0;
        var last = range.End < 0 ? movie.FrameCount - 1 : Math.Min(range.End, movie.FrameCount - 1);
        for (var i = range.Start; i <= last; i += range.Every)
        {
            var rgba = decoder.DecodeFrameRgba(i, CancellationToken.None);
            PngWriter.SaveRgba(rgba.ToArray(), movie.Width, movie.Height,
                Path.Combine(range.OutputDirectory, $"{baseName}_f{i:D5}.png"));
            written++;
        }

        var wrote = string.Empty;
        if (sound is { UnavailableReason: null })
        {
            File.WriteAllBytes(Path.Combine(range.OutputDirectory, baseName + ".wav"), sound.ToWave(movie));
            wrote = $" [grey]+ {Markup.Escape(baseName)}.wav, from {Markup.Escape(sound.Name)}[/]";
        }
        else if (sound is { UnavailableReason: { } reason })
        {
            wrote = $" [yellow]{Markup.Escape(reason)}[/]";
        }

        var (displayWidth, displayHeight) = Mpeg2DecodedMediaDecoder.DisplaySize(movie);
        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4} stored, shown at {5}x{6}, {7:F2}s total[/]{8}",
            written, movie.FrameCount, Markup.Escape(range.OutputDirectory), movie.Width, movie.Height, displayWidth,
            displayHeight, movie.DurationSeconds, wrote);
    }

    private static void ShowVid(DaggerfallVidFile vid)
    {
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(vid.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Size", $"{vid.Width}x{vid.Height}");
        table.AddRow("Frames", $"{vid.FrameCount} (header declares {vid.DeclaredFrameCount})");
        table.AddRow("Header delay", vid.GlobalDelay.ToString(CultureInfo.InvariantCulture));
        table.AddRow("Audio",
            $"{vid.Audio.Length:N0} samples, {vid.AudioSeconds:F2} s at {DaggerfallVidFile.SampleRate} Hz");
        table.AddRow("Frame rate",
            $"{(vid.AudioSeconds > 0 ? vid.FrameCount / vid.AudioSeconds : 0):F1} fps (from the audio track)");
        table.AddRow("Ends cleanly", vid.EndOfFileSeen ? "yes" : "no");
        table.AddRow("Blocks",
            string.Join(", ", vid.BlockCounts.OrderBy(kvp => kvp.Key).Select(kvp => $"{kvp.Key}={kvp.Value}")));
        AnsiConsole.Write(table);
    }

    private static void ExportVid(
        DaggerfallVidFile vid, string outputDir, int every, int start, int end)
    {
        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(vid.Name);
        var written = 0;
        foreach (var frame in vid.EnumerateFrames())
        {
            // A VID paints onto ONE persistent canvas, so frames before the range still have to be
            // replayed to build it; only the PNG write is skipped.
            if (frame.Index < start || (end >= 0 && frame.Index > end)
                                    || (frame.Index - start) % every != 0)
            {
                continue;
            }

            var texture = frame.Bitmap.ToDecodedTexture(frame.Palette);
            PngWriter.SaveRgba(texture.Pixels, texture.Width, texture.Height,
                Path.Combine(outputDir, $"{baseName}_f{frame.Index:D4}.png"));
            written++;
        }

        var wrote = new List<string>();
        if (vid.Audio.Length > 0)
        {
            var audioPath = Path.Combine(outputDir, baseName + ".wav");
            File.WriteAllBytes(audioPath, WavWriter.BuildPcm(vid.Audio.Span, DaggerfallVidFile.SampleRate, 8, 1));
            wrote.Add(Markup.Escape(Path.GetFileName(audioPath)));
        }

        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s audio[/]{6}",
            written, vid.FrameCount, Markup.Escape(outputDir), vid.Width, vid.Height, vid.AudioSeconds,
            wrote.Count > 0 ? $" [grey]+ {string.Join(", ", wrote)}[/]" : string.Empty);
    }

    private static void RunExport(string input, string? entryName, ExportRange requested, string player, string layout)
    {
        var range = requested with { Every = Math.Max(1, requested.Every), Start = Math.Max(0, requested.Start) };
        var outputDir = range.OutputDirectory;
        var every = range.Every;
        var start = range.Start;
        var end = range.End;
        var stored = layout.Equals("stored", StringComparison.OrdinalIgnoreCase);
        if (!stored && !layout.Equals("display", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentOutOfRangeException(nameof(layout), layout, "Expected display or stored.");
        }

        using var loose = entryName is null ? Bink2Input.TryOpen(input) : null;
        if (loose is not null)
        {
            Bink2MovieOutput.ExportPictures(loose.Movie, outputDir, every, start, end);
            return;
        }

        var (bytes, name) = Load(input, entryName);
        if (Bink2Input.HasSignature(bytes))
        {
            Bink2MovieOutput.ExportPictures(Bink2File.Parse(bytes, name), outputDir, every, start, end);
            return;
        }

        if (BinkFile.IsBink(bytes))
        {
            ExportBink(BinkFile.Parse(bytes, name), outputDir, every, start, end);
            return;
        }

        if (SmackerFile.IsSmacker(bytes))
        {
            var smk = SmackerFile.Parse(bytes, name);
            ExportSmacker(smk, range,
                SmackerPresentation.Resolve(ResolveSmackerPlayback(input, entryName, player), smk.Flags), stored);
            return;
        }

        if (InterplayMveFile.IsMveFile(bytes))
        {
            ExportMve(new InterplayMveDecoder(bytes, name), outputDir, every, start, end);
            return;
        }

        if (DaggerfallVidFile.IsVid(bytes))
        {
            ExportVid(DaggerfallVidFile.Parse(bytes, name), outputDir, every, start, end);
            return;
        }

        if (AviFile.IsAvi(bytes))
        {
            AviMovieOutput.Export(AviFile.Parse(bytes, name), outputDir, every, start, end);
            return;
        }

        if (Mp4File.IsMp4(bytes))
        {
            Mp4MovieOutput.Export(Mp4File.Parse(bytes, name), outputDir, every, start, end);
            return;
        }

        if (Mpeg2VideoFile.IsMpeg2Video(bytes))
        {
            ExportMpeg2(Mpeg2VideoFile.Parse(bytes, name), LoadMpeg2Sound(input, entryName), range);
            return;
        }

        var playback = ResolveFlicPlayback(input, entryName, player);
        var flic = FlicFile.Parse(bytes, name, playback);

        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(flic.Name);
        var written = 0;

        var flicLast = end < 0 ? flic.Frames.Count - 1 : Math.Min(end, flic.Frames.Count - 1);
        for (var i = start; i <= flicLast; i++)
        {
            if ((i - start) % every != 0)
            {
                continue;
            }

            var frame = flic.Frames[i];
            var texture = frame.Image.ToDecodedTexture(frame.Palette);
            var path = Path.Combine(outputDir, $"{baseName}_f{i:D3}.png");
            PngWriter.SaveRgba(texture.Pixels, texture.Width, texture.Height, path);
            written++;
        }

        AnsiConsole.MarkupLine(
            "[green]Wrote {0} of {1} frame(s)[/] to {2}  [grey]{3}x{4}, {5:F2}s total, player: {6}[/]",
            written,
            flic.Frames.Count,
            Markup.Escape(outputDir),
            flic.Width,
            flic.Height,
            flic.DurationSeconds,
            Markup.Escape(PlayerLabel(playback, player)));
        if (flic.SkippedChunkTypes.Count > 0)
        {
            AnsiConsole.MarkupLine("  [yellow]{0}[/]: {1}", Markup.Escape(flic.Name),
                Markup.Escape(DescribeSkippedChunks(flic)));
        }
    }

    /// <summary>What <c>video export</c> writes and which frames: the output folder, every Nth frame, the first and last.</summary>
    /// <param name="OutputDirectory">The folder the PNGs (and any audio) go to.</param>
    /// <param name="Every">Write only every Nth frame of the range.</param>
    /// <param name="Start">The first frame.</param>
    /// <param name="End">The last frame, inclusive, or -1 for the end.</param>
    private sealed record ExportRange(string OutputDirectory, int Every, int Start, int End);
}

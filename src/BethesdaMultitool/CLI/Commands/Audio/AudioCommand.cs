using System.CommandLine;
using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Media.Music;
using MeltySynth;
using Slfx77.Multitool.Core.Operations;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Audio;

/// <summary>
///     <c>audio</c> command group — decodes the classic games' audio containers to standard files.
///     Creative Voice (<c>.VOC</c>), Interplay ACM, Daggerfall's <c>DAGGER.SND</c> and Redguard's
///     <c>MAIN.SFX</c> to WAV, XMIDI (<c>.XMI</c>/<c>.XFM</c>) and Daggerfall's HMI songs (<c>.HMI</c>,
///     MIDI.BSA) to standard MIDI; a RIFF/WAVE sound (Battlespire's SPIRE.SND) passes through as it is, and one in
///     Xbox IMA ADPCM (the Morrowind Xbox discs' effects and voices) decodes to 16-bit PCM through Shared's decoder
///     (<see cref="XboxAdpcmWave" />); Oblivion PSP ATRAC3, Shadowkey Ogg Vorbis music and the New Vegas PS3 sounds
///     (IMA ADPCM, <see cref="ImaAdpcmWave" />) decode to PCM WAV with FFmpeg. An AIFF sound
///     (<see cref="AiffFile" />) converts to WAV. A Bink 2 movie (<see cref="Bink2AudioDecoder" />) writes one PCM WAV
///     for each sound track. A Starfield Wwise sound (<see cref="WwiseAudio" />) decodes to PCM
///     WAV, a Vorbis one with FFmpeg and the codebooks of the Starfield.exe found above the input. A Brotherhood of
///     Steel clump sound with no RIFF header, a PS2
///     <c>VAGp</c> file or a headerless PS2 or Xbox stream (<see cref="BosClumpSound" />), decodes to 16-bit PCM. A
///     Windows Media Audio file (ASF, the Morrowind Xbox music) is reported by <c>info</c> and refused by
///     <c>decode</c>: the cross-platform CLI has no WMA decoder. <c>info</c> reports each format through the same
///     reader <c>decode</c> converts it with. An HMI song also renders on the General MIDI device with <c>--render
///     gm</c> (<see cref="HmiMusicExport" />: <c>&lt;stem&gt;.gm.wav</c> and its receipt
///     <c>&lt;stem&gt;.render.json</c>), at the master volume <c>--master-volume</c> names.
/// </summary>
public static class AudioCommand
{
    public static Command Create()
    {
        return Create(GeneralMidiBank.LoadShipped);
    }

    /// <summary>
    ///     The command group, its General MIDI renders playing the bank <paramref name="loadBank" /> loads: the one shipped
    ///     beside the executable (<see cref="GeneralMidiBank.LoadShipped()" />), or a test's synthetic bank. It is loaded
    ///     once per command, when the first song renders.
    /// </summary>
    internal static Command Create(Func<GeneralMidiBank> loadBank,
        Func<string, CancellationToken, HmiOpl2DriverInstall>? loadFm = null,
        Func<byte[], CancellationToken, Task<byte[]>>? decodeAtrac3 = null)
    {
        ArgumentNullException.ThrowIfNull(loadBank);
        var command = new Command("audio", CliText.Get("Cli_AudioCommand_Create_command_Help"));
        command.Subcommands.Add(CreateDecodeCommand(loadBank, loadFm ?? HmiOpl2DriverInstall.LoadForSource,
            decodeAtrac3 ?? Atrac3Wave.DecodeAsync));
        command.Subcommands.Add(CreateInfoCommand());
        return command;
    }

    private static Command CreateDecodeCommand(Func<GeneralMidiBank> loadBank,
        Func<string, CancellationToken, HmiOpl2DriverInstall> loadFm, Func<byte[], CancellationToken, Task<byte[]>> decodeAtrac3)
    {
        var command = new Command("decode", CliText.Get("Cli_AudioCommand_CreateDecodeCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_inputArg_Help")
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_entryOption_Help")
        };
        var allOption = new Option<bool>("--all")
        {
            Description = CliText.Get("Cli_AudioCommand_CreateDecodeCommand_allOption_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_AudioCommand_CreateDecodeCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-audio"
        };
        var deviceOption = CreateDeviceOption();
        var loopOption = new Option<string?>("--loop")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_loopOption_Help")
        };

        var renderOption = new Option<string?>("--render")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_renderOption_Help")
        };
        var floatOption = new Option<bool>("--float")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_floatOption_Help")
        };
        var rateOption = new Option<string?>("--rate")
        {
            Description = CliText.Get("Cli_AudioCommand_CreateDecodeCommand_rateOption_Help")
        };
        var masterVolumeOption = new Option<int?>("--master-volume")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDecodeCommand_masterVolumeOption_Help")
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        var waveOption = new Option<string?>("--wave") { Description = CliText.Get("Cli_AudioCommand_PspWave_Help") };
        command.Options.Add(waveOption);
        command.Options.Add(allOption);
        command.Options.Add(outputOption);
        command.Options.Add(deviceOption);
        command.Options.Add(loopOption);
        command.Options.Add(renderOption);
        command.Options.Add(floatOption);
        command.Options.Add(rateOption);
        command.Options.Add(masterVolumeOption);
        command.SetAction((parseResult, cancellationToken) => Guarded(async () =>
        {
            var exports = new HmiExports(HmiRenderChoice.Parse(parseResult.GetValue(renderOption),
                parseResult.GetValue(floatOption), parseResult.GetValue(masterVolumeOption), parseResult.GetValue(rateOption)), loadBank,
                loadFm, parseResult.GetValue(deviceOption) is not null, parseResult.GetValue(inputArg)!, cancellationToken);
            var source = new DecodeSourceOwner();
            await AssetExportWorkflow.RunAsync(() => source, async captureFailure =>
            {
                try
                {
                    await RunDecodeAsync(
                        parseResult.GetValue(inputArg)!,
                        parseResult.GetValue(entryOption), parseResult.GetValue(waveOption),
                        parseResult.GetValue(allOption),
                        parseResult.GetValue(outputOption)!,
                        ParseDevice(parseResult.GetValue(deviceOption)),
                        XmidiLoopExport.Parse(parseResult.GetValue(loopOption)),
                        exports, source, decodeAtrac3,
                        new Lazy<SoundFont>(() => StandardMidiSong.LoadSoundFont(loadBank())), cancellationToken);
                    exports.ReportUnused(parseResult.GetValue(inputArg)!);
                    return 0;
                }
                catch (Exception failure)
                {
                    captureFailure(failure);
                    throw;
                }
            }, cancellationToken);
        }, cancellationToken));
        AssetExportCommandRetirement.Retain(command);
        return command;
    }

    private static Command CreateInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_AudioCommand_CreateInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateInfoCommand_inputArg_Help")
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateInfoCommand_entryOption_Help")
        };
        var deviceOption = CreateDeviceOption();
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        var waveOption = new Option<string?>("--wave") { Description = CliText.Get("Cli_AudioCommand_PspWave_Help") };
        command.Options.Add(waveOption);
        command.Options.Add(deviceOption);
        command.SetAction((parseResult, _) => Guarded(() => RunInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption), parseResult.GetValue(waveOption),
            ParseDevice(parseResult.GetValue(deviceOption)))));
        return command;
    }

    /// <summary>The HMI device option: the driver type FALL.EXE plays for, which picks the tracks (HmiTrack.DeviceMatches).</summary>
    private static Option<string?> CreateDeviceOption()
    {
        return new Option<string?>("--device")
        {
            Description =
                CliText.Get("Cli_AudioCommand_CreateDeviceOption_Description_Help")
        };
    }

    /// <summary>Parses a <c>--device</c> value: 16-bit hex, with or without a <c>0x</c> prefix.</summary>
    private static ushort ParseDevice(string? value)
    {
        if (value is null)
        {
            return HmiFile.DefaultDevice;
        }

        var digits = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        return ushort.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var device)
            ? device
            : throw new InvalidOperationException($"'{value}' is not a 16-bit hex device id (for example A000).");
    }

    /// <summary>
    ///     Runs a command's action, printing a refusal as an error (exit 1) and a cancellation (Ctrl+C) as such (exit
    ///     130): ordinary reporting follows retirement of the render's owned Shared sibling stage; finished files
    ///     and unrelated old fixed-name partial files are kept. Pending retirement reaches the command's owner.
    /// </summary>
    private static Task<int> Guarded(Action action, CancellationToken cancellationToken = default)
    {
        return Guarded(() =>
        {
            action();
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Reports ordinary completed failures only after the decode workflow has retired its exact source.</summary>
    /// <param name="action">The complete decode and output-retirement action.</param>
    /// <param name="cancellationToken">The command's cancellation request.</param>
    /// <returns>The existing success, ordinary error or cancellation exit code.</returns>
    private static async Task<int> Guarded(Func<Task> action, CancellationToken cancellationToken = default)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException failure) when (cancellationToken.IsCancellationRequested &&
            failure.Data[AssetExportWorkflow.RetirementDataKey] is null)
        {
            AnsiConsole.MarkupLine("[yellow]Canceled.[/] Finished files were kept; the render in progress left none.");
            return 130;
        }
        catch (Exception ex) when (ex.Data[AssetExportWorkflow.RetirementDataKey] is null &&
                                   ex is IOException or InvalidDataException or NotSupportedException
                                       or InvalidOperationException)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
            return 1;
        }

        return 0;
    }

    /// <summary>Resolves a <c>--entry</c> value, which names a sound id, to an archive index.</summary>
    private static int ResolveSoundIndex(DaggerfallSoundFile sounds, string entryName)
    {
        if (!uint.TryParse(entryName, NumberStyles.None, CultureInfo.InvariantCulture, out var soundId))
        {
            throw new InvalidOperationException(
                $"'{entryName}' is not a sound id; {DaggerfallSoundFile.FileName} records are numbered.");
        }

        var index = sounds.IndexOf(soundId);
        return index >= 0 ? index : throw new InvalidOperationException($"No sound with id {soundId}.");
    }

    /// <summary>True for Daggerfall's sound archive, whose records are headerless PCM.</summary>
    private static bool IsDaggerfallSoundArchive(string input)
    {
        return Path.GetFileName(input).Equals(DaggerfallSoundFile.FileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for Redguard's effect bank — by the <c>.SFX</c> extension, then confirmed by its tag.</summary>
    private static bool IsRedguardSfxBank(string input)
    {
        if (!Path.GetExtension(input).Equals(".sfx", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var stream = File.OpenRead(input);
        Span<byte> head = stackalloc byte[RedguardSfxFile.ChunkHeaderLength];
        return stream.Read(head) == head.Length && RedguardSfxFile.IsSfxFile(head);
    }

    /// <summary>True for Redguard's text database, whose voiced lines carry the same PCM records as the effect bank.</summary>
    private static bool IsRedguardRtx(string input)
    {
        return Path.GetExtension(input).Equals(".rtx", StringComparison.OrdinalIgnoreCase) &&
               RedguardRtxFile.IsRtxFile(input);
    }

    /// <summary>A tag as a file-name stem: retail tags use '#', '?' and '$', which Windows will not take.</summary>
    private static string SafeTag(RedguardRtxEntry entry)
    {
        var chars = entry.Tag.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c).ToArray();
        return $"rtx_{entry.Index:D4}_{new string(chars)}";
    }

    /// <summary>Resolves a <c>--entry</c> value, which is a 0-based index, for a bank that stores no names.</summary>
    private static int ResolveSfxIndex(RedguardSfxFile bank, string entryName)
    {
        if (!int.TryParse(entryName, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            || index >= bank.Sounds.Count)
        {
            throw new InvalidOperationException(
                $"'{entryName}' is not a sound index; {bank.Name} holds {bank.Sounds.Count} unnamed sounds, 0-{bank.Sounds.Count - 1}.");
        }

        return index;
    }

    private static IReadOnlyList<OblivionPspWave> SelectPspWaves(byte[] bytes, string? name)
    {
        var waves = OblivionPspWaveDictionary.Read(bytes);
        if (name is null)
        {
            return waves;
        }

        var matches = waves.Where(sound => sound.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            $"{sound.Bank}/{sound.Name}".Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches : throw new InvalidOperationException($"Expected one PSP wave named '{name}', found {matches.Length}.");
    }

    private static async Task<bool> WritePspWavesAsync(byte[] bytes, string? name, string outputDir, string input, CancellationToken token)
    {
        var waves = SelectPspWaves(bytes, name);
        if (waves.Count == 0)
        {
            return false;
        }

        await ExportPspWavesAsync(bytes, waves, outputDir, input, token);
        return true;
    }

    private static async Task ExportPspWavesAsync(byte[] bytes, IReadOnlyList<OblivionPspWave> waves, string folder, string input, CancellationToken token)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var outputs = new List<(OblivionPspWave Sound, string Path)>();
        foreach (var sound in waves)
        {
            if (sound.Bank.Length == 0 || sound.Name.Length == 0 || sound.Bank.IndexOfAny(['/', '\\']) >= 0 ||
                sound.Name.IndexOfAny(['/', '\\']) >= 0)
            {
                throw new InvalidDataException("Invalid PSP bank or wave name.");
            }

            var path = AssetExportService.ResolveDestination(folder, $"{sound.Bank}/{sound.Name}.wav");
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(Path.GetFullPath(input), path, comparison))
            {
                throw new InvalidOperationException("A PSP wave would overwrite its input. Choose another output directory.");
            }

            if (!paths.Add(path))
            {
                throw new InvalidDataException("Duplicate PSP output name: " + path);
            }

            outputs.Add((sound, path));
        }

        foreach (var (sound, path) in outputs)
        {
            token.ThrowIfCancellationRequested();
            var wav = WavWriter.BuildPcm(MemoryMarshal.AsBytes(sound.Decode(bytes).AsSpan()), sound.Rate, 16, 1);
            await StagedStreamExport.WriteGeneratedAsync(path, (stream, ct) => stream.WriteAsync(wav, ct).AsTask(),
                overwrite: true, cancellationToken: token);
        }

        AnsiConsole.MarkupLine("[green]Wrote {0} PSP wave(s)[/]", outputs.Count);
    }

    private static async Task RunDecodeAsync(string input, string? entryName, string? wave, bool all, string outputDir, ushort device,
        XmidiLoopExport loop, HmiExports exports, DecodeSourceOwner source,
        Func<byte[], CancellationToken, Task<byte[]>> decodeAtrac3, Lazy<SoundFont> midiBank, CancellationToken cancellationToken)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        if (wave is not null && all)
        {
            throw new InvalidOperationException("Choose one PSP wave or decode the whole archive.");
        }

        Directory.CreateDirectory(outputDir);

        if (wave is null && IsDaggerfallSoundArchive(input))
        {
            DecodeDaggerfallSounds(input, entryName, all, outputDir);
            return;
        }

        if (wave is null && IsRedguardSfxBank(input))
        {
            DecodeRedguardSfx(input, entryName, all, outputDir);
            return;
        }

        if (wave is null && IsRedguardRtx(input))
        {
            DecodeRedguardRtx(input, entryName, all, outputDir);
            return;
        }

        using var bink2 = !all && entryName is null && wave is null ? Bink2Input.TryOpen(input) : null;
        if (bink2 is not null)
        {
            await WriteBink2SoundAsync(bink2.Movie, input,
                Path.Combine(outputDir, AssetExportService.OutputStem(bink2.Movie.Name) + ".wav"), false,
                cancellationToken);
            return;
        }

        if (!all && entryName is null)
        {
            var bytes = await File.ReadAllBytesAsync(input, cancellationToken);
            if (await WritePspWavesAsync(bytes, wave, outputDir, input, cancellationToken))
            {
                return;
            }

            if (XmidiFile.IsXmidi(bytes))
            {
                WriteMidi(XmidiFile.Parse(bytes, Path.GetFileName(input)), outputDir, loop);
                return;
            }

            if (HmiFile.IsHmi(bytes))
            {
                var name = Path.GetFileName(input);
                var songLoop = exports.LoopFor(loop, device);
                exports.Write(HmiMusicSource.FromBytes(bytes, name, name, null, null), device, outputDir, songLoop);
                return;
            }

            // Every route below writes <stem>.wav, which is the input itself when -o names the input's folder.
            RefuseOverwritingInput(input, outputDir);

            if (StandardMidiSong.IsMidi(bytes))
            {
                await WriteStandardMidiAsync(bytes, Path.GetFileName(input), input, outputDir, midiBank, cancellationToken);
                return;
            }

            if (IsWaveOutput(bytes))
            {
                await WriteWaveAsync(bytes, input, Path.GetFileName(input), outputDir, decodeAtrac3, cancellationToken);
                return;
            }

            if (InterplayAcmFile.IsAcm(bytes))
            {
                WriteAcm(InterplayAcmFile.Parse(bytes, Path.GetFileName(input)), outputDir);
                return;
            }

            WriteAiffOrVoc(bytes, Path.GetFileName(input), outputDir);
            return;
        }

        var archive = source.Own(ArchiveReader.Open(input));
        if (entryName is not null)
        {
            var bytes = archive.ReadFile(entryName)
                        ?? throw new FileNotFoundException(
                            $"Entry '{entryName}' not found in {Path.GetFileName(input)} " +
                            $"({archive.FormatName}, {archive.TotalFiles} files).");
            var logicalName = Path.GetFileName(entryName.Replace('\\', '/'));
            if (await WritePspWavesAsync(bytes, wave, outputDir, input, cancellationToken))
            {
                return;
            }

            if (XmidiFile.IsXmidi(bytes))
            {
                WriteMidi(XmidiFile.Parse(bytes, logicalName), outputDir, loop);
                return;
            }

            if (HmiFile.IsHmi(bytes))
            {
                var songLoop = exports.LoopFor(loop, device);
                exports.Write(HmiMusicSource.FromBytes(bytes, logicalName, Path.GetFileName(input), entryName,
                    exports.ContainerSha256(input)), device, outputDir, songLoop);
                return;
            }

            if (IsWaveOutput(bytes))
            {
                await WriteWaveAsync(bytes, input, logicalName, outputDir, decodeAtrac3, cancellationToken);
                return;
            }

            if (StandardMidiSong.IsMidi(bytes))
            {
                await WriteStandardMidiAsync(bytes, logicalName, input, outputDir, midiBank, cancellationToken);
                return;
            }

            if (InterplayAcmFile.IsAcm(bytes))
            {
                WriteAcm(InterplayAcmFile.Parse(bytes, logicalName), outputDir);
                return;
            }

            // A Brotherhood of Steel _S.CLP sound bank: every section a VAGp file at its own rate.
            if (TryOpenBosBank(bytes, logicalName, out var bosBank))
            {
                WriteBosBank(bosBank, bytes, outputDir);
                return;
            }

            WriteAiffOrVoc(bytes, logicalName, outputDir);
            return;
        }

        // The HMI loop choice is checked before anything is written: XMIDI's 'markers' has no HMI counterpart, and a
        // batch that met it at its first song would stop part way, after the files before it. So are the render's own
        // checks and the General MIDI bank, when the batch renders; a batch without a song checks none of them.
        var entries = archive.ListFiles();
        var hasSongs = entries.Any(static e => HmiFile.IsHmiFileName(e.Name));
        var hmiLoop = hasSongs ? exports.LoopFor(loop, device) : HmiLoopExport.Once;
        if (hasSongs)
        {
            exports.Prepare();
        }

        var written = 0;
        var skipped = 0;
        var hmiLoopsApplied = 0;
        foreach (var entry in entries)
        {
            var isVoc = entry.Name.EndsWith(".VOC", StringComparison.OrdinalIgnoreCase);
            var isXmidi = XmidiFile.IsXmidiFileName(entry.Name);
            var isAcm = entry.Name.EndsWith(".ACM", StringComparison.OrdinalIgnoreCase);
            var isHmi = HmiFile.IsHmiFileName(entry.Name);

            // Battlespire's SPIRE.SND names every entry by NUMBER, so extension routing cannot see
            // its 370 RIFF/WAVE sounds — content has to decide.
            var bytes = archive.ReadFile(entry.FullPath);
            if (bytes is null)
            {
                if (isVoc || isXmidi || isAcm || isHmi)
                {
                    skipped++;
                }

                continue;
            }

            var isWave = IsWaveOutput(bytes);
            var isAiff = AiffFile.IsAiff(bytes);
            var isMidi = StandardMidiSong.IsMidi(bytes);
            var clumpSound = !isVoc && !isXmidi && !isAcm && !isHmi && !isWave && !isAiff && !isMidi
                ? BosClumpSound.TryRead(bytes, entry.Name)
                : null;

            if (AsfAudioHeader.IsAsf(bytes))
            {
                AnsiConsole.MarkupLine("  [yellow]skipped[/] {0}: Windows Media Audio (ASF); the CLI decodes no WMA",
                    Markup.Escape(entry.Name));
                skipped++;
                continue;
            }

            var pspWaves = OblivionPspWaveDictionary.Read(bytes);
            if (pspWaves.Count > 0)
            {
                var folder = AssetExportService.ResolveDestination(outputDir, entry.FullPath.Replace('\\', '/') + ".waves");
                await ExportPspWavesAsync(bytes, pspWaves, folder, input, cancellationToken);
                written++;
                continue;
            }

            if (!isVoc && !isXmidi && !isWave && !isAcm && !isHmi && !isAiff && !isMidi && clumpSound is null)
            {
                continue;
            }

            try
            {
                if (isMidi)
                {
                    await WriteStandardMidiAsync(bytes, entry.FullPath, input, outputDir, midiBank, cancellationToken, batch: true);
                }
                else if (isVoc)
                {
                    WriteWav(VocFile.Parse(bytes, entry.Name), outputDir, true);
                }
                else if (isAcm)
                {
                    // A Fallout DAT repeats an ACM name across folders (MASTER.DAT: 2,511 entries,
                    // 2,510 distinct names), so the entry's folder is kept under the output root.
                    var acmDir = string.IsNullOrEmpty(entry.FolderPath)
                        ? outputDir
                        : Path.Combine(outputDir, entry.FolderPath.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(acmDir);
                    WriteAcm(InterplayAcmFile.Parse(bytes, entry.Name), acmDir, true);
                }
                else if (isHmi)
                {
                    // MIDI.BSA's 131 names are unique, so <stem>.mid never collides. The device is one choice for the
                    // whole batch while each song lists its own, so a song none of whose tracks plays on it is
                    // skipped and named like any song the batch cannot convert: the converter refuses it as a caller
                    // error, which used to end the batch at that song.
                    var music = HmiMusicSource.FromBytes(bytes, entry.Name, Path.GetFileName(input), entry.FullPath,
                        exports.ContainerSha256(input));
                    var songDevice = exports.DeviceFor(music.Song, device);
                    if (music.Song.Select(songDevice).Tracks.Count == 0)
                    {
                        AnsiConsole.MarkupLine("  [yellow]skipped[/] {0}: no track plays on device {1:X4}",
                            Markup.Escape(entry.Name), songDevice);
                        skipped++;
                        continue;
                    }

                    if (exports.Write(music, device, outputDir, hmiLoop, true))
                    {
                        hmiLoopsApplied++;
                    }
                }
                else if (isWave)
                {
                    await WriteWaveAsync(bytes, input, entry.Name, outputDir, decodeAtrac3, cancellationToken,
                        quiet: true, archiveMember: entry.FullPath);
                }
                else if (isAiff)
                {
                    WriteAiff(AiffFile.Parse(bytes, entry.Name), outputDir, true);
                }
                else if (clumpSound is not null)
                {
                    WriteClumpSound(clumpSound, outputDir, true);
                }
                else
                {
                    WriteMidi(XmidiFile.Parse(bytes, entry.Name), outputDir, loop, true);
                }

                written++;
            }
            catch (Exception ex) when (ex is (InvalidDataException or NotSupportedException) &&
                                       StagedStreamExport.GetOutputRetirement(ex) is null)
            {
                AnsiConsole.MarkupLine("  [yellow]skipped[/] {0}: {1}",
                    Markup.Escape(entry.Name), Markup.Escape(ex.Message));
                skipped++;
            }
        }

        // A quiet batch prints no Wrote line, so the label each passes file carries in its song text is said once here.
        if (hmiLoop.Mode == HmiLoopMode.Passes && hmiLoopsApplied > 0)
        {
            AnsiConsole.MarkupLine("  [yellow]{0} HMI song(s) at --loop {1}[/]: {2}", hmiLoopsApplied,
                Markup.Escape(hmiLoop.ToString()), Markup.Escape(HmiLoopExport.JumpRuleStatus));
        }

        exports.ReportBatch();
        AnsiConsole.MarkupLine("[green]Decoded {0} file(s)[/] to {1}{2}",
            written,
            Markup.Escape(outputDir),
            skipped > 0 ? $" ({skipped} skipped)" : string.Empty);
    }

    /// <summary>
    ///     Decodes <c>DAGGER.SND</c>: <c>--entry</c> names one sound id, <c>--all</c> writes every
    ///     record. Files are named by id, with the archive index appended when an id repeats (retail
    ///     uses id 220 twice), so no record silently overwrites another.
    /// </summary>
    private static void DecodeDaggerfallSounds(string input, string? entryName, bool all, string outputDir)
    {
        var sounds = DaggerfallSoundFile.Open(input);
        if (!all && entryName is null)
        {
            throw new InvalidOperationException(
                $"{DaggerfallSoundFile.FileName} holds {sounds.Count} sounds — pass --entry <sound id> or --all.");
        }

        var indices = entryName is null
            ? [.. Enumerable.Range(0, sounds.Count)]
            : new List<int> { ResolveSoundIndex(sounds, entryName) };

        var duplicated = Enumerable.Range(0, sounds.Count)
            .GroupBy(sounds.SoundId)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .ToHashSet();

        var written = 0;
        var empty = 0;
        foreach (var index in indices)
        {
            if (sounds.Samples(index).Length == 0)
            {
                empty++;
                continue;
            }

            var id = sounds.SoundId(index);
            var name = duplicated.Contains(index)
                ? $"sound_{id}_{index}.wav"
                : $"sound_{id}.wav";
            var path = Path.Combine(outputDir, name);
            File.WriteAllBytes(path, sounds.ToWav(index));
            written++;

            if (indices.Count == 1)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1} Hz, {2}-bit, {3} channel(s), {4:F2}s[/]",
                    Markup.Escape(path), DaggerfallSoundFile.SampleRate, DaggerfallSoundFile.BitsPerSample,
                    DaggerfallSoundFile.Channels, sounds.DurationSeconds(index));
            }
        }

        if (indices.Count > 1)
        {
            AnsiConsole.MarkupLine("[green]Decoded {0} sound(s)[/] to {1}{2}",
                written, Markup.Escape(outputDir), empty > 0 ? $" ({empty} empty record(s) skipped)" : string.Empty);
        }
    }

    /// <summary>
    ///     Decodes Redguard's <c>MAIN.SFX</c>: <c>--entry</c> is a 0-based index (the bank stores no
    ///     names), <c>--all</c> writes every sound. Samples are mono at each record's own depth
    ///     (8-bit unsigned or 16-bit signed — WAV's conventions) and rate, and go in verbatim.
    /// </summary>
    private static void DecodeRedguardSfx(string input, string? entryName, bool all, string outputDir)
    {
        var bank = RedguardSfxFile.Parse(File.ReadAllBytes(input), Path.GetFileName(input));
        if (!all && entryName is null)
        {
            throw new InvalidOperationException(
                $"{bank.Name} holds {bank.Sounds.Count} sounds — pass --entry <index> or --all.");
        }

        var indices = entryName is null
            ? Enumerable.Range(0, bank.Sounds.Count).ToList()
            : [ResolveSfxIndex(bank, entryName)];

        foreach (var index in indices)
        {
            var sound = bank.Sounds[index];
            var path = Path.Combine(outputDir, $"sfx_{index:D3}.wav");
            WavWriter.SavePcm(sound.Samples.Span, sound.SampleRate, sound.BitsPerSample, 1, path);

            if (indices.Count == 1)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1} Hz, {2}, mono, {3:F2}s[/]",
                    Markup.Escape(path), sound.SampleRate, DescribeDepth(sound), sound.DurationSeconds);
            }
        }

        if (indices.Count > 1)
        {
            AnsiConsole.MarkupLine("[green]Decoded {0} sound(s)[/] to {1}", indices.Count, Markup.Escape(outputDir));
        }
    }

    /// <summary>
    ///     Decodes the voice acting in <c>ENGLISH.RTX</c>: <c>--entry</c> is a 4-character tag,
    ///     <c>--all</c> writes every voiced line. Files are <c>rtx_NNNN_tag.wav</c> — the index keeps
    ///     names unique and readable after the tag's punctuation is replaced.
    /// </summary>
    private static void DecodeRedguardRtx(string input, string? entryName, bool all, string outputDir)
    {
        using var database = RedguardRtxFile.Open(input);
        if (!all && entryName is null)
        {
            throw new InvalidOperationException(
                $"{database.Name} holds {database.Entries.Count(e => e.IsVoiced)} voiced lines — pass --entry <tag> or --all.");
        }

        List<RedguardRtxEntry> entries;
        if (entryName is null)
        {
            entries = database.Entries.Where(e => e.IsVoiced).ToList();
        }
        else
        {
            var entry = database.Find(entryName)
                        ?? throw new InvalidOperationException($"No record tagged '{entryName}' in {database.Name}.");
            if (!entry.IsVoiced)
            {
                throw new InvalidOperationException($"'{entryName}' is text only: \"{entry.Text}\".");
            }

            entries = [entry];
        }

        foreach (var entry in entries)
        {
            var sound = entry.Sound!.Value;
            var path = Path.Combine(outputDir, SafeTag(entry) + ".wav");
            WavWriter.SavePcm(database.ReadSamples(entry), sound.SampleRate, sound.BitsPerSample, 1, path);
            if (entries.Count == 1)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1} Hz, {2}, mono, {3:F2}s[/]  {4}",
                    Markup.Escape(path), sound.SampleRate, sound.DepthDescription, sound.DurationSeconds,
                    Markup.Escape(entry.Text));
            }
        }

        if (entries.Count > 1)
        {
            AnsiConsole.MarkupLine("[green]Decoded {0} voiced line(s)[/] to {1}", entries.Count,
                Markup.Escape(outputDir));
        }
    }

    /// <summary>
    ///     Writes a RIFF/WAVE sound through unchanged apart from a corrected declared length.
    ///     <para>
    ///         Entry names in a numbered archive are bare integers, so the extension is added here
    ///         rather than assumed to exist.
    ///     </para>
    /// </summary>
    private static void WriteRiff(RiffWaveFile wave, string outputDir, bool quiet = false)
    {
        var path = Path.Combine(outputDir, AssetExportService.OutputStem(wave.Name) + ".wav");
        File.WriteAllBytes(path, wave.Riff);
        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey]({1} Hz, {2}-bit, {3} ch, {4:F2}s)[/]",
                Markup.Escape(path), wave.SampleRate, wave.BitsPerSample, wave.Channels, wave.DurationSeconds);
        }
    }

    private static async Task WriteStandardMidiAsync(byte[] bytes, string name, string input, string outputDir,
        Lazy<SoundFont> bank, CancellationToken token, bool batch = false)
    {
        var song = StandardMidiSong.Read(bytes);
        var path = batch
            ? AssetExportService.ResolveDestination(Path.GetFullPath(outputDir), Path.ChangeExtension(name.Replace('\\', '/'), ".wav"))
            : Path.Combine(outputDir,
                AssetExportService.OutputStem(Path.GetFileName(name.Replace('\\', '/'))) + ".wav");
        HmiMusicExport.RefuseInputReplacement(Path.GetFullPath(input), path);
        await StagedStreamExport.WriteGeneratedAsync(path, (stream, cancellationToken) =>
        {
            song.WriteWave(stream, bank, cancellationToken);
            return Task.CompletedTask;
        }, overwrite: true, cancellationToken: token);
        if (!batch)
            AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey](General MIDI, 44,100 Hz stereo PCM16)[/]", Markup.Escape(path));
    }

    /// <summary>
    ///     Refuses a single-file decode whose WAV would replace its own input: with <c>-o</c> naming the input's folder, a
    ///     .wav input (an Xbox ADPCM or AIFF sound, or a PCM one passed through) would be overwritten by its conversion.
    ///     Full paths are compared, ignoring case on Windows, whose file system does.
    /// </summary>
    private static void RefuseOverwritingInput(string input, string outputDir)
    {
        var source = Path.GetFullPath(input);
        var target = Path.GetFullPath(Path.Combine(outputDir,
            AssetExportService.OutputStem(Path.GetFileName(input)) + ".wav"));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(source, target, comparison))
        {
            throw new InvalidOperationException(
                $"Decoding '{source}' into its own folder would overwrite it with '{target}'; choose another --output.");
        }
    }

    private static bool IsWaveOutput(byte[] bytes) =>
        RiffWaveFile.IsRiffWave(bytes) || XwmaFile.HasSignature(bytes) || OggVorbisAudio.HasOggHeader(bytes) ||
        BinkFile.IsBink(bytes) || Bink2Input.HasSignature(bytes);

    /// <summary>Writes a Bink 2 movie's sound: one WAV, or one for each track.</summary>
    private static async Task WriteBink2SoundAsync(Bink2File movie, string input, string path, bool quiet,
        CancellationToken cancellationToken)
    {
        foreach (var written in await Bink2MovieOutput.ExportSoundAsync(movie, input, path, cancellationToken))
        {
            if (!quiet)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey](Bink audio to 16-bit PCM)[/]",
                    Markup.Escape(written));
            }
        }
    }

    /// <summary>Writes supported RIFF, XWMA and Vorbis streams to WAV, decoding compressed audio to PCM.</summary>
    private static async Task WriteWaveAsync(byte[] bytes, string input, string name, string outputDir,
        Func<byte[], CancellationToken, Task<byte[]>> decodeAtrac3, CancellationToken cancellationToken,
        bool quiet = false, string? archiveMember = null)
    {
        if (Bink2Input.HasSignature(bytes))
        {
            var target = archiveMember is null
                ? Path.Combine(outputDir, AssetExportService.OutputStem(name) + ".wav")
                : AssetExportService.ResolveDestination(Path.GetFullPath(outputDir),
                    Path.ChangeExtension(archiveMember.Replace('\\', '/'), ".wav"));
            await WriteBink2SoundAsync(Bink2File.Parse(bytes, name), input, target, quiet, cancellationToken);
            return;
        }

        var isXma = XmaWaveInput.TryRead(bytes, out _);
        var isOgg = OggVorbisAudio.HasOggHeader(bytes);
        var isBink = BinkFile.IsBink(bytes);
        var isXwma = XwmaFile.HasSignature(bytes);
        var isIma = RiffWaveFile.IsImaAdpcm(bytes);
        var isWwise = WwiseSound.IsWwise(bytes);
        if (isOgg || isBink || isXma || isXwma || isIma || isWwise || Atrac3Wave.IsAtrac3(bytes))
        {
            // Sound archives repeat basenames across speakers and effects. Preserve the member folders in batch exports.
            var path = (isOgg || isBink || isXma || isXwma || isIma || isWwise) && archiveMember is not null
                ? AssetExportService.ResolveDestination(Path.GetFullPath(outputDir),
                    Path.ChangeExtension(archiveMember.Replace('\\', '/'), ".wav"))
                : Path.Combine(outputDir, AssetExportService.OutputStem(name) + ".wav");
            if (isBink)
                HmiMusicExport.RefuseInputReplacement(Path.GetFullPath(input), path);
            var (wave, codec) = (isOgg, isXma) switch
            {
                (true, _) => (await OggVorbisAudio.DecodeAsync(bytes, cancellationToken), "Ogg Vorbis"),
                (_, true) => (await XmaWavConverter.DecodePcmAsync(bytes, cancellationToken), "XMA"),
                _ when isXwma => (await XwmaFile.DecodeAsync(bytes, cancellationToken), "XWMA"),
                _ when isIma => (await ImaAdpcmWave.DecodeAsync(bytes, cancellationToken), "IMA ADPCM"),
                _ when isWwise => (await WwiseAudio.DecodeAsync(bytes, name, [Path.GetFullPath(input)],
                    cancellationToken), "Wwise"),
                _ when isBink => (await BinkSoundtrack.DecodeAsync(bytes, name, cancellationToken), "Bink audio"),
                _ => (await decodeAtrac3(bytes, cancellationToken), "ATRAC3")
            };
            await StagedStreamExport.WriteGeneratedAsync(path, (stream, token) => stream.WriteAsync(wave, token).AsTask(),
                overwrite: true, cancellationToken: cancellationToken);
            if (!quiet)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey]({1} to 16-bit PCM)[/]", Markup.Escape(path),
                    codec);
            }
            return;
        }
        if (RiffWaveFile.IsXboxAdpcm(bytes))
        {
            WriteXboxAdpcm(XboxAdpcmWave.Read(bytes, name), outputDir, quiet);
            return;
        }

        WriteRiff(RiffWaveFile.Parse(bytes, name), outputDir, quiet);
    }

    /// <summary>
    ///     Decodes an Xbox IMA ADPCM sound to a 16-bit PCM WAV at its own rate and channel count, named as a passed-through
    ///     RIFF is: whole blocks of 64 frames, a declared data length longer than the file holds read as what it holds.
    /// </summary>
    private static void WriteXboxAdpcm(XboxAdpcmWave wave, string outputDir, bool quiet = false)
    {
        var path = Path.Combine(outputDir, AssetExportService.OutputStem(wave.Name) + ".wav");
        File.WriteAllBytes(path, wave.DecodeToPcmWave());
        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey](Xbox IMA ADPCM decoded: {1} Hz, 16-bit, {2} ch, {3} frames, {4:F2}s)[/]",
                Markup.Escape(path), wave.SampleRate, wave.Channels,
                wave.FrameCount.ToString("N0", CultureInfo.InvariantCulture), wave.DurationSeconds);
        }
    }

    /// <summary>
    ///     Converts an AIFF sound to a PCM WAV: big-endian samples reversed, 8-bit made unsigned, the rate rounded to whole
    ///     hertz (<see cref="AiffFile" />). The stem is the source's, so Morrowind Xbox's runl2.wav stays runl2.wav.
    /// </summary>
    private static void WriteAiff(AiffFile aiff, string outputDir, bool quiet = false)
    {
        var path = Path.Combine(outputDir, AssetExportService.OutputStem(aiff.Name) + ".wav");
        WavWriter.SavePcm(aiff.Samples, aiff.SampleRate, aiff.BitsPerSample, aiff.Channels, path);
        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey](AIFF converted: {1} Hz, {2}-bit, {3} ch, {4:F2}s)[/]",
                Markup.Escape(path), aiff.SampleRate, aiff.BitsPerSample, aiff.Channels, aiff.DurationSeconds);
        }
    }

    /// <summary>
    ///     Writes a Brotherhood of Steel clump sound as 16-bit PCM WAV (<see cref="BosClumpSound" />). A PS2 stream's
    ///     23,976.5625 Hz is written as 23,977, the whole number a WAV header holds.
    /// </summary>
    private static void WriteClumpSound(BosClumpSound sound, string outputDir, bool quiet = false)
    {
        var path = Path.Combine(outputDir, AssetExportService.OutputStem(sound.Name) + ".wav");
        WavWriter.SavePcm(MemoryMarshal.AsBytes(sound.Decode().AsSpan()), sound.SampleRate, 16, sound.Channels, path);
        if (!quiet)
        {
            AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey]({1}: {2} Hz, {3} ch, {4} s)[/]", Markup.Escape(path),
                sound.Form, sound.SampleRate.ToString(CultureInfo.InvariantCulture), sound.Channels,
                sound.DurationSeconds.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Reports a Brotherhood of Steel clump sound: form, rate, channels, length, loop.</summary>
    private static void ShowClumpSound(BosClumpSound sound)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]{1} (decode writes a PCM .wav)[/]", Markup.Escape(sound.Name),
            sound.Form);

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Sample rate", double.IsInteger(sound.ExactSampleRate)
            ? $"{sound.SampleRate.ToString(culture)} Hz"
            : string.Create(culture, $"{sound.SampleRate} Hz ({sound.ExactSampleRate:R} Hz on the console)"));
        table.AddRow("Channels", sound.Channels.ToString(culture));
        table.AddRow("Frames", sound.FrameCount.ToString(culture));
        table.AddRow("Duration", $"{sound.DurationSeconds.ToString("F3", culture)} s");
        table.AddRow("Loops", sound.Loops switch
        {
            true => "yes (decoded once)",
            false => "no",
            null => "not stated in the stream"
        });
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     The last content routes of a single-file decode, in order: AIFF converts to a PCM WAV; a Brotherhood of
    ///     Steel clump sound decodes; Windows Media Audio (ASF) is refused by name, since the cross-platform CLI has no
    ///     WMA decoder; anything else is read as a Creative Voice File.
    /// </summary>
    private static void WriteAiffOrVoc(byte[] bytes, string name, string outputDir)
    {
        if (AiffFile.IsAiff(bytes))
        {
            WriteAiff(AiffFile.Parse(bytes, name), outputDir);
            return;
        }

        if (BosClumpSound.TryRead(bytes, name) is { } clumpSound)
        {
            WriteClumpSound(clumpSound, outputDir);
            return;
        }

        if (AsfAudioHeader.IsAsf(bytes))
        {
            throw new NotSupportedException(
                $"'{name}' is Windows Media Audio (ASF): the cross-platform CLI decodes no WMA. 'audio info' reports it, " +
                "and the Assets pane plays it through Windows Media Foundation.");
        }

        WriteWav(VocFile.Parse(bytes, name), outputDir);
    }

    /// <summary>
    ///     Reports a RIFF/WAVE sound through the reader <c>audio decode</c> passes it through with: its format, its data
    ///     chunk's length and duration, its chunks, and the RIFF length it declares beside the one decode writes (9 of
    ///     Battlespire's 370 SPIRE.SND entries declare one byte more than they hold).
    /// </summary>
    private static void ShowRiff(RiffWaveFile wave)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]RIFF/WAVE, PCM (decode writes it through as .wav)[/]",
            Markup.Escape(wave.Name));

        var present = (uint)(wave.Riff.Length - RiffWaveFile.HeaderLength);
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Sample rate", $"{wave.SampleRate.ToString(culture)} Hz");
        table.AddRow("Bit depth", $"{wave.BitsPerSample.ToString(culture)}-bit");
        table.AddRow("Channels", wave.Channels.ToString(culture));
        table.AddRow("Data bytes", wave.DataLength.ToString("N0", culture));
        table.AddRow("Frames", wave.FrameCount.ToString("N0", culture));
        table.AddRow("Duration", $"{wave.DurationSeconds.ToString("F3", culture)} s");
        table.AddRow("Chunks", Markup.Escape(string.Join(", ", wave.ChunkTags.Select(static tag => tag.TrimEnd()))));
        table.AddRow("RIFF length", wave.DeclaredLength == present
            ? present.ToString("N0", culture)
            : string.Create(culture, $"{wave.DeclaredLength:N0} declared, {present:N0} present (decode writes {present:N0})"));
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports an Xbox IMA ADPCM sound through the reader <c>audio decode</c> decodes it with
    ///     (<see cref="XboxAdpcmWave" />, Shared's): its format, the data it declares beside the data it holds (46 sounds
    ///     on the 2002 Morrowind Xbox disc and 57 on the GOTY disc declare more), its whole blocks, frames and duration.
    /// </summary>
    private static void ShowXboxAdpcm(XboxAdpcmWave wave)
    {
        var culture = CultureInfo.InvariantCulture;
        var container = wave.Container;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]RIFF/WAVE, Xbox IMA ADPCM (decode writes a 16-bit PCM .wav)[/]",
            Markup.Escape(wave.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format",
            string.Create(culture, $"Xbox IMA ADPCM (0x{container.FormatTag:X4}), {container.BitsPerSample}-bit"));
        table.AddRow("Sample rate", $"{wave.SampleRate.ToString(culture)} Hz");
        table.AddRow("Channels", wave.Channels.ToString(culture));
        table.AddRow("Block",
            string.Create(culture, $"{container.BlockAlign} bytes, {XboxAdpcmWave.FramesPerBlock} frames"));
        table.AddRow("Data bytes", container.IsDataTruncated
            ? string.Create(culture, $"{container.DataLength:N0} present, {container.DeclaredDataLength:N0} declared")
            : container.DataLength.ToString("N0", culture));
        table.AddRow("Blocks", wave.DroppedPartialBlockBytes == 0
            ? wave.BlockCount.ToString("N0", culture)
            : string.Create(culture, $"{wave.BlockCount:N0}, then {wave.DroppedPartialBlockBytes:N0} byte(s) not decoded"));
        table.AddRow("Frames", wave.FrameCount.ToString("N0", culture));
        table.AddRow("Duration", $"{wave.DurationSeconds.ToString("F3", culture)} s");
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports an ATRAC3 sound (the Oblivion PSP music, named .RWS) through <see cref="Atrac3Wave.Read" />, with no
    ///     FFmpeg: its format and blocks, the fact chunk's frames and offset beside the frames the blocks decode to,
    ///     and its <c>smpl</c> loops.
    /// </summary>
    private static void ShowAtrac3(string name, Atrac3Wave.Info wave)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]RIFF/WAVE, ATRAC3 (decode writes a 16-bit PCM .wav through " +
            "FFmpeg)[/]", Markup.Escape(name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format", "ATRAC3 (0x0270)");
        table.AddRow("Sample rate", $"{wave.SampleRate.ToString(culture)} Hz");
        table.AddRow("Channels", wave.Channels.ToString(culture));
        var rate = wave.KilobitsPerSecond.ToString("F1", culture);
        table.AddRow("Block", string.Create(culture,
            $"{wave.BlockAlign:N0} bytes, {Atrac3Wave.Info.FramesPerBlock:N0} frames ({rate} kbit/s)"));
        table.AddRow("Data bytes", wave.DataLength.ToString("N0", culture));
        table.AddRow("Blocks", wave.Blocks.ToString("N0", culture));
        table.AddRow("Frames", wave.FactFrames is { } fact
            ? string.Create(culture, $"{fact:N0} (fact; the blocks decode to {wave.DecodedFrames:N0})")
            : string.Create(culture, $"{wave.DecodedFrames:N0} (the blocks; no fact chunk)"));
        if (wave.FactOffset is { } offset)
        {
            table.AddRow("Fact offset", string.Create(culture, $"{offset:N0} frames"));
        }

        foreach (var loop in wave.Loops)
        {
            var kind = loop.Type == 0 ? "forward" : "type " + loop.Type.ToString(culture);
            table.AddRow("Loop", string.Create(culture, $"frames {loop.Start:N0} to {loop.End:N0}, {kind}"));
        }

        table.AddRow("Duration", $"{wave.DurationSeconds.ToString("F3", culture)} s");
        if (wave.TrailingBytes > 0)
        {
            table.AddRow("After the RIFF", string.Create(culture, $"{wave.TrailingBytes:N0} byte(s), not decoded"));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports a Microsoft IMA ADPCM sound (the New Vegas PS3 voice lines and effects) through the reader
    ///     <c>audio decode</c> decodes it with (<see cref="ImaAdpcmWave" />): its format and block, the frames its blocks
    ///     decode to beside the <c>fact</c> count the decode is cut to, and any bytes after the RIFF's declared end.
    /// </summary>
    private static void ShowImaAdpcm(string name, ImaAdpcmWave.Layout layout)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]RIFF/WAVE, IMA ADPCM (decode writes a 16-bit PCM .wav)[/]",
            Markup.Escape(name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format", string.Create(culture, $"IMA ADPCM (0x{RiffWaveFile.ImaAdpcmFormatTag:X4}), 4-bit"));
        table.AddRow("Sample rate", $"{layout.SampleRate.ToString(culture)} Hz");
        table.AddRow("Channels", layout.Channels.ToString(culture));
        table.AddRow("Block", string.Create(culture, $"{layout.BlockAlign} bytes, {layout.FramesPerBlock} frames"));
        table.AddRow("Data bytes", layout.DataLength.ToString("N0", culture));
        table.AddRow("Blocks", layout.PartialBlockBytes == 0
            ? layout.WholeBlocks.ToString("N0", culture)
            : string.Create(culture, $"{layout.WholeBlocks:N0}, then {layout.PartialBlockBytes:N0} byte(s) of one more"));
        table.AddRow("Frames", layout.FactFrames is { } fact && fact != layout.DecodedFrames
            ? string.Create(culture, $"{layout.Frames:N0} (fact; the blocks decode to {layout.DecodedFrames:N0})")
            : layout.Frames.ToString("N0", culture));
        table.AddRow("Duration", $"{layout.DurationSeconds.ToString("F3", culture)} s");
        if (layout.TrailingBytes > 0)
        {
            table.AddRow("After the RIFF", string.Create(culture, $"{layout.TrailingBytes:N0} byte(s), not decoded"));
        }

        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports a Wwise sound through the reader <c>audio decode</c> decodes it with (<see cref="WwiseSound" />).
    ///     The codebooks and FFmpeg a Vorbis one needs are not looked for here.
    /// </summary>
    private static void ShowWwise(WwiseSound sound)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]RIFF/WAVE, Wwise (decode writes a 16-bit PCM .wav)[/]",
            Markup.Escape(sound.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format", sound.IsVorbis ? "Wwise Vorbis (0xFFFF)" : "Wwise PCM (0xFFFE), 16-bit");
        table.AddRow("Sample rate", $"{sound.SampleRate.ToString(culture)} Hz");
        table.AddRow("Channels", sound.Channels.ToString(culture));
        table.AddRow("Data bytes", sound.Data.Length.ToString("N0", culture));
        table.AddRow("Frames", sound.FrameCount.ToString("N0", culture));
        table.AddRow("Duration", $"{sound.DurationSeconds.ToString("F3", culture)} s");
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports an AIFF sound through the reader <c>audio decode</c> converts it with (<see cref="AiffFile" />): the
    ///     COMM fields as stored beside what the WAV gets, the frames the sound chunk holds, the duration and the chunks.
    /// </summary>
    private static void ShowAiff(AiffFile aiff)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]AIFF (decode writes a PCM .wav)[/]", Markup.Escape(aiff.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Sample rate", double.IsInteger(aiff.DeclaredSampleRate)
            ? $"{aiff.SampleRate.ToString(culture)} Hz"
            : string.Create(culture, $"{aiff.SampleRate} Hz ({aiff.DeclaredSampleRate:R} Hz stored)"));
        table.AddRow("Bit depth", aiff.DeclaredBitsPerSample == aiff.BitsPerSample
            ? $"{aiff.BitsPerSample.ToString(culture)}-bit"
            : string.Create(culture, $"{aiff.DeclaredBitsPerSample}-bit in {aiff.BitsPerSample}-bit samples"));
        table.AddRow("Channels", aiff.Channels.ToString(culture));
        table.AddRow("Frames", aiff.FrameCount == aiff.DeclaredFrameCount
            ? aiff.FrameCount.ToString("N0", culture)
            : string.Create(culture, $"{aiff.FrameCount:N0} held, {aiff.DeclaredFrameCount:N0} declared"));
        table.AddRow("Duration", $"{aiff.DurationSeconds.ToString("F3", culture)} s");
        table.AddRow("Chunks", Markup.Escape(string.Join(", ", aiff.ChunkTags.Select(static tag => tag.TrimEnd()))));
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports a Windows Media Audio (ASF) file: its audio stream's format as the header declares it and the duration
    ///     Shared reads (<see cref="AsfAudioHeader" />). <c>audio decode</c> refuses it, as the cross-platform CLI has no
    ///     WMA decoder; the Assets pane plays it through Windows Media Foundation.
    /// </summary>
    private static void ShowAsf(AsfAudioHeader asf)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] [grey]ASF, Windows Media Audio (the Assets pane plays it; decode does not)[/]",
            Markup.Escape(asf.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Codec", DescribeAsfCodec(asf.FormatTag));
        table.AddRow("Sample rate", $"{asf.SampleRate.ToString(culture)} Hz");
        table.AddRow("Channels", asf.Channels.ToString(culture));
        table.AddRow("Bit rate", string.Create(culture, $"{asf.BitRate:N0} bit/s"));
        table.AddRow("Block align", asf.BlockAlign.ToString(culture));
        table.AddRow("Bits per sample", asf.BitsPerSample.ToString(culture));
        table.AddRow("Duration", asf.DurationSeconds is { } seconds
            ? $"{seconds.ToString("F3", culture)} s (play duration less preroll)"
            : "not declared");
        table.AddRow("File bytes", asf.TotalLength.ToString("N0", culture));
        AnsiConsole.Write(table);
    }

    /// <summary>A WAVEFORMATEX tag of the Windows Media Audio family by name, with the tag in hex.</summary>
    private static string DescribeAsfCodec(int tag)
    {
        var name = tag switch
        {
            0x0160 => "WMA version 1",
            0x0161 => "WMA version 2",
            0x0162 => "WMA Pro",
            0x0163 => "WMA Lossless",
            _ => "Format"
        };
        return string.Create(CultureInfo.InvariantCulture, $"{name} (0x{tag:X4})");
    }

    /// <summary>
    ///     Writes one XMIDI sequence as a standard MIDI file, its loop played as <paramref name="loop" /> asks
    ///     (<see cref="XmidiPlayer" />: one tick is 1/120 s, the loop as Arena's driver plays it).
    ///     <para>
    ///         The stem keeps the source extension's identity — <c>.XMI</c> and <c>.XFM</c> are the
    ///         General-MIDI and FM-synth arrangements of the SAME track, so writing both as
    ///         <c>NAME.mid</c> would have one silently overwrite the other.
    ///     </para>
    /// </summary>
    private static void WriteMidi(XmidiFile xmidi, string outputDir, XmidiLoopExport loop, bool quiet = false)
    {
        var stem = Path.GetFileNameWithoutExtension(xmidi.Name);
        var variant = Path.GetExtension(xmidi.Name).TrimStart('.').ToLowerInvariant();
        for (var i = 0; i < xmidi.Sequences.Count; i++)
        {
            var suffix = xmidi.Sequences.Count == 1 ? string.Empty : $"_{i:D2}";
            var path = Path.Combine(outputDir, $"{stem}_{variant}{suffix}.mid");
            var conversion = xmidi.Convert(i, loop);
            File.WriteAllBytes(path, conversion.Bytes);
            if (!quiet)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1}[/]", Markup.Escape(path),
                    Markup.Escape(string.Create(CultureInfo.InvariantCulture,
                        $"{loop.Describe()}, {DescribeXmidiEnd(conversion.Playback.EndTick, conversion.Playback.Stop, conversion.Playback.RepeatingLoop)}")));
            }
        }
    }

    /// <summary>Where an XMIDI export ends and why, as "5,789 ticks (48.242 s), source loop repeats from tick 29".</summary>
    private static string DescribeXmidiEnd(long endTick, XmidiStop stop, XmidiLoop? repeating)
    {
        var culture = CultureInfo.InvariantCulture;
        var end = string.Create(culture, $"{endTick:N0} ticks ({XmidiFile.TicksToSeconds(endTick):F3} s)");
        return stop switch
        {
            XmidiStop.Loop when repeating is { } loop =>
                string.Create(culture, $"{end}, source loop repeats from tick {loop.StartTick:N0}"),
            XmidiStop.EndOfTrack => end + ", to the end of track",
            _ => end + ", to the end of the stream"
        };
    }

    /// <summary>The HMI choices of <c>audio decode</c> beside the loop: the render, its sample format and the master volume.</summary>
    /// <param name="Mode">The rendering mode selected by <c>--render</c>: <c>none</c>, <c>auto</c>, <c>gm</c> or <c>fm</c>.</param>
    /// <param name="Format">The WAV's sample format (<c>--float</c>).</param>
    /// <param name="MasterVolume">FALL.EXE's music master volume (<c>--master-volume</c>, 127 by default).</param>
    /// <param name="Explicit">Whether any of the three was given.</param>
    private sealed record HmiRenderChoice(string Mode, MusicSampleFormat Format, int MasterVolume, bool NativeRate, bool Explicit)
    {
        public bool Render => Mode != "none";
        /// <summary>Why a render refuses XMIDI's <c>--loop markers</c>.</summary>
        private const string MarkersRefusal =
            "markers applies to XMIDI songs only; a render plays once (the default) or passes:K.";

        /// <summary>Parses the three options, refusing what cannot be written before anything is.</summary>
        public static HmiRenderChoice Parse(string? render, bool asFloat, int? masterVolume, string? rate)
        {
            var mode = render?.ToLowerInvariant() switch
            {
                null or "none" => "none",
                "gm" => "gm",
                "fm" => "fm",
                "auto" => "auto",
                _ => throw new InvalidOperationException(
                    $"'{render}' is not a render: none (the default, the .mid only), auto, gm or fm.")
            };
            var renders = mode != "none";
            var native = rate?.ToLowerInvariant() switch
            {
                null or "44100" => false,
                "native" => true,
                _ => throw new InvalidOperationException("--rate takes 44100 (the default) or native (FM only).")
            };
            if (rate is not null && !renders) throw new InvalidOperationException("--rate applies to HMI audio renders only.");
            if (native && mode == "gm") throw new InvalidOperationException("--rate native applies to FM renders only; General MIDI uses 44100 Hz.");
            if (asFloat && !renders)
            {
                throw new InvalidOperationException("--float applies to a render: pass --render gm.");
            }

            var master = masterVolume ?? HmiPlayer.DefaultMasterVolume;
            if (master is < 0 or > HmiPlayer.LoadedSaveMasterVolume)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"--master-volume takes 0 to {HmiPlayer.LoadedSaveMasterVolume} (127 when the music starts, 128 after loading a save whose music slider was never moved), not {master}."));
            }

            if (master > HmiPlayer.DefaultMasterVolume && !renders)
            {
                throw new InvalidOperationException(
                    "--master-volume 128 renders only: the engine then sends data bytes of 128, which a .mid cannot hold; pass --render gm (no .mid is written).");
            }

            return new HmiRenderChoice(mode, asFloat ? MusicSampleFormat.Float32 : MusicSampleFormat.Pcm16, master, native,
                render is not null || asFloat || masterVolume is not null || rate is not null);
        }

        /// <summary>
        ///     Refuses, before anything of an HMI song is written, a render the device or the loop choice cannot make:
        ///     a render plays once or passes:K, so the stream (the .mid's only) and XMIDI's markers are refused with
        ///     that reason, and a driver type that is not General MIDI.
        /// </summary>
        public void Validate(ushort device, XmidiLoopExport loop)
        {
            if (!Render)
            {
                return;
            }

            if (loop.Mode == XmidiLoopMode.Stream)
            {
                throw new InvalidOperationException(HmiMusicExport.StreamRefusal + ".");
            }

            if (loop.Mode == XmidiLoopMode.Markers)
            {
                throw new InvalidOperationException(MarkersRefusal);
            }

            if (Mode == "gm" && !HmiMusicExport.IsGeneralMidiDevice(device))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"--render gm plays what a General MIDI driver receives: --device {device:X4} is not one (A000, A001 or A008)."));
            }
        }
    }

    /// <summary>Retains the exact decode archive after a failed output retirement; loose inputs are already materialized.</summary>
    private sealed class DecodeSourceOwner : IAsyncDisposable
    {
        private ArchiveHandle? _archive;

        /// <summary>Takes the already opened archive without reopening or changing its entry identities.</summary>
        /// <param name="archive">The existing original handle, transferred on success.</param>
        /// <returns>The same handle used by decode.</returns>
        internal ArchiveHandle Own(ArchiveHandle archive)
        {
            if (_archive is not null) { throw new InvalidOperationException("The decode already owns an archive."); }
            _archive = archive;
            return archive;
        }

        /// <summary>Releases the archive last; a failed release keeps that same handle for explicit retry.</summary>
        /// <returns>Completion after synchronous archive retirement succeeds.</returns>
        public ValueTask DisposeAsync()
        {
            _archive?.Dispose();
            _archive = null;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    ///     One <c>audio decode</c> run's HMI exports: the render choice, the General MIDI renderer (made once, from the
    ///     bank the factory loads, before the first file of a run that renders is written), the command's cancellation
    ///     (Ctrl+C stops generation and retires its owned Shared sibling stage), and what the run rendered, for a
    ///     batch's summary. Unrelated old fixed-name partial files are never opened or deleted.
    /// </summary>
    private sealed class HmiExports(HmiRenderChoice choice, Func<GeneralMidiBank> loadBank,
        Func<string, CancellationToken, HmiOpl2DriverInstall> loadFm, bool explicitDevice,
        string inputPath, CancellationToken cancellationToken)
    {
        private GmRenderer? _renderer;
        private string? _containerSha256;
        private int _songs;
        private int _renders;
        private int _fmOnGeneralMidi;
        private int _fmRenders;
        private FmRenderer? _fmRenderer;

        /// <summary>Uses the same per-song device for batch admission and actual playback; explicit IDs are preserved.</summary>
        public ushort DeviceFor(HmiFile song, ushort requested)
        {
            if (!choice.Render || explicitDevice) return requested;
            return UsesFm(song) ? (ushort)HmiDriverImage.FmDeviceId : HmiFile.DefaultDevice;
        }

        private bool UsesFm(HmiFile song) => choice.Mode == "fm" || choice.Mode == "auto" &&
            DaggerfallSongDevices.Classify(song.Name).Class == DaggerfallSongDeviceClass.Fm;

        /// <summary>
        ///     The HMI loop choice of the run's <c>--loop</c>, the render's checks first
        ///     (<see cref="HmiRenderChoice.Validate" />): called when the first HMI song is met, before anything of it
        ///     is written, so an input without one is never refused for them.
        /// </summary>
        public HmiLoopExport LoopFor(XmidiLoopExport loop, ushort device)
        {
            choice.Validate(device, loop);
            return HmiLoopExport.From(loop);
        }

        /// <summary>Loads the bank now when the run renders, so a missing bank is refused before anything is written.</summary>
        public void Prepare()
        {
            if (choice.Mode == "gm")
            {
                _renderer ??= new MeltySynthGmRenderer(loadBank());
            }
        }

        /// <summary>The archive's SHA-256 for a render's receipt, hashed once; null when the run does not render.</summary>
        public string? ContainerSha256(string archivePath)
        {
            if (!choice.Render)
            {
                return null;
            }

            return _containerSha256 ??= HmiMusicSource.Sha256OfFile(archivePath);
        }

        /// <summary>
        ///     Writes one song's exports: its .mid (none at master volume 128, which a .mid cannot hold) and, with
        ///     <c>--render gm</c>, its General MIDI render and receipt. The render is planned first
        ///     (<see cref="HmiMusicExport.Plan" />), so a render the song cannot make writes nothing, its .mid
        ///     included. In a quiet batch a pass count a song without a global loop cannot take is noted here, whether
        ///     or not a .mid is written. Returns whether the loop choice applied.
        /// </summary>
        public bool Write(HmiMusicSource source, ushort device, string outputDir, HmiLoopExport loop, bool quiet = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // RunDecode has admitted the existing input before it reaches an actual HMI export.
            var originalInputPath = Path.GetFullPath(inputPath);
            _songs++;
            var fm = UsesFm(source.Song);
            device = DeviceFor(source.Song, device);
            if (fm)
            {
                _fmRenderer ??= new FmRenderer(loadFm(originalInputPath, cancellationToken));
                var fmPlan = HmiMusicExport.PlanFm(source.Song,
                    new HmiRenderRequest(device, choice.MasterVolume, loop, choice.Format), _fmRenderer,
                    choice.NativeRate, cancellationToken);
                if (quiet && loop.Mode == HmiLoopMode.Passes && fmPlan.Selection.Loop is null)
                    AnsiConsole.MarkupLine("  [yellow]{0}[/]: {1}", Markup.Escape(source.Song.Name),
                        Markup.Escape(DescribeNoLoop(loop)));
                if (choice.MasterVolume <= HmiPlayer.DefaultMasterVolume)
                    WriteHmiMidi(source.Song, device, outputDir, loop, choice.MasterVolume, quiet,
                        path => HmiMusicExport.RefuseInputReplacement(originalInputPath, path), cancellationToken);
                else if (!quiet) AnsiConsole.MarkupLine("  [yellow]{0}[/]: no .mid at master volume 128 (a MIDI file cannot hold its data bytes of 128)",
                    Markup.Escape(source.Song.Name));
                var fmExport = HmiMusicExport.WriteFm(source, fmPlan, _fmRenderer, outputDir, true,
                    path => HmiMusicExport.RefuseInputReplacement(originalInputPath, path), cancellationToken);
                _fmRenders++;
                if (!quiet) AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]ymfm YM3812, chip level 1.0; game master {1}; {2} Hz dual mono; not normalized; receipt {3}[/]",
                    Markup.Escape(fmExport.WavePath), choice.MasterVolume, fmExport.Render.SampleRate,
                    Markup.Escape(Path.GetFileName(fmExport.ReceiptPath)));
                if (!quiet && HmiMusicExport.LoopNote(loop, fmPlan.Selection) is { } loopNote)
                    AnsiConsole.MarkupLine("  [grey]{0}[/]", Markup.Escape(loopNote));
                return fmPlan.Playback.LoopApplied;
            }
            if (choice.Render && choice.NativeRate)
                throw new InvalidOperationException("--rate native applies to FM renders only; General MIDI uses 44100 Hz.");
            Prepare();
            if (choice.Render) _renderer ??= new MeltySynthGmRenderer(loadBank());
            var plan = _renderer is null
                ? null
                : HmiMusicExport.Plan(source.Song,
                    new HmiRenderRequest(device, choice.MasterVolume, loop, choice.Format));
            if (quiet && loop.Mode == HmiLoopMode.Passes && source.Song.Select(device).Loop is null)
            {
                AnsiConsole.MarkupLine("  [yellow]{0}[/]: {1}", Markup.Escape(source.Song.Name),
                    Markup.Escape(DescribeNoLoop(loop)));
            }

            var loopApplied = false;
            if (choice.MasterVolume <= HmiPlayer.DefaultMasterVolume)
            {
                loopApplied = WriteHmiMidi(source.Song, device, outputDir, loop, choice.MasterVolume, quiet,
                    path => HmiMusicExport.RefuseInputReplacement(originalInputPath, path), cancellationToken);
            }
            else if (!quiet)
            {
                AnsiConsole.MarkupLine(
                    "  [yellow]{0}[/]: no .mid at master volume 128 (the engine's data bytes of 128 cannot be held by a MIDI file)",
                    Markup.Escape(source.Song.Name));
            }

            if (plan is null || _renderer is not { } renderer)
            {
                return loopApplied;
            }

            var export = HmiMusicExport.WriteGeneralMidi(source, plan, renderer, outputDir, true,
                path => HmiMusicExport.RefuseInputReplacement(originalInputPath, path), cancellationToken);
            var request = plan.Request;
            _renders++;
            if (export.Rendering.OnItsDevice is false)
            {
                _fmOnGeneralMidi++;
            }

            if (!quiet)
            {
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1}[/]", Markup.Escape(export.WavePath),
                    Markup.Escape(DescribeRender(export, request, renderer.Description)));
            }

            return loopApplied || export.Rendering.Playback.LoopApplied;
        }

        /// <summary>A batch's render summary, after its songs.</summary>
        public void ReportBatch()
        {
            if (_fmRenders != 0) AnsiConsole.MarkupLine("  [green]Rendered {0} HMI song(s) on FM OPL2[/] (ymfm YM3812, chip level 1.0; not normalized)", _fmRenders);
            if (_renders == 0 || _renderer is not { } renderer)
            {
                return;
            }

            var description = renderer.Description;
            var level = string.Create(CultureInfo.InvariantCulture,
                $"{description.Synthesizer} {description.Version} at {description.MasterGainDb:+0.0;-0.0} dB, game master volume {choice.MasterVolume}");
            var fm = _fmOnGeneralMidi == 0
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture,
                    $"; {_fmOnGeneralMidi} FM song(s), for which General MIDI is not the game's device");
            var noMidi = choice.MasterVolume > HmiPlayer.DefaultMasterVolume
                ? "; no .mid at master volume 128 (a MIDI file cannot hold its data bytes of 128)"
                : string.Empty;
            AnsiConsole.MarkupLine("  [green]Rendered {0} HMI song(s) on General MIDI[/] ({1}){2}{3}", _renders,
                Markup.Escape(level), Markup.Escape(fm), Markup.Escape(noMidi));
        }

        /// <summary>Says so when the HMI options were given and the input held no HMI song.</summary>
        public void ReportUnused(string input)
        {
            if (choice.Explicit && _songs == 0)
            {
                AnsiConsole.MarkupLine(
                    "[yellow]Note:[/] --render, --float and --master-volume apply to HMI songs; {0} held none.",
                    Markup.Escape(Path.GetFileName(input)));
            }
        }

        /// <summary>
        ///     Writes an HMI song as a format 0 standard MIDI file, <c>&lt;stem&gt;.mid</c>, through
        ///     <see cref="HmiMidiConverter" />: what FALL.EXE sends a driver of type <paramref name="device" />, in
        ///     its order, its global loop played as <paramref name="loop" /> asks. Tracks written for other devices,
        ///     events the engine leaves unsent because their track is muted are reported even in a quiet batch (a pass
        ///     count a song without a global loop cannot take is noted by <see cref="Write" />). Returns whether the
        ///     loop choice applied (the play stopped at the song's global loop end), which a quiet batch counts for its
        ///     passes label. The file is the one the Assets pane's Export MIDI writes
        ///     (<see cref="HmiMusicExport.WriteMidi(HmiFile, ushort, int, HmiLoopExport, string, bool, CancellationToken)" />).
        /// </summary>
        private static bool WriteHmiMidi(HmiFile song, ushort device, string outputDir, HmiLoopExport loop,
            int masterVolume, bool quiet, Action<string> validateOutput, CancellationToken cancellationToken)
        {
            var export = HmiMusicExport.WriteMidi(song, device, masterVolume, loop, outputDir, true, validateOutput,
                cancellationToken);
            var path = export.Path;
            var conversion = export.Conversion;
            var selection = conversion.Selection;
            var playback = conversion.Playback;
            if (selection.DroppedTracks.Count > 0)
            {
                AnsiConsole.MarkupLine("  [yellow]{0}[/]: {1} track(s) do not play on device {2:X4} and were left out: {3}",
                    Markup.Escape(song.Name), selection.DroppedTracks.Count, device,
                    string.Join(", ", selection.DroppedTracks.Select(static t => t.Index)));
            }

            if (playback.MutedEvents + playback.ReleasesNotSent > 0)
            {
                AnsiConsole.MarkupLine(
                    "  [yellow]{0}[/]: {1} event(s) and {2} release(s) of muted tracks are left out, as FALL.EXE does not send them",
                    Markup.Escape(song.Name), playback.MutedEvents, playback.ReleasesNotSent);
            }

            if (!quiet)
            {
                var master = masterVolume == HmiPlayer.DefaultMasterVolume
                    ? string.Empty
                    : string.Create(CultureInfo.InvariantCulture, $", master volume {masterVolume}");
                AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1}[/]", Markup.Escape(path),
                    Markup.Escape(string.Create(CultureInfo.InvariantCulture,
                        $"{selection.Tracks.Count} track(s) for device {device:X4}, {playback.NoteOns} note-ons, {loop.Describe()}, {DescribeHmiEnd(song, selection, playback)}{master}")));
            }

            return playback.LoopApplied;
        }

        /// <summary>
        ///     A General MIDI render's Wrote line: the song's device class and where FALL.EXE names it, the synthesizer
        ///     at its one fixed level and the bank, the game's master volume, the loop (for a song without a loop
        ///     point, that a pass count does not apply, owner decision D2), the span and its tail, the levels, the
        ///     voices (and whether they reached the limit), the format, that nothing is normalized, what the device
        ///     stage dropped and the notes struck again while held.
        /// </summary>
        private static string DescribeRender(HmiGmExport export, HmiRenderRequest request, GmRendererDescription renderer)
        {
            var culture = CultureInfo.InvariantCulture;
            var rendering = export.Rendering;
            var render = rendering.Render;
            var dropped = render.MessagesDropped == 0
                ? string.Empty
                : string.Create(culture,
                    $"; the device stage dropped {render.MessagesDropped} message(s) carrying a data byte of 128");
            var jumps = request.Loop.Mode == HmiLoopMode.Passes && rendering.Playback.LoopApplied
                ? "; " + HmiLoopExport.JumpRuleStatus
                : string.Empty;
            var peak = render.PeakDbfs is { } p ? string.Create(culture, $"{p:F1} dBFS") : "silent";
            var rms = render.RmsDbfs is { } r ? string.Create(culture, $"{r:F1} dBFS") : "silent";
            var format = request.Format == MusicSampleFormat.Pcm16
                ? string.Create(culture, $"16-bit PCM, {export.Receipt.Output.ClippedSamples:N0} sample(s) clipped")
                : string.Create(culture, $"32-bit float, {render.SamplesBeyondFullScale:N0} sample(s) beyond full scale");
            var tail = render.TailEnd == GmTailEnd.Quiet ? "quiet" : "10 s limit";
            var loop = request.Loop.Mode == HmiLoopMode.Passes && rendering.Selection.Loop is null
                ? DescribeNoLoop(request.Loop)
                : request.Loop.Describe();
            var limit = render.PolyphonyLimitReached
                ? ", the voice limit: voices were taken for new notes"
                : string.Empty;
            var restruck = render.RestruckNotes == 0
                ? string.Empty
                : string.Create(culture,
                    $"; {render.RestruckNotes} note(s) struck again while held, each keeping its first voice");
            return string.Create(culture,
                $"{DescribeSongDevice(rendering.Device)}, {renderer.Synthesizer} {renderer.Version} at {renderer.MasterGainDb:+0.0;-0.0} dB (one fixed level), {renderer.Bank.Name}, game master volume {request.MasterVolume}, {loop}, {render.SongSeconds:F3} s + {render.TailSeconds:F3} s tail ({tail}), peak {peak}, RMS {rms}, polyphony peak {render.PolyphonyPeak}{limit}, {format}, not normalized{dropped}{restruck}{jumps}; receipt {Path.GetFileName(export.ReceiptPath)}");
        }

        /// <summary>
        ///     A song's device class as the CLI names it: "General MIDI song (FALL.EXE table A slot 32, read)", an FM
        ///     song rendered on General MIDI and "not the game's device for this song", or a song FALL.EXE does not
        ///     name.
        /// </summary>
        private static string DescribeSongDevice(DaggerfallSongDevice device)
        {
            var site = device.Sites.Count == 0
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture,
                    $" (FALL.EXE {device.Sites[0].Place}, {device.Evidence.ToString().ToLowerInvariant()})");
            return device.Class switch
            {
                DaggerfallSongDeviceClass.GeneralMidi => "General MIDI song" + site,
                DaggerfallSongDeviceClass.Fm => "FM song" + site + " rendered on General MIDI: " +
                                                HmiMusicExport.NotTheGameDevice,
                _ => "song " + HmiMusicExport.UnclassifiedNote
            };
        }
    }

    /// <summary>
    ///     Where an HMI export ends and why, in XMIDI's shape: "9,849 ticks (82.075 s), source loop repeats from tick
    ///     14" (and the jump rule status for passes), or "..., to the end of track" (with the reason when a looping
    ///     song played once runs to its end), or, for a song without a global loop asked for passes, that the count
    ///     does not apply.
    /// </summary>
    private static string DescribeHmiEnd(HmiFile song, HmiSelection selection, HmiPlayback playback)
    {
        var culture = CultureInfo.InvariantCulture;
        var end = string.Create(culture, $"{playback.EndTick:N0} ticks ({song.TicksToSeconds(playback.EndTick):F3} s)");
        if (playback.LoopApplied && selection.Loop is { } loop)
        {
            return playback.Loop.Mode == HmiLoopMode.Passes
                ? string.Create(culture,
                    $"{end}, source loop repeats from tick {loop.StartTick:N0}; {HmiLoopExport.JumpRuleStatus}")
                : string.Create(culture, $"{end}, source loop repeats from tick {loop.StartTick:N0}");
        }

        if (selection.Loop is null)
        {
            return playback.Loop.Mode == HmiLoopMode.Passes
                ? string.Create(culture, $"{end}, {DescribeNoLoop(playback.Loop)}")
                : string.Create(culture, $"{end}, to the end of track");
        }

        // A looping song played to its end: a stream, or once over a counter that resets to 0 (its FE 15 falls
        // through).
        return playback.Loop.Mode == HmiLoopMode.Stream
            ? string.Create(culture, $"{end}, to the end of track")
            : string.Create(culture,
                $"{end}, to the end of track: the global loop's counter resets to 0, so its FE 15 falls through");
    }

    /// <summary>What a pass count does to a song without a global loop: "...; passes:3 does not apply".</summary>
    private static string DescribeNoLoop(HmiLoopExport loop)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"no global loop: played to the end of track; {loop} does not apply");
    }

    /// <summary>A loop as "loop 0 to 26,128 ticks (0.000 to 217.733 s)", or "no loop".</summary>
    private static string DescribeLoop(HmiFile song, HmiGlobalLoop? loop)
    {
        var culture = CultureInfo.InvariantCulture;
        return loop is null
            ? "no loop"
            : string.Create(culture,
                $"loop {loop.StartTick:N0} to {loop.EndTick:N0} ticks ({song.TicksToSeconds(loop.StartTick):F3} to {song.TicksToSeconds(loop.EndTick):F3} s)");
    }

    /// <summary>
    ///     A global loop end's facts: the track holding the FE 15, the branch it jumps to, how its counter repeats it,
    ///     and the tracks the jump's one-tick seam delays, as "FE 15 in track 7 to branch 0x0180, forever; tracks 0 to
    ///     6 resume one tick late after each jump".
    /// </summary>
    private static string DescribeLoopEnd(HmiSelection selection, HmiGlobalLoop loop)
    {
        var culture = CultureInfo.InvariantCulture;
        var counter = HmiPlayer.FindLoopCounter(selection) switch
        {
            null => "its counter set by no FE 14 or FE 12 ahead of it (once and passes refuse it)",
            { InitialCount: 0xFF } => "forever",
            { InitialCount: 0 } => "counter reset to 0, so it falls through (once plays to the end of track; passes refuses it)",
            { } counted => string.Create(culture,
                $"counted, reset to {counted.InitialCount} (once stops at its first jump; passes refuses it)")
        };
        var seam = loop.TrackIndex switch
        {
            0 => "no track resumes late after a jump",
            1 => "track 0 resumes one tick late after each jump",
            _ => string.Create(culture, $"tracks 0 to {loop.TrackIndex - 1} resume one tick late after each jump")
        };
        return string.Create(culture,
            $"FE 15 in track {loop.TrackIndex} to branch 0x{(ushort)loop.BranchId:X4}, {counter}; {seam}");
    }

    /// <summary>
    ///     A <c>.CLP</c> entry is a Brotherhood of Steel clump and nothing else, so one that is not a
    ///     sound bank is reported with the parser's reason rather than handed on to the VOC reader.
    /// </summary>
    private static bool TryOpenBosBank(byte[] bytes, string name, out BosSoundBank bank)
    {
        if (BosSoundBank.TryParse(bytes, name, out bank, out var error))
        {
            return true;
        }

        if (name.EndsWith(".clp", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(error);
        }

        return false;
    }

    /// <summary>
    ///     Writes every sound of a Brotherhood of Steel <c>_S.CLP</c> bank as 16-bit mono WAV at the
    ///     rate its own <c>VAGp</c> header declares (the banks mix 16, 18 and 22.05 kHz freely).
    ///     Files are <c>NNN_name.wav</c>: the header's 16-byte name field truncates at 15
    ///     characters, so the bank index keeps every file distinct.
    /// </summary>
    private static void WriteBosBank(BosSoundBank bank, byte[] bytes, string outputDir)
    {
        var culture = CultureInfo.InvariantCulture;
        var rates = new SortedDictionary<int, int>();
        foreach (var sound in bank.Sounds)
        {
            var pcm = BosSoundBank.Decode(bytes, sound);
            var safe = string.Concat(sound.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var path = Path.Combine(outputDir, $"{sound.Index:D3}_{(safe.Length == 0 ? "sound" : safe)}.wav");
            WavWriter.SavePcm(MemoryMarshal.AsBytes(pcm.AsSpan()), sound.SampleRate, 16, 1, path);
            rates[sound.SampleRate] = rates.GetValueOrDefault(sound.SampleRate) + 1;
        }

        AnsiConsole.MarkupLine(
            "[green]Wrote {0} sound(s)[/] from {1} to {2}  [grey]rates: {3}[/]",
            bank.Sounds.Count,
            Markup.Escape(bank.Name),
            Markup.Escape(outputDir),
            string.Join(", ", rates.Select(r => $"{r.Key.ToString(culture)} Hz x{r.Value.ToString(culture)}")));
    }

    private static void ShowBosBank(BosSoundBank bank)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] — {1} VAGp sound(s), 256-byte pages, table CRC 0x{2:X8} [grey](rate per sound from its header +0x10)[/]",
            Markup.Escape(bank.Name), bank.Sounds.Count, bank.Clump.Crc);

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("#");
        table.AddColumn("Name");
        table.AddColumn("Rate");
        table.AddColumn("Pitch");
        table.AddColumn("Blocks");
        table.AddColumn("Duration");
        table.AddColumn("Tag");
        foreach (var sound in bank.Sounds)
        {
            table.AddRow(
                sound.Index.ToString(culture),
                Markup.Escape(sound.Name),
                $"{sound.SampleRate.ToString(culture)} Hz",
                sound.Pitch.ToString(culture),
                sound.BlockCount.ToString(culture),
                $"{sound.DurationSeconds.ToString("F3", culture)} s",
                $"0x{sound.Hash:X8}");
        }

        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Decodes one Interplay ACM to a 16-bit WAV at the header's rate and the channel count the
    ///     VALUES support (<see cref="InterplayAcmChannelProbe" />) — the header says 2 on every
    ///     Fallout speech line and they are mono; written at the header's count they play at double
    ///     speed. The header total counts values over all channels; an odd total read as stereo
    ///     cannot make a final frame, so the stray value would be dropped (libacm drops it the same
    ///     way) — read as mono, which is what an odd total infers, nothing is.
    /// </summary>
    private static void WriteAcm(InterplayAcmFile acm, string outputDir, bool quiet = false)
    {
        var pcm = acm.Decode().AsInferred();
        var wholeFrames = pcm.FrameCount * pcm.Channels;
        var bytes = MemoryMarshal.AsBytes(pcm.Samples.AsSpan(0, wholeFrames));
        var path = Path.Combine(outputDir, Path.ChangeExtension(acm.Name, ".wav"));
        WavWriter.SavePcm(bytes, pcm.SampleRate, 16, pcm.Channels, path);

        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0}  [grey]{1} Hz, 16-bit, {2} channel(s) (header says {3}: {4}), {5:F2}s, {6} values in {7} block(s) of {8}; " +
                "last block used {9} padding bit(s), {10} bit(s) of file unread[/]",
                Markup.Escape(path), pcm.SampleRate, pcm.Channels, acm.DeclaredChannels,
                Markup.Escape(pcm.Probe.Reason), pcm.DurationSeconds,
                acm.TotalValues, acm.BlockCount, acm.BlockLength, pcm.PaddingBitsUsed, pcm.TrailingBits);
        }
    }

    private static void ShowAcm(InterplayAcmFile acm)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(acm.Name));

        // The channel question is answered by the values, so info decodes too (a 4-minute track is
        // sub-second); the header's own figures are shown beside the inferred ones.
        var pcm = acm.Decode().AsInferred();
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Format", acm.IsWavc ? "Interplay ACM (WAVC wrapped)" : "Interplay ACM");
        table.AddRow("Sample rate", $"{acm.SampleRate} Hz");
        table.AddRow("Channels (header)", acm.DeclaredChannels.ToString(culture));
        table.AddRow("Channels (inferred)", $"{pcm.Channels} — {pcm.Probe.Reason}");
        table.AddRow("Channel probe",
            $"lag-1/lag-2 step {pcm.Probe.Lag1ToLag2Step:F3}, within/across frame step {pcm.Probe.WithinToBetweenStep:F3}, equal pairs {pcm.Probe.EqualPairFraction:P1}");
        table.AddRow("Total values", acm.TotalValues.ToString("N0", culture));
        table.AddRow("Frames (inferred)", pcm.FrameCount.ToString("N0", culture));
        table.AddRow("Duration (inferred)",
            $"{pcm.DurationSeconds:F3} s (header's count would give {acm.DurationSeconds:F3} s)");
        table.AddRow("Packing",
            $"level {acm.Level}: {acm.Rows} rows x {acm.Columns} cols = {acm.BlockLength} values per block");
        table.AddRow("Blocks",
            $"{acm.BlockCount} (last carries {acm.LastBlockValues}; used {pcm.PaddingBitsUsed} padding bit(s), {pcm.TrailingBits} bit(s) of file unread)");
        if (acm.DeclaredChannels == 2 && acm.TotalValues % 2 != 0)
        {
            table.AddRow("Note",
                "odd value total on a file declared stereo — a real stereo stream cannot do that; the header channel count is wrong");
        }

        AnsiConsole.Write(table);
    }

    private static void WriteWav(VocFile voc, string outputDir, bool quiet = false)
    {
        var path = Path.Combine(outputDir, Path.ChangeExtension(voc.Name, ".wav"));
        WavWriter.SavePcm(voc.Samples, voc.SampleRate, voc.BitsPerSample, voc.Channels, path);

        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0}  [grey]{1} Hz, {2}-bit, {3} channel(s), {4:F2}s[/]",
                Markup.Escape(path),
                voc.SampleRate,
                voc.BitsPerSample,
                voc.Channels,
                voc.DurationSeconds);
        }
    }

    private static void RunInfo(string input, string? entryName, string? wave, ushort device)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        if (wave is null && IsDaggerfallSoundArchive(input))
        {
            ShowDaggerfallSounds(input, entryName);
            return;
        }

        if (wave is null && IsRedguardSfxBank(input))
        {
            ShowRedguardSfx(input, entryName);
            return;
        }

        if (wave is null && IsRedguardRtx(input))
        {
            ShowRedguardRtx(input, entryName);
            return;
        }

        using var bink2 = entryName is null ? Bink2Input.TryOpen(input) : null;
        if (bink2 is not null)
        {
            Bink2MovieOutput.ShowSound(bink2.Movie);
            return;
        }

        byte[] bytes;
        string name;
        if (entryName is null)
        {
            bytes = File.ReadAllBytes(input);
            name = Path.GetFileName(input);
        }
        else
        {
            using var archive = ArchiveReader.Open(input);
            bytes = archive.ReadFile(entryName)
                    ?? throw new FileNotFoundException($"Entry '{entryName}' not found in {Path.GetFileName(input)}.");
            name = Path.GetFileName(entryName.Replace('/', '\\'));
        }

        var waves = SelectPspWaves(bytes, wave);
        if (waves.Count > 0)
        {
            foreach (var sound in waves)
            {
                AnsiConsole.MarkupLine("{0}/{1}: {2} Hz, mono, {3} frames", Markup.Escape(sound.Bank),
                    Markup.Escape(sound.Name), sound.Rate, sound.Frames);
            }

            return;
        }

        if (Bink2Input.HasSignature(bytes))
        {
            Bink2MovieOutput.ShowSound(Bink2File.Parse(bytes, name));
            return;
        }

        if (BinkFile.IsBink(bytes))
        {
            var movie = BinkFile.Parse(bytes, name);
            if (movie.AudioTracks.Count == 0)
            {
                AnsiConsole.MarkupLine("[bold]{0}[/]: Bink {1}, no audio tracks", Markup.Escape(name), movie.Magic);
            }
            else
            {
                foreach (var track in movie.AudioTracks)
                {
                    AnsiConsole.MarkupLine("[bold]{0}[/]: Bink {1}, audio track {2}, {3} Hz, {4} ch",
                        Markup.Escape(name), movie.Magic, track.Id, track.SampleRate, track.Channels);
                }
            }

            return;
        }

        // Content first, as decode routes it: an XMIDI file is no VOC whatever its name says.
        if (StandardMidiSong.IsMidi(bytes))
        {
            var song = StandardMidiSong.Read(bytes);
            AnsiConsole.MarkupLine("Standard MIDI: [cyan]{0}[/]", Markup.Escape(name));
            AnsiConsole.MarkupLine("  Format {0}, tracks: {1}, ticks per quarter note: {2}", song.Format, song.Tracks, song.TicksPerQuarterNote);
            AnsiConsole.MarkupLine("  Sequence duration: {0:F3} s", song.Duration.TotalSeconds);
            return;
        }

        if (XmidiFile.IsXmidi(bytes))
        {
            ShowXmidi(XmidiFile.Parse(bytes, name));
            return;
        }

        if (HmiFile.IsHmi(bytes))
        {
            ShowHmi(HmiFile.Parse(bytes, name), device);
            return;
        }

        // RIFF/WAVE in the order decode routes it: Battlespire's SPIRE.SND numbers its 370 entries, so content decides,
        // and an Xbox ADPCM sound reports through the reader that decodes it.
        if (RiffWaveFile.IsXboxAdpcm(bytes))
        {
            ShowXboxAdpcm(XboxAdpcmWave.Read(bytes, name));
            return;
        }

        if (RiffWaveFile.IsImaAdpcm(bytes))
        {
            ShowImaAdpcm(name, ImaAdpcmWave.Read(bytes, name));
            return;
        }

        if (Atrac3Wave.IsAtrac3(bytes))
        {
            ShowAtrac3(name, Atrac3Wave.Read(bytes, name));
            return;
        }

        if (WwiseSound.IsWwise(bytes))
        {
            ShowWwise(WwiseSound.Read(bytes, name));
            return;
        }

        if (XwmaFile.HasSignature(bytes))
        {
            var (channels, rate, decodedBytes) = XwmaFile.ReadLayout(bytes);
            AnsiConsole.MarkupLine("[bold]{0}[/]: XWMA, {1} Hz, {2} ch", Markup.Escape(name), rate, channels);
            if (decodedBytes is { } length)
            {
                var frames = length / (channels * 2);
                AnsiConsole.MarkupLine("  {0} decoded frames, {1:F3} seconds", frames, (double)frames / rate);
            }

            return;
        }

        if (OggVorbisAudio.HasOggHeader(bytes))
        {
            var info = OggVorbisAudio.Read(bytes);
            AnsiConsole.MarkupLine("[bold]{0}[/]: Ogg Vorbis, {1} Hz, {2} ch", Markup.Escape(name), info.SampleRate, info.Channels);
            AnsiConsole.MarkupLine("  {0} declared frames, {1:F3} seconds", info.SampleFrames, info.DurationSeconds);
            return;
        }

        if (RiffWaveFile.IsRiffWave(bytes))
        {
            ShowRiff(RiffWaveFile.Parse(bytes, name));
            return;
        }

        if (InterplayAcmFile.IsAcm(bytes))
        {
            ShowAcm(InterplayAcmFile.Parse(bytes, name));
            return;
        }

        if (TryOpenBosBank(bytes, name, out var bosBank))
        {
            ShowBosBank(bosBank);
            return;
        }

        // Before the VOC reader, which would call both "not a Creative Voice File": Morrowind Xbox's AIFF footstep is
        // named .wav, and its music is WMA.
        if (AiffFile.IsAiff(bytes))
        {
            ShowAiff(AiffFile.Parse(bytes, name));
            return;
        }

        if (AsfAudioHeader.IsAsf(bytes))
        {
            ShowAsf(AsfAudioHeader.Read(bytes, name));
            return;
        }

        if (BosClumpSound.TryRead(bytes, name) is { } clumpSound)
        {
            ShowClumpSound(clumpSound);
            return;
        }

        var voc = VocFile.Parse(bytes, name);
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(voc.Name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Sample rate", $"{voc.SampleRate} Hz");
        table.AddRow("Bit depth", $"{voc.BitsPerSample}-bit");
        table.AddRow("Channels", voc.Channels.ToString());
        table.AddRow("Frames", voc.FrameCount.ToString());
        table.AddRow("Duration", $"{voc.DurationSeconds:F3} s");
        if (voc.RepeatCount is { } repeat)
        {
            table.AddRow("Loops", repeat == 0xFFFF ? "forever" : repeat.ToString());
        }

        foreach (var text in voc.Texts)
        {
            table.AddRow("Text", Markup.Escape(text));
        }

        AnsiConsole.Write(table);
    }

    private static string DescribeDepth(RedguardSfxSound sound)
    {
        return sound.BitsPerSample == 16 ? "16-bit signed" : "8-bit unsigned";
    }

    private static void ShowRedguardSfx(string input, string? entryName)
    {
        var bank = RedguardSfxFile.Parse(File.ReadAllBytes(input), Path.GetFileName(input));
        var culture = CultureInfo.InvariantCulture;
        if (entryName is not null)
        {
            var sound = bank.Sounds[ResolveSfxIndex(bank, entryName)];
            var single = new Table { Border = TableBorder.Rounded };
            single.AddColumn("Property");
            single.AddColumn("Value");
            single.AddRow("Index", sound.Index.ToString(culture));
            single.AddRow("Sample rate", $"{sound.SampleRate} Hz");
            single.AddRow("Sample bytes", sound.Samples.Length.ToString("N0", culture));
            single.AddRow("Duration", $"{sound.DurationSeconds:F3} s");
            single.AddRow("Volume", sound.Volume.ToString(culture));
            single.AddRow("Flags", sound.Flags.ToString(culture));
            single.AddRow("Format", $"{DescribeDepth(sound)}, mono (format word {sound.Format})");
            AnsiConsole.Write(single);
            return;
        }

        var rates = bank.Sounds.GroupBy(s => s.SampleRate).OrderBy(g => g.Key)
            .Select(g => $"{g.Key} Hz x{g.Count()}");
        var depths = bank.Sounds.GroupBy(s => s.BitsPerSample).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}-bit x{g.Count()}");
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Banner", Markup.Escape(bank.Banner));
        table.AddRow("Sounds", bank.Sounds.Count.ToString("N0", culture));
        table.AddRow("Sample rates", string.Join(", ", rates));
        table.AddRow("Total audio", $"{bank.Sounds.Sum(s => s.DurationSeconds):F1} s");
        table.AddRow("Total bytes", bank.Sounds.Sum(s => (long)s.Samples.Length).ToString("N0", culture));
        table.AddRow("Depths", string.Join(", ", depths));
        table.AddRow("Format", "mono; 8-bit unsigned or 16-bit signed per record");
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(bank.Name));
        AnsiConsole.Write(table);
    }

    private static void ShowRedguardRtx(string input, string? entryName)
    {
        using var database = RedguardRtxFile.Open(input);
        var culture = CultureInfo.InvariantCulture;
        if (entryName is not null)
        {
            var entry = database.Find(entryName)
                        ?? throw new InvalidOperationException($"No record tagged '{entryName}' in {database.Name}.");
            var single = new Table { Border = TableBorder.Rounded };
            single.AddColumn("Property");
            single.AddColumn("Value");
            single.AddRow("Tag", Markup.Escape(entry.Tag));
            single.AddRow("Index", entry.Index.ToString(culture));
            single.AddRow("Text", Markup.Escape(entry.Text));
            if (entry.Sound is { } sound)
            {
                single.AddRow("Sample rate", $"{sound.SampleRate} Hz");
                single.AddRow("Format", $"{sound.DepthDescription}, mono");
                single.AddRow("Sample bytes", sound.ByteLength.ToString("N0", culture));
                single.AddRow("Duration", $"{sound.DurationSeconds:F3} s");
            }
            else
            {
                single.AddRow("Voice", "(text only)");
            }

            AnsiConsole.Write(single);
            return;
        }

        var voiced = database.Entries.Where(e => e.IsVoiced).ToList();
        var rates = voiced.GroupBy(e => e.Sound!.Value.SampleRate).OrderBy(g => g.Key)
            .Select(g => $"{g.Key} Hz x{g.Count()}");
        var depths = voiced.GroupBy(e => e.Sound!.Value.BitsPerSample).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}-bit x{g.Count()}");
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Records", database.Entries.Count.ToString("N0", culture));
        table.AddRow("Voiced", voiced.Count.ToString("N0", culture));
        table.AddRow("Text only", (database.Entries.Count - voiced.Count).ToString("N0", culture));
        table.AddRow("Sample rates", string.Join(", ", rates));
        table.AddRow("Depths", string.Join(", ", depths));
        table.AddRow("Total voice", $"{voiced.Sum(e => e.Sound!.Value.DurationSeconds) / 60:F1} min");
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(database.Name));
        AnsiConsole.Write(table);
    }

    private static void ShowDaggerfallSounds(string input, string? entryName)
    {
        var sounds = DaggerfallSoundFile.Open(input);
        if (entryName is not null)
        {
            var index = ResolveSoundIndex(sounds, entryName);
            var single = new Table { Border = TableBorder.Rounded };
            single.AddColumn("Property");
            single.AddColumn("Value");
            single.AddRow("Sound id", sounds.SoundId(index).ToString(CultureInfo.InvariantCulture));
            single.AddRow("Archive index", index.ToString(CultureInfo.InvariantCulture));
            single.AddRow("Samples", sounds.Samples(index).Length.ToString("N0", CultureInfo.InvariantCulture));
            single.AddRow("Duration", $"{sounds.DurationSeconds(index):F3} s");
            single.AddRow("Format",
                $"{DaggerfallSoundFile.SampleRate} Hz, {DaggerfallSoundFile.BitsPerSample}-bit unsigned, mono");
            AnsiConsole.Write(single);
            return;
        }

        var ids = Enumerable.Range(0, sounds.Count).Select(sounds.SoundId).ToList();
        var totalSamples = Enumerable.Range(0, sounds.Count).Sum(i => (long)sounds.Samples(i).Length);
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Records", sounds.Count.ToString("N0", CultureInfo.InvariantCulture));
        table.AddRow("Distinct ids", ids.Distinct().Count().ToString("N0", CultureInfo.InvariantCulture));
        table.AddRow("Id range", $"{ids.Min()}-{ids.Max()}");
        table.AddRow("Empty records",
            Enumerable.Range(0, sounds.Count).Count(i => sounds.Samples(i).Length == 0)
                .ToString(CultureInfo.InvariantCulture));
        table.AddRow("Total audio", $"{totalSamples / (double)DaggerfallSoundFile.SampleRate:F1} s");
        table.AddRow("Format",
            $"{DaggerfallSoundFile.SampleRate} Hz, {DaggerfallSoundFile.BitsPerSample}-bit unsigned, mono");
        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(Path.GetFileName(input)));
        AnsiConsole.Write(table);
    }

    /// <summary>
    ///     Reports an XMIDI file through the reader and the player <c>audio decode</c> converts it with: one table per
    ///     sequence. One tick is 1/120 s, the driver's rate, whatever the tempo metas say (they set only its beat
    ///     counter). The stored length and duration include any trailing rest (<c>SUNNYDAY.XMI</c> stores 1,193,520
    ///     ticks of it, about two hours and 46 minutes), so the table also says where the notes end, how the driver
    ///     pairs the FOR/NEXT loops, and where the default export (<c>--loop once</c>) ends: SUNNYDAY's last note ends at
    ///     48.225 s and its loop runs 0.242 to 48.242 s forever, so the export ends at 48.242 s and the rest is never
    ///     played.
    /// </summary>
    private static void ShowXmidi(XmidiFile xmidi)
    {
        var culture = CultureInfo.InvariantCulture;
        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] [grey]XMIDI (FORM XDIR + CAT XMID): {1} sequence(s), one tick = 1/120 s (the AIL 2 driver's rate)[/]",
            Markup.Escape(xmidi.Name), xmidi.Sequences.Count.ToString(culture));

        for (var i = 0; i < xmidi.Sequences.Count; i++)
        {
            var sequence = xmidi.Sequences[i];
            var summary = sequence.Summarize(xmidi.Name);
            var table = new Table { Border = TableBorder.Rounded };
            table.AddColumn("Property");
            table.AddColumn("Value");
            table.AddRow("Sequence", i.ToString(culture));
            table.AddRow("TIMB entries", sequence.TimbreCount?.ToString(culture) ?? "none");
            table.AddRow("EVNT bytes", sequence.Events.Length.ToString("N0", culture));
            table.AddRow("Note-ons", summary.NoteCount.ToString("N0", culture));
            table.AddRow("Tempo events", DescribeTempos(summary.Tempos));
            table.AddRow("Stored length", string.Create(culture, $"{summary.LengthTicks:N0} ticks"));
            table.AddRow("Stored duration", string.Create(culture, $"{summary.DurationSeconds:F3} s"));
            table.AddRow("Notes end", summary is { NotesEndTick: { } notesEnd, NotesEndSeconds: { } notesEndSeconds }
                ? string.Create(culture, $"{notesEnd:N0} ticks ({notesEndSeconds:F3} s)")
                : "no notes");
            table.AddRow("Loop", DescribeXmidiLoops(summary));
            table.AddRow("Once through",
                DescribeXmidiEnd(summary.OnceThroughTicks, summary.OnceThroughStop, summary.RepeatingLoop));
            AnsiConsole.Write(table);
        }
    }

    /// <summary>
    ///     A sequence's FOR/NEXT loops as the driver pairs them, as "29 to 5,789 ticks (0.242 to 48.242 s), forever",
    ///     joined by "; ", or "none"; then each FOR or NEXT that pairs with nothing and why.
    /// </summary>
    private static string DescribeXmidiLoops(XmidiSequenceSummary summary)
    {
        var culture = CultureInfo.InvariantCulture;
        var parts = summary.Loops.Select(loop =>
        {
            var count = loop.Count == 0 ? "forever" : string.Create(culture, $"FOR count {loop.Count}");
            return string.Create(culture,
                $"{loop.StartTick:N0} to {loop.EndTick:N0} ticks ({loop.StartSeconds:F3} to {loop.EndSeconds:F3} s), {count}");
        }).ToList();
        if (parts.Count == 0)
        {
            parts.Add("none");
        }

        parts.AddRange(summary.UnpairedLoopControllers.Select(DescribeUnpairedLoopController));
        return string.Join("; ", parts);
    }

    /// <summary>A FOR or NEXT the driver pairs with nothing, as "NEXT at tick 37 ignored (no FOR open)".</summary>
    private static string DescribeUnpairedLoopController(XmidiUnpairedController controller)
    {
        var culture = CultureInfo.InvariantCulture;
        return controller.Reason switch
        {
            XmidiUnpairedReason.NextBelowThreshold =>
                string.Create(culture, $"NEXT {controller.Value} at tick {controller.Tick:N0} ignored (below 64)"),
            XmidiUnpairedReason.NextWithoutFor =>
                string.Create(culture, $"NEXT at tick {controller.Tick:N0} ignored (no FOR open)"),
            XmidiUnpairedReason.ForDropped =>
                string.Create(culture, $"FOR at tick {controller.Tick:N0} dropped (four loops open)"),
            _ => string.Create(culture, $"FOR at tick {controller.Tick:N0} never closed")
        };
    }

    /// <summary>
    ///     The tempo metas' count and the range they span in BPM, or "none". The driver keeps them for its beat counter
    ///     only, so none sets the speed.
    /// </summary>
    private static string DescribeTempos(IReadOnlyList<(long Tick, int MicrosecondsPerQuarter)> tempos)
    {
        var culture = CultureInfo.InvariantCulture;
        if (tempos.Count == 0)
        {
            return "none";
        }

        var slowest = 60_000_000.0 / tempos.Max(static t => t.MicrosecondsPerQuarter);
        var fastest = 60_000_000.0 / tempos.Min(static t => t.MicrosecondsPerQuarter);
        return string.Create(culture, $"{tempos.Count} ({slowest:F1} to {fastest:F1} BPM), not applied");
    }

    /// <summary>
    ///     Reports an HMI song through the reader and the player <c>audio decode</c> converts it with: a song table
    ///     (tag, source name, timer, the declared PPQN, tempo and meter, the tracks the device plays, the drum
    ///     velocities the engine scales, the global loop, its loop end, where the default export ends and the stored
    ///     length) and a track table (channel, the output channel the engine plays it on, devices, events, note-ons,
    ///     end tick and the name block, if any). The drums (so labeled: OVERSNOW's stream strikes 1,082 drum notes, its
    ///     default export 367), the output channels and the length are the stored stream's (a straight play); "Once
    ///     through" is the default export's (<c>--loop once</c>): SUNNYDAY stores 1,199,310 ticks and its export ends
    ///     at 5,789.
    /// </summary>
    private static void ShowHmi(HmiFile song, ushort device)
    {
        var culture = CultureInfo.InvariantCulture;
        var selection = song.Select(device);
        HmiPlayback? playback = null;
        var drums = "no track plays on this device";
        var once = drums;
        if (selection.Tracks.Count > 0)
        {
            try
            {
                playback = HmiPlayer.Play(song, selection, loop: HmiLoopExport.Stream);
                drums = string.Create(culture,
                    $"{playback.DrumNotes:N0} note(s) on channel 9, {playback.DrumVelocitiesChanged:N0} velocity(ies) scaled by its volume (master volume {HmiPlayer.DefaultMasterVolume})");
            }
            catch (NotSupportedException ex)
            {
                drums = "not modelled: " + ex.Message;
            }

            try
            {
                once = DescribeHmiEnd(song, selection, HmiPlayer.Play(song, selection, loop: HmiLoopExport.Once));
            }
            catch (NotSupportedException ex)
            {
                once = "not modeled: " + ex.Message;
            }
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/] [grey]HMI song, {1} track(s)[/]",
            Markup.Escape(song.Name), song.Tracks.Count.ToString(culture));

        var dropped = selection.DroppedTracks.Count == 0
            ? string.Empty
            : string.Create(culture,
                $"; tracks {string.Join(", ", selection.DroppedTracks.Select(static t => t.Index))} do not play on it");
        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Tag", Markup.Escape(song.Tag));
        table.AddRow("Source name", Markup.Escape(song.SourceName ?? "(none)"));
        table.AddRow("Timer", $"{song.TimerRateHz.ToString(culture)} Hz (the unit of every delta and duration)");
        table.AddRow("Declared PPQN", song.PulsesPerQuarterNote.ToString(culture));
        table.AddRow("Declared tempo", Markup.Escape(song.DescribeDeclaredTempo()));
        table.AddRow("Declared meter", Markup.Escape(song.DescribeDeclaredMeter()));
        table.AddRow("Controller slots", song.ControllerSlotCount.ToString(culture));
        table.AddRow("Device", Markup.Escape(string.Create(culture,
            $"{device:X4}: {selection.Tracks.Count} of {song.Tracks.Count} track(s){dropped}")));
        table.AddRow("Device class", Markup.Escape(DescribeDeviceClass(DaggerfallSongDevices.Classify(song.Name))));
        table.AddRow("Note-ons", selection.Tracks.Sum(static t => t.NoteOnCount).ToString("N0", culture));
        table.AddRow("Drums (stored stream)", Markup.Escape(drums));
        table.AddRow("Loop", Markup.Escape(DescribeLoop(song, selection.Loop)));
        if (selection.Loop is { } loop)
        {
            table.AddRow("Loop end", Markup.Escape(DescribeLoopEnd(selection, loop)));
        }

        table.AddRow("Once through", Markup.Escape(once));
        table.AddRow("Length", string.Create(culture,
            $"{selection.EndTick:N0} ticks ({song.TicksToSeconds(selection.EndTick):F3} s)"));
        AnsiConsole.Write(table);

        var tracks = new Table { Border = TableBorder.Rounded };
        tracks.AddColumn("Track", c => c.RightAligned());
        tracks.AddColumn("Channel", c => c.RightAligned());
        tracks.AddColumn("Output", c => c.RightAligned());
        tracks.AddColumn("Devices");
        tracks.AddColumn("Events", c => c.RightAligned());
        tracks.AddColumn("Note-ons", c => c.RightAligned());
        tracks.AddColumn("End tick", c => c.RightAligned());
        tracks.AddColumn("Name");
        foreach (var track in song.Tracks)
        {
            tracks.AddRow(
                track.Index.ToString(culture),
                track.Channel.ToString(culture),
                DescribeOutput(track, selection, playback),
                string.Join(" ", track.Devices.Select(d => d.ToString("X4", culture))),
                track.Events.Count.ToString("N0", culture),
                track.NoteOnCount.ToString("N0", culture),
                track.EndTick.ToString("N0", culture),
                Markup.Escape(track.Name is null ? string.Empty : $"'{track.Name}'"));
        }

        AnsiConsole.Write(tracks);
    }

    /// <summary>
    ///     The device class row of <c>audio info</c>: the class FALL.EXE's tables give the song, every place they name it
    ///     (read from table A, or inferred from table B and the code pairs), and its counterparts on the other class.
    /// </summary>
    private static string DescribeDeviceClass(DaggerfallSongDevice device)
    {
        if (device.Class == DaggerfallSongDeviceClass.Unclassified)
        {
            return HmiMusicExport.UnclassifiedInfo;
        }

        var places = string.Join(", ", device.Sites.Select(static s => s.Place));
        var evidence = device.Evidence.ToString().ToLowerInvariant();
        var counterparts = string.Join(", ", device.Counterparts);
        return device.Class == DaggerfallSongDeviceClass.GeneralMidi
            ? string.Create(CultureInfo.InvariantCulture,
                $"General MIDI (FALL.EXE {places}; {evidence}); FM counterpart {counterparts}")
            : string.Create(CultureInfo.InvariantCulture,
                $"FM (FALL.EXE {places}; {evidence}): a General MIDI render is not the game's device for it; General MIDI counterpart {counterparts}");
    }

    /// <summary>A track's output channel for the info table: the channel, "-" when the device drops it, "none" when it never claims one.</summary>
    private static string DescribeOutput(HmiTrack track, HmiSelection selection, HmiPlayback? playback)
    {
        if (playback is null || !selection.Tracks.Contains(track))
        {
            return "-";
        }

        return playback.OutputChannels.TryGetValue(track.Index, out var channel)
            ? channel.ToString(CultureInfo.InvariantCulture)
            : "none";
    }
}

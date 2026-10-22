using System.CommandLine;
using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Redguard;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Audio;

/// <summary>
///     <c>audio</c> command group — decodes the classic games' audio containers to standard files.
///     Creative Voice (<c>.VOC</c>), Interplay ACM, Daggerfall's <c>DAGGER.SND</c> and Redguard's
///     <c>MAIN.SFX</c> to WAV, XMIDI (<c>.XMI</c>/<c>.XFM</c>) and Daggerfall's HMI songs (<c>.HMI</c>,
///     MIDI.BSA) to standard MIDI; a RIFF/WAVE sound (Battlespire's SPIRE.SND) passes through as it is. <c>info</c>
///     reports each format through the same reader <c>decode</c> converts it with.
/// </summary>
public static class AudioCommand
{
    public static Command Create()
    {
        var command = new Command("audio", "Decode classic-game audio to standard formats");
        command.Subcommands.Add(CreateDecodeCommand());
        command.Subcommands.Add(CreateInfoCommand());
        return command;
    }

    private static Command CreateDecodeCommand()
    {
        var command = new Command("decode", "Decode an audio file (or a whole archive) to WAV or MIDI");
        var inputArg = new Argument<string>("input")
        {
            Description =
                "A .VOC, .ACM, .WAV, .XMI, .XFM or .HMI file, DAGGER.SND, MAIN.SFX, ENGLISH.RTX, or an archive (BSA, Fallout DAT, ...) when --entry or --all is given"
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                "Virtual path of one entry inside the archive input (a sound id for DAGGER.SND, a 0-based index for MAIN.SFX, a 4-char tag for ENGLISH.RTX, e.g. SOUND/MUSIC/01HUB.ACM in a Fallout DAT)"
        };
        var allOption = new Option<bool>("--all")
        {
            Description = "Decode every supported audio file in the archive input"
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = "Output directory",
            DefaultValueFactory = _ => "TestOutput/classic-audio"
        };
        var deviceOption = CreateDeviceOption();
        var loopOption = new Option<string?>("--loop")
        {
            Description =
                "How a looping song is written, as its game's driver plays it (XMIDI: Arena's AIL 2 driver; HMI: FALL.EXE's player). once (default): the intro and one pass, to the first loop end; a song without a loop plays to its end. passes:K: the intro and K passes, K from 1 to 1000 (HMI: jump rules read from FALL.EXE, not yet validated); each song's output is bounded (1,000,000 messages, 32 MiB of them, 1,000,000 events), so a long song is refused at a large K (an HMI refusal names the most passes that fit). markers (XMIDI only): once, with loopStart/loopEnd markers for a looping player. stream: the stored stream once (XMIDI: FOR/NEXT kept as controllers; HMI: played straight through with loopStart/loopEnd markers, the file BMT wrote before)"
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(allOption);
        command.Options.Add(outputOption);
        command.Options.Add(deviceOption);
        command.Options.Add(loopOption);
        command.SetAction((parseResult, _) => Guarded(() => RunDecode(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            parseResult.GetValue(allOption),
            parseResult.GetValue(outputOption)!,
            ParseDevice(parseResult.GetValue(deviceOption)),
            XmidiLoopExport.Parse(parseResult.GetValue(loopOption)))));
        return command;
    }

    private static Command CreateInfoCommand()
    {
        var command = new Command("info", "Show sample rate, depth and duration without writing files");
        var inputArg = new Argument<string>("input")
        {
            Description =
                "A .VOC, .ACM, .WAV, .XMI, .XFM or .HMI file, DAGGER.SND, MAIN.SFX, ENGLISH.RTX, or an archive with --entry"
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                "Virtual path of the entry inside the archive input (a sound id for DAGGER.SND, a 0-based index for MAIN.SFX)"
        };
        var deviceOption = CreateDeviceOption();
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(deviceOption);
        command.SetAction((parseResult, _) => Guarded(() => RunInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            ParseDevice(parseResult.GetValue(deviceOption)))));
        return command;
    }

    /// <summary>The HMI device option: the driver type FALL.EXE plays for, which picks the tracks (HmiTrack.DeviceMatches).</summary>
    private static Option<string?> CreateDeviceOption()
    {
        return new Option<string?>("--device")
        {
            Description =
                "HMI songs only: the driver type to play for, in hex as HMISET.CFG names it (default A000, General MIDI; A001 and A008 play the same tracks, A002 and A009 the FM ones; TEST.HMI has device-specific tracks)"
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

    private static void RunDecode(string input, string? entryName, bool all, string outputDir, ushort device,
        XmidiLoopExport loop)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        Directory.CreateDirectory(outputDir);

        if (IsDaggerfallSoundArchive(input))
        {
            DecodeDaggerfallSounds(input, entryName, all, outputDir);
            return;
        }

        if (IsRedguardSfxBank(input))
        {
            DecodeRedguardSfx(input, entryName, all, outputDir);
            return;
        }

        if (IsRedguardRtx(input))
        {
            DecodeRedguardRtx(input, entryName, all, outputDir);
            return;
        }

        if (!all && entryName is null)
        {
            var bytes = File.ReadAllBytes(input);
            if (XmidiFile.IsXmidi(bytes))
            {
                WriteMidi(XmidiFile.Parse(bytes, Path.GetFileName(input)), outputDir, loop);
                return;
            }

            if (HmiFile.IsHmi(bytes))
            {
                WriteHmiMidi(HmiFile.Parse(bytes, Path.GetFileName(input)), device, outputDir,
                    HmiLoopExport.From(loop));
                return;
            }

            if (RiffWaveFile.IsRiffWave(bytes))
            {
                WriteRiff(RiffWaveFile.Parse(bytes, Path.GetFileName(input)), outputDir);
                return;
            }

            if (InterplayAcmFile.IsAcm(bytes))
            {
                WriteAcm(InterplayAcmFile.Parse(bytes, Path.GetFileName(input)), outputDir);
                return;
            }

            WriteWav(VocFile.Parse(bytes, Path.GetFileName(input)), outputDir);
            return;
        }

        using var archive = ArchiveReader.Open(input);
        if (entryName is not null)
        {
            var bytes = archive.ReadFile(entryName)
                        ?? throw new FileNotFoundException(
                            $"Entry '{entryName}' not found in {Path.GetFileName(input)} " +
                            $"({archive.FormatName}, {archive.TotalFiles} files).");
            var logicalName = Path.GetFileName(entryName.Replace('/', '\\'));
            if (XmidiFile.IsXmidi(bytes))
            {
                WriteMidi(XmidiFile.Parse(bytes, logicalName), outputDir, loop);
                return;
            }

            if (HmiFile.IsHmi(bytes))
            {
                WriteHmiMidi(HmiFile.Parse(bytes, logicalName), device, outputDir, HmiLoopExport.From(loop));
                return;
            }

            if (RiffWaveFile.IsRiffWave(bytes))
            {
                WriteRiff(RiffWaveFile.Parse(bytes, logicalName), outputDir);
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

            WriteWav(VocFile.Parse(bytes, logicalName), outputDir);
            return;
        }

        // The HMI loop choice is checked before anything is written: XMIDI's 'markers' has no HMI counterpart, and a
        // batch that met it at its first song would stop part way, after the files before it.
        var entries = archive.ListFiles();
        var hmiLoop = entries.Any(static e => HmiFile.IsHmiFileName(e.Name))
            ? HmiLoopExport.From(loop)
            : HmiLoopExport.Once;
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

            var isRiff = RiffWaveFile.IsRiffWave(bytes);
            if (!isVoc && !isXmidi && !isRiff && !isAcm && !isHmi)
            {
                continue;
            }

            try
            {
                if (isVoc)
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
                    var song = HmiFile.Parse(bytes, entry.Name);
                    if (song.Select(device).Tracks.Count == 0)
                    {
                        AnsiConsole.MarkupLine("  [yellow]skipped[/] {0}: no track plays on device {1:X4}",
                            Markup.Escape(entry.Name), device);
                        skipped++;
                        continue;
                    }

                    if (WriteHmiMidi(song, device, outputDir, hmiLoop, true))
                    {
                        hmiLoopsApplied++;
                    }
                }
                else if (isRiff)
                {
                    WriteRiff(RiffWaveFile.Parse(bytes, entry.Name), outputDir, true);
                }
                else
                {
                    WriteMidi(XmidiFile.Parse(bytes, entry.Name), outputDir, loop, true);
                }

                written++;
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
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
        var stem = Path.GetFileNameWithoutExtension(wave.Name);
        if (string.IsNullOrEmpty(stem))
        {
            stem = wave.Name;
        }

        var path = Path.Combine(outputDir, stem + ".wav");
        File.WriteAllBytes(path, wave.Riff);
        if (!quiet)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey]({1} Hz, {2}-bit, {3} ch, {4:F2}s)[/]",
                Markup.Escape(path), wave.SampleRate, wave.BitsPerSample, wave.Channels, wave.DurationSeconds);
        }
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

    /// <summary>
    ///     Writes an HMI song as a format 0 standard MIDI file, <c>&lt;stem&gt;.mid</c>, through
    ///     <see cref="HmiMidiConverter" />: what FALL.EXE sends a driver of type <paramref name="device" />, in its
    ///     order, its global loop played as <paramref name="loop" /> asks. Tracks written for other devices, events the
    ///     engine leaves unsent because their track is muted, and a pass count a song without a global loop cannot
    ///     take are reported even in a quiet batch. Returns whether the loop choice applied (the play stopped at the
    ///     song's global loop end), which a quiet batch counts for its passes label.
    /// </summary>
    private static bool WriteHmiMidi(HmiFile song, ushort device, string outputDir, HmiLoopExport loop,
        bool quiet = false)
    {
        var conversion = HmiMidiConverter.Convert(song, device, loop: loop);
        var path = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(song.Name) + ".mid");
        File.WriteAllBytes(path, conversion.Bytes);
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

        if (quiet && loop.Mode == HmiLoopMode.Passes && selection.Loop is null)
        {
            AnsiConsole.MarkupLine("  [yellow]{0}[/]: {1}", Markup.Escape(song.Name),
                Markup.Escape(DescribeNoLoop(loop)));
        }

        if (!quiet)
        {
            AnsiConsole.MarkupLine("[green]Wrote[/] {0}  [grey]{1}[/]", Markup.Escape(path),
                Markup.Escape(string.Create(CultureInfo.InvariantCulture,
                    $"{selection.Tracks.Count} track(s) for device {device:X4}, {playback.NoteOns} note-ons, {loop.Describe()}, {DescribeHmiEnd(song, selection, playback)}")));
        }

        return playback.LoopApplied;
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

    private static void RunInfo(string input, string? entryName, ushort device)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        if (IsDaggerfallSoundArchive(input))
        {
            ShowDaggerfallSounds(input, entryName);
            return;
        }

        if (IsRedguardSfxBank(input))
        {
            ShowRedguardSfx(input, entryName);
            return;
        }

        if (IsRedguardRtx(input))
        {
            ShowRedguardRtx(input, entryName);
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

        // Content first, as decode routes it: an XMIDI file is no VOC whatever its name says.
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

        // RIFF/WAVE in the order decode routes it: Battlespire's SPIRE.SND numbers its 370 entries, so content decides.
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

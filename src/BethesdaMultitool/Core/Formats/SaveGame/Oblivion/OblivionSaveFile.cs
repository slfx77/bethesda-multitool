using System.Globalization;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Formats.SaveGame.Unreal;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     An Oblivion save (<c>TES4SAVEGAME</c>), or an Oblivion Remastered save, which holds one inside an Unreal Engine
///     save together with its own parts (<see cref="RemasteredSaveParts" />).
///     <para>
///         Layout of the original's data: magic, the version (0 and a minor version), the time of the program, a uint32
///         header version, the header behind its length (<see cref="OblivionSaveHeader" />), a uint8 plugin count with
///         the plugin names, and where the list of record IDs stands. <see cref="OblivionSaveContents" /> reads what
///         follows. Little-endian throughout.
///     </para>
///     <para>
///         Measured December 16, 2026 on the 61 Oblivion Remastered saves on this machine (minor version 127): every
///         part ends where the next one begins. The layout comes from the remaster's own program, which still reads
///         older versions; no save of the original game was at hand to measure.
///     </para>
/// </summary>
internal sealed class OblivionSaveFile
{
    private const string RemasterClass = "/Script/Altar.VAltarSaveContainer";

    internal enum SaveKind { Unknown, Original, Remastered }

    private OblivionSaveFile(string path, PluginSaveReader save, byte[] bytes, RemasteredSaveParts? remaster)
    {
        (SourcePath, Bytes, Start, End, Remaster) = (path, bytes, save.Position, save.Position + save.Left, remaster);
        if (save.Left < Magic.Length || !save.Take(Magic.Length).SequenceEqual(Magic))
        {
            throw new InvalidDataException($"'{path}' does not hold an Oblivion save.");
        }

        (_, MinorVersion) = (save.Byte(), save.Byte());
        save.Take(8 * sizeof(ushort) + sizeof(uint));
        var length = save.UInt32();
        var header = save.Position;
        save.Take(length);
        Header = OblivionSaveHeader.Read(new OblivionSaveReader(bytes, header, save.Position, []));
        var names = new OblivionSaveReader(bytes, save.Position, End, []);
        Plugins = names.List(names.Byte(), _ => names.ByteText());
        (IdsOffset, ContentsStart) = (names.UInt32(), names.Position);
    }

    public static ReadOnlySpan<byte> Magic => "TES4SAVEGAME"u8;

    public string SourcePath { get; }

    public byte MinorVersion { get; }

    public OblivionSaveHeader Header { get; }

    public IReadOnlyList<string> Plugins { get; }

    /// <summary>What Oblivion Remastered adds; null for a save of the original game.</summary>
    public RemasteredSaveParts? Remaster { get; }

    /// <summary>The bytes that hold the original's data, from <see cref="Start" /> to <see cref="End" />.</summary>
    internal byte[] Bytes { get; }

    internal int Start { get; }

    internal int End { get; }

    /// <summary>Where the list of record IDs stands, counted from <see cref="Start" />.</summary>
    internal uint IdsOffset { get; }

    internal int ContentsStart { get; }

    /// <summary>Reads the save, or gives null when the file is neither kind.</summary>
    /// <exception cref="InvalidDataException">The file is truncated or damaged.</exception>
    public static OblivionSaveFile? TryRead(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using (var input = File.OpenRead(path))
        {
            Span<byte> prefix = stackalloc byte[Magic.Length];
            var signature = prefix[..input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false)];
            if (!HasSignature(signature))
            {
                return null;
            }
        }

        var bytes = File.ReadAllBytes(path);
        var reader = new PluginSaveReader(bytes);
        if (bytes.AsSpan().StartsWith(Magic))
        {
            return new OblivionSaveFile(path, reader, bytes, null);
        }

        // Other games' Unreal Engine saves, and the remaster's settings, have other classes.
        if (UnrealSaveArchive.ReadClass(reader) != RemasterClass ||
            !UnrealProperty.ReadAll(bytes, reader).TryGetValue("AltarSaveData", out var packed))
        {
            return null;
        }

        var unpacked = UnrealSaveArchive.Unpack(packed.OpenBytes(), bytes);
        var save = new PluginSaveReader(unpacked, sizeof(uint));
        UnrealSaveArchive.ReadClass(save);
        var parts = UnrealProperty.ReadAll(unpacked, save);
        return parts.TryGetValue("OblivionData", out var data)
            ? new OblivionSaveFile(path, data.OpenBytes(), unpacked, RemasteredSaveParts.Read(parts))
            : throw new InvalidDataException($"'{path}' holds no Oblivion data.");
    }

    /// <summary>Whether a file that begins like this can be a save of either kind.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> prefix) =>
        prefix.StartsWith(Magic) || prefix.StartsWith(UnrealSaveArchive.Magic);

    internal static SaveKind Probe(string path)
    {
        if (!File.Exists(path)) return SaveKind.Unknown;
        using var input = File.OpenRead(path);
        return Probe(input);
    }

    internal static SaveKind Probe(Stream input)
    {
        Span<byte> prefix = stackalloc byte[Magic.Length];
        var bytes = prefix[..input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false)];
        if (bytes.StartsWith(Magic)) return SaveKind.Original;
        if (!bytes.StartsWith(UnrealSaveArchive.Magic)) return SaveKind.Unknown;

        input.Position = UnrealSaveArchive.Magic.Length;
        return UnrealSaveArchive.HasClass(input, RemasterClass) ? SaveKind.Remastered : SaveKind.Unknown;
    }

    /// <summary>The header and the plugins as fields.</summary>
    public ClassicSaveDetails Describe() => new(BethesdaGame.Oblivion, SourcePath,
    [
        new("Save", "Format", FormattableString.Invariant($"TES4SAVEGAME 0.{MinorVersion}") +
                              (Remaster is null ? "" : " (Oblivion Remastered)")),
        new("Save", "Number", PluginSaveReport.Text(Header.SaveNumber)),
        new("Save", "Saved", Header.SavedTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? ""),
        new("Save", "Played time", Header.PlayedTime.ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture)),
        new("Character", "Name", Words(Header.PlayerName)),
        new("Character", "Level", PluginSaveReport.Text(Header.Level)),
        new("Location", "Location", Header.Place),
        .. Plugins.Select((plugin, index) => new ClassicSaveField("Plugins",
            index.ToString("X2", CultureInfo.InvariantCulture), plugin, IsSourceName: true))
    ]);

    /// <summary>The picture the save carries.</summary>
    public SaveScreenshot? ReadPicture() => Remaster is null ? Header.Picture : Remaster.ReadPicture();

    /// <summary>What the player typed, when the save holds a key in its place.</summary>
    public string Words(string text) => Remaster?.Words.GetValueOrDefault(text) ?? text;
}
